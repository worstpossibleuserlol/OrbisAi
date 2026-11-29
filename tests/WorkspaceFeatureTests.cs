using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using OrbisAI.UI;

namespace OrbisAI.Storage.Tests
{
    internal static class WorkspaceFeatureTests
    {
        private static int _assertions;

        private static void Assert(bool condition, string message)
        {
            _assertions++;
            if (!condition) throw new InvalidOperationException("Workspace features: " + message);
        }

        public static void Run(string root)
        {
            Directory.CreateDirectory(root);
            RunContextTests();
            RunMarkdownTests();
            RunMetadataTests(Path.Combine(root, "metadata"));
            RunPromptTests(Path.Combine(root, "prompts"));
            RunDraftTests(Path.Combine(root, "drafts"));
            RunBenchmarkTests(Path.Combine(root, "benchmarks"));
            Console.WriteLine("Workspace feature tests passed (" + _assertions + " assertions).");
        }

        private static void RunContextTests()
        {
            List<StoredMessage> messages = new List<StoredMessage>
            {
                new StoredMessage { Role = StoredMessageRole.User, Text = "Earlier question" },
                new StoredMessage { Role = StoredMessageRole.Assistant, Text = "Earlier answer" },
                new StoredMessage { Role = StoredMessageRole.User, Text = "Recent question" },
                new StoredMessage { Role = StoredMessageRole.Assistant, Text = new string('z', 2000) }
            };
            string error;
            IList<InferenceMessage> result = ConversationContextBuilder.Build(
                messages, "Current question", 512, "You are a test assistant.", out error);
            Assert(result != null && error == null, "context builder returns a valid chat");
            Assert(result[0].Role == "system" && result[result.Count - 1].Content == "Current question",
                "system and current user prompt retain their required positions");
            Assert(result.Count <= 128, "native message limit is respected");
            Assert(result[result.Count - 2].Content.Length > 0,
                "a recent overlong turn is clipped instead of discarding all context");
            Assert(ConversationContextBuilder.Build(messages, new string('x', 3000), 512,
                "system", out error) == null && error != null, "oversized prompt is rejected");

            List<StoredMessage> many = new List<StoredMessage>();
            for (int i = 0; i < 200; i++)
                many.Add(new StoredMessage { Role = i % 2 == 0 ? StoredMessageRole.User : StoredMessageRole.Assistant, Text = "turn " + i });
            result = ConversationContextBuilder.Build(many, "latest", 4096, "system", out error);
            Assert(result.Count <= 128 && result[result.Count - 1].Content == "latest",
                "context builder bounds message count while retaining latest prompt");
        }

        private static void RunMarkdownTests()
        {
            string formatted = MarkdownDisplayFormatter.Format("# Heading" + Environment.NewLine +
                "- item" + Environment.NewLine + "> note" + Environment.NewLine +
                "```cs" + Environment.NewLine + "int x = 1;" + Environment.NewLine + "```");
            Assert(formatted.Contains("◆ Heading"), "Markdown heading becomes a clear TV label");
            Assert(formatted.Contains("• item"), "Markdown bullet gets a readable marker");
            Assert(formatted.Contains("│ note"), "Markdown quote gets a readable marker");
            Assert(formatted.Contains("  │ int x = 1;"), "fenced code is visually separated and indented");
        }

        private static void RunMetadataTests(string directory)
        {
            WorkspaceMetadataStore store = new WorkspaceMetadataStore(directory);
            store.SetPinned(12, true);
            store.SetFolder(12, "Research");
            ConversationWorkspaceMetadata value = store.Get(12);
            Assert(value.Pinned && value.Folder == "Research", "pin and folder metadata are set");
            store = new WorkspaceMetadataStore(directory);
            value = store.Get(12);
            Assert(value.Pinned && value.Folder == "Research", "pin and folder metadata persist after reopening");
            string metadataPath = Path.Combine(directory, "conversation-meta.dat");
            File.Move(metadataPath, metadataPath + ".bak");
            store = new WorkspaceMetadataStore(directory);
            value = store.Get(12);
            Assert(value.Pinned && value.Folder == "Research" && !File.Exists(metadataPath + ".bak"),
                "metadata store recovers a previous complete backup after an interrupted replacement");
            store.SetPinned(12, false);
            Assert(!store.Get(12).Pinned, "pin state can be toggled off");
            bool rejected = false;
            try { store.SetFolder(12, new string('a', 41)); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "oversized folder names are rejected");
            store.Remove(12);
            Assert(store.Get(12).Folder == string.Empty && !store.Get(12).Pinned,
                "removing metadata clears a conversation entry");
        }

        private static void RunPromptTests(string directory)
        {
            PromptLibraryStore store = new PromptLibraryStore(directory);
            IList<PromptPreset> presets = store.List();
            Assert(presets.Count >= 5, "built-in assistant presets are available");
            Assert(presets[2].Name == "Patient Tutor", "tutor preset is present");
            PromptPreset saved = store.Save("My helper", "You are a custom helper.", "Explain this: ");
            Assert(!saved.BuiltIn && saved.Name == "My helper", "custom prompt preset can be saved");
            store = new PromptLibraryStore(directory);
            presets = store.List();
            Assert(presets.Count == 6, "custom prompt preset persists");
            Assert(presets[5].SystemPrompt == "You are a custom helper.", "custom assistant instructions persist");
            Assert(store.Delete(saved.Id), "custom preset can be deleted");
            Assert(!store.Delete("balanced"), "built-in presets cannot be deleted");
        }

        private static void RunDraftTests(string directory)
        {
            DraftStore store = new DraftStore(directory);
            store.Save(77, "unfinished prompt");
            DraftSnapshot value = new DraftStore(directory).Load(77);
            Assert(value != null && value.ConversationId == 77 && value.Text == "unfinished prompt",
                "composer draft survives reopening the store");
            string draftPath = Path.Combine(directory, "composer-draft-77.dat");
            File.Move(draftPath, draftPath + ".bak");
            value = new DraftStore(directory).Load(77);
            Assert(value != null && value.Text == "unfinished prompt" && !File.Exists(draftPath + ".bak"),
                "draft store restores its backup after an interrupted replacement");
            store.Save(88, "another conversation draft");
            Assert(store.Load(77).Text == "unfinished prompt" &&
                store.Load(88).Text == "another conversation draft",
                "drafts remain isolated per conversation");
            store.Save(77, string.Empty);
            Assert(store.Load(77) == null && store.Load(88) != null,
                "clearing one conversation draft preserves another conversation draft");
            bool rejected = false;
            try { store.Save(77, new string('x', 17000)); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "oversized drafts are rejected");
        }

        private static void RunBenchmarkTests(string directory)
        {
            BenchmarkHistoryStore store = new BenchmarkHistoryStore(directory);
            store.Add(new BenchmarkRunRecord
            {
                ModelId = "orbis-nano", ElapsedMilliseconds = 2000,
                GeneratedTokens = 100, ResponseCharacters = 420,
                ResponseText = "First model sample output"
            });
            Assert(Math.Abs(store.List()[0].TokensPerSecond - 50.0) < 0.0001,
                "benchmark token throughput is calculated from generated token count");
            store = new BenchmarkHistoryStore(directory);
            IList<BenchmarkRunRecord> values = store.List();
            Assert(values.Count == 1 && values[0].ModelId == "orbis-nano",
                "benchmark results persist across restarts");
            Assert(values[0].ResponseCharacters == 420, "benchmark response length persists");
            Assert(values[0].ResponseText == "First model sample output",
                "benchmark response sample persists for manual quality review");
            store.Add(new BenchmarkRunRecord
            {
                ModelId = "orbis-lite", ElapsedMilliseconds = 4000,
                GeneratedTokens = 100, ResponseCharacters = 510,
                ResponseText = "Second model sample output"
            });
            Assert(store.List().Count == 2, "results from different bundled models can be compared");

            string legacyDirectory = Path.Combine(directory, "legacy-v1");
            Directory.CreateDirectory(legacyDirectory);
            string legacyModelId = Convert.ToBase64String(Encoding.UTF8.GetBytes("orbis-nano"));
            File.WriteAllText(Path.Combine(legacyDirectory, "benchmark-history.dat"),
                "ORBIBENCH1\n" + legacyModelId + "\t1000\t50\t200\n",
                new UTF8Encoding(false));
            BenchmarkHistoryStore migrated = new BenchmarkHistoryStore(legacyDirectory);
            Assert(migrated.List().Count == 1 && migrated.List()[0].ResponseText == string.Empty,
                "legacy benchmark records migrate without response sample data");
            migrated.Add(new BenchmarkRunRecord
            {
                ModelId = "orbis-nano", ElapsedMilliseconds = 1000,
                GeneratedTokens = 50, ResponseCharacters = 200, ResponseText = "migrated output"
            });
            Assert(File.ReadAllText(Path.Combine(legacyDirectory, "benchmark-history.dat"))
                .StartsWith("ORBIBENCH2", StringComparison.Ordinal),
                "adding a record rewrites legacy benchmark history in the current format");
        }
    }
}