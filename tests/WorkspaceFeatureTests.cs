using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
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
            RunUiTextLayoutTests();
            RunHistorySelectionTests();
            RunRuntimeSettingsTests();
            RunStreamingUtf8DecoderTests();
            RunConversationSaveStatusTests();
            RunNativeResponseTextTests();
            RunInferenceReadinessTests();
            RunMarkdownTests();
            RunMetadataTests(Path.Combine(root, "metadata"));
            RunPromptTests(Path.Combine(root, "prompts"));
            RunActiveAssistantTests(Path.Combine(root, "active-assistant"));
            RunDraftTests(Path.Combine(root, "drafts"));
            RunBenchmarkTests(Path.Combine(root, "benchmarks"));
            Console.WriteLine("Workspace feature tests passed (" + _assertions + " assertions).");
        }

        private static void RunInferenceReadinessTests()
        {
            InferenceReadinessState readiness = new InferenceReadinessState();
            Assert(!readiness.IsReady, "a new readiness snapshot starts false");
            readiness.Set(true);
            Assert(readiness.IsReady, "a successfully loaded model is published as ready");

            Thread writer = new Thread(delegate()
            {
                for (int index = 0; index < 10000; index++)
                    readiness.Set((index & 1) == 0);
            });
            Thread reader = new Thread(delegate()
            {
                for (int index = 0; index < 10000; index++)
                {
                    // Reads must remain independent from the native generation lock.
                    if (readiness.IsReady)
                        Thread.SpinWait(1);
                }
            });
            writer.Start();
            reader.Start();
            writer.Join();
            reader.Join();
            readiness.Set(false);
            Assert(!readiness.IsReady, "unloading a model publishes not-ready after concurrent reads");
        }

        private static void RunUiTextLayoutTests()
        {
            string ascii = UiTextLayout.WrapText("alpha beta gamma delta", 10);
            foreach (string line in ascii.Split('\n'))
                Assert(UiTextLayout.GetDisplayWidth(line) <= 10,
                    "ASCII wrapped lines stay within the configured display width");
            Assert(ascii.Replace("\n", string.Empty) == "alpha beta gamma delta",
                "ASCII wrapping preserves words and order");

            string cjk = new string('\u754C', 9);
            string cjkWrapped = UiTextLayout.WrapText(cjk, 6);
            foreach (string line in cjkWrapped.Split('\n'))
                Assert(UiTextLayout.GetDisplayWidth(line) <= 6,
                    "wide CJK characters wrap by display cells");
            Assert(cjkWrapped.Replace("\n", string.Empty) == cjk,
                "CJK wrapping preserves every character");

            string emoji = "A😀B😀C";
            string emojiWrapped = UiTextLayout.WrapText(emoji, 2);
            Assert(emojiWrapped.Replace("\n", string.Empty) == emoji,
                "emoji wrapping preserves complete surrogate pairs");
            Assert(!emojiWrapped.Contains("\uD83D\n\uDE00"),
                "emoji wrapping never splits a surrogate pair");

            string combined = "e\u0301cole";
            string combinedWrapped = UiTextLayout.WrapText(combined, 2);
            Assert(combinedWrapped.Replace("\n", string.Empty) == combined,
                "combining sequences survive wrapping intact");

            string formattedCode = "  if  (ready) {\n\treturn  1;\n}";
            string wrappedCode = UiTextLayout.WrapText(formattedCode, 24);
            Assert(wrappedCode.Contains("  if  (ready) {"),
                "wrapping preserves leading indentation and repeated spaces");
            Assert(wrappedCode.Contains("    return  1;"),
                "tabs expand to stable four-column code indentation");

            string shortened = UiTextLayout.Truncate("界界界界", 5);
            Assert(shortened == "界界…",
                "wide text truncation reserves display space for the ellipsis");
            Assert(UiTextLayout.GetDisplayWidth(shortened) <= 5,
                "truncated text respects its display-cell limit");
        }

        private static void RunHistorySelectionTests()
        {
            List<StoredConversation> conversations = new List<StoredConversation>
            {
                new StoredConversation { Id = 11 },
                new StoredConversation { Id = 22 },
                new StoredConversation { Id = 33 },
                new StoredConversation { Id = 44 }
            };
            Assert(ConversationHistorySelection.PreserveVisibleSelection(22, conversations, 0, 2) == 22,
                "history selection is preserved on the first page");
            Assert(ConversationHistorySelection.PreserveVisibleSelection(33, conversations, 2, 2) == 33,
                "history selection is preserved on later pages");
            Assert(ConversationHistorySelection.PreserveVisibleSelection(22, conversations, 2, 2) == 0,
                "history selection is cleared when it is outside the visible page");
        }

        private static void RunRuntimeSettingsTests()
        {
            RuntimeInferenceSettings active = RuntimeInferenceSettings.Defaults();
            Assert(active.HasSameValues(active.Copy()),
                "copied runtime settings are recognized as identical");

            RuntimeInferenceSettings pending = active.Copy();
            pending.ContextTokens += 128;
            Assert(!active.HasSameValues(pending),
                "a changed context length requires a model reload");

            pending = active.Copy();
            pending.ModelLibraryRoot = "/different/model/root";
            Assert(!active.HasSameValues(pending),
                "a changed model library root requires a model reload");

            pending = active.Copy();
            pending.Temperature += 0.1f;
            Assert(!active.HasSameValues(pending),
                "changed sampling parameters require a model reload");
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

            const string formattedPrompt = "\n    int answer = 42;\n        return answer;\n";
            result = ConversationContextBuilder.Build(null, formattedPrompt, 512, "system", out error);
            Assert(result != null && result[result.Count - 1].Content == formattedPrompt,
                "chat context preserves leading indentation and trailing line breaks");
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

            string cjkPrompt = new string('\u754C', 700);
            Assert(ConversationContextBuilder.Build(null, cjkPrompt, 512, "system", out error) == null,
                "UTF-8-aware context budgeting rejects oversized CJK prompts before native tokenization");
            Assert(ConversationContextBuilder.Build(null, new string('a', 600), 512,
                "system", out error) == null,
                "single-byte tokenizer fallback prompts cannot exceed the configured context");

            List<StoredMessage> unicodeHistory = new List<StoredMessage>
            {
                new StoredMessage { Role = StoredMessageRole.Assistant, Text = new string('x', 1800) + "😀" }
            };
            result = ConversationContextBuilder.Build(unicodeHistory, "next", 512, "system", out error);
            string clipped = result[1].Content;
            Assert(clipped.Length > 0 && !char.IsLowSurrogate(clipped[0]),
                "context clipping never begins with a detached low surrogate");
            Assert(clipped.Length >= 2 && char.IsHighSurrogate(clipped[clipped.Length - 2]) &&
                char.IsLowSurrogate(clipped[clipped.Length - 1]),
                "context clipping preserves the complete final emoji code point");
        }

        private static void RunStreamingUtf8DecoderTests()
        {
            string expected = new string('x', 8192) + " streamed 😀 text";
            byte[] payload = Encoding.UTF8.GetBytes(expected);
            StreamingUtf8Decoder decoder = new StreamingUtf8Decoder();
            string actual = decoder.Decode(payload, false) + decoder.Decode(new byte[0], true);
            Assert(actual == expected, "stream decoder accepts valid chunks larger than 1024 characters");

            byte[] splitEmoji = Encoding.UTF8.GetBytes("A😀B");
            decoder = new StreamingUtf8Decoder();
            string split = decoder.Decode(new byte[] { splitEmoji[0], splitEmoji[1] }, false) +
                decoder.Decode(new byte[] { splitEmoji[2] }, false) +
                decoder.Decode(new byte[] { splitEmoji[3], splitEmoji[4], splitEmoji[5] }, true);
            Assert(split == "A😀B", "stream decoder preserves UTF-8 characters split across native callbacks");

            bool rejected = false;
            try { new StreamingUtf8Decoder().Decode(new byte[] { 0xFF }, true); }
            catch (DecoderFallbackException) { rejected = true; }
            Assert(rejected, "stream decoder rejects malformed UTF-8 instead of silently corrupting output");
        }

        private static void RunConversationSaveStatusTests()
        {
            Assert(ConversationSaveStatus.Format("Ready", null) == "Ready",
                "normal chat status is unchanged without a transcript save error");
            Assert(ConversationSaveStatus.Format("Thinking…", "Autosave failed: disk full") ==
                "Thinking… · conversation changes not saved",
                "active generation visibly warns when transcript persistence has failed");
            Assert(ConversationSaveStatus.Format("Ready", "Prompt Library save failed") == "Ready",
                "unrelated workspace warnings do not masquerade as transcript save failures");
            Assert(ConversationSaveStatus.Format(null, "Autosave failed: disk full") ==
                " · conversation changes not saved",
                "save warning formatting is null-safe");
        }

        private static void RunNativeResponseTextTests()
        {
            const string formattedResponse = "\n    if (ready)\n        return 42;\n";
            Assert(InferenceResponseText.Preserve(formattedResponse) == formattedResponse,
                "native response preservation retains whitespace formatting");
            Assert(!InferenceResponseText.HasContent(" \r\n\t"),
                "whitespace-only native output is rejected as empty");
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
            rejected = false;
            try { store.SetFolder(12, "\uD800"); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "invalid UTF-16 folder names are rejected before UTF-8 persistence");
            rejected = false;
            try { store.SetFolder(12, "bad" + '\0' + "folder"); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "embedded NUL in folder names is rejected");

            string malformedDirectory = Path.Combine(directory, "malformed");
            Directory.CreateDirectory(malformedDirectory);
            string encodedFolder = Convert.ToBase64String(Encoding.UTF8.GetBytes("Duplicate"));
            File.WriteAllText(Path.Combine(malformedDirectory, "conversation-meta.dat"),
                "ORBIMETA1\n44\t1\t" + encodedFolder + "\n44\t0\t" + encodedFolder + "\n",
                new UTF8Encoding(false));
            rejected = false;
            try { new WorkspaceMetadataStore(malformedDirectory); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "duplicate conversation metadata identifiers are rejected");

            string invalidUtf8Directory = Path.Combine(directory, "invalid-utf8");
            Directory.CreateDirectory(invalidUtf8Directory);
            File.WriteAllText(Path.Combine(invalidUtf8Directory, "conversation-meta.dat"),
                "ORBIMETA1\n45\t1\t/w==\n", new UTF8Encoding(false));
            rejected = false;
            try { new WorkspaceMetadataStore(invalidUtf8Directory); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "invalid UTF-8 metadata payloads are rejected");

            string failureDirectory = Path.Combine(directory, "write-failure");
            WorkspaceMetadataStore failureStore = new WorkspaceMetadataStore(failureDirectory);
            failureStore.SetPinned(99, true);
            Directory.CreateDirectory(Path.Combine(failureDirectory, "conversation-meta.dat.tmp"));
            bool writeFailed = false;
            try { failureStore.SetPinned(99, false); }
            catch (Exception) { writeFailed = true; }
            Assert(writeFailed && failureStore.Get(99).Pinned,
                "failed metadata writes roll back the in-memory pin state");

            string retryDirectory = Path.Combine(directory, "retry-write");
            WorkspaceMetadataStore retryStore = new WorkspaceMetadataStore(retryDirectory);
            retryStore.SetPinned(101, true);
            string retryPath = Path.Combine(retryDirectory, "conversation-meta.dat");
            string retryBackup = retryPath + ".bak";
            File.Move(retryPath, retryBackup);
            Directory.CreateDirectory(retryPath);
            bool retryFailed = false;
            try { retryStore.SetPinned(101, false); }
            catch (Exception) { retryFailed = true; }
            Assert(retryFailed && File.Exists(retryBackup) && retryStore.Get(101).Pinned,
                "a failed metadata retry preserves the committed backup and in-memory value");
            Directory.Delete(retryPath);
            Assert(new WorkspaceMetadataStore(retryDirectory).Get(101).Pinned,
                "workspace metadata retry recovery restores the previous committed value");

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
            const string formattedTemplate = "\n    int answer = 42;\n        return answer;\n";
            PromptPreset saved = store.Save("My helper", "You are a custom helper.", formattedTemplate);
            Assert(!saved.BuiltIn && saved.Name == "My helper", "custom prompt preset can be saved");
            Assert(saved.PromptTemplate == formattedTemplate,
                "prompt library preserves leading indentation and surrounding line breaks");
            store = new PromptLibraryStore(directory);
            presets = store.List();
            Assert(presets.Count == 6, "custom prompt preset persists");
            Assert(presets[5].SystemPrompt == "You are a custom helper.", "custom assistant instructions persist");
            Assert(presets[5].PromptTemplate == formattedTemplate,
                "formatted prompt templates survive a library reload");
            Assert(store.Delete(saved.Id), "custom preset can be deleted");
            Assert(!store.Delete("balanced"), "built-in presets cannot be deleted");
            bool invalidUnicodeRejected = false;
            try { store.Save("\uD800", "System prompt", string.Empty); }
            catch (InvalidDataException) { invalidUnicodeRejected = true; }
            Assert(invalidUnicodeRejected, "invalid UTF-16 prompt preset names are rejected");
            invalidUnicodeRejected = false;
            try { store.Save("NUL prompt", "system" + '\0' + "prompt", string.Empty); }
            catch (InvalidDataException) { invalidUnicodeRejected = true; }
            Assert(invalidUnicodeRejected, "embedded NUL in assistant instructions is rejected");

            string failureDirectory = Path.Combine(directory, "write-failure");
            PromptLibraryStore failureStore = new PromptLibraryStore(failureDirectory);
            Directory.CreateDirectory(Path.Combine(failureDirectory, "prompt-library.dat.tmp"));
            bool writeFailed = false;
            try { failureStore.Save("Not persisted", "System prompt", string.Empty); }
            catch (Exception) { writeFailed = true; }
            Assert(writeFailed && failureStore.List().Count == 5,
                "failed prompt saves roll back unsaved in-memory presets");

            string retryDirectory = Path.Combine(directory, "retry-write");
            PromptLibraryStore retryStore = new PromptLibraryStore(retryDirectory);
            retryStore.Save("Committed preset", "Original instructions.", string.Empty);
            string retryPath = Path.Combine(retryDirectory, "prompt-library.dat");
            string retryBackup = retryPath + ".bak";
            File.Move(retryPath, retryBackup);
            Directory.CreateDirectory(retryPath);
            bool retryFailed = false;
            try { retryStore.Save("Uncommitted preset", "New instructions.", string.Empty); }
            catch (Exception) { retryFailed = true; }
            Assert(retryFailed && File.Exists(retryBackup) && retryStore.List().Count == 6,
                "a failed prompt-library retry preserves the committed backup and rolls back its new preset");
            Directory.Delete(retryPath);
            IList<PromptPreset> recoveredPrompts = new PromptLibraryStore(retryDirectory).List();
            Assert(recoveredPrompts.Count == 6 && recoveredPrompts[5].Name == "Committed preset",
                "prompt-library retry recovery restores the previous committed preset");

            string sizeDirectory = Path.Combine(directory, "size-limit");
            PromptLibraryStore sizeStore = new PromptLibraryStore(sizeDirectory);
            int savedLargePresets = 0;
            bool sizeRejected = false;
            for (int i = 0; i < 40; i++)
            {
                try
                {
                    sizeStore.Save("Large " + i, new string('s', 2048), new string('p', 4096));
                    savedLargePresets++;
                }
                catch (InvalidDataException)
                {
                    sizeRejected = true;
                    break;
                }
            }
            Assert(sizeRejected && savedLargePresets > 0,
                "prompt library refuses records that would exceed its on-disk size limit");
            PromptLibraryStore reopenedSizeStore = new PromptLibraryStore(sizeDirectory);
            Assert(reopenedSizeStore.List().Count == 5 + savedLargePresets,
                "prompt library remains readable after rejecting an oversized addition");

            string duplicateDirectory = Path.Combine(directory, "duplicate-id");
            Directory.CreateDirectory(duplicateDirectory);
            string id = "0123456789abcdef0123456789abcdef";
            Func<string, string> encode = delegate(string value)
            {
                return Convert.ToBase64String(Encoding.UTF8.GetBytes(value));
            };
            string record = encode(id) + "\t" + encode("Duplicate") + "\t" +
                encode("System prompt") + "\t" + encode(string.Empty);
            File.WriteAllText(Path.Combine(duplicateDirectory, "prompt-library.dat"),
                "ORBIPROMPT1\n" + record + "\n" + record + "\n", new UTF8Encoding(false));
            bool duplicateRejected = false;
            try { new PromptLibraryStore(duplicateDirectory); }
            catch (InvalidDataException) { duplicateRejected = true; }
            Assert(duplicateRejected, "duplicate prompt preset identifiers are rejected");
        }

        private static void RunActiveAssistantTests(string directory)
        {
            ActiveAssistantStore store = new ActiveAssistantStore(directory);
            Assert(store.Load() == "balanced",
                "active assistant defaults to Balanced Assistant when no preference exists");

            store.Save("code-reviewer");
            Assert(new ActiveAssistantStore(directory).Load() == "code-reviewer",
                "selected built-in assistant persists after reopening the store");

            store.Save("0123456789abcdef0123456789abcdef");
            string path = Path.Combine(directory, "active-assistant.dat");
            File.Move(path, path + ".bak");
            store = new ActiveAssistantStore(directory);
            Assert(store.Load() == "0123456789abcdef0123456789abcdef",
                "active assistant preference restores the most recent committed backup");

            string retryDirectory = Path.Combine(directory, "retry-write");
            ActiveAssistantStore retryStore = new ActiveAssistantStore(retryDirectory);
            retryStore.Save("code-reviewer");
            string retryPath = Path.Combine(retryDirectory, "active-assistant.dat");
            string retryBackup = retryPath + ".bak";
            File.Move(retryPath, retryBackup);
            Directory.CreateDirectory(retryPath);
            bool retryFailed = false;
            try { retryStore.Save("balanced"); }
            catch (Exception) { retryFailed = true; }
            Assert(retryFailed && File.Exists(retryBackup),
                "a failed active-assistant retry preserves the only committed preference backup");
            Directory.Delete(retryPath);
            Assert(new ActiveAssistantStore(retryDirectory).Load() == "code-reviewer",
                "active-assistant retry recovery restores the previously committed preset");

            bool rejected = false;
            try { store.Save("../invalid"); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "active assistant identifiers reject path traversal");

            string malformedDirectory = Path.Combine(directory, "malformed");
            Directory.CreateDirectory(malformedDirectory);
            File.WriteAllText(Path.Combine(malformedDirectory, "active-assistant.dat"),
                "ORBIACTIVE1\n../../outside\n", new UTF8Encoding(false));
            rejected = false;
            try { new ActiveAssistantStore(malformedDirectory).Load(); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "malformed active assistant preferences are rejected");
        }

        private static void RunDraftTests(string directory)
        {
            DraftStore store = new DraftStore(directory);
            store.Save(77, "unfinished prompt", true);
            DraftSnapshot value = new DraftStore(directory).Load(77);
            Assert(value != null && value.ConversationId == 77 && value.Text == "unfinished prompt" &&
                value.IsPromptEdit,
                "composer draft and pending edit intent survive reopening the store");

            store.Save(77, "ordinary draft", false);
            value = store.Load(77);
            Assert(value != null && value.Text == "ordinary draft" && !value.IsPromptEdit,
                "a normal composer draft clears the pending edit marker");
            string draftPath = Path.Combine(directory, "composer-draft-77.dat");
            File.Move(draftPath, draftPath + ".bak");
            value = new DraftStore(directory).Load(77);
            Assert(value != null && value.Text == "ordinary draft" && !value.IsPromptEdit &&
                !File.Exists(draftPath + ".bak"),
                "draft store restores the latest committed backup after an interrupted replacement");
            store.Save(88, "another conversation draft");
            Assert(store.Load(77).Text == "ordinary draft" &&
                store.Load(88).Text == "another conversation draft",
                "drafts remain isolated per conversation");

            string legacyPath = Path.Combine(directory, "composer-draft-99.dat");
            File.WriteAllText(legacyPath, "ORBIDRAFT1\n99\n" +
                Convert.ToBase64String(Encoding.UTF8.GetBytes("legacy draft")) + "\n",
                new UTF8Encoding(false));
            DraftSnapshot legacy = store.Load(99);
            Assert(legacy != null && legacy.Text == "legacy draft" && !legacy.IsPromptEdit,
                "legacy draft files migrate as ordinary non-edit drafts");
            store.Save(77, string.Empty);
            Assert(store.Load(77) == null && store.Load(88) != null,
                "clearing one conversation draft preserves another conversation draft");

            store.Save(100, "sent prompt draft");
            string interruptedClearPath = Path.Combine(directory, "composer-draft-100.dat");
            File.Copy(interruptedClearPath, interruptedClearPath + ".bak", true);
            File.WriteAllText(interruptedClearPath + ".clear", "1", new UTF8Encoding(false));
            DraftSnapshot afterInterruptedClear = new DraftStore(directory).Load(100);
            Assert(afterInterruptedClear == null && !File.Exists(interruptedClearPath) &&
                !File.Exists(interruptedClearPath + ".bak") &&
                !File.Exists(interruptedClearPath + ".clear"),
                "recovery finishes an interrupted draft clear instead of resurrecting sent text");

            bool rejected = false;
            try { store.Save(77, new string('x', 17000)); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "oversized drafts are rejected");
            rejected = false;
            try { store.Load(0); }
            catch (ArgumentOutOfRangeException) { rejected = true; }
            Assert(rejected, "drafts cannot be loaded with a zero conversation identifier");
            rejected = false;
            try { store.Save(0, "invalid"); }
            catch (ArgumentOutOfRangeException) { rejected = true; }
            Assert(rejected, "drafts cannot be saved with a zero conversation identifier");
            rejected = false;
            try { store.Save(77, "before" + '\0' + "after"); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "embedded NUL in composer drafts is rejected");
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
            BenchmarkRunRecord mutableInput = new BenchmarkRunRecord
            {
                ModelId = "orbis-nano", ElapsedMilliseconds = 500,
                GeneratedTokens = 25, ResponseCharacters = 8, ResponseText = "snapshot"
            };
            store.Add(mutableInput);
            mutableInput.ModelId = "orbis-plus";
            mutableInput.ResponseText = "mutated after save";
            Assert(store.List()[2].ResponseText == "snapshot" &&
                store.List()[2].ModelId == "orbis-nano",
                "benchmark history stores an independent snapshot of caller-owned records");
            bool invalidUnicodeRejected = false;
            try
            {
                store.Add(new BenchmarkRunRecord
                {
                    ModelId = "orbis-nano", ElapsedMilliseconds = 100,
                    GeneratedTokens = 1, ResponseCharacters = 1, ResponseText = "\uD800"
                });
            }
            catch (InvalidDataException) { invalidUnicodeRejected = true; }
            Assert(invalidUnicodeRejected, "invalid UTF-16 benchmark samples are rejected");
            invalidUnicodeRejected = false;
            try
            {
                store.Add(new BenchmarkRunRecord
                {
                    ModelId = "orbis-nano", ElapsedMilliseconds = 100,
                    GeneratedTokens = 1, ResponseCharacters = 12,
                    ResponseText = "before" + '\0' + "after"
                });
            }
            catch (InvalidDataException) { invalidUnicodeRejected = true; }
            Assert(invalidUnicodeRejected, "embedded NUL in benchmark samples is rejected");

            string failureDirectory = Path.Combine(directory, "write-failure");
            BenchmarkHistoryStore failureStore = new BenchmarkHistoryStore(failureDirectory);
            Directory.CreateDirectory(Path.Combine(failureDirectory, "benchmark-history.dat.tmp"));
            bool writeFailed = false;
            try
            {
                failureStore.Add(new BenchmarkRunRecord
                {
                    ModelId = "orbis-nano", ElapsedMilliseconds = 1000,
                    GeneratedTokens = 10, ResponseCharacters = 20, ResponseText = "unsaved"
                });
            }
            catch (Exception) { writeFailed = true; }
            Assert(writeFailed && failureStore.List().Count == 0,
                "failed benchmark writes roll back the in-memory result");

            string retryDirectory = Path.Combine(directory, "retry-write");
            BenchmarkHistoryStore retryStore = new BenchmarkHistoryStore(retryDirectory);
            retryStore.Add(new BenchmarkRunRecord
            {
                ModelId = "orbis-nano", ElapsedMilliseconds = 1000,
                GeneratedTokens = 20, ResponseCharacters = 10, ResponseText = "committed"
            });
            string retryPath = Path.Combine(retryDirectory, "benchmark-history.dat");
            string retryBackup = retryPath + ".bak";
            File.Move(retryPath, retryBackup);
            Directory.CreateDirectory(retryPath);
            bool retryFailed = false;
            try
            {
                retryStore.Add(new BenchmarkRunRecord
                {
                    ModelId = "orbis-lite", ElapsedMilliseconds = 1200,
                    GeneratedTokens = 30, ResponseCharacters = 12, ResponseText = "uncommitted"
                });
            }
            catch (Exception) { retryFailed = true; }
            Assert(retryFailed && File.Exists(retryBackup) && retryStore.List().Count == 1,
                "a failed benchmark retry preserves the backup and rolls back its new result");
            Directory.Delete(retryPath);
            Assert(new BenchmarkHistoryStore(retryDirectory).List().Count == 1,
                "benchmark-history retry recovery restores previous committed results");

            string sizeDirectory = Path.Combine(directory, "size-limit");
            BenchmarkHistoryStore sizeStore = new BenchmarkHistoryStore(sizeDirectory);
            int savedRecords = 0;
            bool sizeRejected = false;
            for (int i = 0; i < 60; i++)
            {
                try
                {
                    sizeStore.Add(new BenchmarkRunRecord
                    {
                        ModelId = "orbis-nano", ElapsedMilliseconds = 1000,
                        GeneratedTokens = 10, ResponseCharacters = 4096,
                        ResponseText = new string('\u754C', 4096)
                    });
                    savedRecords++;
                }
                catch (InvalidDataException)
                {
                    sizeRejected = true;
                    break;
                }
            }
            Assert(sizeRejected && savedRecords > 0,
                "benchmark store refuses records that would exceed its on-disk size limit");
            BenchmarkHistoryStore reopenedSizeStore = new BenchmarkHistoryStore(sizeDirectory);
            Assert(reopenedSizeStore.List().Count == savedRecords,
                "benchmark history stays readable after rejecting an oversized addition");

            Exception concurrentReadError = null;
            Thread reader = new Thread(delegate()
            {
                try
                {
                    for (int i = 0; i < 200; i++)
                    {
                        IList<BenchmarkRunRecord> snapshot = store.List();
                        Assert(snapshot.Count <= 60, "concurrent benchmark snapshots stay within the record limit");
                    }
                }
                catch (Exception error) { concurrentReadError = error; }
            });
            reader.IsBackground = true;
            reader.Start();
            for (int i = 0; i < 30; i++)
            {
                store.Add(new BenchmarkRunRecord
                {
                    ModelId = i % 2 == 0 ? "orbis-nano" : "orbis-lite",
                    ElapsedMilliseconds = 1000 + i,
                    GeneratedTokens = 10 + i,
                    ResponseCharacters = 16,
                    ResponseText = "concurrent benchmark sample " + i
                });
            }
            reader.Join();
            Assert(concurrentReadError == null,
                "benchmark history allows UI snapshots while the worker appends results");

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