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
