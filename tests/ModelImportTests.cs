using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using OrbisAI.UI;

namespace OrbisAI.Storage.Tests
{
    internal static class ModelImportTests
    {
        private static int _assertions;

        private static void Assert(bool value, string message)
        {
            _assertions++;
            if (!value)
                throw new InvalidOperationException("Model import assertion failed: " + message);
        }

        public static void Run(string root)
        {
            Directory.CreateDirectory(root);
            string source = Path.Combine(root, "source.gguf");
            string dataRoot = Path.Combine(root, "data");
            WriteFakeGguf(source, 1024, "qwen3", true);
            string nanoSource = Path.Combine(root, "nano.gguf");
            WriteFakeGguf(nanoSource, 1024, "llama", true);
            string plusSource = Path.Combine(root, "plus.gguf");
            WriteFakeGguf(plusSource, 1024, "qwen2", true);
            ModelImportService importer = new ModelImportService(delegate { return 1024L * 1024L * 1024L; });

            byte[] hashFixture = Encoding.UTF8.GetBytes("OrbisAI verifier hash regression");
            string expectedFixtureHash;
            using (SHA256 sha = SHA256.Create())
                expectedFixtureHash = BitConverter.ToString(sha.ComputeHash(hashFixture)).Replace("-", string.Empty).ToLowerInvariant();
            using (MemoryStream hashStream = new MemoryStream(hashFixture))
                Assert(BundledModelVerifier.ComputeSha256(hashStream, null) == expectedFixtureHash,
                    "cancellable verifier hash helper computes the standard SHA-256 digest");

            bool cancellationObserved = false;
            bool cancellationRejected = false;
            using (MemoryStream largeHashStream = new MemoryStream(new byte[2 * 1024 * 1024]))
            {
                try
                {
                    BundledModelVerifier.ComputeSha256(largeHashStream, delegate
                    {
                        cancellationObserved = true;
                        return true;
                    });
                }
                catch (OperationCanceledException) { cancellationRejected = true; }
            }
            Assert(cancellationObserved && cancellationRejected,
                "bundled model hash verification stops immediately when cancellation is requested");

            Assert(ModelCatalog.All.Count == 3, "catalog contains Nano, Lite and Plus");
            Assert(ModelCatalog.Find("orbis-nano").Architecture == "llama", "Nano uses llama architecture");
            Assert(ModelCatalog.Find("orbis-lite").Architecture == "qwen3", "Lite uses qwen3 architecture");
            Assert(ModelCatalog.Find("orbis-plus").Architecture == "qwen2", "Plus uses qwen2 architecture");
            Assert(ModelCatalog.Find("orbis-nano").SourceRevision == "391ed11137586e383b1be0fab9acf01d282c2e11",
                "Nano has an immutable source revision");
            Assert(ModelCatalog.Find("orbis-lite").ExpectedSha256 == "9acfc1e001311f34b4252001b626f2e466d592a42065f66571bff3790d4e1b14",
                "Lite has a pinned GGUF SHA-256");
            Assert(ModelCatalog.Find("orbis-nano").ExpectedSha256.Length == 64 &&
                ModelCatalog.Find("orbis-lite").ExpectedSha256.Length == 64 &&
                ModelCatalog.Find("orbis-plus").ExpectedSha256.Length == 64,
                "all model entries carry pinned SHA-256 digests");
            Assert(ModelCatalog.Find("orbis-lite").SourceRepository == "SandLogicTechnologies/Qwen3-GGUF",
                "Lite uses the exact Q4_K_M source repository");
            Assert(ModelCatalog.Find("orbis-plus").FileSizeBytes == 986048512L,
                "Plus catalog has exact GGUF byte size");
            Assert(ModelCatalog.Find("orbis-lite").FileName == "Qwen_Qwen3-0.6B-Q4_K_M.gguf",
                "Lite filename matches the pinned quantization repository artifact");
            string externalRoot = Path.Combine(root, "external-model-library");
            string externalNanoPath = Path.Combine(externalRoot, ModelCatalog.Find("orbis-nano").RelativeInstallPath);
            Assert(ModelImportService.ResolveDataRoot("orbis-nano", externalNanoPath) == Path.GetFullPath(externalRoot),
                "model path resolver supports a user-selected mounted library directory");
            bool wrongSlotRejected = false;
            try { ModelImportService.ResolveDataRoot("orbis-lite", externalNanoPath); }
            catch (InvalidDataException) { wrongSlotRejected = true; }
            Assert(wrongSlotRejected, "model path resolver rejects another model's catalog destination");
            Assert(ModelCatalog.All[0].GgufFileType == 15 && ModelCatalog.All[1].GgufFileType == 15 && ModelCatalog.All[2].GgufFileType == 15,
                "all catalog entries require the GGUF Q4_K_M file_type value");
            Assert(ModelCatalog.Find("orbis-nano").Quantization == "Q4_K_M" && ModelCatalog.Find("orbis-lite").Quantization == "Q4_K_M" && ModelCatalog.Find("orbis-plus").Quantization == "Q4_K_M", "all model entries use Q4_K_M");
            ModelImportResult nanoResult = importer.ImportForTest("orbis-nano", nanoSource, dataRoot, null);
            Assert(File.Exists(nanoResult.InstalledPath), "Nano GGUF imports successfully");
            Assert(ModelImportService.RemoveInstalledModel("orbis-nano", dataRoot), "Nano model and sidecar can be removed");
            string nanoVerifiedPath;
            Assert(!ModelImportService.IsInstalledForTest("orbis-nano", dataRoot, out nanoVerifiedPath), "removed Nano is no longer installed");
            Assert(!ModelImportService.RemoveInstalledModel("orbis-nano", dataRoot), "second Nano removal is harmless");

            bool rejected = false;
            try { importer.ImportForTest("orbis-lite", source, dataRoot, new string('0', 64)); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "incorrect expected SHA-256 is rejected before installation");

            rejected = false;
            try { importer.Import("orbis-lite", source, dataRoot); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "production import rejects a synthetic file with the wrong pinned size/hash");

            ModelImportResult result = importer.ImportForTest("orbis-lite", source, dataRoot, null);
            Assert(result.ModelId == "orbis-lite", "import result identifies the selected model");
            Assert(File.Exists(result.InstalledPath), "imported GGUF is promoted to the model path");
            string verifiedPath;
            Assert(ModelImportService.IsInstalledForTest("orbis-lite", dataRoot, out verifiedPath),
                "installed model checksum and sidecar verify");
            Assert(verifiedPath == result.InstalledPath, "installed path is stable");
            string sidecarPath = result.InstalledPath + ".orbisai";
            string validSidecar = File.ReadAllText(sidecarPath, new UTF8Encoding(false));
            File.WriteAllText(sidecarPath, validSidecar.Replace("size=", "bytes="), new UTF8Encoding(false));
            Assert(!ModelImportService.IsInstalledForTest("orbis-lite", dataRoot, out verifiedPath),
                "model sidecars with missing size field names are rejected");
            File.WriteAllText(sidecarPath, validSidecar, new UTF8Encoding(false));
            Assert(ModelImportService.IsInstalledForTest("orbis-lite", dataRoot, out verifiedPath),
                "restored exact sidecar fields pass verification");

            ModelImportResult plusResult = importer.ImportForTest("orbis-plus", plusSource, dataRoot, null);
            Assert(File.Exists(plusResult.InstalledPath), "Qwen2.5 GGUF imports with qwen2 architecture");
            rejected = false;
            try { importer.ImportForTest("orbis-plus", source, dataRoot, null); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "Qwen3 GGUF is rejected from the Qwen2.5 slot");

            rejected = false;
            try { importer.ImportForTest("orbis-nano", source, dataRoot, null); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "GGUF architecture cannot be imported into the wrong assistant slot");

            string arrayTemplate = Path.Combine(root, "array-template.gguf");
            WriteFakeGgufWithTemplateArray(arrayTemplate, "qwen3");
            ModelImportResult arrayResult = importer.ImportForTest("orbis-lite", arrayTemplate, Path.Combine(root, "array-data"), null);
            Assert(File.Exists(arrayResult.InstalledPath), "GGUF chat-template string arrays are accepted");

            string wrongQuantization = Path.Combine(root, "wrong-quantization.gguf");
            WriteFakeGguf(wrongQuantization, 1024, "qwen3", true, 17);
            rejected = false;
            try { importer.ImportForTest("orbis-lite", wrongQuantization, dataRoot, null); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "Qwen3 assistant rejects a GGUF whose general.file_type is not Q4_K_M");

            string deeplyNested = Path.Combine(root, "deeply-nested-array.gguf");
            WriteFakeGgufWithNestedArray(deeplyNested, "qwen3", 18);
            rejected = false;
            try { importer.ImportForTest("orbis-lite", deeplyNested, Path.Combine(root, "nested-array-data"), null); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "deeply nested unknown GGUF arrays are rejected without recursive stack exhaustion");

            string noTemplate = Path.Combine(root, "no-template.gguf");
            WriteFakeGguf(noTemplate, 1024, "qwen3", false);
            rejected = false;
            try { importer.ImportForTest("orbis-lite", noTemplate, dataRoot, null); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "model without GGUF chat template is rejected");

            byte[] original = File.ReadAllBytes(result.InstalledPath);
            WriteFakeGguf(source, 2048, "qwen3", true);
            rejected = false;
            try
            {
                importer.ImportForTest("orbis-lite", source, dataRoot, null);
            }
            catch (IOException) { rejected = true; }
            Assert(rejected, "a verified installed model cannot be silently overwritten");
            Assert(ByteArraysEqual(original, File.ReadAllBytes(result.InstalledPath)),
                "a rejected replacement leaves the previous verified model intact");

            // Simulate leftovers from an interrupted import/backup cleanup.
            // Removal must clear recovery sources before deleting the live pair.
            string modelBackup = result.InstalledPath + ".bak";
            string metadataBackup = result.InstalledPath + ".orbisai.bak";
            string staging = result.InstalledPath + ".importing";
            string metadataStaging = result.InstalledPath + ".orbisai.tmp";
            File.Copy(result.InstalledPath, modelBackup, true);
            File.WriteAllText(metadataBackup, "stale sidecar backup", new UTF8Encoding(false));
            File.WriteAllBytes(staging, new byte[] { 1, 2, 3 });
            File.WriteAllText(metadataStaging, "unfinished sidecar", new UTF8Encoding(false));

            Assert(ModelImportService.RemoveInstalledModel("orbis-lite", dataRoot),
                "remove helper removes the model and all import transaction artifacts");
            Assert(!File.Exists(result.InstalledPath) &&
                !File.Exists(result.InstalledPath + ".orbisai") &&
                !File.Exists(modelBackup) && !File.Exists(metadataBackup) &&
                !File.Exists(staging) && !File.Exists(metadataStaging),
                "removed model cannot be restored by stale import recovery files");
            Assert(!ModelImportService.IsInstalledForTest("orbis-lite", dataRoot, out verifiedPath),
                "removed model is no longer reported as installed");

            // If archiving the old sidecar fails after the old model was moved
            // to backup, rollback must preserve that original sidecar unchanged.
            string rollbackRoot = Path.Combine(root, "sidecar-backup-failure");
            string rollbackPath = Path.Combine(rollbackRoot, ModelCatalog.Find("orbis-lite").RelativeInstallPath);
            Directory.CreateDirectory(Path.GetDirectoryName(rollbackPath));
            byte[] previousModel = new byte[] { 1, 2, 3, 4 };
            File.WriteAllBytes(rollbackPath, previousModel);
            string rollbackMetadata = rollbackPath + ".orbisai";
            const string previousMetadata = "previous-sidecar-must-survive";
            File.WriteAllText(rollbackMetadata, previousMetadata, new UTF8Encoding(false));
            Directory.CreateDirectory(rollbackMetadata + ".bak");
            rejected = false;
            try { importer.ImportForTest("orbis-lite", source, rollbackRoot, null); }
            catch (IOException) { rejected = true; }
            Assert(rejected, "model import reports a failed sidecar backup operation");
            Assert(ByteArraysEqual(previousModel, File.ReadAllBytes(rollbackPath)),
                "failed sidecar backup preserves the previous model file");
            Assert(File.ReadAllText(rollbackMetadata) == previousMetadata,
                "failed sidecar backup preserves the original sidecar rather than deleting it");

            string bad = Path.Combine(root, "bad.gguf");
            File.WriteAllBytes(bad, new byte[64]);
            rejected = false;
            try { importer.ImportForTest("orbis-nano", bad, dataRoot, null); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "non-GGUF file is rejected");

            rejected = false;
            try { importer.ImportForTest("unknown", source, dataRoot, null); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "unknown model identifiers are rejected");

            rejected = false;
            try
            {
                ModelImportService lowSpace = new ModelImportService(delegate { return 1; });
                lowSpace.ImportForTest("orbis-lite", source, dataRoot, null);
            }
            catch (IOException) { rejected = true; }
            Assert(rejected, "insufficient free space is rejected before copy");

            Console.WriteLine("Model import tests passed (" + _assertions + " assertions).");
        }

        private static void WriteFakeGguf(string path, int payloadBytes,
            string architecture, bool includeChatTemplate, uint fileType = 15)
        {
            using (FileStream stream = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(new byte[] { (byte)'G', (byte)'G', (byte)'U', (byte)'F' });
                writer.Write((uint)3);
                writer.Write((ulong)1);
                writer.Write((ulong)(includeChatTemplate ? 3 : 2));
                WriteGgufString(writer, "general.architecture");
                writer.Write((uint)8);
                WriteGgufString(writer, architecture);
                WriteGgufString(writer, "general.file_type");
                writer.Write((uint)4);
                writer.Write(fileType);
                if (includeChatTemplate)
                {
                    WriteGgufString(writer, "tokenizer.chat_template");
                    writer.Write((uint)8);
                    WriteGgufString(writer, "chatml");
                }
                writer.Write(new byte[payloadBytes]);
                long remaining = 16L * 1024L * 1024L - stream.Length;
                if (remaining > 0)
                    writer.Write(new byte[checked((int)remaining)]);
            }
        }

        private static void WriteFakeGgufWithNestedArray(string path, string architecture, int nestingDepth)
        {
            using (FileStream stream = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(new byte[] { (byte)'G', (byte)'G', (byte)'U', (byte)'F' });
                writer.Write((uint)3);
                writer.Write((ulong)1);
                writer.Write((ulong)4);
                WriteGgufString(writer, "general.architecture");
                writer.Write((uint)8);
                WriteGgufString(writer, architecture);
                WriteGgufString(writer, "general.file_type");
                writer.Write((uint)4);
                writer.Write((uint)15);

                WriteGgufString(writer, "untrusted.nested_metadata");
                writer.Write((uint)9);
                for (int depth = 0; depth < nestingDepth; depth++)
                {
                    writer.Write((uint)9);
                    writer.Write((ulong)1);
                }
                writer.Write((uint)0);
                writer.Write((ulong)1);
                writer.Write((byte)0);

                WriteGgufString(writer, "tokenizer.chat_template");
                writer.Write((uint)8);
                WriteGgufString(writer, "chatml");
                long remaining = 16L * 1024L * 1024L - stream.Length;
                if (remaining > 0)
                    writer.Write(new byte[checked((int)remaining)]);
            }
        }

        private static void WriteFakeGgufWithTemplateArray(string path, string architecture)
        {
            using (FileStream stream = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(new byte[] { (byte)'G', (byte)'G', (byte)'U', (byte)'F' });
                writer.Write((uint)3);
                writer.Write((ulong)1);
                writer.Write((ulong)3);
                WriteGgufString(writer, "general.architecture");
                writer.Write((uint)8);
                WriteGgufString(writer, architecture);
                WriteGgufString(writer, "general.file_type");
                writer.Write((uint)4);
                writer.Write((uint)15);
                WriteGgufString(writer, "tokenizer.chat_template");
                writer.Write((uint)9);
                writer.Write((uint)8);
                writer.Write((ulong)2);
                WriteGgufString(writer, "{% for message in messages %}{{ message.content }}{% endfor %}");
                WriteGgufString(writer, "{{ bos_token }}{{ messages[0].content }}");
                long remaining = 16L * 1024L * 1024L - stream.Length;
                if (remaining > 0)
                    writer.Write(new byte[checked((int)remaining)]);
            }
        }

        private static void WriteGgufString(BinaryWriter writer, string value)
        {
            byte[] bytes = new UTF8Encoding(false, true).GetBytes(value);
            writer.Write((ulong)bytes.Length);
            writer.Write(bytes);
        }

        private static bool ByteArraysEqual(byte[] left, byte[] right)
        {
            if (left.Length != right.Length)
                return false;
            for (int i = 0; i < left.Length; i++)
                if (left[i] != right[i])
                    return false;
            return true;
        }
    }
}
