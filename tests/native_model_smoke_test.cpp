#include "orbisai/native_inference.h"

#include <chrono>
#include <cstdio>
#include <cstring>
#include <thread>

struct CancellationCallbackState {
    OrbisAiEngine * engine;
    bool requested;
};

static int32_t cancel_after_first_token(const char * token, size_t bytes, void * user_data) {
    (void)token;
    (void)bytes;
    CancellationCallbackState * state = static_cast<CancellationCallbackState *>(user_data);
    if (state != nullptr && !state->requested) {
        state->requested = true;
        orbisai_engine_cancel(state->engine);
    }
    return 0;
}

static int test_model(OrbisAiEngine * engine, const char * path, const char * expected_architecture,
    bool exercise_load_cancellation) {
    char error[1024] = {};
    char architecture[128] = {};
    char prompt[32768] = {};
    char response[8192] = {};
    size_t prompt_bytes = 0;
    size_t response_bytes = 0;
    OrbisAiEngineOptions options = orbisai_engine_default_options();
    options.context_tokens = 512;
    options.max_new_tokens = 16;
    options.threads = 4;

    if (exercise_load_cancellation) {
        // The model is a real bundled-size GGUF. Cancel after loading has
        // entered llama.cpp so the progress callback, not the preflight flag,
        // must stop tensor loading.
        std::thread cancel_loader([engine]() {
            std::this_thread::sleep_for(std::chrono::milliseconds(20));
            orbisai_engine_cancel(engine);
        });
        const int32_t cancelled_load = orbisai_engine_load_model(
            engine, path, &options, error, sizeof(error));
        cancel_loader.join();
        if (cancelled_load != ORBISAI_ENGINE_CANCELLED) {
            std::fprintf(stderr, "Model loading did not stop on request (%d): %s\n",
                cancelled_load, error);
            if (orbisai_engine_is_ready(engine) != 0)
                orbisai_engine_unload_model(engine);
            return 1;
        }
        if (orbisai_engine_is_ready(engine) != 0) {
            std::fprintf(stderr, "Cancelled model load left a partially ready engine.\n");
            orbisai_engine_unload_model(engine);
            return 1;
        }
        orbisai_engine_reset_cancel(engine);
        error[0] = '\0';
    }

    int32_t result = orbisai_engine_load_model(engine, path, &options, error, sizeof(error));
    if (result != ORBISAI_ENGINE_OK) {
        std::fprintf(stderr, "Model load failed (%d): %s\n", result, error);
        return 1;
    }

    // A stop request arriving before replacement begins must not destroy the
    // currently working model. The managed readiness snapshot relies on this
    // native preflight-cancellation contract.
    orbisai_engine_cancel(engine);
    error[0] = '\0';
    const int32_t cancelled_replacement = orbisai_engine_load_model(
        engine, path, &options, error, sizeof(error));
    if (cancelled_replacement != ORBISAI_ENGINE_CANCELLED ||
        orbisai_engine_is_ready(engine) != 1) {
        std::fprintf(stderr, "Preflight replacement cancellation did not preserve the loaded model (%d): %s\n",
            cancelled_replacement, error);
        return 1;
    }
    orbisai_engine_reset_cancel(engine);
    error[0] = '\0';

    result = orbisai_engine_get_model_architecture(engine, architecture, sizeof(architecture), error, sizeof(error));
    if (result != ORBISAI_ENGINE_OK) {
        std::fprintf(stderr, "Architecture query failed (%d): %s\n", result, error);
        return 1;
    }
    if (std::strcmp(architecture, expected_architecture) != 0) {
        std::fprintf(stderr, "Architecture mismatch: expected %s, received %s\n", expected_architecture, architecture);
        return 1;
    }

    const OrbisAiChatMessage messages[] = {
        { "system", "You are OrbisAI, an offline assistant. Reply briefly and accurately." },
        { "user", "Reply with the word OK." }
    };
    result = orbisai_engine_format_chat(engine, messages, 2, prompt, sizeof(prompt),
        &prompt_bytes, error, sizeof(error));
    if (result != ORBISAI_ENGINE_OK || prompt_bytes == 0 || prompt_bytes >= sizeof(prompt) ||
        std::memchr(prompt, '\0', prompt_bytes) != nullptr) {
        std::fprintf(stderr, "Model chat-template formatting failed (%d): %s\n", result, error);
        return 1;
    }

    result = orbisai_engine_generate(engine, prompt, response, sizeof(response),
        &response_bytes, error, sizeof(error));
    if (result != ORBISAI_ENGINE_OK || response_bytes == 0 || response_bytes >= sizeof(response)) {
        std::fprintf(stderr, "Local inference failed (%d): %s\n", result, error);
        return 1;
    }

    // Exercise the full cancellation/reset lifecycle against the real model.
    char cancel_response[8192] = {};
    size_t cancel_response_bytes = 0;
    CancellationCallbackState callback_state = { engine, false };
    orbisai_engine_reset_cancel(engine);
    result = orbisai_engine_generate_stream(engine, prompt, cancel_response,
        sizeof(cancel_response), &cancel_response_bytes,
        &cancel_after_first_token, &callback_state, error, sizeof(error));
    if (!callback_state.requested || result != ORBISAI_ENGINE_CANCELLED) {
        std::fprintf(stderr, "Model cancellation failed (%d; callback=%s): %s\n",
            result, callback_state.requested ? "called" : "not called", error);
        return 1;
    }
    if (orbisai_engine_is_ready(engine) != 1) {
        std::fprintf(stderr, "Model became unavailable after generation cancellation.\n");
        return 1;
    }

    orbisai_engine_reset_cancel(engine);
    response[0] = '\0';
    response_bytes = 0;
    error[0] = '\0';
    result = orbisai_engine_generate(engine, prompt, response, sizeof(response),
        &response_bytes, error, sizeof(error));
    if (result != ORBISAI_ENGINE_OK || response_bytes == 0 || response_bytes >= sizeof(response)) {
        std::fprintf(stderr, "Generation after cancellation reset failed (%d): %s\n", result, error);
        return 1;
    }

    std::printf("PASS: %s (runtime %s; %zu response bytes; cancel/reset passed)\n",
        architecture, orbisai_engine_runtime_version(), response_bytes);
    return 0;
}

int main(int argc, char ** argv) {
    if (argc != 3) {
        std::fprintf(stderr, "Usage: %s <model.gguf> <expected-architecture>\n", argv[0]);
        return 2;
    }
    OrbisAiEngine * engine = orbisai_engine_create();
    if (engine == nullptr) {
        std::fprintf(stderr, "Could not create llama.cpp engine.\n");
        return 1;
    }
    const int result = test_model(engine, argv[1], argv[2], true);
    const int unload_result = orbisai_engine_unload_model(engine);
    orbisai_engine_destroy(engine);
    if (result != 0) return result;
    if (unload_result != ORBISAI_ENGINE_OK) {
        std::fprintf(stderr, "Model unload failed (%d).\n", unload_result);
        return 1;
    }
    return 0;
}
