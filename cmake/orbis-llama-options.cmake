# Conservative initial profile for a cross-compiled PS4 build.
# These values avoid host-CPU auto-detection and optional backends. They are
# a starting point, not a claim that every upstream source file is Orbis-ready.

set(BUILD_SHARED_LIBS OFF CACHE BOOL "Build static libraries for Orbis" FORCE)

set(LLAMA_BUILD_COMMON OFF CACHE BOOL "Do not build host utility library" FORCE)
set(LLAMA_BUILD_TESTS OFF CACHE BOOL "Do not build upstream tests" FORCE)
set(LLAMA_BUILD_TOOLS OFF CACHE BOOL "Do not build host tools" FORCE)
set(LLAMA_BUILD_EXAMPLES OFF CACHE BOOL "Do not build host examples" FORCE)
set(LLAMA_BUILD_SERVER OFF CACHE BOOL "No server in an offline console app" FORCE)
set(LLAMA_BUILD_APP OFF CACHE BOOL "No upstream command-line app" FORCE)
set(LLAMA_BUILD_UI OFF CACHE BOOL "No embedded web UI" FORCE)
set(LLAMA_OPENSSL OFF CACHE BOOL "No HTTPS in an offline runtime" FORCE)
set(LLAMA_SUBPROCESS OFF CACHE BOOL "No subprocess support required" FORCE)

set(GGML_STATIC ON CACHE BOOL "Build static ggml libraries" FORCE)
set(GGML_NATIVE OFF CACHE BOOL "Never optimize for the build host" FORCE)
set(GGML_OPENMP OFF CACHE BOOL "Avoid OpenMP dependency until Orbis support is proven" FORCE)
set(GGML_CPU_REPACK OFF CACHE BOOL "Start with baseline CPU kernels" FORCE)
set(GGML_SSE42 OFF CACHE BOOL "Start with the conservative scalar baseline" FORCE)
set(GGML_AVX OFF CACHE BOOL "PS4 target support not assumed" FORCE)
set(GGML_AVX2 OFF CACHE BOOL "PS4 target support not assumed" FORCE)
set(GGML_AVX_VNNI OFF CACHE BOOL "Unsupported optimization not assumed" FORCE)
set(GGML_AVX512 OFF CACHE BOOL "Unsupported optimization not assumed" FORCE)
set(GGML_BMI2 OFF CACHE BOOL "Unsupported optimization not assumed" FORCE)
set(GGML_FMA OFF CACHE BOOL "Unsupported optimization not assumed" FORCE)
set(GGML_F16C OFF CACHE BOOL "Unsupported optimization not assumed" FORCE)
set(GGML_CUDA OFF CACHE BOOL "No CUDA on PS4" FORCE)
set(GGML_VULKAN OFF CACHE BOOL "CPU-only first implementation" FORCE)
set(GGML_METAL OFF CACHE BOOL "No Metal on PS4" FORCE)
set(GGML_BLAS OFF CACHE BOOL "No external BLAS dependency" FORCE)
set(GGML_RPC OFF CACHE BOOL "No remote inference" FORCE)
