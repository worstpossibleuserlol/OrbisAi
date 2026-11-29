using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace OrbisAI.UI
{
    internal sealed class ModelImportResult
    {
        public string ModelId { get; internal set; }
        public string InstalledPath { get; internal set; }
        public long FileSizeBytes { get; internal set; }
        public string Sha256 { get; internal set; }
    }

    // Imports local GGUF files only. This class never downloads model data.
    // The native llama.cpp loader remains the authoritative tensor/architecture check.
    internal sealed class ModelImportService
    {
        private const long MinimumGgufBytes = 16L * 1024L * 1024L;
        private const long FreeSpaceReserveBytes = 8L * 1024L * 1024L;
        private readonly Func<string, long> _availableBytes;

        public ModelImportService() : this(GetAvailableBytes) { }

        internal ModelImportService(Func<string, long> availableBytes)
        {
            if (availableBytes == null)
                throw new ArgumentNullException("availableBytes");
            _availableBytes = availableBytes;
        }

        public static string ResolveDataRoot(string modelId, string installedModelPath)
        {
            ModelDefinition model = ModelCatalog.Find(modelId);
            if (model == null || string.IsNullOrWhiteSpace(installedModelPath))
                throw new InvalidDataException("A model identifier and full installed model path are required.");

            string fullPath = Path.GetFullPath(installedModelPath.Trim());
            string relativePath = model.RelativeInstallPath.TrimStart(
                Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string suffix = Path.DirectorySeparatorChar + relativePath;
            if (!fullPath.EndsWith(suffix, StringComparison.Ordinal))
                throw new InvalidDataException("The path must end with " + model.RelativeInstallPath + ".");

            string root = fullPath.Substring(0, fullPath.Length - suffix.Length);
            string pathRoot = Path.GetPathRoot(fullPath) ?? string.Empty;
            string normalizedRoot = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string normalizedPathRoot = pathRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (normalizedRoot.Length == 0 ||
                string.Equals(normalizedRoot, normalizedPathRoot, StringComparison.Ordinal))
                throw new InvalidDataException("Choose a model library folder below the filesystem root.");

            return Path.GetFullPath(root);
        }

        // Verifies model files shipped inside /app0. This does not import, copy,
        // remove, or download model data.
        public static bool VerifyBundledModel(string applicationRoot, ModelDefinition model,
            out string modelPath, out string error)
        {
            modelPath = null;
            error = null;
            if (model == null || string.IsNullOrWhiteSpace(applicationRoot))
            {
                error = "Bundled model metadata or application root is missing.";
                return false;
            }

            try
            {
                string root = Path.GetFullPath(applicationRoot);
                string path = Path.GetFullPath(Path.Combine(root, model.RelativeInstallPath));
                string prefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    + Path.DirectorySeparatorChar;
                if (!path.StartsWith(prefix, StringComparison.Ordinal))
                    throw new InvalidDataException("The bundled model path escapes the application directory.");
                if (!File.Exists(path))
                    throw new FileNotFoundException("The bundled model is missing from the installed app package.", path);

                FileInfo info = new FileInfo(path);
                if (info.Length != model.FileSizeBytes)
                    throw new InvalidDataException("The bundled model size does not match its pinned catalog value.");
                if (!IsSha256(model.ExpectedSha256) ||
                    !string.Equals(ComputeSha256(path), model.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The bundled model SHA-256 does not match the pinned catalog value.");

                ValidateGgufMetadata(path, model);
                modelPath = path;
                return true;
            }
            catch (Exception failure)
            {
                error = failure.Message;
                return false;
            }
        }

        // Legacy importer helpers are retained for test compatibility; the app no longer exposes import UI.
        public ModelImportResult Import(string modelId, string sourcePath, string dataRoot)
        {
            ModelDefinition model = ModelCatalog.Find(modelId);
            if (model == null)
                throw new InvalidDataException("Unknown OrbisAI model identifier.");
            if (model.FileSizeBytes <= 0 || !IsSha256(model.ExpectedSha256) ||
                !IsCommitSha(model.SourceRevision) || string.IsNullOrWhiteSpace(model.SourceRepository))
                throw new InvalidDataException("The selected model does not have a complete immutable source pin.");
            return ImportCore(model, sourcePath, dataRoot, model.ExpectedSha256, model.FileSizeBytes, true);
        }

        // Test-only path for synthetic GGUF fixtures. The application must never call this.
        internal ModelImportResult ImportForTest(string modelId, string sourcePath, string dataRoot,
            string expectedSha256)
        {
            ModelDefinition model = ModelCatalog.Find(modelId);
            if (model == null)
                throw new InvalidDataException("Unknown OrbisAI model identifier.");
            return ImportCore(model, sourcePath, dataRoot, expectedSha256, null, false);
        }

        private ModelImportResult ImportCore(ModelDefinition model, string sourcePath, string dataRoot,
            string expectedSha256, long? expectedFileSize, bool requirePinnedCatalog)
        {
            if (model == null)
                throw new InvalidDataException("Unknown OrbisAI model identifier.");

            if (string.IsNullOrWhiteSpace(sourcePath) || string.IsNullOrWhiteSpace(dataRoot))
                throw new ArgumentException("A source file and model data directory are required.");

            string source = Path.GetFullPath(sourcePath);
            string root = Path.GetFullPath(dataRoot);
            if (!File.Exists(source))
                throw new FileNotFoundException("The selected local model file does not exist.", source);
            if (!string.Equals(Path.GetExtension(source), ".gguf", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Only GGUF model files can be imported.");
            ValidateExpectedChecksum(expectedSha256);

            FileInfo sourceInfo = new FileInfo(source);
            if (sourceInfo.Length < MinimumGgufBytes)
                throw new InvalidDataException("The selected file is too small to be a supported model GGUF.");
            if (expectedFileSize.HasValue && sourceInfo.Length != expectedFileSize.Value)
                throw new InvalidDataException("The selected GGUF byte size does not match the pinned model artifact. Expected " +
                    expectedFileSize.Value.ToString(CultureInfo.InvariantCulture) + " bytes; found " +
                    sourceInfo.Length.ToString(CultureInfo.InvariantCulture) + " bytes.");
            ValidateGgufMetadata(source, model);

            string relative = model.RelativeInstallPath;
            string destination = Path.GetFullPath(Path.Combine(root, relative));
            string rootPrefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            if (!destination.StartsWith(rootPrefix, StringComparison.Ordinal))
                throw new InvalidDataException("The model install path escapes the configured data directory.");

            string directory = Path.GetDirectoryName(destination);
            Directory.CreateDirectory(directory);

            string previouslyInstalled;
            if (IsInstalledCore(model.Id, root, out previouslyInstalled, requirePinnedCatalog))
                throw new IOException("A verified " + model.DisplayName +
                    " model is already installed. Remove it before importing a replacement.");

            long requiredBytes = checked(sourceInfo.Length + FreeSpaceReserveBytes);
            long availableBytes = _availableBytes(directory);
            if (availableBytes < requiredBytes)
                throw new IOException("Not enough free storage for this import. Required: " +
                    requiredBytes.ToString(CultureInfo.InvariantCulture) + " bytes; available: " +
                    availableBytes.ToString(CultureInfo.InvariantCulture) + " bytes.");

            string staging = destination + ".importing";
            string backup = destination + ".bak";
            string metadata = destination + ".orbisai";
            string metadataStaging = metadata + ".tmp";
            string metadataBackup = metadata + ".bak";

            Recover(destination, backup, metadata, metadataBackup, staging, metadataStaging);

            try
            {
                CopyAndVerify(source, staging, sourceInfo.Length);
                string digest = ComputeSha256(staging);
                if (!string.IsNullOrEmpty(expectedSha256) &&
                    !string.Equals(digest, expectedSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The model SHA-256 does not match the expected checksum.");

                WriteMetadata(metadataStaging, model, sourceInfo.Length, digest);

                bool destinationPromoted = false;
                bool metadataPromoted = false;
                try
                {
                    if (File.Exists(destination))
                        File.Move(destination, backup);
                    if (File.Exists(metadata))
                        File.Move(metadata, metadataBackup);

                    File.Move(staging, destination);
                    destinationPromoted = true;
                    File.Move(metadataStaging, metadata);
                    metadataPromoted = true;
                }
                catch
                {
                    // Only remove files installed by this transaction. A backup
                    // move can fail before promotion, in which case the original
                    // destination/sidecar must remain untouched.
                    if (destinationPromoted && File.Exists(destination))
                        File.Delete(destination);
                    if (metadataPromoted && File.Exists(metadata))
                        File.Delete(metadata);
                    if (File.Exists(backup) && !File.Exists(destination))
                        File.Move(backup, destination);
                    if (File.Exists(metadataBackup) && !File.Exists(metadata))
                        File.Move(metadataBackup, metadata);
                    throw;
                }

                // The two new files are now committed. Backup cleanup is
                // housekeeping only: a cleanup error must not delete the valid
                // newly imported model or attempt an impossible rollback.
                try { if (File.Exists(backup)) File.Delete(backup); }
                catch { }
                try { if (File.Exists(metadataBackup)) File.Delete(metadataBackup); }
                catch { }

                return new ModelImportResult
                {
                    ModelId = model.Id,
                    InstalledPath = destination,
                    FileSizeBytes = sourceInfo.Length,
                    Sha256 = digest
                };
            }
            finally
            {
                // Staging files are disposable. Cleanup failure must not mask a
                // successfully committed import or replace its success result.
                try { if (File.Exists(staging)) File.Delete(staging); }
                catch { }
                try { if (File.Exists(metadataStaging)) File.Delete(metadataStaging); }
                catch { }
            }
        }

        public static bool IsInstalled(string modelId, string dataRoot, out string installedPath)
        {
            return IsInstalledCore(modelId, dataRoot, out installedPath, true);
        }

        internal static bool IsInstalledForTest(string modelId, string dataRoot, out string installedPath)
        {
            return IsInstalledCore(modelId, dataRoot, out installedPath, false);
        }

        private static bool IsInstalledCore(string modelId, string dataRoot,
            out string installedPath, bool requirePinnedCatalog)
        {
            installedPath = null;
            ModelDefinition model = ModelCatalog.Find(modelId);
            if (model == null || string.IsNullOrWhiteSpace(dataRoot))
                return false;

            string root = Path.GetFullPath(dataRoot);
            string path = Path.GetFullPath(Path.Combine(root, model.RelativeInstallPath));
            string prefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            if (!path.StartsWith(prefix, StringComparison.Ordinal) || !File.Exists(path) ||
                !File.Exists(path + ".orbisai"))
                return false;

            try
            {
                string[] lines = File.ReadAllLines(path + ".orbisai", new UTF8Encoding(false, true));
                bool legacySidecar = lines.Length == 5 && lines[0] == "ORBISAI-MODEL-2";
                bool pinnedSidecar = lines.Length == 7 && lines[0] == "ORBISAI-MODEL-3" &&
                    lines[5] == "repository=" + model.SourceRepository &&
                    lines[6] == "revision=" + model.SourceRevision;
                if ((!legacySidecar && !pinnedSidecar) ||
                    lines[1] != "id=" + model.Id ||
                    lines[2] != "architecture=" + model.Architecture)
                    return false;

                if (!lines[3].StartsWith("size=", StringComparison.Ordinal) ||
                    !lines[4].StartsWith("sha256=", StringComparison.Ordinal))
                    return false;
                long expectedLength;
                if (!long.TryParse(lines[3].Substring("size=".Length),
                    NumberStyles.None, CultureInfo.InvariantCulture, out expectedLength) ||
                    expectedLength <= 0)
                    return false;
                string expectedHash = lines[4].Substring("sha256=".Length);
                FileInfo info = new FileInfo(path);
                if (info.Length != expectedLength || !IsSha256(expectedHash))
                    return false;
                if (!string.Equals(ComputeSha256(path), expectedHash, StringComparison.OrdinalIgnoreCase))
                    return false;
                if (requirePinnedCatalog &&
                    (info.Length != model.FileSizeBytes ||
                     !string.Equals(expectedHash, model.ExpectedSha256, StringComparison.OrdinalIgnoreCase)))
                    return false;

                installedPath = path;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool RemoveInstalledModel(string modelId, string dataRoot)
        {
            ModelDefinition model = ModelCatalog.Find(modelId);
            if (model == null || string.IsNullOrWhiteSpace(dataRoot))
                return false;

            string root = Path.GetFullPath(dataRoot);
            string path = Path.GetFullPath(Path.Combine(root, model.RelativeInstallPath));
            string prefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            if (!path.StartsWith(prefix, StringComparison.Ordinal))
                throw new InvalidDataException("The model removal path escapes the configured data directory.");

            string metadata = path + ".orbisai";
            string backup = path + ".bak";
            string metadataBackup = metadata + ".bak";
            string staging = path + ".importing";
            string metadataStaging = metadata + ".tmp";

            bool existed = File.Exists(path) || File.Exists(metadata) ||
                File.Exists(backup) || File.Exists(metadataBackup) ||
                File.Exists(staging) || File.Exists(metadataStaging);

            // Backups are recovery sources. Remove them before the live pair so
            // a later import recovery pass cannot resurrect an explicitly removed model.
            if (File.Exists(backup))
                File.Delete(backup);
            if (File.Exists(metadataBackup))
                File.Delete(metadataBackup);

            if (File.Exists(path))
                File.Delete(path);
            if (File.Exists(metadata))
                File.Delete(metadata);
            if (File.Exists(staging))
                File.Delete(staging);
            if (File.Exists(metadataStaging))
                File.Delete(metadataStaging);

            return existed;
        }

        private static void Recover(string destination, string backup, string metadata,
            string metadataBackup, string staging, string metadataStaging)
        {
            bool targetHasMetadata = File.Exists(destination) && File.Exists(metadata);
            if (!targetHasMetadata && File.Exists(backup))
            {
                if (File.Exists(destination))
                    File.Delete(destination);
                File.Move(backup, destination);
            }
            else if (File.Exists(backup))
            {
                // A complete live pair means the import already committed.
                // Deleting its obsolete backup is optional housekeeping.
                try { File.Delete(backup); }
                catch { }
            }

            if (!File.Exists(metadata) && File.Exists(metadataBackup))
                File.Move(metadataBackup, metadata);
            else if (File.Exists(metadataBackup))
            {
                try { File.Delete(metadataBackup); }
                catch { }
            }

            try { if (File.Exists(staging)) File.Delete(staging); }
            catch { }
            try { if (File.Exists(metadataStaging)) File.Delete(metadataStaging); }
            catch { }
        }

        private static void ValidateGgufMetadata(string path, ModelDefinition expectedModel)
        {
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (BinaryReader reader = new BinaryReader(stream, new UTF8Encoding(false, true)))
            {
                byte[] magic = reader.ReadBytes(4);
                if (magic.Length != 4 || magic[0] != (byte)'G' || magic[1] != (byte)'G' ||
                    magic[2] != (byte)'U' || magic[3] != (byte)'F')
                    throw new InvalidDataException("The selected file does not have a GGUF header.");

                uint version = reader.ReadUInt32();
                ulong tensors = reader.ReadUInt64();
                ulong metadataCount = reader.ReadUInt64();
                if (version < 2 || version > 3 || tensors == 0 || tensors > 1000000 ||
                    metadataCount == 0 || metadataCount > 100000)
                    throw new InvalidDataException("The GGUF header has an unsupported version or invalid counts.");

                string architecture = null;
                uint? fileType = null;
                bool hasChatTemplate = false;
                for (ulong index = 0; index < metadataCount; index++)
                {
                    string key = ReadGgufString(reader);
                    uint valueType = reader.ReadUInt32();
                    if (key == "general.architecture" && valueType == 8)
                    {
                        architecture = ReadGgufString(reader);
                    }
                    else if (key == "general.file_type" && valueType == 4)
                    {
                        fileType = reader.ReadUInt32();
                    }
                    else if (key == "tokenizer.chat_template" && valueType == 8)
                    {
                        string template = ReadGgufString(reader);
                        hasChatTemplate = !string.IsNullOrWhiteSpace(template);
                    }
                    else if (key == "tokenizer.chat_template" && valueType == 9)
                    {
                        uint elementType = reader.ReadUInt32();
                        ulong elementCount = reader.ReadUInt64();
                        if (elementCount > 10000)
                            throw new InvalidDataException("The GGUF chat-template array is too large.");
                        if (elementType == 8)
                        {
                            for (ulong item = 0; item < elementCount; item++)
                            {
                                string template = ReadGgufString(reader);
                                if (!string.IsNullOrWhiteSpace(template))
                                    hasChatTemplate = true;
                            }
                        }
                        else
                        {
                            SkipGgufArray(reader, elementType, elementCount);
                        }
                    }
                    else
                    {
                        SkipGgufValue(reader, valueType);
                    }
                }

                if (!string.Equals(architecture, expectedModel.Architecture, StringComparison.Ordinal))
                    throw new InvalidDataException("GGUF architecture mismatch. Expected " +
                        expectedModel.Architecture + " but found " + (architecture ?? "missing") + ".");
                if (!fileType.HasValue)
                    throw new InvalidDataException("GGUF metadata is missing the required uint32 general.file_type quantization field.");
                if (fileType.Value != expectedModel.GgufFileType)
                    throw new InvalidDataException("GGUF quantization mismatch. Expected " +
                        expectedModel.Quantization + " (file_type " +
                        expectedModel.GgufFileType.ToString(CultureInfo.InvariantCulture) +
                        ") but found file_type " + fileType.Value.ToString(CultureInfo.InvariantCulture) + ".");
                if (!hasChatTemplate)
                    throw new InvalidDataException("The GGUF file does not contain a supported tokenizer.chat_template value.");
            }
        }

        private static string ReadGgufString(BinaryReader reader)
        {
            ulong length = reader.ReadUInt64();
            if (length > 1024UL * 1024UL ||
                length > (ulong)(reader.BaseStream.Length - reader.BaseStream.Position))
                throw new InvalidDataException("A GGUF metadata string is invalid or truncated.");

            byte[] bytes = reader.ReadBytes((int)length);
            if ((ulong)bytes.Length != length)
                throw new EndOfStreamException("GGUF metadata string is truncated.");
            return new UTF8Encoding(false, true).GetString(bytes);
        }

        private static void SkipGgufArray(BinaryReader reader, uint elementType, ulong count)
        {
            SkipGgufArray(reader, elementType, count, 0);
        }

        private static void SkipGgufArray(BinaryReader reader, uint elementType, ulong count, int depth)
        {
            if (depth > 16)
                throw new InvalidDataException("GGUF metadata arrays exceed the maximum nesting depth.");
            if (count > 1000000)
                throw new InvalidDataException("A GGUF metadata array exceeds the supported element limit.");
            for (ulong index = 0; index < count; index++)
                SkipGgufValue(reader, elementType, depth);
        }

        private static void SkipGgufValue(BinaryReader reader, uint valueType)
        {
            SkipGgufValue(reader, valueType, 0);
        }

        private static void SkipGgufValue(BinaryReader reader, uint valueType, int depth)
        {
            switch (valueType)
            {
                case 0:
                case 1:
                case 7:
                    reader.ReadByte();
                    return;
                case 2:
                case 3:
                    reader.ReadUInt16();
                    return;
                case 4:
                case 5:
                case 6:
                    reader.ReadUInt32();
                    return;
                case 8:
                    ReadGgufString(reader);
                    return;
                case 9:
                    uint elementType = reader.ReadUInt32();
                    ulong count = reader.ReadUInt64();
                    SkipGgufArray(reader, elementType, count, depth + 1);
                    return;
                case 10:
                case 11:
                case 12:
                    reader.ReadUInt64();
                    return;
                default:
                    throw new InvalidDataException("The GGUF metadata contains an unknown value type.");
            }
        }

        private static void CopyAndVerify(string source, string staging, long expectedLength)
        {
            byte[] buffer = new byte[1024 * 1024];
            long copied = 0;
            using (FileStream input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (FileStream output = new FileStream(staging, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    output.Write(buffer, 0, read);
                    copied += read;
                }
                output.Flush(true);
            }

            if (copied != expectedLength || new FileInfo(source).Length != expectedLength)
                throw new IOException("The source model changed or was truncated during import.");
        }

        private static void WriteMetadata(string path, ModelDefinition model, long size, string sha256)
        {
            string content = "ORBISAI-MODEL-3\n" +
                "id=" + model.Id + "\n" +
                "architecture=" + model.Architecture + "\n" +
                "size=" + size.ToString(CultureInfo.InvariantCulture) + "\n" +
                "sha256=" + sha256 + "\n" +
                "repository=" + model.SourceRepository + "\n" +
                "revision=" + model.SourceRevision + "\n";
            byte[] bytes = new UTF8Encoding(false).GetBytes(content);
            using (FileStream stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
        }

        private static string ComputeSha256(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                byte[] digest = sha.ComputeHash(stream);
                StringBuilder result = new StringBuilder(digest.Length * 2);
                foreach (byte value in digest)
                    result.Append(value.ToString("x2", CultureInfo.InvariantCulture));
                return result.ToString();
            }
        }

        private static void ValidateExpectedChecksum(string checksum)
        {
            if (!string.IsNullOrEmpty(checksum) && !IsSha256(checksum))
                throw new InvalidDataException("The expected SHA-256 must contain 64 hexadecimal characters.");
        }

        private static bool IsCommitSha(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length != 40)
                return false;
            foreach (char character in value)
                if (!((character >= '0' && character <= '9') ||
                      (character >= 'a' && character <= 'f') ||
                      (character >= 'A' && character <= 'F')))
                    return false;
            return true;
        }

        private static bool IsSha256(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length != 64)
                return false;
            foreach (char character in value)
                if (!((character >= '0' && character <= '9') ||
                      (character >= 'a' && character <= 'f') ||
                      (character >= 'A' && character <= 'F')))
                    return false;
            return true;
        }

        private static long GetAvailableBytes(string directory)
        {
            string root = Path.GetPathRoot(Path.GetFullPath(directory));
            if (string.IsNullOrEmpty(root))
                throw new IOException("Could not determine the model storage volume.");
            try
            {
                return new DriveInfo(root).AvailableFreeSpace;
            }
            catch (Exception error)
            {
                throw new IOException("The platform did not expose available space for the model storage volume.", error);
            }
        }
    }
}
