#if ORBIS
using System;
using System.Collections.Generic;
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
        public int RepeatLastN;
        public float RepeatPenalty;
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
                TopK = settings.TopK,
                RepeatLastN = settings.RepeatLastN,
                RepeatPenalty = settings.RepeatPenalty,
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
        private const uint ExpectedAbiVersion = 3;
        private const uint RequiredCapabilities = 0x7FU;
        private const int NativeCancelledResult = -7;
        private const int ErrorCapacity = 1024;
        // Supports the configured 1024-token output limit without truncating
        // longer UTF-8/code-heavy responses at the old 16 KiB boundary.
        private const int OutputCapacity = 256 * 1024;
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly Encoding ErrorUtf8 = new UTF8Encoding(false, false);

        private readonly object _sync = new object();
        private readonly InferenceReadinessState _readiness = new InferenceReadinessState();
        // Cancel bypasses _sync so it can interrupt active llama work. This
        // separate lock protects the native handle lifetime against Dispose().
        private readonly object _engineLifetimeSync = new object();
        private IntPtr _engine;
        private string _loadError;
        private string _modelArchitecture;

        public string RuntimeVersion { get; private set; }
        public string ModelArchitecture { get { lock (_sync) return _modelArchitecture; } }

        [DllImport(NativeLibraryName, EntryPoint = "orbisai_engine_abi_version",
            CallingConvention = CallingConvention.Cdecl)]
        private static extern uint NativeAbiVersion();

        [DllImport(NativeLibraryName, EntryPoint = "orbisai_engine_capabilities",
            CallingConvention = CallingConvention.Cdecl)]
        private static extern uint NativeCapabilities();

        [DllImport(NativeLibraryName, EntryPoint = "orbisai_engine_runtime_version",
            CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr NativeRuntimeVersionPointer();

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

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeChatMessage
        {
            public IntPtr Role;
            public IntPtr Content;
        }

        [DllImport(NativeLibraryName, EntryPoint = "orbisai_engine_format_chat",
            CallingConvention = CallingConvention.Cdecl)]
        private static extern int NativeFormatChat(
            IntPtr engine, IntPtr messages, UIntPtr messageCount, byte[] outputBuffer,
            UIntPtr outputCapacity, out UIntPtr outputBytes, byte[] errorBuffer, UIntPtr errorCapacity);

        [DllImport(NativeLibraryName, EntryPoint = "orbisai_engine_get_model_architecture",
            CallingConvention = CallingConvention.Cdecl)]
        private static extern int NativeGetModelArchitecture(
            IntPtr engine, byte[] architectureBuffer, UIntPtr architectureCapacity,
            byte[] errorBuffer, UIntPtr errorCapacity);

        [DllImport(NativeLibraryName, EntryPoint = "orbisai_engine_unload_model",
            CallingConvention = CallingConvention.Cdecl)]
        private static extern int NativeUnloadModel(IntPtr engine);

        [DllImport(NativeLibraryName, EntryPoint = "orbisai_engine_generate",
            CallingConvention = CallingConvention.Cdecl)]
        private static extern int NativeGenerate(
            IntPtr engine, byte[] prompt, byte[] outputBuffer, UIntPtr outputCapacity,
            out UIntPtr outputBytes, byte[] errorBuffer, UIntPtr errorCapacity);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NativeTokenCallback(IntPtr utf8Bytes, UIntPtr byteCount, IntPtr userData);

        [DllImport(NativeLibraryName, EntryPoint = "orbisai_engine_generate_stream",
            CallingConvention = CallingConvention.Cdecl)]
        private static extern int NativeGenerateStream(
            IntPtr engine, byte[] prompt, byte[] outputBuffer, UIntPtr outputCapacity,
            out UIntPtr outputBytes, NativeTokenCallback tokenCallback, IntPtr userData,
            byte[] errorBuffer, UIntPtr errorCapacity);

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

            uint abiVersion = NativeAbiVersion();
            if (abiVersion != ExpectedAbiVersion)
                throw new InvalidOperationException("Unsupported native inference ABI. Expected " +
                    ExpectedAbiVersion + " but found " + abiVersion + ".");

            uint capabilities = NativeCapabilities();
            if ((capabilities & RequiredCapabilities) != RequiredCapabilities)
                throw new InvalidOperationException("The native inference module is missing required llama runtime capabilities.");

            IntPtr runtimeVersion = NativeRuntimeVersionPointer();
            RuntimeVersion = runtimeVersion == IntPtr.Zero
                ? "unknown" : Marshal.PtrToStringAnsi(runtimeVersion);
            if (string.IsNullOrEmpty(RuntimeVersion))
                RuntimeVersion = "unknown";

            _engine = NativeCreate();
            if (_engine == IntPtr.Zero)
                throw new InvalidOperationException("The native inference module did not create an engine instance.");
        }

        public bool IsReady
        {
            // This property is read from the UI thread. Native generation owns
            // _sync until llama.cpp returns, so querying the native engine here
            // would freeze the interface for the entire response.
            get { return _readiness.IsReady; }
        }

        public bool LoadModel(string modelPath, RuntimeInferenceSettings settings, out string error)
        {
            return LoadModel(modelPath, settings, null, out error);
        }

        public bool LoadModel(string modelPath, RuntimeInferenceSettings settings,
            string expectedArchitecture, out string error)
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

                // Publish "not ready" while replacing the model, without making
                // UI readers wait for the long native load operation. A cancelled
                // replacement can preserve the old model, so retain its metadata
                // only for that explicit native cancellation result.
                bool previousReady = _readiness.IsReady;
                string previousArchitecture = _modelArchitecture;
                _readiness.Set(false);
                _modelArchitecture = null;
                _loadError = null;
                byte[] errorBuffer = new byte[ErrorCapacity];
                NativeEngineOptions options = NativeEngineOptions.From(settings);
                int result = NativeLoadModel(_engine, NullTerminatedUtf8(modelPath), ref options,
                    errorBuffer, new UIntPtr(ErrorCapacity));
                if (result != 0)
                {
                    bool previousModelPreserved = result == NativeCancelledResult && previousReady &&
                        NativeIsReady(_engine) != 0;
                    if (previousModelPreserved)
                        _modelArchitecture = previousArchitecture;
                    _readiness.Set(previousModelPreserved);
                    _loadError = DecodeError(errorBuffer);
                    error = _loadError ?? ("Model load failed (code " + result + ").");
                    return false;
                }

                byte[] architectureBuffer = new byte[128];
                int infoResult = NativeGetModelArchitecture(_engine, architectureBuffer,
                    new UIntPtr((uint)architectureBuffer.Length), errorBuffer,
                    new UIntPtr(ErrorCapacity));
                if (infoResult != 0)
                {
                    NativeUnloadModel(_engine);
                    _readiness.Set(false);
                    _loadError = DecodeError(errorBuffer) ?? "The model architecture metadata could not be read.";
                    error = _loadError;
                    return false;
                }

                _modelArchitecture = DecodeError(architectureBuffer);
                if (string.IsNullOrEmpty(_modelArchitecture))
                {
                    NativeUnloadModel(_engine);
                    _readiness.Set(false);
                    _loadError = "The GGUF model does not declare its architecture.";
                    error = _loadError;
                    return false;
                }

                if (!string.IsNullOrWhiteSpace(expectedArchitecture) &&
                    !string.Equals(_modelArchitecture, expectedArchitecture, StringComparison.OrdinalIgnoreCase))
                {
                    string actualArchitecture = _modelArchitecture;
                    NativeUnloadModel(_engine);
                    _modelArchitecture = null;
                    _readiness.Set(false);
                    _loadError = "Model architecture mismatch. Expected " + expectedArchitecture +
                        " but the GGUF declares " + actualArchitecture + ".";
                    error = _loadError;
                    return false;
                }

                _loadError = null;
                _readiness.Set(true);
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
                byte[] promptBytes;
                try
                {
                    promptBytes = NullTerminatedUtf8(prompt);
                }
                catch (InvalidDataException encodingError)
                {
                    error = encodingError.Message;
                    return false;
                }
                catch (EncoderFallbackException encodingError)
                {
                    error = "Prompt contains invalid Unicode text: " + encodingError.Message;
                    return false;
                }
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

                response = InferenceResponseText.Preserve(Utf8.GetString(output, 0, (int)count));
                if (!InferenceResponseText.HasContent(response))
                {
                    error = "The local model returned an empty response.";
                    return false;
                }

                return true;
            }
        }

        public bool TryGenerateChat(IList<InferenceMessage> messages, out string response, out string error)
        {
            return TryGenerateChat(messages, null, out response, out error);
        }

        public bool TryGenerateChat(IList<InferenceMessage> messages, Action<string> onToken,
            out string response, out string error)
        {
            response = null;
            error = null;
            if (messages == null || messages.Count == 0 || messages.Count > 128)
            {
                error = "The conversation must contain between 1 and 128 messages.";
                return false;
            }

            lock (_sync)
            {
                if (_engine == IntPtr.Zero || NativeIsReady(_engine) == 0)
                {
                    error = _loadError ?? "Load a local GGUF model in Model Center first.";
                    return false;
                }

                IntPtr messageArray = IntPtr.Zero;
                List<IntPtr> allocatedStrings = new List<IntPtr>();
                try
                {
                    int structureSize = Marshal.SizeOf(typeof(NativeChatMessage));
                    messageArray = Marshal.AllocHGlobal(checked(structureSize * messages.Count));
                    for (int index = 0; index < messages.Count; index++)
                    {
                        InferenceMessage message = messages[index];
                        if (message == null || string.IsNullOrEmpty(message.Role) || message.Content == null)
                            throw new InvalidDataException("A chat message is missing its role or content.");

                        NativeChatMessage nativeMessage = new NativeChatMessage
                        {
                            Role = AllocateUtf8(message.Role, allocatedStrings),
                            Content = AllocateUtf8(message.Content, allocatedStrings)
                        };
                        Marshal.StructureToPtr(nativeMessage,
                            IntPtr.Add(messageArray, index * structureSize), false);
                    }

                    byte[] promptBuffer = new byte[128 * 1024];
                    byte[] errorBuffer = new byte[ErrorCapacity];
                    UIntPtr promptBytes;
                    int formatResult = NativeFormatChat(_engine, messageArray,
                        new UIntPtr((uint)messages.Count), promptBuffer,
                        new UIntPtr((uint)promptBuffer.Length), out promptBytes,
                        errorBuffer, new UIntPtr(ErrorCapacity));
                    if (formatResult != 0)
                    {
                        error = DecodeError(errorBuffer) ??
                            "The model's GGUF chat template could not be applied (code " + formatResult + ").";
                        return false;
                    }

                    ulong count = promptBytes.ToUInt64();
                    if (count == 0 || count > (ulong)(promptBuffer.Length - 1))
                    {
                        error = "The native engine returned an invalid formatted prompt length.";
                        return false;
                    }

                    string formattedPrompt = Utf8.GetString(promptBuffer, 0, (int)count);
                    return TryGenerateLocked(formattedPrompt, onToken, out response, out error);
                }
                catch (Exception failure)
                {
                    error = "Could not format the local conversation: " + failure.Message;
                    return false;
                }
                finally
                {
                    if (messageArray != IntPtr.Zero)
                        Marshal.FreeHGlobal(messageArray);
                    foreach (IntPtr value in allocatedStrings)
                        Marshal.FreeHGlobal(value);
                }
            }
        }

        private bool TryGenerateLocked(string prompt, Action<string> onToken,
            out string response, out string error)
        {
            response = null;
            error = null;
            byte[] promptBytes = NullTerminatedUtf8(prompt);
            byte[] output = new byte[OutputCapacity];
            byte[] errorBuffer = new byte[ErrorCapacity];
            UIntPtr outputBytes;
            string callbackError = null;
            StreamingUtf8Decoder decoder = new StreamingUtf8Decoder();
            NativeTokenCallback callback = null;

            if (onToken != null)
            {
                callback = delegate(IntPtr chunkPointer, UIntPtr chunkLength, IntPtr userData)
                {
                    try
                    {
                        ulong length = chunkLength.ToUInt64();
                        if (chunkPointer == IntPtr.Zero || length == 0 || length > 64 * 1024)
                            throw new InvalidDataException("The native token callback supplied an invalid byte range.");

                        byte[] chunk = new byte[(int)length];
                        Marshal.Copy(chunkPointer, chunk, 0, chunk.Length);
                        string decodedChunk = decoder.Decode(chunk, false);
                        // Count every native token callback, even when the UTF-8
                        // decoder is still buffering continuation bytes. Metrics
                        // are token-based, not "chunks that displayed a character".
                        // The UI's AppendAssistantStream safely ignores empty text.
                        onToken(decodedChunk);
                        return 0;
                    }
                    catch (Exception callbackFailure)
                    {
                        callbackError = callbackFailure.Message;
                        return 1;
                    }
                };
            }

            int result;
            if (callback == null)
            {
                result = NativeGenerate(_engine, promptBytes, output,
                    new UIntPtr((uint)OutputCapacity), out outputBytes, errorBuffer,
                    new UIntPtr(ErrorCapacity));
            }
            else
            {
                result = NativeGenerateStream(_engine, promptBytes, output,
                    new UIntPtr((uint)OutputCapacity), out outputBytes, callback,
                    IntPtr.Zero, errorBuffer, new UIntPtr(ErrorCapacity));
            }

            ulong count = outputBytes.ToUInt64();
            if (count > (ulong)(output.Length - 1))
            {
                error = "The native engine returned an invalid output length.";
                return false;
            }

            try
            {
                if (onToken != null && result == 0)
                {
                    string trailingText = decoder.Decode(new byte[0], true);
                    if (trailingText.Length > 0)
                        onToken(trailingText);
                }
            }
            catch (Exception decodeFailure)
            {
                callbackError = decodeFailure.Message;
            }

            if (count > 0)
                response = InferenceResponseText.Preserve(
                    (result == 0 ? Utf8 : ErrorUtf8).GetString(output, 0, (int)count));

            if (callbackError != null)
            {
                error = "Streaming callback failed: " + callbackError;
                return false;
            }

            if (result != 0)
            {
                error = DecodeError(errorBuffer);
                if (string.IsNullOrEmpty(error))
                    error = "Local generation failed (code " + result + ").";
                return false;
            }

            if (!InferenceResponseText.HasContent(response))
            {
                error = "The local model returned an empty response.";
                return false;
            }
            return true;
        }

        public bool UnloadModel(out string error)
        {
            error = null;
            lock (_sync)
            {
                if (_engine == IntPtr.Zero)
                {
                    error = "The native inference engine is unavailable.";
                    return false;
                }

                int result = NativeUnloadModel(_engine);
                if (result != 0)
                {
                    error = "Could not unload the current model (code " + result + ").";
                    return false;
                }

                _modelArchitecture = null;
                _loadError = null;
                _readiness.Set(false);
                return true;
            }
        }

        private static IntPtr AllocateUtf8(string value, IList<IntPtr> allocated)
        {
            string text = value ?? string.Empty;
            if (text.IndexOf('\0') >= 0)
                throw new InvalidDataException("Chat messages cannot contain embedded NUL characters.");
            byte[] bytes = Utf8.GetBytes(text);
            IntPtr pointer = Marshal.AllocHGlobal(bytes.Length + 1);
            byte[] terminated = new byte[bytes.Length + 1];
            Buffer.BlockCopy(bytes, 0, terminated, 0, bytes.Length);
            Marshal.Copy(terminated, 0, pointer, terminated.Length);
            allocated.Add(pointer);
            return pointer;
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
            // Cancel must not wait for TryGenerate's lock: generation owns _sync
            // while llama.cpp runs. The lifetime lock only coordinates this short
            // native cancellation call with handle destruction.
            lock (_engineLifetimeSync)
            {
                IntPtr engine = _engine;
                if (engine != IntPtr.Zero)
                    NativeCancel(engine);
            }
        }

        public void Dispose()
        {
            lock (_sync)
            {
                lock (_engineLifetimeSync)
                {
                    if (_engine == IntPtr.Zero)
                        return;

                    IntPtr engine = _engine;
                    _readiness.Set(false);
                    _engine = IntPtr.Zero;
                    NativeDestroy(engine);
                }
            }
        }

        private static byte[] NullTerminatedUtf8(string value)
        {
            string text = value ?? string.Empty;
            if (text.IndexOf('\0') >= 0)
                throw new InvalidDataException("Native prompt strings cannot contain embedded NUL characters.");
            byte[] bytes = Utf8.GetBytes(text);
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

            // Native error buffers are byte-limited and may end part-way through
            // a multibyte UTF-8 character. Preserve the diagnostic with replacement
            // fallback rather than throwing and hiding the original native error.
            return ErrorUtf8.GetString(buffer, 0, length);
        }
    }
}
#endif
