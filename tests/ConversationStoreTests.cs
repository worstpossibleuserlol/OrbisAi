using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using OrbisAI.UI;

namespace OrbisAI.Storage.Tests
{
    internal static class ConversationStoreTests
    {
        private static int _assertions;

        private static void Assert(bool condition, string message)
        {
            _assertions++;
            if (!condition)
                throw new InvalidOperationException("Assertion failed: " + message);
        }

        private static void RunArchiveTests(ConversationStore store, StoredConversation original, string root)
        {
            string exportDirectory = Path.Combine(root, "exports");
            Directory.CreateDirectory(exportDirectory);
            string exportedPath = Path.Combine(exportDirectory, "conversation.orba");
            string actualExport = store.Export(original.Id, exportedPath);
            Assert(actualExport == exportedPath, "export returns the selected destination");
            Assert(File.Exists(exportedPath), "export creates a conversation archive");

            string interruptedExport = Path.Combine(exportDirectory, "interrupted.orba");
            File.WriteAllBytes(interruptedExport + ".tmp", new byte[] { 1, 2, 3 });
            Assert(store.Export(original.Id, interruptedExport) == interruptedExport &&
                File.Exists(interruptedExport) && !File.Exists(interruptedExport + ".tmp"),
                "export recovers from a stale temporary file left by an interrupted attempt");

            StoredConversation imported = store.Import(exportedPath);
            Assert(imported.Id != original.Id, "import assigns a fresh ID to avoid replacing the source");
            int importedSuffix = imported.Title.IndexOf(" (imported)", StringComparison.Ordinal);
            Assert(importedSuffix >= 0, "import preserves the title and appends its marker");
            Assert(Encoding.UTF8.GetByteCount(imported.Title) <= 120, "imported title respects the UTF-8 byte limit");
            Assert(importedSuffix == 0 || !char.IsHighSurrogate(imported.Title[importedSuffix - 1]),
                "import title truncation never leaves a dangling high surrogate");
            Assert(imported.Messages.Count == original.Messages.Count, "import preserves message count");
            Assert(imported.Messages[0].Text == original.Messages[0].Text, "import preserves message content");
            Assert(store.Load(imported.Id) != null, "imported conversation is persisted");

            bool rejected = false;
            try { store.Export(original.Id, Path.Combine(exportDirectory, "missing", "bad.orba")); }
            catch (DirectoryNotFoundException) { rejected = true; }
            Assert(rejected, "export rejects missing destination folders");

            string invalidArchive = Path.Combine(exportDirectory, "invalid.orba");
            File.WriteAllBytes(invalidArchive, new byte[] { 1, 2, 3, 4 });
            rejected = false;
            try { store.Import(invalidArchive); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "import rejects malformed conversation archives");
            Assert(store.GetUsedBytes() > 0, "storage usage reports stored conversation bytes");
        }

        private static void RunSettingsTests(string directory)
        {
            RuntimeSettingsStore settingsStore = new RuntimeSettingsStore(directory);
            RuntimeInferenceSettings settings = settingsStore.Load();
            Assert(settings.Threads == 4, "default thread count");
            Assert(settings.ContextTokens == 512, "default context size");
            Assert(settings.MaxNewTokens == 192, "default output limit");
            Assert(settings.ModelId == "orbis-nano", "default selected model");
            Assert(settings.TopK == 40, "default top-k");
            Assert(Math.Abs(settings.RepeatPenalty - 1.1f) < 0.0001f, "default repeat penalty");
            Assert(settings.RepeatLastN == 64, "default repeat penalty window");
            Assert(settings.ModelLibraryRoot == RuntimeInferenceSettings.DefaultModelLibraryRoot,
                "default model library root");

            settings.Threads = 6;
            settings.ContextTokens = 1024;
            settings.MaxNewTokens = 256;
            settings.Temperature = 0.65f;
            settings.TopP = 0.92f;
            settings.TopK = 64;
            settings.RepeatPenalty = 1.25f;
            settings.RepeatLastN = 128;
            settings.ModelId = "orbis-lite";
            settings.ModelLibraryRoot = Path.Combine(Path.GetTempPath(), "orbisai-external-models");
            settingsStore.Save(settings);

            RuntimeInferenceSettings loaded = settingsStore.Load();
            Assert(loaded.Threads == 6, "thread setting round trip");
            Assert(loaded.ContextTokens == 1024, "context setting round trip");
            Assert(loaded.MaxNewTokens == 256, "generation limit round trip");
            Assert(loaded.ModelId == "orbis-lite", "selected model round trip");
            Assert(loaded.ModelLibraryRoot == settings.ModelLibraryRoot, "custom model library root round trip");
            Assert(Math.Abs(loaded.Temperature - 0.65f) < 0.0001f, "temperature round trip");
            Assert(Math.Abs(loaded.TopP - 0.92f) < 0.0001f, "top-p round trip");
            Assert(loaded.TopK == 64, "top-k round trip");
            Assert(Math.Abs(loaded.RepeatPenalty - 1.25f) < 0.0001f, "repeat penalty round trip");
            Assert(loaded.RepeatLastN == 128, "repeat window round trip");

            RuntimeInferenceSettings invalid = loaded.Copy();
            invalid.Threads = 0;
            bool rejected = false;
            try { settingsStore.Save(invalid); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "invalid settings must not be saved");
            invalid = loaded.Copy();
            invalid.ModelId = "unknown-model";
            rejected = false;
            try { settingsStore.Save(invalid); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "unknown selected model must not be saved");
            invalid = loaded.Copy();
            invalid.ModelLibraryRoot = "relative/models";
            rejected = false;
            try { settingsStore.Save(invalid); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "relative model library roots must be rejected");
            invalid = loaded.Copy();
            invalid.ModelLibraryRoot = Path.Combine(Path.GetTempPath(), "invalid-" + new string((char)0xD800, 1) + "-path");
            rejected = false;
            try { settingsStore.Save(invalid); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "invalid UTF-16 model library paths must be rejected without replacement");
            invalid = loaded.Copy();
            invalid.TopK = 0;
            rejected = false;
            try { settingsStore.Save(invalid); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "invalid top-k must be rejected");
            invalid = loaded.Copy();
            invalid.RepeatPenalty = 0.5f;
            rejected = false;
            try { settingsStore.Save(invalid); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "out-of-range repeat penalty must be rejected");
            invalid = loaded.Copy();
            invalid.RepeatLastN = -1;
            rejected = false;
            try { settingsStore.Save(invalid); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "negative repeat window must be rejected");

            string path = Path.Combine(directory, "runtime.cfg");
            string backup = path + ".bak";
            File.Copy(path, backup, true);
            File.Delete(path);
            settingsStore = new RuntimeSettingsStore(directory);
            loaded = settingsStore.Load();
            Assert(loaded.Threads == 6, "settings store recovers interrupted replacement");
            Assert(!File.Exists(backup), "settings backup is consumed during recovery");

            File.WriteAllText(path, string.Join("\n", new[]
            {
                "ORBSCFG2", "threads=6", "context_tokens=1024", "max_new_tokens=256",
                "temperature=0.65", "top_p=0.92", "model_id=orbis-plus"
            }) + "\n", new UTF8Encoding(false));
            loaded = settingsStore.Load();
            Assert(loaded.ModelId == "orbis-plus", "ORBSCFG2 settings remain readable");
            Assert(loaded.ModelLibraryRoot == RuntimeInferenceSettings.DefaultModelLibraryRoot,
                "ORBSCFG2 migration supplies default model library root");

            File.WriteAllText(path, string.Join("\n", new[]
            {
                "ORBSCFG3", "threads=6", "context_tokens=1024", "max_new_tokens=256",
                "temperature=0.65", "top_p=0.92", "model_id=orbis-plus",
                "model_library_root=" + RuntimeInferenceSettings.DefaultModelLibraryRoot
            }) + "\n", new UTF8Encoding(false));
            loaded = settingsStore.Load();
            Assert(loaded.ModelId == "orbis-plus" && loaded.TopK == 40,
                "ORBSCFG3 migration supplies the default top-k value");

            File.WriteAllText(path, string.Join("\n", new[]
            {
                "ORBSCFG4", "threads=6", "context_tokens=1024", "max_new_tokens=256",
                "temperature=0.65", "top_p=0.92", "model_id=orbis-plus", "top_k=72",
                "model_library_root=" + RuntimeInferenceSettings.DefaultModelLibraryRoot
            }) + "\n", new UTF8Encoding(false));
            loaded = settingsStore.Load();
            Assert(loaded.ModelId == "orbis-plus",
                "ORBSCFG4 migration preserves the selected model");
            Assert(loaded.TopK == 72 && loaded.RepeatLastN == 64 &&
                Math.Abs(loaded.RepeatPenalty - 1.1f) < 0.0001f,
                "ORBSCFG4 migration preserves top-k and defaults new repeat controls");

            File.WriteAllText(path, string.Join("\n", new[]
            {
                "ORBSCFG1", "threads=4", "context_tokens=512", "max_new_tokens=192",
                "temperature=0.7", "top_p=0.9"
            }) + "\n", new UTF8Encoding(false));
            loaded = settingsStore.Load();
            Assert(loaded.ModelId == "orbis-nano", "ORBSCFG1 settings still migrate to Nano");
            Assert(loaded.ModelLibraryRoot == RuntimeInferenceSettings.DefaultModelLibraryRoot,
                "ORBSCFG1 migration supplies default model library root");

            File.WriteAllText(path, "not-a-valid-config", new UTF8Encoding(false));
            rejected = false;
            try { settingsStore.Load(); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "malformed settings file must be rejected");
            RunSettingsRetryRecoveryTests(Path.Combine(directory, "retry-write"));
        }

        private static void RunSettingsRetryRecoveryTests(string directory)
        {
            RuntimeSettingsStore store = new RuntimeSettingsStore(directory);
            RuntimeInferenceSettings committed = RuntimeInferenceSettings.Defaults();
            committed.Threads = 6;
            store.Save(committed);

            string path = Path.Combine(directory, "runtime.cfg");
            string backup = path + ".bak";
            File.Move(path, backup);
            Directory.CreateDirectory(path);

            RuntimeInferenceSettings retry = committed.Copy();
            retry.Threads = 8;
            bool failed = false;
            try { store.Save(retry); }
            catch (IOException) { failed = true; }

            Assert(failed && File.Exists(backup),
                "a failed settings retry preserves the only committed backup");
            Directory.Delete(path);
            RuntimeInferenceSettings recovered = new RuntimeSettingsStore(directory).Load();
            Assert(recovered.Threads == 6,
                "settings retry recovery restores the last committed values after the failed retry");
        }

        private static void RunConversationDeleteBackupTests(string directory)
        {
            ConversationStore store = new ConversationStore(directory);
            StoredConversation first = store.Create("Delete with stale backup");
            store.Save(first);

            string firstPath = Path.Combine(directory, first.Id.ToString("D20") + ".orba");
            string firstBackup = firstPath + ".bak";
            long committedUsage = store.GetUsedBytes();
            File.Copy(firstPath, firstBackup, true);
            Assert(store.GetUsedBytes() >= committedUsage + new FileInfo(firstBackup).Length,
                "conversation storage usage includes retained backup files");
            Assert(store.Delete(first.Id),
                "deleting a conversation with a stale backup succeeds");
            Assert(!File.Exists(firstPath) && !File.Exists(firstBackup) &&
                new ConversationStore(directory).Load(first.Id) == null,
                "deleting a conversation removes its backup so startup cannot resurrect it");

            StoredConversation second = store.Create("Delete recovered-only backup");
            store.Save(second);
            string secondPath = Path.Combine(directory, second.Id.ToString("D20") + ".orba");
            string secondBackup = secondPath + ".bak";
            File.Move(secondPath, secondBackup);
            Assert(store.Delete(second.Id),
                "a conversation with only a recoverable backup can still be deleted");
            Assert(!File.Exists(secondBackup) &&
                new ConversationStore(directory).Load(second.Id) == null,
                "deleting a backup-only conversation prevents recovery from restoring it");
        }

        private static void RunConversationSaveRetryRecoveryTests(string directory)
        {
            ConversationStore store = new ConversationStore(directory);
            StoredConversation conversation = store.Create("Committed conversation");
            conversation.Messages.Add(new StoredMessage
            {
                Role = StoredMessageRole.User,
                Text = "previous committed message"
            });
            store.Save(conversation);

            string path = Path.Combine(directory, conversation.Id.ToString("D20") + ".orba");
            string backup = path + ".bak";
            File.Move(path, backup);
            Directory.CreateDirectory(path);

            conversation.Messages[0].Text = "uncommitted retry message";
            bool failed = false;
            try { store.Save(conversation); }
            catch (IOException) { failed = true; }

            Assert(failed && File.Exists(backup),
                "a failed conversation retry preserves the only committed ORBA backup");
            Directory.Delete(path);

            StoredConversation recovered = new ConversationStore(directory).Load(conversation.Id);
            Assert(recovered != null &&
                recovered.Messages[0].Text == "previous committed message",
                "conversation retry recovery restores the previously committed transcript");
        }

        public static int Main(string[] args)
        {
            string root = Path.Combine(Path.GetTempPath(), "orbisai-storage-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(root);
                ConversationStore store = new ConversationStore(root);
                bool invalidTitleRejected = false;
                try { store.Create("invalid" + '\0' + "title"); }
                catch (InvalidDataException) { invalidTitleRejected = true; }
                Assert(invalidTitleRejected,
                    "conversation creation rejects embedded NUL before reserving an ID");
                invalidTitleRejected = false;
                try { store.Create("multi-line\ntitle"); }
                catch (InvalidDataException) { invalidTitleRejected = true; }
                Assert(invalidTitleRejected,
                    "conversation creation rejects multi-line titles before reserving an ID");

                Assert(ConversationStore.CanAppendTurn(ConversationStore.MaxMessages - 2),
                    "a complete user/assistant turn fits at the final two message slots");
                Assert(!ConversationStore.CanAppendTurn(ConversationStore.MaxMessages - 1),
                    "a new prompt is blocked when only one message slot remains");
                Assert(!ConversationStore.CanAppendTurn(ConversationStore.MaxMessages),
                    "a full conversation cannot accept another turn");
                Assert(ConversationStore.CanAppendMessage(ConversationStore.MaxMessages - 1),
                    "the final available message slot can be used");
                Assert(!ConversationStore.CanAppendMessage(ConversationStore.MaxMessages),
                    "a full conversation rejects any additional message");
                Assert(!ConversationStore.CanAppendMessage(-1),
                    "negative message counts are rejected by the storage capacity guard");
                Assert(!ConversationStore.CanAppendTurn(-1),
                    "invalid history counts are rejected by the turn-capacity guard");
                HashSet<ulong> pendingConversationIds = new HashSet<ulong>();
                for (int i = 0; i < 256; i++)
                {
                    StoredConversation pending = store.Create("Pending " + i.ToString());
                    Assert(pendingConversationIds.Add(pending.Id),
                        "new unsaved conversations must always receive unique IDs");
                }
                StoredConversation conversation = store.Create("Controller and UI test");
                conversation.Messages.Add(new StoredMessage
                {
                    Role = StoredMessageRole.User,
                    Text = "Hello from the PS4 controller"
                });
                conversation.Messages.Add(new StoredMessage
                {
                    Role = StoredMessageRole.Assistant,
                    Text = "Offline response: 日本語 and emoji 🎮"
                });

                store.Save(conversation);

                string file = Path.Combine(root, conversation.Id.ToString("D20") + ".orba");
                byte[] bytes = File.ReadAllBytes(file);
                Assert(bytes.Length > 24, "serialized file should contain a header and messages");
                Assert(bytes[0] == (byte)'O' && bytes[1] == (byte)'R' &&
                       bytes[2] == (byte)'B' && bytes[3] == (byte)'A', "ORBA magic");
                Assert(bytes[4] == 1 && bytes[5] == 0, "little-endian version 1");

                StoredConversation loaded = store.Load(conversation.Id);
                Assert(loaded != null, "saved conversation should load");
                Assert(loaded.Id == conversation.Id, "conversation ID round trip");
                Assert(loaded.Title == conversation.Title, "title round trip");
                Assert(loaded.Messages.Count == 2, "message count round trip");
                Assert(loaded.Messages[0].Role == StoredMessageRole.User, "user role round trip");
                Assert(loaded.Messages[1].Role == StoredMessageRole.Assistant, "assistant role round trip");
                Assert(loaded.Messages[1].Text == "Offline response: 日本語 and emoji 🎮", "strict UTF-8 round trip");

                IList<StoredConversation> listed;
                IList<string> warnings;
                listed = store.List(out warnings);
                Assert(listed.Count == 1, "history listing should show the saved conversation");
                Assert(warnings.Count == 0, "valid conversation should not produce a warning");
                Assert(File.Exists(Path.Combine(root, "index.orbi")), "store creates a rebuildable history index");
                Assert(listed[0].MessageCount == 2, "history index preserves the message count");
                Assert(listed[0].Messages.Count == 0, "history index avoids loading transcript bodies");
                Assert(store.GetUsedBytes() > bytes.Length, "storage usage includes the history index");

                store.Rename(conversation.Id, "Renamed conversation");
                loaded = store.Load(conversation.Id);
                Assert(loaded.Title == "Renamed conversation", "rename should persist");

                string unicodeTitle = string.Empty;
                for (int i = 0; i < 40; i++)
                    unicodeTitle += "🎮";
                store.Rename(conversation.Id, unicodeTitle);
                loaded = store.Load(conversation.Id);
                Assert(Encoding.UTF8.GetByteCount(loaded.Title) <= 120, "renamed title must respect 120 UTF-8 byte limit");
                Assert(!char.IsHighSurrogate(loaded.Title[loaded.Title.Length - 1]), "title truncation must not split a surrogate pair");

                string indexPath = Path.Combine(root, "index.orbi");
                File.WriteAllBytes(indexPath, new byte[] { 1, 2, 3, 4, 5 });
                store = new ConversationStore(root);
                listed = store.List(out warnings);
                Assert(File.Exists(indexPath), "corrupt history index is rebuilt at startup");
                Assert(listed.Count == 1 && listed[0].Title == loaded.Title,
                    "rebuilt history index restores the current conversation summary");
                Assert(listed[0].MessageCount == 2, "rebuilt index restores message count");
                File.Delete(indexPath);
                store = new ConversationStore(root);
                listed = store.List(out warnings);
                Assert(File.Exists(indexPath), "missing history index is rebuilt at startup");
                Assert(listed.Count == 1, "missing-index recovery preserves conversation entries");

                StoredConversation largeResponse = store.Create("Large response");
                string longText = new string('x', 200 * 1024);
                largeResponse.Messages.Add(new StoredMessage { Role = StoredMessageRole.Assistant, Text = longText });
                store.Save(largeResponse);
                StoredConversation largeResponseLoaded = store.Load(largeResponse.Id);
                Assert(largeResponseLoaded != null && largeResponseLoaded.Messages[0].Text.Length == longText.Length,
                    "valid long model responses survive ORBA save and load");

                StoredConversation tooLarge = store.Create("Too large");
                tooLarge.Messages.Add(new StoredMessage { Role = StoredMessageRole.User, Text = new string('x', 256 * 1024 + 1) });
                bool rejected = false;
                try { store.Save(tooLarge); }
                catch (InvalidDataException) { rejected = true; }
                Assert(rejected, "message larger than 256 KiB should be rejected");

                StoredConversation nulMessage = store.Create("NUL input");
                nulMessage.Messages.Add(new StoredMessage
                {
                    Role = StoredMessageRole.User,
                    Text = "before" + '\0' + "after"
                });
                rejected = false;
                try { store.Save(nulMessage); }
                catch (InvalidDataException) { rejected = true; }
                Assert(rejected, "conversation archives reject embedded NUL in message text");

                string corrupt = Path.Combine(root, "corrupt.orba");
                File.WriteAllBytes(corrupt, new byte[] { 0, 1, 2, 3 });
                listed = store.List(out warnings);
                Assert(warnings.Count == 1, "corrupt history entry should be reported without hiding valid entries");
                Assert(listed.Count == 2,
                    "corrupt history entry is skipped while both valid conversations remain visible");

                string backup = file + ".bak";
                File.Copy(file, backup, true);
                File.Delete(file);
                store = new ConversationStore(root);
                loaded = store.Load(conversation.Id);
                Assert(loaded != null, "store startup should recover a backup after interrupted replacement");
                Assert(!File.Exists(backup), "recovered backup should be consumed");

                StoredConversation misplaced = store.Create("Misplaced archive");
                string misplacedPath = Path.Combine(root, misplaced.Id.ToString("D20") + ".orba");
                File.Copy(file, misplacedPath);
                rejected = false;
                try { store.Load(misplaced.Id); }
                catch (InvalidDataException) { rejected = true; }
                Assert(rejected, "loading an ORBA file under the wrong ID is rejected");
                rejected = false;
                try { store.Export(misplaced.Id, Path.Combine(root, "misplaced-export.orba")); }
                catch (InvalidDataException) { rejected = true; }
                Assert(rejected, "exporting an ORBA file under the wrong ID is rejected");
                File.Delete(misplacedPath);

                RunArchiveTests(store, conversation, root);
                RunConversationSaveRetryRecoveryTests(Path.Combine(root, "retry-conversation"));
                RunConversationDeleteBackupTests(Path.Combine(root, "delete-backup"));

                Assert(store.Delete(conversation.Id), "delete should remove an existing conversation");
                Assert(store.Load(conversation.Id) == null, "deleted conversation should no longer load");
                Assert(!store.Delete(conversation.Id), "deleting a missing conversation should return false");

                RunSettingsTests(Path.Combine(root, "settings"));
                BuiltInToolTests.Run();
                ConversationTurnEditorTests.Run();
                ModelImportTests.Run(Path.Combine(root, "model-import"));
                WorkspaceFeatureTests.Run(Path.Combine(root, "workspace-features"));

                Console.WriteLine("ConversationStore and runtime settings tests passed (" + _assertions + " assertions).");
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                return 1;
            }
            finally
            {
                try
                {
                    if (Directory.Exists(root))
                        Directory.Delete(root, true);
                }
                catch { }
            }
        }
    }

    internal static class ConversationTurnEditorTests
    {
        private static int _assertions;

        private static void Assert(bool condition, string message)
        {
            _assertions++;
            if (!condition)
                throw new InvalidOperationException("ConversationTurnEditor: " + message);
        }

        public static void Run()
        {
            List<StoredMessage> messages = new List<StoredMessage>
            {
                new StoredMessage { Role = StoredMessageRole.System, Text = "system" },
                new StoredMessage { Role = StoredMessageRole.User, Text = "first question" },
                new StoredMessage { Role = StoredMessageRole.Assistant, Text = "first answer" },
                new StoredMessage { Role = StoredMessageRole.User, Text = "last question" },
                new StoredMessage { Role = StoredMessageRole.Assistant, Text = "last answer" },
                new StoredMessage { Role = StoredMessageRole.System, Text = "trailing status" }
            };

            string prompt;
            Assert(ConversationTurnEditor.TryRemoveLastUserTurn(messages, out prompt),
                "last user turn should be found");
            Assert(prompt == "last question", "the original prompt should be returned");
            Assert(messages.Count == 3, "the user turn and all later messages should be removed");
            Assert(messages[1].Text == "first question" && messages[2].Text == "first answer",
                "earlier conversation context should remain");

            List<StoredMessage> savedHistory = new List<StoredMessage>
            {
                new StoredMessage { Role = StoredMessageRole.User, Text = "keep this saved question" },
                new StoredMessage { Role = StoredMessageRole.Assistant, Text = "keep this saved answer" },
                new StoredMessage { Role = StoredMessageRole.User, Text = "edit this question" },
                new StoredMessage { Role = StoredMessageRole.Assistant, Text = "edit this answer" }
            };
            List<StoredMessage> pendingEdit = new List<StoredMessage>(savedHistory);
            Assert(ConversationTurnEditor.TryRemoveLastUserTurn(pendingEdit, out prompt),
                "an edit snapshot can prepare the latest turn for replacement");
            Assert(prompt == "edit this question" && pendingEdit.Count == 2,
                "the pending edit contains only earlier context");
            Assert(savedHistory.Count == 4 && savedHistory[2].Text == "edit this question" &&
                savedHistory[3].Text == "edit this answer",
                "preparing an edit snapshot never mutates saved history");

            List<StoredMessage> noUserMessages = new List<StoredMessage>
            {
                new StoredMessage { Role = StoredMessageRole.System, Text = "system" },
                new StoredMessage { Role = StoredMessageRole.Assistant, Text = "orphaned assistant" }
            };
            int originalCount = noUserMessages.Count;
            Assert(!ConversationTurnEditor.TryRemoveLastUserTurn(noUserMessages, out prompt),
                "a conversation without a user turn should be rejected");
            Assert(noUserMessages.Count == originalCount, "rejected edit must not mutate the message list");
            Assert(prompt == null, "rejected edit must not return a prompt");
            Assert(!ConversationTurnEditor.TryRemoveLastUserTurn(null, out prompt),
                "null lists should be rejected safely");

            List<StoredConversation> history = new List<StoredConversation>
            {
                new StoredConversation { Id = 17, Title = "Earlier" },
                new StoredConversation { Id = 29, Title = "Imported archive" }
            };
            Assert(ConversationHistorySelection.PreserveVisibleSelection(29, history, 2) == 29,
                "a visible selected conversation should remain selected after refresh");
            Assert(ConversationHistorySelection.PreserveVisibleSelection(31, history, 2) == 0,
                "a filtered-out conversation should lose selection");
            Assert(ConversationHistorySelection.PreserveVisibleSelection(29, history, 1) == 0,
                "a selection outside the visible item cap should not be retained");
            Assert(ConversationHistorySelection.PreserveVisibleSelection(29, null, 2) == 0,
                "a null history list should safely clear selection");

            Console.WriteLine("Conversation turn edit/retry tests passed (" + _assertions + " assertions).");
        }
    }

}
