#if ORBIS
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Orbis.Internals;

namespace OrbisAI.UI
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeEngineOptions
    {
        public int Threads;
        public uint ContextTokens;
        public uint MaxNewTokens;
        public int TopK;
        public float TopP;
        public float Temperature;
        public uint RandomSeed;

        public static NativeEngineOptions From(RuntimeInferenceSettings settings)
        {
            return new NativeEngineOptions
            {
                Threads = settings.Threads,
                ContextTokens = settings.ContextTokens,
                MaxNewTokens = settings.MaxNewTokens,
                TopK = 40,
                TopP = settings.TopP,
                Temperature = settings.Temperature,
                RandomSeed = 0x4F524249
            };
        }
    }

    // The launcher loads this PRX from sce_module before any import is called.
    // The C ABI is defined by include/orbisai/native_inference.h.
    internal sealed class NativeInferenceBackend : ILocalInferenceBackend, IDisposable
    {
        private const string NativeLibraryName = "liborbisai_native.prx";
        private const int ErrorCapacity = 1024;
        private const int OutputCapacity = 16 * 1024;
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

        private readonly object _sync = new object();
        private IntPtr _engine;
        private string _loadError;

        [DllImport(NativeLibraryName, EntryPoint = "orbisai_engine_create",
            CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr NativeCreate();

        [DllImport(NativeLibraryName, EntryPoint = "orbisai_engine_destroy",
            CallingConvention = CallingConvention.Cdecl)]
        private static extern void NativeDestroy(IntPtr engine);

        [DllImport(NativeLibraryName, EntryPoint = "orbisai_engine_load_model",
            CallingConvention = CallingConvention.Cdecl)]
        private static extern int NativeLoadModel(
            IntPtr engine, byte[] modelPath, ref NativeEngineOptions options,
            byte[] errorBuffer, UIntPtr errorCapacity);

        [DllImport(NativeLibraryName, EntryPoint = "orbisai_engine_generate",
            CallingConvention = CallingConvention.Cdecl)]
        private static extern int NativeGenerate(
            IntPtr engine, byte[] prompt, byte[] outputBuffer, UIntPtr outputCapacity,
            out UIntPtr outputBytes, byte[] errorBuffer, UIntPtr errorCapacity);

        [DllImport(NativeLibraryName, EntryPoint = "orbisai_engine_reset_cancel",
            CallingConvention = CallingConvention.Cdecl)]
        private static extern void NativeResetCancel(IntPtr engine);

        [DllImport(NativeLibraryName, EntryPoint = "orbisai_engine_cancel",
            CallingConvention = CallingConvention.Cdecl)]
        private static extern void NativeCancel(IntPtr engine);

        [DllImport(NativeLibraryName, EntryPoint = "orbisai_engine_is_ready",
            CallingConvention = CallingConvention.Cdecl)]
        private static extern int NativeIsReady(IntPtr engine);

        public NativeInferenceBackend()
        {
            string baseDirectory = IO.GetAppBaseDirectory();
            string modulePath = Path.Combine(baseDirectory, "sce_module", NativeLibraryName);
            int moduleId = Kernel.LoadStartModule(modulePath);
            if (moduleId < 0)
                throw new InvalidOperationException("Could not load the local inference module (code " + moduleId + ").");

            _engine = NativeCreate();
            if (_engine == IntPtr.Zero)
                throw new InvalidOperationException("The native inference module did not create an engine instance.");
        }

        public bool IsReady
        {
            get
            {
                lock (_sync)
                    return _engine != IntPtr.Zero && NativeIsReady(_engine) != 0;
            }
        }

        public bool LoadModel(string modelPath, RuntimeInferenceSettings settings, out string error)
        {
            error = null;
            if (settings == null)
            {
                error = "Runtime settings are missing.";
                return false;
            }

            string settingsError;
            if (!settings.Validate(out settingsError))
            {
                error = settingsError;
                return false;
            }

            if (string.IsNullOrWhiteSpace(modelPath))
            {
                error = "Enter the full path to a local GGUF model.";
                return false;
            }

            if (!Path.IsPathRooted(modelPath) || !File.Exists(modelPath))
            {
                error = "The selected model file does not exist. Check the full path on the PS4.";
                return false;
            }

            lock (_sync)
            {
                if (_engine == IntPtr.Zero)
                {
                    error = "The native inference engine is not available.";
                    return false;
                }

                byte[] errorBuffer = new byte[ErrorCapacity];
                NativeEngineOptions options = NativeEngineOptions.From(settings);
                int result = NativeLoadModel(_engine, NullTerminatedUtf8(modelPath), ref options,
                    errorBuffer, new UIntPtr(ErrorCapacity));
                if (result != 0)
                {
                    _loadError = DecodeError(errorBuffer);
                    error = _loadError ?? ("Model load failed (code " + result + ").");
                    return false;
                }

                _loadError = null;
                return true;
            }
        }

        public bool TryGenerate(string prompt, out string response, out string error)
        {
            response = null;
            error = null;

            lock (_sync)
            {
                if (_engine == IntPtr.Zero || NativeIsReady(_engine) == 0)
                {
                    error = _loadError ?? "Load a local GGUF model in Model Center first.";
                    return false;
                }

                // The application passes a fully formatted ChatML prompt,
                // including the recent conversation turns and final assistant prefix.
                byte[] promptBytes = NullTerminatedUtf8(prompt);
                byte[] output = new byte[OutputCapacity];
                byte[] errorBuffer = new byte[ErrorCapacity];
                UIntPtr outputBytes;

                int result = NativeGenerate(_engine, promptBytes, output,
                    new UIntPtr(OutputCapacity), out outputBytes, errorBuffer,
                    new UIntPtr(ErrorCapacity));

                if (result != 0)
                {
                    error = DecodeError(errorBuffer);
                    if (string.IsNullOrEmpty(error))
                        error = "Local generation failed (code " + result + ").";
                    return false;
                }

                ulong count = outputBytes.ToUInt64();
                if (count > (ulong)(output.Length - 1))
                {
                    error = "The native engine returned an invalid output length.";
                    return false;
                }

                response = Utf8.GetString(output, 0, (int)count).Trim();
                if (response.Length == 0)
                {
                    error = "The local model returned an empty response.";
                    return false;
                }

                return true;
            }
        }

        public void ResetCancellation()
        {
            lock (_sync)
            {
                if (_engine == IntPtr.Zero)
                    throw new InvalidOperationException("The native inference engine is not available.");

                NativeResetCancel(_engine);
            }
        }

        public void Cancel()
        {
            // Cancel must not wait for TryGenerate's lock: generation owns that
            // lock while llama.cpp runs, and the native cancellation flag is atomic.
            IntPtr engine = System.Threading.Interlocked.CompareExchange(
                ref _engine, IntPtr.Zero, IntPtr.Zero);
            if (engine != IntPtr.Zero)
                NativeCancel(engine);
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (_engine == IntPtr.Zero)
                    return;

                NativeDestroy(_engine);
                _engine = IntPtr.Zero;
            }
        }

        private static byte[] NullTerminatedUtf8(string value)
        {
            byte[] bytes = Utf8.GetBytes(value ?? string.Empty);
            byte[] result = new byte[bytes.Length + 1];
            Buffer.BlockCopy(bytes, 0, result, 0, bytes.Length);
            result[result.Length - 1] = 0;
            return result;
        }

        private static string DecodeError(byte[] buffer)
        {
            if (buffer == null)
                return null;

            int length = Array.IndexOf(buffer, (byte)0);
            if (length < 0)
                length = buffer.Length;

            if (length == 0)
                return null;

            return Utf8.GetString(buffer, 0, length);
        }
    }
}
#endif
