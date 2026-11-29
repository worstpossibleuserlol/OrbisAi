#include "orbisai/native_inference.h"

#include <iostream>
#include <limits>

int main() {
    OrbisAiEngine * engine = orbisai_engine_create();
    if (engine == nullptr) {
        std::cerr << "native engine allocation failed\n";
        return 1;
    }

    const OrbisAiEngineOptions options = orbisai_engine_default_options();
    if (orbisai_engine_abi_version() != 3U ||
        (orbisai_engine_capabilities() & ORBISAI_CAP_REPEAT_PENALTY) == 0U ||
        options.repeat_last_n != 64 || options.repeat_penalty < 1.0f || options.repeat_penalty > 1.5f) {
        std::cerr << "native ABI or repeat-penalty defaults are invalid\n";
        orbisai_engine_destroy(engine);
        return 1;
    }
    char error[256] = {};
    char stale_architecture[32] = "stale-architecture";
    int32_t invalid_architecture_result = orbisai_engine_get_model_architecture(
        nullptr, stale_architecture, sizeof(stale_architecture), error, sizeof(error));
    if (invalid_architecture_result != ORBISAI_ENGINE_INVALID_ARGUMENT ||
        stale_architecture[0] != '\0') {
        std::cerr << "invalid architecture query did not clear its output buffer\\n";
        orbisai_engine_destroy(engine);
        return 1;
    }

    const OrbisAiChatMessage unloaded_message = { "user", "hello" };
    char stale_prompt_output[64] = "stale prompt";
    size_t stale_prompt_length = 456;
    int32_t unloaded_format_result = orbisai_engine_format_chat(
        engine, &unloaded_message, 1, stale_prompt_output, sizeof(stale_prompt_output),
        &stale_prompt_length, error, sizeof(error));
    if (unloaded_format_result != ORBISAI_ENGINE_NOT_READY ||
        stale_prompt_length != 0 || stale_prompt_output[0] != '\0') {
        std::cerr << "format_chat did not clear output when no model was loaded\\n";
        orbisai_engine_destroy(engine);
        return 1;
    }

    char stale_stream_output[16] = "stale";
    size_t stale_stream_length = 123;
    int32_t invalid_stream_result = orbisai_engine_generate_stream(
        engine, "prompt", stale_stream_output, sizeof(stale_stream_output),
        &stale_stream_length, nullptr, nullptr, error, sizeof(error));
    if (invalid_stream_result != ORBISAI_ENGINE_INVALID_ARGUMENT ||
        stale_stream_length != 0 || stale_stream_output[0] != '\0') {
        std::cerr << "invalid streaming call did not clear output parameters\\n";
        orbisai_engine_destroy(engine);
        return 1;
    }


    // Generation later narrows output capacities to llama.cpp's int32 API.
    // Reject oversized capacities before any narrowing cast or buffer access.
    char capacity_output[16] = "stale";
    size_t capacity_bytes = 99;
    const size_t oversized_capacity =
        static_cast<size_t>(std::numeric_limits<int32_t>::max()) + 1U;
    int32_t oversized_generation = orbisai_engine_generate(
        engine, "prompt", capacity_output, oversized_capacity,
        &capacity_bytes, error, sizeof(error));
    if (oversized_generation != ORBISAI_ENGINE_INVALID_ARGUMENT ||
        capacity_bytes != 0 || capacity_output[0] != '\\0') {
        std::cerr << "native generation accepted an output capacity larger than int32; result="
                  << oversized_generation << "\\n";
        orbisai_engine_destroy(engine);
        return 1;
    }

    capacity_output[0] = 'x';
    capacity_bytes = 99;
    int32_t oversized_stream = orbisai_engine_generate_stream(
        engine, "prompt", capacity_output, oversized_capacity,
        &capacity_bytes, nullptr, nullptr, error, sizeof(error));
    if (oversized_stream != ORBISAI_ENGINE_INVALID_ARGUMENT ||
        capacity_bytes != 0 || capacity_output[0] != '\\0') {
        std::cerr << "native streaming accepted an output capacity larger than int32; result="
                  << oversized_stream << "\\n";
        orbisai_engine_destroy(engine);
        return 1;
    }

    // The C ABI must reject invalid floating-point values before asking llama.cpp
    // to load a model. NaN otherwise passes ordinary lower/upper-bound comparisons.
    OrbisAiEngineOptions invalid_options = options;
    invalid_options.temperature = std::numeric_limits<float>::quiet_NaN();
    int32_t invalid_result = orbisai_engine_load_model(
        engine, "/tmp/orbisai-invalid-options.gguf",
        &invalid_options, error, sizeof(error));
    if (invalid_result != ORBISAI_ENGINE_INVALID_ARGUMENT) {
        std::cerr << "native engine accepted a NaN temperature; result="
                  << invalid_result << "\n";
        orbisai_engine_destroy(engine);
        return 1;
    }

    invalid_options = options;
    invalid_options.top_p = std::numeric_limits<float>::infinity();
    error[0] = '\0';
    invalid_result = orbisai_engine_load_model(
        engine, "/tmp/orbisai-invalid-options.gguf",
        &invalid_options, error, sizeof(error));
    if (invalid_result != ORBISAI_ENGINE_INVALID_ARGUMENT) {
        std::cerr << "native engine accepted an infinite top-p value; result="
                  << invalid_result << "\n";
        orbisai_engine_destroy(engine);
        return 1;
    }

    invalid_options = options;
    invalid_options.max_new_tokens = invalid_options.context_tokens;
    error[0] = '\0';
    invalid_result = orbisai_engine_load_model(
        engine, "/tmp/orbisai-invalid-options.gguf",
        &invalid_options, error, sizeof(error));
    if (invalid_result != ORBISAI_ENGINE_INVALID_ARGUMENT) {
        std::cerr << "native engine accepted an output budget equal to its context; result="
                  << invalid_result << "\n";
        orbisai_engine_destroy(engine);
        return 1;
    }

    // Unloading an existing/empty model must not erase a pending stop request.
    orbisai_engine_cancel(engine);
    int32_t unload_result = orbisai_engine_unload_model(engine);
    if (unload_result != ORBISAI_ENGINE_OK) {
        std::cerr << "unload failed while cancellation was pending; result="
                  << unload_result << "\\n";
        orbisai_engine_destroy(engine);
        return 1;
    }

    // A pending cancellation must not be cleared when the next call enters.
    int32_t result = orbisai_engine_load_model(
        engine, "/tmp/orbisai-cancel-test-missing.gguf",
        &options, error, sizeof(error));
    if (result != ORBISAI_ENGINE_CANCELLED) {
        std::cerr << "pending cancellation was lost; result=" << result
                  << ", error=" << error << "\n";
        orbisai_engine_destroy(engine);
        return 1;
    }

    // A deliberately started new operation resets cancellation explicitly.
    orbisai_engine_reset_cancel(engine);
    error[0] = '\0';
    result = orbisai_engine_load_model(
        engine, "/tmp/orbisai-cancel-test-missing.gguf",
        &options, error, sizeof(error));
    if (result != ORBISAI_ENGINE_MODEL_LOAD_FAILED) {
        std::cerr << "reset did not permit the next operation; result=" << result
                  << ", error=" << error << "\n";
        orbisai_engine_destroy(engine);
        return 1;
    }

    orbisai_engine_destroy(engine);
    std::cout << "native cancellation reset test passed\n";
    return 0;
}
