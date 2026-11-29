cmake_minimum_required(VERSION 3.16)
project(OrbisAIEngine LANGUAGES C CXX)

include(${CMAKE_CURRENT_LIST_DIR}/../cmake/orbis-llama-options.cmake)

set(ORBISAI_LLAMA_SOURCE_DIR
    "${CMAKE_CURRENT_LIST_DIR}/../third_party/llama.cpp"
    CACHE PATH "Path to the pinned llama.cpp submodule")

if(NOT EXISTS "${ORBISAI_LLAMA_SOURCE_DIR}/CMakeLists.txt")
    message(FATAL_ERROR
        "llama.cpp source is missing. Run: git submodule update --init --recursive")
endif()

add_subdirectory(
    "${ORBISAI_LLAMA_SOURCE_DIR}"
    "${CMAKE_BINARY_DIR}/llama.cpp"
    EXCLUDE_FROM_ALL)

if(NOT TARGET llama)
    message(FATAL_ERROR "The pinned llama.cpp revision did not define the expected 'llama' target")
endif()

add_library(orbisai_llama INTERFACE)
target_link_libraries(orbisai_llama INTERFACE llama)
target_include_directories(orbisai_llama INTERFACE
    "${ORBISAI_LLAMA_SOURCE_DIR}/include")

# The native ABI is independent from the managed OrbisGL layer. It uses the
# pinned llama.cpp C API so the PS4 launcher can bind it through a platform
# bridge once the Mono/native loading path is finalized.
add_library(orbisai_native STATIC
    native/llama_backend.cpp)

target_compile_features(orbisai_native PUBLIC cxx_std_17)
target_include_directories(orbisai_native
    PUBLIC "${CMAKE_CURRENT_LIST_DIR}/../include")
target_link_libraries(orbisai_native
    PUBLIC orbisai_llama)

if(MSVC)
    target_compile_options(orbisai_native PRIVATE /W4)
else()
    target_compile_options(orbisai_native PRIVATE -Wall -Wextra -Wpedantic)
endif()

# Explicit host-only regression test for the native cancellation state. It is
# excluded from the default build so it is never packaged into the PS4 PRX.
add_executable(orbisai_native_cancel_test EXCLUDE_FROM_ALL
    "${CMAKE_CURRENT_LIST_DIR}/../tests/native_cancel_test.cpp")
target_link_libraries(orbisai_native_cancel_test PRIVATE orbisai_native)

# Compile-time integration runner; run it only with genuine GGUF weights.
add_executable(orbisai_model_smoke_test EXCLUDE_FROM_ALL
    "${CMAKE_CURRENT_LIST_DIR}/../tests/native_model_smoke_test.cpp")
if(CMAKE_CROSSCOMPILING)
    target_link_libraries(orbisai_model_smoke_test PRIVATE orbisai_native)
else()
    find_package(Threads REQUIRED)
    target_link_libraries(orbisai_model_smoke_test PRIVATE orbisai_native Threads::Threads)
endif()
