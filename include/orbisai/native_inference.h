#pragma once

#include <stddef.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

typedef struct OrbisAiEngine OrbisAiEngine;

#define ORBISAI_ENGINE_ABI_VERSION 3U

typedef enum OrbisAiEngineCapability {
    ORBISAI_CAP_STRUCTURED_CHAT = 1U << 0,
    ORBISAI_CAP_MODEL_UNLOAD = 1U << 1,
    ORBISAI_CAP_TOKEN_STREAMING = 1U << 2,
    ORBISAI_CAP_MODEL_ARCHITECTURE = 1U << 3,
    ORBISAI_CAP_CANCELLATION = 1U << 4,
    ORBISAI_CAP_CHAT_TEMPLATE_VALIDATION = 1U << 5,
    ORBISAI_CAP_REPEAT_PENALTY = 1U << 6
} OrbisAiEngineCapability;

uint32_t orbisai_engine_abi_version(void);
uint32_t orbisai_engine_capabilities(void);
const char * orbisai_engine_runtime_version(void);

typedef int32_t (*OrbisAiTokenCallback)(
    const char * utf8_bytes,
    size_t byte_count,
    void * user_data);

typedef struct OrbisAiChatMessage {
    const char * role;
    const char * content;
} OrbisAiChatMessage;

typedef struct OrbisAiEngineOptions {
    int32_t threads;
    uint32_t context_tokens;
    uint32_t max_new_tokens;
    int32_t top_k;
    int32_t repeat_last_n;
    float repeat_penalty;
    float top_p;
    float temperature;
    uint32_t random_seed;
} OrbisAiEngineOptions;

typedef enum OrbisAiEngineResult {
    ORBISAI_ENGINE_OK = 0,
    ORBISAI_ENGINE_INVALID_ARGUMENT = -1,
    ORBISAI_ENGINE_NOT_READY = -2,
    ORBISAI_ENGINE_MODEL_LOAD_FAILED = -3,
    ORBISAI_ENGINE_TOKENIZE_FAILED = -4,
    ORBISAI_ENGINE_DECODE_FAILED = -5,
    ORBISAI_ENGINE_OUTPUT_TOO_SMALL = -6,
    ORBISAI_ENGINE_CANCELLED = -7,
    ORBISAI_ENGINE_INTERNAL_ERROR = -8,
    ORBISAI_ENGINE_UNSUPPORTED_TEMPLATE = -9,
    ORBISAI_ENGINE_MODEL_INFO_FAILED = -10,
    ORBISAI_ENGINE_CALLBACK_FAILED = -11
} OrbisAiEngineResult;

OrbisAiEngineOptions orbisai_engine_default_options(void);
OrbisAiEngine * orbisai_engine_create(void);
void orbisai_engine_destroy(OrbisAiEngine * engine);

int32_t orbisai_engine_load_model(
    OrbisAiEngine * engine,
    const char * model_path,
    const OrbisAiEngineOptions * options,
    char * error_buffer,
    size_t error_capacity);

int32_t orbisai_engine_generate(
    OrbisAiEngine * engine,
    const char * formatted_prompt,
    char * output_buffer,
    size_t output_capacity,
    size_t * output_bytes,
    char * error_buffer,
    size_t error_capacity);
int32_t orbisai_engine_generate_stream(
    OrbisAiEngine * engine,
    const char * formatted_prompt,
    char * output_buffer,
    size_t output_capacity,
    size_t * output_bytes,
    OrbisAiTokenCallback token_callback,
    void * user_data,
    char * error_buffer,
    size_t error_capacity);

int32_t orbisai_engine_unload_model(OrbisAiEngine * engine);

int32_t orbisai_engine_get_model_architecture(
    OrbisAiEngine * engine,
    char * architecture_buffer,
    size_t architecture_capacity,
    char * error_buffer,
    size_t error_capacity);

int32_t orbisai_engine_format_chat(
    OrbisAiEngine * engine,
    const OrbisAiChatMessage * messages,
    size_t message_count,
    char * output_buffer,
    size_t output_capacity,
    size_t * output_bytes,
    char * error_buffer,
    size_t error_capacity);

void orbisai_engine_reset_cancel(OrbisAiEngine * engine);
void orbisai_engine_cancel(OrbisAiEngine * engine);
int32_t orbisai_engine_is_ready(const OrbisAiEngine * engine);

#ifdef __cplusplus
}
#endif
