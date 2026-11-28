#include "orbisai/native_inference.h"

#include <iostream>

int main() {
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
