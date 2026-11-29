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
            ModelImportService importer = new ModelImportService(delegate { return 1024L * 1024L * 1024L; });

            bool rejected = false;
            try { importer.Import("orbis-lite", source, dataRoot, new string('0', 64)); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "incorrect expected SHA-256 is rejected before installation");

            ModelImportResult result = importer.Import("orbis-lite", source, dataRoot, null);
            Assert(result.ModelId == "orbis-lite", "import result identifies the selected model");
            Assert(File.Exists(result.InstalledPath), "imported GGUF is promoted to the model path");
            string verifiedPath;
            Assert(ModelImportService.IsInstalled("orbis-lite", dataRoot, out verifiedPath),
                "installed model checksum and sidecar verify");
            Assert(verifiedPath == result.InstalledPath, "installed path is stable");

            rejected = false;
            try { importer.Import("orbis-nano", source, dataRoot, null); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "GGUF architecture cannot be imported into the wrong assistant slot");

            string noTemplate = Path.Combine(root, "no-template.gguf");
            WriteFakeGguf(noTemplate, 1024, "qwen3", false);
            rejected = false;
            try { importer.Import("orbis-lite", noTemplate, dataRoot, null); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "model without GGUF chat template is rejected");

            byte[] original = File.ReadAllBytes(result.InstalledPath);
            WriteFakeGguf(source, 2048, "qwen3", true);
            rejected = false;
            try
            {
                importer.Import("orbis-lite", source, dataRoot, null);
            }
            catch (IOException) { rejected = true; }
            Assert(rejected, "a verified installed model cannot be silently overwritten");
            Assert(ByteArraysEqual(original, File.ReadAllBytes(result.InstalledPath)),
                "a rejected replacement leaves the previous verified model intact");
            Assert(ModelImportService.RemoveInstalledModel("orbis-lite", dataRoot),
                "remove helper removes a model and its verification sidecar");
            Assert(!ModelImportService.IsInstalled("orbis-lite", dataRoot, out verifiedPath),
                "removed model is no longer reported as installed");

            string bad = Path.Combine(root, "bad.gguf");
            File.WriteAllBytes(bad, new byte[64]);
            rejected = false;
            try { importer.Import("orbis-nano", bad, dataRoot, null); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "non-GGUF file is rejected");

            rejected = false;
            try { importer.Import("unknown", source, dataRoot, null); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "unknown model identifiers are rejected");

            rejected = false;
            try
            {
                ModelImportService lowSpace = new ModelImportService(delegate { return 1; });
                lowSpace.Import("orbis-lite", source, dataRoot, null);
            }
            catch (IOException) { rejected = true; }
            Assert(rejected, "insufficient free space is rejected before copy");

            Console.WriteLine("Model import tests passed (" + _assertions + " assertions).");
        }

        private static void WriteFakeGguf(string path, int payloadBytes,
            string architecture, bool includeChatTemplate)
        {
            using (FileStream stream = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(new byte[] { (byte)'G', (byte)'G', (byte)'U', (byte)'F' });
                writer.Write((uint)3);
                writer.Write((ulong)1);
                writer.Write((ulong)(includeChatTemplate ? 2 : 1));
                WriteGgufString(writer, "general.architecture");
                writer.Write((uint)8);
                WriteGgufString(writer, architecture);
                if (includeChatTemplate)
                {
                    WriteGgufString(writer, "tokenizer.chat_template");
                    writer.Write((uint)8);
                    WriteGgufString(writer, "chatml");
                }
                writer.Write(new byte[payloadBytes]);
                while (stream.Length < 16L * 1024L * 1024L)
                    writer.Write((byte)0);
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
