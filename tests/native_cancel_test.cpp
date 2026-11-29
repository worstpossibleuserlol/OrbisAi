#include "orbisai/native_inference.h"

#include <cassert>
#include <iostream>

int main() {
    const uint32_t required_capabilities = ORBISAI_CAP_STRUCTURED_CHAT |
        ORBISAI_CAP_MODEL_UNLOAD |
        ORBISAI_CAP_TOKEN_STREAMING |
        ORBISAI_CAP_MODEL_ARCHITECTURE |
        ORBISAI_CAP_CANCELLATION |
        ORBISAI_CAP_CHAT_TEMPLATE_VALIDATION;
    assert(orbisai_engine_abi_version() == ORBISAI_ENGINE_ABI_VERSION);
    assert((orbisai_engine_capabilities() & required_capabilities) == required_capabilities);
    assert(orbisai_engine_runtime_version() != nullptr);

    OrbisAiEngine * null_engine = nullptr;
    char architecture[64] = {};
    char null_error[128] = {};
    size_t formatted_bytes = 0;
    assert(orbisai_engine_unload_model(null_engine) == ORBISAI_ENGINE_INVALID_ARGUMENT);
    assert(orbisai_engine_get_model_architecture(
        null_engine, architecture, sizeof(architecture), null_error, sizeof(null_error)) == ORBISAI_ENGINE_INVALID_ARGUMENT);
    assert(orbisai_engine_format_chat(
        null_engine, nullptr, 0, architecture, sizeof(architecture),
        &formatted_bytes, null_error, sizeof(null_error)) == ORBISAI_ENGINE_INVALID_ARGUMENT);
    assert(orbisai_engine_is_ready(null_engine) == 0);
    assert(orbisai_engine_generate_stream(null_engine, nullptr, architecture,
        sizeof(architecture), &formatted_bytes, nullptr, nullptr,
        null_error, sizeof(null_error)) == ORBISAI_ENGINE_INVALID_ARGUMENT);

    OrbisAiEngine * engine = orbisai_engine_create();
    if (engine == nullptr) {
        std::cerr << "native engine allocation failed\n";
        return 1;
    }

    const OrbisAiEngineOptions options = orbisai_engine_default_options();
    char error[256] = {};

    // A pending cancellation must not be cleared when the next call enters.
    orbisai_engine_cancel(engine);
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
