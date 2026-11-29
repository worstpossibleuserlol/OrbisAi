using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace OrbisAI.UI
{
    internal sealed class RuntimeInferenceSettings
    {
        public int Threads;
        public uint ContextTokens;
        public uint MaxNewTokens;
        public float Temperature;
        public float TopP;
        public int TopK;
        public float RepeatPenalty;
        public int RepeatLastN;
        public string ModelId;
        public string ModelLibraryRoot;

        public const string DefaultModelLibraryRoot = "/app0";

        public static RuntimeInferenceSettings Defaults()
        {
            return new RuntimeInferenceSettings
            {
                Threads = 4,
                ContextTokens = 512,
                MaxNewTokens = 192,
                Temperature = 0.7f,
                TopP = 0.9f,
                TopK = 40,
                RepeatPenalty = 1.1f,
                RepeatLastN = 64,
                ModelId = "orbis-nano",
                ModelLibraryRoot = DefaultModelLibraryRoot
            };
        }

        public RuntimeInferenceSettings Copy()
        {
            return new RuntimeInferenceSettings
            {
                Threads = Threads,
                ContextTokens = ContextTokens,
                MaxNewTokens = MaxNewTokens,
                Temperature = Temperature,
                TopP = TopP,
                TopK = TopK,
                RepeatPenalty = RepeatPenalty,
                RepeatLastN = RepeatLastN,
                ModelId = ModelId,
                ModelLibraryRoot = ModelLibraryRoot
            };
        }

        public bool HasSameValues(RuntimeInferenceSettings other)
        {
            return other != null &&
                Threads == other.Threads &&
                ContextTokens == other.ContextTokens &&
                MaxNewTokens == other.MaxNewTokens &&
                Temperature == other.Temperature &&
                TopP == other.TopP &&
                TopK == other.TopK &&
                RepeatPenalty == other.RepeatPenalty &&
                RepeatLastN == other.RepeatLastN &&
                string.Equals(ModelId, other.ModelId, StringComparison.Ordinal) &&
                string.Equals(ModelLibraryRoot, other.ModelLibraryRoot, StringComparison.Ordinal);
        }

        public bool Validate(out string error)
        {
            bool validPathEncoding = false;
            if (!string.IsNullOrWhiteSpace(ModelLibraryRoot) && ModelLibraryRoot.Length <= 512)
            {
                try
                {
                    new UTF8Encoding(false, true).GetByteCount(ModelLibraryRoot);
                    validPathEncoding = true;
                }
                catch (EncoderFallbackException) { }
            }

            if (string.IsNullOrWhiteSpace(ModelLibraryRoot) || ModelLibraryRoot.Length > 512 ||
                !Path.IsPathRooted(ModelLibraryRoot) || !validPathEncoding ||
                ModelLibraryRoot.IndexOf('\0') >= 0 ||
                ModelLibraryRoot.IndexOf('\n') >= 0 || ModelLibraryRoot.IndexOf('\r') >= 0 ||
                ModelLibraryRoot.IndexOf('\t') >= 0)
                error = "Model library root must be an absolute path with valid Unicode and no control characters.";
            else if (ModelCatalog.Find(ModelId) == null)
                error = "Selected model identifier is not in the model catalog.";
            else if (Threads < 1 || Threads > 16)
                error = "CPU threads must be between 1 and 16.";
            else if (ContextTokens < 128 || ContextTokens > 4096)
                error = "Context length must be between 128 and 4096 tokens.";
            else if (MaxNewTokens < 1 || MaxNewTokens > 1024 || MaxNewTokens >= ContextTokens)
                error = "Output tokens must be 1–1024 and smaller than the context length.";
            else if (float.IsNaN(Temperature) || float.IsInfinity(Temperature) ||
                     Temperature < 0.0f || Temperature > 2.0f)
                error = "Temperature must be between 0 and 2.";
            else if (float.IsNaN(TopP) || float.IsInfinity(TopP) ||
                     TopP <= 0.0f || TopP > 1.0f)
                error = "Top-p must be greater than 0 and no more than 1.";
            else if (TopK < 1 || TopK > 1000)
                error = "Top-k must be between 1 and 1000.";
            else if (float.IsNaN(RepeatPenalty) || float.IsInfinity(RepeatPenalty) ||
                     RepeatPenalty < 1.0f || RepeatPenalty > 1.5f)
                error = "Repeat penalty must be between 1.0 and 1.5.";
            else if (RepeatLastN < 0 || RepeatLastN > 4096)
                error = "Repeat penalty window must be between 0 and 4096 tokens.";
            else
            {
                error = null;
                return true;
            }

            return false;
        }
    }

    // Small versioned settings file stored beside the PS4 conversation files.
    // It deliberately avoids a JSON runtime dependency on the legacy Mono target.
    internal sealed class RuntimeSettingsStore
    {
        private const string Header = "ORBSCFG5";
        private const int MaximumFileBytes = 4096;

        private readonly string _path;
        private readonly string _temporaryPath;
        private readonly string _backupPath;

        public RuntimeSettingsStore(string directory)
        {
            if (string.IsNullOrEmpty(directory))
                throw new ArgumentException("A settings directory is required.", "directory");

            Directory.CreateDirectory(directory);
            _path = Path.Combine(directory, "runtime.cfg");
            _temporaryPath = _path + ".tmp";
            _backupPath = _path + ".bak";
            RecoverInterruptedWrite();
        }

        public RuntimeInferenceSettings Load()
        {
            if (!File.Exists(_path))
                return RuntimeInferenceSettings.Defaults();

            FileInfo info = new FileInfo(_path);
            if (info.Length <= 0 || info.Length > MaximumFileBytes)
                throw new InvalidDataException("Runtime settings file has an invalid size.");

            string[] lines = File.ReadAllLines(_path, new UTF8Encoding(false, true));
            bool legacyV1 = lines.Length == 6 && lines[0] == "ORBSCFG1";
            bool legacyV2 = lines.Length == 7 && lines[0] == "ORBSCFG2";
            bool legacyV3 = lines.Length == 8 && lines[0] == "ORBSCFG3";
            bool legacyV4 = lines.Length == 9 && lines[0] == "ORBSCFG4";
            bool current = lines.Length == 11 && lines[0] == Header;
            if (!legacyV1 && !legacyV2 && !legacyV3 && !legacyV4 && !current)
                throw new InvalidDataException("Runtime settings file has an invalid header or field count.");

            RuntimeInferenceSettings result = RuntimeInferenceSettings.Defaults();
            int threads;
            uint contextTokens;
            uint maxNewTokens;
            float temperature;
            float topP;

            if (!TryReadInt(lines[1], "threads", out threads) ||
                !TryReadUInt(lines[2], "context_tokens", out contextTokens) ||
                !TryReadUInt(lines[3], "max_new_tokens", out maxNewTokens) ||
                !TryReadFloat(lines[4], "temperature", out temperature) ||
                !TryReadFloat(lines[5], "top_p", out topP))
                throw new InvalidDataException("Runtime settings contain a missing or invalid value.");
            if ((legacyV2 || legacyV3 || legacyV4 || current) &&
                !TryReadString(lines[6], "model_id", out result.ModelId))
                throw new InvalidDataException("Runtime settings contain an invalid selected model identifier.");
            if ((legacyV4 || current) && !TryReadInt(lines[7], "top_k", out result.TopK))
                throw new InvalidDataException("Runtime settings contain an invalid top-k value.");
            if (current && (!TryReadFloat(lines[8], "repeat_penalty", out result.RepeatPenalty) ||
                !TryReadInt(lines[9], "repeat_last_n", out result.RepeatLastN) ||
                !TryReadPath(lines[10], "model_library_root", out result.ModelLibraryRoot)))
                throw new InvalidDataException("Runtime settings contain invalid repeat penalty values or model library root.");
            if (legacyV4 && !TryReadPath(lines[8], "model_library_root", out result.ModelLibraryRoot))
                throw new InvalidDataException("Runtime settings contain an invalid model library root.");
            if (legacyV3 && !TryReadPath(lines[7], "model_library_root", out result.ModelLibraryRoot))
                throw new InvalidDataException("Runtime settings contain an invalid model library root.");

            result.Threads = threads;
            result.ContextTokens = contextTokens;
            result.MaxNewTokens = maxNewTokens;
            result.Temperature = temperature;
            result.TopP = topP;

            string validationError;
            if (!result.Validate(out validationError))
                throw new InvalidDataException(validationError);

            return result;
        }

        public void Save(RuntimeInferenceSettings settings)
        {
            if (settings == null)
                throw new ArgumentNullException("settings");

            string validationError;
            if (!settings.Validate(out validationError))
                throw new InvalidDataException(validationError);

            // Resolve an interrupted previous replacement before deleting any
            // backup as part of this new settings transaction.
            RecoverInterruptedWrite();
            string content = string.Join("\n", new[]
            {
                Header,
                "threads=" + settings.Threads.ToString(CultureInfo.InvariantCulture),
                "context_tokens=" + settings.ContextTokens.ToString(CultureInfo.InvariantCulture),
                "max_new_tokens=" + settings.MaxNewTokens.ToString(CultureInfo.InvariantCulture),
                "temperature=" + settings.Temperature.ToString("R", CultureInfo.InvariantCulture),
                "top_p=" + settings.TopP.ToString("R", CultureInfo.InvariantCulture),
                "model_id=" + settings.ModelId,
                "top_k=" + settings.TopK.ToString(CultureInfo.InvariantCulture),
                "repeat_penalty=" + settings.RepeatPenalty.ToString("R", CultureInfo.InvariantCulture),
                "repeat_last_n=" + settings.RepeatLastN.ToString(CultureInfo.InvariantCulture),
                "model_library_root=" + settings.ModelLibraryRoot
            }) + "\n";

            byte[] bytes = new UTF8Encoding(false, true).GetBytes(content);
            if (bytes.Length > MaximumFileBytes)
                throw new InvalidDataException("Runtime settings exceed the maximum file size.");

            using (FileStream stream = new FileStream(_temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }

            if (File.Exists(_backupPath))
                File.Delete(_backupPath);

            if (File.Exists(_path))
            {
                File.Move(_path, _backupPath);
                try
                {
                    File.Move(_temporaryPath, _path);
                }
                catch
                {
                    if (!File.Exists(_path) && File.Exists(_backupPath))
                        File.Move(_backupPath, _path);
                    throw;
                }

                // The settings file is committed after the rename. Failure to
                // remove its old backup must not leave memory/disk settings split.
                try { if (File.Exists(_backupPath)) File.Delete(_backupPath); }
                catch { }
            }
            else
            {
                File.Move(_temporaryPath, _path);
            }
        }

        private void RecoverInterruptedWrite()
        {
            if (File.Exists(_backupPath))
            {
                if (File.Exists(_path))
                {
                    try { File.Delete(_backupPath); }
                    catch { }
                }
                else
                {
                    File.Move(_backupPath, _path);
                }
            }

            // A committed runtime.cfg remains authoritative. A stale temp file
            // is not needed for recovery and must not disable settings loading.
            try { if (File.Exists(_temporaryPath)) File.Delete(_temporaryPath); }
            catch { }
        }

        private static bool TryReadInt(string line, string key, out int value)
        {
            value = 0;
            string prefix = key + "=";
            return line.StartsWith(prefix, StringComparison.Ordinal) &&
                int.TryParse(line.Substring(prefix.Length), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out value);
        }

        private static bool TryReadUInt(string line, string key, out uint value)
        {
            value = 0;
            string prefix = key + "=";
            return line.StartsWith(prefix, StringComparison.Ordinal) &&
                uint.TryParse(line.Substring(prefix.Length), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out value);
        }

        private static bool TryReadString(string line, string key, out string value)
        {
            value = null;
            string prefix = key + "=";
            if (!line.StartsWith(prefix, StringComparison.Ordinal))
                return false;
            value = line.Substring(prefix.Length);
            return value.Length > 0 && value.Length <= 64;
        }

        private static bool TryReadPath(string line, string key, out string value)
        {
            value = null;
            string prefix = key + "=";
            if (!line.StartsWith(prefix, StringComparison.Ordinal))
                return false;
            value = line.Substring(prefix.Length);
            return value.Length > 0 && value.Length <= 512 &&
                Path.IsPathRooted(value) && value.IndexOf('\n') < 0 && value.IndexOf('\r') < 0;
        }

        private static bool TryReadFloat(string line, string key, out float value)
        {
            value = 0.0f;
            string prefix = key + "=";
            return line.StartsWith(prefix, StringComparison.Ordinal) &&
                float.TryParse(line.Substring(prefix.Length), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out value);
        }
    }
}
