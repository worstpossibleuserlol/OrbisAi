#include "orbisai/native_inference.h"

#include "llama.h"

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdint>
#include <cstring>
#include <exception>
#include <limits>
#include <mutex>
#include <memory>
#include <new>
#include <string>
#include <vector>

struct OrbisAiEngine {
    std::mutex mutex;
    std::atomic<bool> cancelled{false};
    llama_model * model = nullptr;
    llama_context * context = nullptr;
    const llama_vocab * vocab = nullptr;
    OrbisAiEngineOptions options = {};
    uint64_t generation_count = 0;
};

namespace {

std::once_flag g_backend_once;

void set_error(char * destination, size_t capacity, const char * message) {
    if (destination == nullptr || capacity == 0) {
        return;
    }

    const char * text = message == nullptr ? "Unknown native inference error." : message;
    const size_t length = std::min(capacity - 1, std::strlen(text));
    std::memcpy(destination, text, length);
    destination[length] = '\0';
}

bool should_abort(void * user_data) {
    const OrbisAiEngine * engine = static_cast<const OrbisAiEngine *>(user_data);
    return engine == nullptr || engine->cancelled.load(std::memory_order_relaxed);
}

bool continue_model_loading(float progress, void * user_data) {
    (void)progress;
    const OrbisAiEngine * engine = static_cast<const OrbisAiEngine *>(user_data);
    return engine != nullptr && !engine->cancelled.load(std::memory_order_relaxed);
}

void release_model(OrbisAiEngine * engine) {
    if (engine->context != nullptr) {
        llama_free(engine->context);
        engine->context = nullptr;
    }

    if (engine->model != nullptr) {
        llama_model_free(engine->model);
        engine->model = nullptr;
    }

    engine->vocab = nullptr;
}

bool valid_options(const OrbisAiEngineOptions & options) {
    return options.threads >= 1 && options.threads <= 16 &&
           options.context_tokens >= 128 && options.context_tokens <= 4096 &&
           options.max_new_tokens >= 1 && options.max_new_tokens <= 1024 &&
           options.max_new_tokens < options.context_tokens &&
           options.top_k >= 1 && options.top_k <= 1000 &&
           options.repeat_last_n >= 0 && options.repeat_last_n <= 4096 &&
           std::isfinite(options.repeat_penalty) &&
           options.repeat_penalty >= 1.0f && options.repeat_penalty <= 1.5f &&
           std::isfinite(options.top_p) &&
           options.top_p > 0.0f && options.top_p <= 1.0f &&
           std::isfinite(options.temperature) &&
           options.temperature >= 0.0f && options.temperature <= 2.0f;
}

int32_t process_tokens(
    OrbisAiEngine * engine,
    llama_batch_ext * batch,
    const std::vector<llama_token> & tokens,
    llama_pos & next_position) {

    const size_t batch_limit = std::max<size_t>(1, llama_n_batch(engine->context));

    for (size_t offset = 0; offset < tokens.size(); offset += batch_limit) {
        if (engine->cancelled.load(std::memory_order_relaxed)) {
            return ORBISAI_ENGINE_CANCELLED;
        }

        llama_batch_ext_clear(batch);
        const size_t count = std::min(batch_limit, tokens.size() - offset);

        for (size_t index = 0; index < count; ++index) {
            const int32_t batch_index = llama_batch_ext_add_token(batch, 0, tokens[offset + index]);
            if (batch_index < 0) {
                return ORBISAI_ENGINE_DECODE_FAILED;
            }

            const llama_pos position = next_position++;
            if (!llama_batch_ext_set_pos(batch, batch_index, &position)) {
                return ORBISAI_ENGINE_DECODE_FAILED;
            }

            const bool is_last_prompt_token = offset + index + 1 == tokens.size();
            if (!llama_batch_ext_set_output_logits(batch, batch_index, is_last_prompt_token)) {
                return ORBISAI_ENGINE_DECODE_FAILED;
            }
        }

        const int32_t result = llama_process(engine->context, LLAMA_PROCESS_TYPE_DECODE, batch);
        if (result != 0) {
            return engine->cancelled.load(std::memory_order_relaxed)
                ? ORBISAI_ENGINE_CANCELLED
                : ORBISAI_ENGINE_DECODE_FAILED;
        }
    }

    return ORBISAI_ENGINE_OK;
}

struct BatchDeleter {
    void operator()(llama_batch_ext * batch) const {
        if (batch != nullptr) llama_batch_ext_free(batch);
    }
};

struct SamplerDeleter {
    void operator()(llama_sampler * sampler) const {
        if (sampler != nullptr) llama_sampler_free(sampler);
    }
};

} // namespace

extern "C" {

uint32_t orbisai_engine_abi_version(void) {
    return ORBISAI_ENGINE_ABI_VERSION;
}

uint32_t orbisai_engine_capabilities(void) {
    return ORBISAI_CAP_STRUCTURED_CHAT |
        ORBISAI_CAP_MODEL_UNLOAD |
        ORBISAI_CAP_TOKEN_STREAMING |
        ORBISAI_CAP_MODEL_ARCHITECTURE |
        ORBISAI_CAP_CANCELLATION |
        ORBISAI_CAP_CHAT_TEMPLATE_VALIDATION |
        ORBISAI_CAP_REPEAT_PENALTY;
}

const char * orbisai_engine_runtime_version(void) {
    return llama_version();
}

OrbisAiEngineOptions orbisai_engine_default_options(void) {
    OrbisAiEngineOptions options = {};
    options.threads = 4;
    options.context_tokens = 512;
    options.max_new_tokens = 192;
    options.top_k = 40;
    options.repeat_last_n = 64;
    options.repeat_penalty = 1.1f;
    options.top_p = 0.9f;
    options.temperature = 0.7f;
    options.random_seed = 0x4F524249U;
    return options;
}

OrbisAiEngine * orbisai_engine_create(void) {
    return new (std::nothrow) OrbisAiEngine();
}

void orbisai_engine_destroy(OrbisAiEngine * engine) {
    if (engine == nullptr) {
        return;
    }

    engine->cancelled.store(true, std::memory_order_relaxed);
    {
        // Wait for an active operation before releasing model state.
        std::lock_guard<std::mutex> lock(engine->mutex);
        release_model(engine);
    }

    // The mutex must be unlocked before its owning engine object is destroyed.
    delete engine;
}

int32_t orbisai_engine_load_model(
    OrbisAiEngine * engine,
    const char * model_path,
    const OrbisAiEngineOptions * options,
    char * error_buffer,
    size_t error_capacity) {

    if (engine == nullptr || model_path == nullptr || model_path[0] == '\0') {
        set_error(error_buffer, error_capacity, "A model path and engine handle are required.");
        return ORBISAI_ENGINE_INVALID_ARGUMENT;
    }

    const OrbisAiEngineOptions selected = options == nullptr
        ? orbisai_engine_default_options() : *options;
    if (!valid_options(selected)) {
        set_error(error_buffer, error_capacity, "Runtime options are outside their supported limits.");
        return ORBISAI_ENGINE_INVALID_ARGUMENT;
    }

    std::lock_guard<std::mutex> lock(engine->mutex);
    if (engine->cancelled.load(std::memory_order_relaxed)) {
        set_error(error_buffer, error_capacity, "Model loading was cancelled.");
        return ORBISAI_ENGINE_CANCELLED;
    }
    release_model(engine);

    try {
        std::call_once(g_backend_once, [] { llama_backend_init(); });

        llama_model_params model_params = llama_model_default_params();
        model_params.n_gpu_layers = 0;
        // Model loading can take much longer than context creation. Poll the
        // same atomic stop flag from llama.cpp so the UI Stop action aborts
        // tensor loading instead of waiting for the whole GGUF to finish.
        model_params.progress_callback = &continue_model_loading;
        model_params.progress_callback_user_data = engine;

        engine->model = llama_model_load_from_file(model_path, model_params);
        if (engine->cancelled.load(std::memory_order_relaxed)) {
            release_model(engine);
            set_error(error_buffer, error_capacity, "Model loading was cancelled.");
            return ORBISAI_ENGINE_CANCELLED;
        }
        if (engine->model == nullptr) {
            set_error(error_buffer, error_capacity, "llama.cpp could not load this GGUF model file.");
            return ORBISAI_ENGINE_MODEL_LOAD_FAILED;
        }

        const char * embedded_template = llama_model_chat_template(engine->model, nullptr);
        if (embedded_template == nullptr || embedded_template[0] == '\0') {
            release_model(engine);
            set_error(error_buffer, error_capacity,
                "This GGUF does not contain a supported default chat template.");
            return ORBISAI_ENGINE_UNSUPPORTED_TEMPLATE;
        }

        llama_context_params context_params = llama_context_default_params();
        context_params.n_ctx = selected.context_tokens;
        context_params.n_batch = std::min<uint32_t>(selected.context_tokens, 128);
        context_params.n_ubatch = context_params.n_batch;
        context_params.n_seq_max = 1;
        context_params.n_threads = selected.threads;
        context_params.n_threads_batch = selected.threads;
        context_params.abort_callback = &should_abort;
        context_params.abort_callback_data = engine;

        engine->context = llama_init_from_model(engine->model, context_params);
        if (engine->context == nullptr) {
            const bool was_cancelled = engine->cancelled.load(std::memory_order_relaxed);
            release_model(engine);
            set_error(error_buffer, error_capacity, was_cancelled
                ? "Model loading was cancelled."
                : "llama.cpp could not create the inference context.");
            return was_cancelled ? ORBISAI_ENGINE_CANCELLED : ORBISAI_ENGINE_MODEL_LOAD_FAILED;
        }

        engine->vocab = llama_model_get_vocab(engine->model);
        engine->options = selected;
        engine->generation_count = 0;
        if (engine->vocab == nullptr) {
            release_model(engine);
            set_error(error_buffer, error_capacity, "The loaded model does not expose a tokenizer vocabulary.");
            return ORBISAI_ENGINE_MODEL_LOAD_FAILED;
        }

        if (engine->cancelled.load(std::memory_order_relaxed)) {
            release_model(engine);
            set_error(error_buffer, error_capacity, "Model loading was cancelled.");
            return ORBISAI_ENGINE_CANCELLED;
        }
        if (error_buffer != nullptr && error_capacity > 0)
            error_buffer[0] = '\0';
        return ORBISAI_ENGINE_OK;
    }
    catch (const std::exception & error) {
        const bool was_cancelled = engine->cancelled.load(std::memory_order_relaxed);
        release_model(engine);
        set_error(error_buffer, error_capacity, was_cancelled
            ? "Model loading was cancelled." : error.what());
        return was_cancelled ? ORBISAI_ENGINE_CANCELLED : ORBISAI_ENGINE_INTERNAL_ERROR;
    }
    catch (...) {
        const bool was_cancelled = engine->cancelled.load(std::memory_order_relaxed);
        release_model(engine);
        set_error(error_buffer, error_capacity, was_cancelled
            ? "Model loading was cancelled."
            : "Unexpected error while loading the local model.");
        return was_cancelled ? ORBISAI_ENGINE_CANCELLED : ORBISAI_ENGINE_INTERNAL_ERROR;
    }
}

int32_t orbisai_engine_unload_model(OrbisAiEngine * engine) {
    if (engine == nullptr)
        return ORBISAI_ENGINE_INVALID_ARGUMENT;

    std::lock_guard<std::mutex> lock(engine->mutex);
    // Unload is not a new operation. Preserve a pending stop request so a model
    // switch cannot accidentally erase cancellation and continue loading.
    release_model(engine);
    return ORBISAI_ENGINE_OK;
}

int32_t orbisai_engine_get_model_architecture(
    OrbisAiEngine * engine,
    char * architecture_buffer,
    size_t architecture_capacity,
    char * error_buffer,
    size_t error_capacity) {

    if (architecture_buffer != nullptr && architecture_capacity > 0)
        architecture_buffer[0] = '\0';

    if (engine == nullptr || architecture_buffer == nullptr || architecture_capacity == 0) {
        set_error(error_buffer, error_capacity, "An engine and architecture output buffer are required.");
        return ORBISAI_ENGINE_INVALID_ARGUMENT;
    }
    std::lock_guard<std::mutex> lock(engine->mutex);
    if (engine->model == nullptr) {
        set_error(error_buffer, error_capacity, "No local model is loaded.");
        return ORBISAI_ENGINE_NOT_READY;
    }

    const int32_t length = llama_model_meta_val_str(
        engine->model, "general.architecture", architecture_buffer, architecture_capacity);
    if (length <= 0 || static_cast<size_t>(length) >= architecture_capacity) {
        architecture_buffer[0] = '\0';
        set_error(error_buffer, error_capacity, "The GGUF file does not expose a valid general.architecture value.");
        return ORBISAI_ENGINE_MODEL_INFO_FAILED;
    }

    if (error_buffer != nullptr && error_capacity > 0)
        error_buffer[0] = '\0';
    return ORBISAI_ENGINE_OK;
}

int32_t orbisai_engine_format_chat(
    OrbisAiEngine * engine,
    const OrbisAiChatMessage * messages,
    size_t message_count,
    char * output_buffer,
    size_t output_capacity,
    size_t * output_bytes,
    char * error_buffer,
    size_t error_capacity) {

    if (output_bytes != nullptr)
        *output_bytes = 0;
    if (output_buffer != nullptr && output_capacity > 0)
        output_buffer[0] = '\0';

    if (engine == nullptr || messages == nullptr || message_count == 0 ||
        message_count > 128 || output_buffer == nullptr || output_capacity == 0 ||
        output_bytes == nullptr ||
        output_capacity > static_cast<size_t>(std::numeric_limits<int32_t>::max())) {
        set_error(error_buffer, error_capacity, "A loaded engine, 1-128 chat messages and a valid output buffer are required.");
        return ORBISAI_ENGINE_INVALID_ARGUMENT;
    }

    std::lock_guard<std::mutex> lock(engine->mutex);
    if (engine->model == nullptr) {
        set_error(error_buffer, error_capacity, "No local model is loaded.");
        return ORBISAI_ENGINE_NOT_READY;
    }

    try {
    const char * chat_template = llama_model_chat_template(engine->model, nullptr);
    if (chat_template == nullptr || chat_template[0] == '\0') {
        set_error(error_buffer, error_capacity, "This GGUF model does not contain a default chat template.");
        return ORBISAI_ENGINE_UNSUPPORTED_TEMPLATE;
    }

    std::vector<llama_chat_message> native_messages;
    native_messages.reserve(message_count);
    for (size_t index = 0; index < message_count; ++index) {
        const char * role = messages[index].role;
        const char * content = messages[index].content;
        if (role == nullptr || content == nullptr ||
            (std::strcmp(role, "system") != 0 &&
             std::strcmp(role, "user") != 0 &&
             std::strcmp(role, "assistant") != 0)) {
            set_error(error_buffer, error_capacity, "Chat messages must use system, user or assistant roles and non-null content.");
            return ORBISAI_ENGINE_INVALID_ARGUMENT;
        }

        native_messages.push_back({ role, content });
    }

    // llama.cpp applies the exact template stored in this model's GGUF metadata.
    // Unsupported Jinja constructs are rejected by llama.cpp; no ChatML fallback is used.
    const int32_t required = llama_chat_apply_template(
        chat_template, native_messages.data(), native_messages.size(), true, nullptr, 0);
    if (required <= 0) {
        set_error(error_buffer, error_capacity, "llama.cpp could not apply this model's GGUF chat template.");
        return ORBISAI_ENGINE_UNSUPPORTED_TEMPLATE;
    }

    *output_bytes = static_cast<size_t>(required);
    if (static_cast<size_t>(required) >= output_capacity) {
        set_error(error_buffer, error_capacity, "The formatted prompt buffer is too small.");
        return ORBISAI_ENGINE_OUTPUT_TOO_SMALL;
    }

    const int32_t written = llama_chat_apply_template(
        chat_template, native_messages.data(), native_messages.size(), true,
        output_buffer, static_cast<int32_t>(output_capacity));
    if (written != required || written < 0 ||
        static_cast<size_t>(written) >= output_capacity) {
        output_buffer[0] = '\0';
        *output_bytes = 0;
        set_error(error_buffer, error_capacity, "The model chat template could not be formatted into the output buffer.");
        return ORBISAI_ENGINE_UNSUPPORTED_TEMPLATE;
    }
    if (std::memchr(output_buffer, '\0', static_cast<size_t>(written)) != nullptr) {
        output_buffer[0] = '\0';
        *output_bytes = 0;
        set_error(error_buffer, error_capacity, "The model chat template produced an embedded NUL character.");
        return ORBISAI_ENGINE_UNSUPPORTED_TEMPLATE;
    }

    output_buffer[written] = '\0';
    if (error_buffer != nullptr && error_capacity > 0)
        error_buffer[0] = '\0';
    return ORBISAI_ENGINE_OK;
    }
    catch (const std::exception & error) {
        if (output_buffer != nullptr && output_capacity > 0)
            output_buffer[0] = '\0';
        if (output_bytes != nullptr)
            *output_bytes = 0;
        set_error(error_buffer, error_capacity, error.what());
        return ORBISAI_ENGINE_INTERNAL_ERROR;
    }
    catch (...) {
        if (output_buffer != nullptr && output_capacity > 0)
            output_buffer[0] = '\0';
        if (output_bytes != nullptr)
            *output_bytes = 0;
        set_error(error_buffer, error_capacity, "Unexpected error while formatting the local conversation.");
        return ORBISAI_ENGINE_INTERNAL_ERROR;
    }
}

static int32_t generate_internal(
    OrbisAiEngine * engine,
    const char * formatted_prompt,
    char * output_buffer,
    size_t output_capacity,
    size_t * output_bytes,
    char * error_buffer,
    size_t error_capacity,
    OrbisAiTokenCallback token_callback,
    void * user_data) {

    if (output_bytes != nullptr)
        *output_bytes = 0;
    if (output_buffer != nullptr && output_capacity > 0)
        output_buffer[0] = '\0';

    if (engine == nullptr || formatted_prompt == nullptr ||
        output_buffer == nullptr || output_capacity == 0 || output_bytes == nullptr ||
        output_capacity > static_cast<size_t>(std::numeric_limits<int32_t>::max())) {
        set_error(error_buffer, error_capacity,
            "The engine, prompt, and output buffer are required; output capacity must fit the native API.");
        return ORBISAI_ENGINE_INVALID_ARGUMENT;
    }

    const size_t prompt_length = std::strlen(formatted_prompt);
    if (prompt_length == 0 || prompt_length > 128 * 1024 ||
        prompt_length > static_cast<size_t>(std::numeric_limits<int32_t>::max())) {
        set_error(error_buffer, error_capacity, "Prompt is empty or exceeds the 128 KiB input limit.");
        return ORBISAI_ENGINE_INVALID_ARGUMENT;
    }

    std::lock_guard<std::mutex> lock(engine->mutex);
    if (engine->cancelled.load(std::memory_order_relaxed)) {
        set_error(error_buffer, error_capacity, "Generation was cancelled.");
        return ORBISAI_ENGINE_CANCELLED;
    }
    if (engine->model == nullptr || engine->context == nullptr || engine->vocab == nullptr) {
        set_error(error_buffer, error_capacity, "No local model is loaded.");
        return ORBISAI_ENGINE_NOT_READY;
    }

    try {
        llama_memory_clear(llama_get_memory(engine->context), true);

        int32_t token_count = llama_tokenize(
            engine->vocab, formatted_prompt, static_cast<int32_t>(prompt_length),
            nullptr, 0, false, true);

        if (token_count == std::numeric_limits<int32_t>::min()) {
            set_error(error_buffer, error_capacity, "Prompt token count exceeds the supported range.");
            return ORBISAI_ENGINE_TOKENIZE_FAILED;
        }
        if (token_count < 0)
            token_count = -token_count;
        if (token_count <= 0 ||
            static_cast<uint32_t>(token_count) >= engine->options.context_tokens) {
            set_error(error_buffer, error_capacity, "Prompt must leave at least one token slot in the configured context.");
            return ORBISAI_ENGINE_TOKENIZE_FAILED;
        }

        const uint32_t context_budget =
            engine->options.context_tokens - static_cast<uint32_t>(token_count);
        const uint32_t generation_budget =
            std::min(engine->options.max_new_tokens, context_budget);
        if (generation_budget == 0) {
            set_error(error_buffer, error_capacity, "Configured context has no room for a generated token.");
            return ORBISAI_ENGINE_TOKENIZE_FAILED;
        }

        std::vector<llama_token> prompt_tokens(static_cast<size_t>(token_count));
        const int32_t actual_count = llama_tokenize(
            engine->vocab, formatted_prompt, static_cast<int32_t>(prompt_length),
            prompt_tokens.data(), token_count, false, true);
        if (actual_count <= 0 || actual_count != token_count) {
            set_error(error_buffer, error_capacity, "The model tokenizer could not encode the prompt.");
            return ORBISAI_ENGINE_TOKENIZE_FAILED;
        }

        llama_batch_ext * raw_batch = llama_batch_ext_init(engine->context);
        if (raw_batch == nullptr) {
            set_error(error_buffer, error_capacity, "Could not allocate a llama.cpp token batch.");
            return ORBISAI_ENGINE_INTERNAL_ERROR;
        }

        std::unique_ptr<llama_batch_ext, BatchDeleter> batch(raw_batch);
        llama_pos next_position = 0;
        int32_t status = process_tokens(engine, batch.get(), prompt_tokens, next_position);
        if (status != ORBISAI_ENGINE_OK) {
            
            set_error(error_buffer, error_capacity,
                status == ORBISAI_ENGINE_CANCELLED ? "Generation was cancelled." : "Prompt evaluation failed.");
            return status;
        }

        llama_sampler * raw_sampler = llama_sampler_chain_init(llama_sampler_chain_default_params());
        if (raw_sampler == nullptr) {
            
            set_error(error_buffer, error_capacity, "Could not create the local sampling chain.");
            return ORBISAI_ENGINE_INTERNAL_ERROR;
        }

        std::unique_ptr<llama_sampler, SamplerDeleter> sampler(raw_sampler);
        const auto add_sampler = [&sampler](llama_sampler * child) {
            if (child == nullptr)
                return false;
            llama_sampler_chain_add(sampler.get(), child);
            return true;
        };
        if (engine->options.temperature <= 0.001f) {
            // Deterministic decoding still honors the user's repeat-penalty setting.
            if (!add_sampler(llama_sampler_init_penalties(
                    llama_vocab_n_tokens(engine->vocab), engine->options.repeat_last_n,
                    engine->options.repeat_penalty, 0.0f, 0.0f)) ||
                !add_sampler(llama_sampler_init_greedy())) {
                set_error(error_buffer, error_capacity, "Could not initialize the deterministic sampling chain.");
                return ORBISAI_ENGINE_INTERNAL_ERROR;
            }
        } else {
            if (!add_sampler(llama_sampler_init_top_k(engine->options.top_k)) ||
                !add_sampler(llama_sampler_init_top_p(engine->options.top_p, 1))) {
                set_error(error_buffer, error_capacity, "Could not initialize top-k/top-p sampling.");
                return ORBISAI_ENGINE_INTERNAL_ERROR;
            }
            // The pinned llama.cpp API recommends top-k/top-p before penalties to
            // avoid scanning the full vocabulary for repeated tokens.
            if (!add_sampler(llama_sampler_init_penalties(
                    llama_vocab_n_tokens(engine->vocab), engine->options.repeat_last_n,
                    engine->options.repeat_penalty, 0.0f, 0.0f)) ||
                !add_sampler(llama_sampler_init_temp(engine->options.temperature))) {
                set_error(error_buffer, error_capacity, "Could not initialize penalty/temperature sampling.");
                return ORBISAI_ENGINE_INTERNAL_ERROR;
            }
            const uint64_t generation_sequence = engine->generation_count;
            const uint32_t generation_seed = engine->options.random_seed ^
                static_cast<uint32_t>(generation_sequence) ^
                static_cast<uint32_t>(generation_sequence >> 32);
            if (!add_sampler(llama_sampler_init_dist(generation_seed))) {
                set_error(error_buffer, error_capacity, "Could not initialize random sampling.");
                return ORBISAI_ENGINE_INTERNAL_ERROR;
            }
            ++engine->generation_count;
        }

        int32_t result = ORBISAI_ENGINE_OK;
        for (uint32_t generated = 0; generated < generation_budget; ++generated) {
            if (engine->cancelled.load(std::memory_order_relaxed)) {
                result = ORBISAI_ENGINE_CANCELLED;
                break;
            }

            const llama_token token = llama_sampler_sample(sampler.get(), engine->context, -1);
            if (llama_vocab_is_eog(engine->vocab, token))
                break;

            char piece_buffer[256];
            int32_t piece_length = llama_token_to_piece(
                engine->vocab, token, piece_buffer, static_cast<int32_t>(sizeof(piece_buffer)), 0, false);

            std::vector<char> expanded_piece;
            if (piece_length == std::numeric_limits<int32_t>::min()) {
                result = ORBISAI_ENGINE_DECODE_FAILED;
                set_error(error_buffer, error_capacity, "A generated token reported an invalid text buffer size.");
                break;
            }
            if (piece_length < 0) {
                const size_t required_piece_bytes = static_cast<size_t>(-piece_length);
                const size_t remaining_output_bytes = output_capacity - 1 - *output_bytes;
                if (required_piece_bytes > remaining_output_bytes) {
                    result = ORBISAI_ENGINE_OUTPUT_TOO_SMALL;
                    set_error(error_buffer, error_capacity, "A generated token exceeds the remaining response buffer.");
                    break;
                }
                expanded_piece.resize(required_piece_bytes);
                piece_length = llama_token_to_piece(
                    engine->vocab, token, expanded_piece.data(),
                    static_cast<int32_t>(expanded_piece.size()), 0, false);
            }

            if (piece_length < 0) {
                result = ORBISAI_ENGINE_DECODE_FAILED;
                set_error(error_buffer, error_capacity, "A generated token could not be converted to text.");
                break;
            }

            const char * piece = expanded_piece.empty() ? piece_buffer : expanded_piece.data();
            if (std::memchr(piece, '\0', static_cast<size_t>(piece_length)) != nullptr) {
                result = ORBISAI_ENGINE_DECODE_FAILED;
                set_error(error_buffer, error_capacity, "The model generated text containing an embedded NUL character.");
                break;
            }
            if (static_cast<size_t>(piece_length) > output_capacity - 1 - *output_bytes) {
                result = ORBISAI_ENGINE_OUTPUT_TOO_SMALL;
                set_error(error_buffer, error_capacity, "Output buffer is too small for the generated response.");
                break;
            }

            std::memcpy(output_buffer + *output_bytes, piece, static_cast<size_t>(piece_length));
            *output_bytes += static_cast<size_t>(piece_length);
            output_buffer[*output_bytes] = '\0';

            if (token_callback != nullptr && piece_length > 0 &&
                token_callback(piece, static_cast<size_t>(piece_length), user_data) != 0) {
                result = ORBISAI_ENGINE_CALLBACK_FAILED;
                set_error(error_buffer, error_capacity, "The token callback aborted generation.");
                break;
            }

            // The sampled token only needs to be decoded when another sample
            // will be requested. Skipping the final decode keeps the position
            // counter inside the configured context window.
            if (generated + 1U < generation_budget) {
                llama_batch_ext_clear(batch.get());
                const int32_t batch_index = llama_batch_ext_add_token(batch.get(), 0, token);
                if (batch_index < 0) {
                    result = ORBISAI_ENGINE_DECODE_FAILED;
                    set_error(error_buffer, error_capacity, "Could not append a generated token to the context.");
                    break;
                }

                const llama_pos position = next_position++;
                if (!llama_batch_ext_set_pos(batch.get(), batch_index, &position) ||
                    !llama_batch_ext_set_output_logits(batch.get(), batch_index, true)) {
                    result = ORBISAI_ENGINE_DECODE_FAILED;
                    set_error(error_buffer, error_capacity, "Could not configure the next-token evaluation.");
                    break;
                }

                const int32_t decode_result = llama_process(engine->context, LLAMA_PROCESS_TYPE_DECODE, batch.get());
                if (decode_result != 0) {
                    result = engine->cancelled.load(std::memory_order_relaxed)
                        ? ORBISAI_ENGINE_CANCELLED : ORBISAI_ENGINE_DECODE_FAILED;
                    set_error(error_buffer, error_capacity,
                        result == ORBISAI_ENGINE_CANCELLED ? "Generation was cancelled." : "Model token evaluation failed.");
                    break;
                }
            }
        }

        
        

        if (result == ORBISAI_ENGINE_OK && error_buffer != nullptr && error_capacity > 0)
            error_buffer[0] = '\0';
        return result;
    }
    catch (const std::exception & error) {
        const bool was_cancelled = engine->cancelled.load(std::memory_order_relaxed);
        set_error(error_buffer, error_capacity, was_cancelled
            ? "Generation was cancelled." : error.what());
        return was_cancelled ? ORBISAI_ENGINE_CANCELLED : ORBISAI_ENGINE_INTERNAL_ERROR;
    }
    catch (...) {
        const bool was_cancelled = engine->cancelled.load(std::memory_order_relaxed);
        set_error(error_buffer, error_capacity, was_cancelled
            ? "Generation was cancelled." : "Unexpected error during local inference.");
        return was_cancelled ? ORBISAI_ENGINE_CANCELLED : ORBISAI_ENGINE_INTERNAL_ERROR;
    }
}

int32_t orbisai_engine_generate(
    OrbisAiEngine * engine,
    const char * formatted_prompt,
    char * output_buffer,
    size_t output_capacity,
    size_t * output_bytes,
    char * error_buffer,
    size_t error_capacity) {
    return generate_internal(engine, formatted_prompt, output_buffer, output_capacity,
        output_bytes, error_buffer, error_capacity, nullptr, nullptr);
}

int32_t orbisai_engine_generate_stream(
    OrbisAiEngine * engine,
    const char * formatted_prompt,
    char * output_buffer,
    size_t output_capacity,
    size_t * output_bytes,
    OrbisAiTokenCallback token_callback,
    void * user_data,
    char * error_buffer,
    size_t error_capacity) {
    // Initialize caller-owned output parameters even when argument
    // validation rejects the request before generate_internal() is entered.
    if (output_bytes != nullptr)
        *output_bytes = 0;
    if (output_buffer != nullptr && output_capacity > 0)
        output_buffer[0] = '\0';

    if (token_callback == nullptr) {
        set_error(error_buffer, error_capacity, "A token callback is required for streaming generation.");
        return ORBISAI_ENGINE_INVALID_ARGUMENT;
    }

    return generate_internal(engine, formatted_prompt, output_buffer, output_capacity,
        output_bytes, error_buffer, error_capacity, token_callback, user_data);
}

void orbisai_engine_reset_cancel(OrbisAiEngine * engine) {
    if (engine != nullptr)
        engine->cancelled.store(false, std::memory_order_relaxed);
}

void orbisai_engine_cancel(OrbisAiEngine * engine) {
    if (engine != nullptr)
        engine->cancelled.store(true, std::memory_order_relaxed);
}

int32_t orbisai_engine_is_ready(const OrbisAiEngine * engine) {
    if (engine == nullptr)
        return 0;

    std::lock_guard<std::mutex> lock(const_cast<OrbisAiEngine *>(engine)->mutex);
    return engine->model != nullptr && engine->context != nullptr && engine->vocab != nullptr ? 1 : 0;
}

} // extern "C"
