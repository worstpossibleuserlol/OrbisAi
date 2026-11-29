using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace OrbisAI.UI
{
    internal sealed class InferenceMessage { public string Role; public string Content; }

    internal static class InferenceResponseText
    {
        // Whitespace can be meaningful in code, Markdown and structured output.
        // Preserve it verbatim; only reject a response that contains no content.
        public static string Preserve(string value)
        {
            return value ?? string.Empty;
        }

        public static bool HasContent(string value)
        {
            return !string.IsNullOrWhiteSpace(value);
        }
    }

    // Keeps incomplete UTF-8 sequences between native token callbacks and sizes
    // its character buffer from the actual byte count instead of assuming tokens
    // are short. A single native callback may contain up to 64 KiB.
    internal sealed class StreamingUtf8Decoder
    {
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private readonly Decoder _decoder = StrictUtf8.GetDecoder();
        private char[] _characters = new char[256];

        public string Decode(byte[] bytes, bool flush)
        {
            if (bytes == null)
                throw new ArgumentNullException("bytes");

            int required = StrictUtf8.GetMaxCharCount(bytes.Length);
            if (required > _characters.Length)
                Array.Resize(ref _characters, required);

            int count = _decoder.GetChars(bytes, 0, bytes.Length, _characters, 0, flush);
            return count == 0 ? string.Empty : new string(_characters, 0, count);
        }
    }

    internal static class MarkdownDisplayFormatter
    {
        public static string Format(string text)
        {
            string[] lines = (text ?? string.Empty).Replace("\r", string.Empty).Split('\n');
            List<string> result = new List<string>();
            bool inCode = false;
            foreach (string line in lines)
            {
                string trimmed = line.TrimStart();
                if (trimmed.StartsWith("```", StringComparison.Ordinal))
                {
                    inCode = !inCode;
                    result.Add(inCode ? "┌── CODE ─────────────────────" : "└────────────────────────────");
                    continue;
                }
                if (inCode)
                {
                    result.Add("  │ " + line);
                    continue;
                }
                if (trimmed.StartsWith("### ", StringComparison.Ordinal) ||
                    trimmed.StartsWith("## ", StringComparison.Ordinal) ||
                    trimmed.StartsWith("# ", StringComparison.Ordinal))
                {
                    int firstSpace = trimmed.IndexOf(' ');
                    result.Add("◆ " + trimmed.Substring(firstSpace + 1).Trim());
                    continue;
                }
                if (trimmed.StartsWith("- ", StringComparison.Ordinal) ||
                    trimmed.StartsWith("* ", StringComparison.Ordinal))
                {
                    result.Add("• " + trimmed.Substring(2));
                    continue;
                }
                if (trimmed.StartsWith("> ", StringComparison.Ordinal))
                {
                    result.Add("│ " + trimmed.Substring(2));
                    continue;
                }
                if (trimmed == "---" || trimmed == "***" || trimmed == "___")
                {
                    result.Add("────────────────────────────");
                    continue;
                }
                result.Add(line.Replace("**", string.Empty).Replace("__", string.Empty)
                    .Replace("`", string.Empty));
            }
            if (inCode) result.Add("└────────────────────────────");
            return string.Join("\n", result.ToArray());
        }
    }

    internal static class ConversationContextBuilder
    {
        // Byte-level tokenizer fallback pieces can consume one token per byte.
        // One byte per token is deliberately conservative so ASCII-heavy prompts
        // cannot exceed context merely because they compress poorly.
        private const int MinimumUtf8BytesPerToken = 1;
        private const int NativeMaximumMessages = 128;
        private const int ChatTemplateOverheadBytesPerMessage = 48;
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        public static IList<InferenceMessage> Build(IList<StoredMessage> source,
            string currentPrompt, uint contextTokens, string systemPrompt, out string error)
        {
            error = null;
            string prompt = currentPrompt ?? string.Empty;
            string system = string.IsNullOrWhiteSpace(systemPrompt)
                ? "You are OrbisAI, a helpful offline assistant. Answer clearly and honestly. Do not claim to access the internet or remote services. If unsure, say so."
                : systemPrompt.Trim();

            int budget;
            try { budget = checked((int)contextTokens * MinimumUtf8BytesPerToken); }
            catch (OverflowException) { error = "The configured context is outside the supported range."; return null; }

            int used;
            try
            {
                used = checked(StrictUtf8.GetByteCount(system) + StrictUtf8.GetByteCount(prompt) +
                    64 + (2 * ChatTemplateOverheadBytesPerMessage));
            }
            catch (EncoderFallbackException)
            {
                error = "The prompt contains invalid Unicode text. Re-enter the affected characters.";
                return null;
            }

            if (used >= budget)
            {
                error = "This prompt and assistant instructions are too long for the configured context. Shorten them or increase Context Tokens.";
                return null;
            }

            List<InferenceMessage> recent = new List<InferenceMessage>();
            int remaining = budget - used;
            if (source != null)
            {
                for (int index = source.Count - 1; index >= 0 && recent.Count < NativeMaximumMessages - 2; index--)
                {
                    StoredMessage message = source[index];
                    if (message == null || message.Role == StoredMessageRole.System)
                        continue;

                    string content = message.Text ?? string.Empty;
                    if (content.Length == 0)
                        continue;

                    int contentBytes;
                    try { contentBytes = StrictUtf8.GetByteCount(content); }
                    catch (EncoderFallbackException)
                    {
                        error = "Saved conversation history contains invalid Unicode text.";
                        return null;
                    }

                    if (remaining <= ChatTemplateOverheadBytesPerMessage)
                        break;

                    int availableBytes = remaining - ChatTemplateOverheadBytesPerMessage;
                    if (contentBytes > availableBytes)
                    {
                        // Keep the newest complete Unicode code points. Never split
                        // a UTF-16 surrogate pair when trimming a saved message.
                        content = TakeUtf8SafeSuffix(content, availableBytes);
                        if (content.Length == 0)
                            break;
                        remaining = 0;
                    }
                    else
                    {
                        remaining -= contentBytes + ChatTemplateOverheadBytesPerMessage;
                    }

                    recent.Add(new InferenceMessage
                    {
                        Role = message.Role == StoredMessageRole.User ? "user" : "assistant",
                        Content = content
                    });
                    if (remaining == 0)
                        break;
                }
            }

            recent.Reverse();
            List<InferenceMessage> result = new List<InferenceMessage>();
            result.Add(new InferenceMessage { Role = "system", Content = system });
            result.AddRange(recent);
            result.Add(new InferenceMessage { Role = "user", Content = prompt });
            return result;
        }

        private static string TakeUtf8SafeSuffix(string value, int maximumBytes)
        {
            int start = value.Length;
            int usedBytes = 0;
            while (start > 0)
            {
                int unitStart = start - 1;
                char last = value[unitStart];
                int unitBytes;

                if (char.IsLowSurrogate(last))
                {
                    // Valid UTF-8 measurement has already rejected an unpaired
                    // surrogate, so this low surrogate must have a high partner.
                    unitStart--;
                    unitBytes = 4;
                }
                else if (last <= 0x7F)
                    unitBytes = 1;
                else if (last <= 0x7FF)
                    unitBytes = 2;
                else
                    unitBytes = 3;

                if (usedBytes + unitBytes > maximumBytes)
                    break;

                usedBytes += unitBytes;
                start = unitStart;
            }

            return value.Substring(start);
        }
    }

    internal sealed class ConversationWorkspaceMetadata
    {
        public ulong ConversationId;
        public bool Pinned;
        public string Folder;
    }

    internal sealed class WorkspaceMetadataStore
    {
        private const string Header = "ORBIMETA1";
        private const int MaximumEntries = 10000;
        private readonly string _path;
        private readonly string _temporary;
        private readonly string _backup;
        private readonly Dictionary<ulong, ConversationWorkspaceMetadata> _items =
            new Dictionary<ulong, ConversationWorkspaceMetadata>();

        public WorkspaceMetadataStore(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory))
                throw new ArgumentException("A workspace metadata directory is required.", "directory");
            Directory.CreateDirectory(directory);
            _path = Path.Combine(directory, "conversation-meta.dat");
            _temporary = _path + ".tmp";
            _backup = _path + ".bak";
            Recover();
            Load();
        }

        public ConversationWorkspaceMetadata Get(ulong id)
        {
            ConversationWorkspaceMetadata value;
            if (_items.TryGetValue(id, out value))
                return new ConversationWorkspaceMetadata { ConversationId = id, Pinned = value.Pinned, Folder = value.Folder };
            return new ConversationWorkspaceMetadata { ConversationId = id, Folder = string.Empty };
        }

        public void SetPinned(ulong id, bool pinned)
        {
            ConversationWorkspaceMetadata value = Get(id);
            value.Pinned = pinned;
            Set(value);
        }

        public void SetFolder(ulong id, string folder)
        {
            ConversationWorkspaceMetadata value = Get(id);
            value.Folder = NormalizeFolder(folder);
            Set(value);
        }

        public void Remove(ulong id)
        {
            ConversationWorkspaceMetadata previous;
            if (!_items.TryGetValue(id, out previous))
                return;

            _items.Remove(id);
            try
            {
                Save();
            }
            catch
            {
                _items[id] = previous;
                throw;
            }
        }

        private void Set(ConversationWorkspaceMetadata value)
        {
            if (value == null || value.ConversationId == 0)
                throw new ArgumentException("A valid conversation identifier is required.", "value");
            if (!_items.ContainsKey(value.ConversationId) && _items.Count >= MaximumEntries)
                throw new InvalidDataException("The workspace metadata limit has been reached.");
            value.Folder = NormalizeFolder(value.Folder);
            ConversationWorkspaceMetadata previous;
            bool hadPrevious = _items.TryGetValue(value.ConversationId, out previous);
            _items[value.ConversationId] = value;
            try
            {
                Save();
            }
            catch
            {
                if (hadPrevious)
                    _items[value.ConversationId] = previous;
                else
                    _items.Remove(value.ConversationId);
                throw;
            }
        }

        private static string NormalizeFolder(string value)
        {
            string folder = (value ?? string.Empty).Trim();
            if (folder.Length > 40 || folder.IndexOf('\0') >= 0 ||
                folder.IndexOf('\n') >= 0 || folder.IndexOf('\r') >= 0 ||
                folder.IndexOf('\t') >= 0)
                throw new InvalidDataException("Folder names must be 40 characters or fewer and cannot contain line breaks.");
            try { new UTF8Encoding(false, true).GetByteCount(folder); }
            catch (EncoderFallbackException)
            {
                throw new InvalidDataException("Folder names must contain valid Unicode text.");
            }
            return folder;
        }

        private void Load()
        {
            if (!File.Exists(_path))
                return;
            FileInfo info = new FileInfo(_path);
            if (info.Length > 2 * 1024 * 1024)
                throw new InvalidDataException("Conversation metadata file exceeds its size limit.");
            string[] lines = File.ReadAllLines(_path, new UTF8Encoding(false, true));
            if (lines.Length == 0 || lines[0] != Header || lines.Length - 1 > MaximumEntries)
                throw new InvalidDataException("Conversation metadata header or entry count is invalid.");
            for (int index = 1; index < lines.Length; index++)
            {
                string[] parts = lines[index].Split('\t');
                ulong id;
                if (parts.Length != 3 ||
                    !ulong.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out id) ||
                    id == 0 || (parts[1] != "0" && parts[1] != "1"))
                    throw new InvalidDataException("Conversation metadata contains an invalid record.");
                if (_items.ContainsKey(id))
                    throw new InvalidDataException("Conversation metadata contains a duplicate identifier.");

                string folder;
                byte[] folderBytes;
                try { folderBytes = Convert.FromBase64String(parts[2]); }
                catch (FormatException) { throw new InvalidDataException("Conversation folder metadata is malformed."); }
                try { folder = new UTF8Encoding(false, true).GetString(folderBytes); }
                catch (DecoderFallbackException) { throw new InvalidDataException("Conversation folder metadata is not valid UTF-8."); }
                folder = NormalizeFolder(folder);
                _items[id] = new ConversationWorkspaceMetadata
                {
                    ConversationId = id,
                    Pinned = parts[1] == "1",
                    Folder = folder
                };
            }
        }

        private void Save()
        {
            List<ulong> ids = _items.Keys.ToList();
            ids.Sort();
            StringBuilder text = new StringBuilder(Header).Append('\n');
            foreach (ulong id in ids)
            {
                ConversationWorkspaceMetadata value = _items[id];
                string folder = Convert.ToBase64String(Encoding.UTF8.GetBytes(value.Folder ?? string.Empty));
                text.Append(id.ToString(CultureInfo.InvariantCulture)).Append('\t')
                    .Append(value.Pinned ? "1" : "0").Append('\t').Append(folder).Append('\n');
            }
            AtomicWrite(text.ToString());
        }

        private void Recover()
        {
            if (File.Exists(_backup))
            {
                if (File.Exists(_path))
                {
                    // The live file is the committed version; stale backup
                    // cleanup is best-effort and must not disable this store.
                    try { File.Delete(_backup); }
                    catch { }
                }
                else
                {
                    File.Move(_backup, _path);
                }
            }
            // A valid live store is usable even if its stale write temp cannot
            // be removed; new writes replace the temp atomically.
            try { if (File.Exists(_temporary)) File.Delete(_temporary); }
            catch { }
        }

        private void AtomicWrite(string value)
        {
            Recover();
            byte[] bytes = new UTF8Encoding(false, true).GetBytes(value);
            using (FileStream stream = new FileStream(_temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (File.Exists(_backup)) File.Delete(_backup);
            if (File.Exists(_path)) File.Move(_path, _backup);
            try
            {
                File.Move(_temporary, _path);
            }
            catch
            {
                if (!File.Exists(_path) && File.Exists(_backup)) File.Move(_backup, _path);
                throw;
            }

            // The new file is committed. Failure to remove an obsolete backup
            // must not report a failed save or roll back in-memory state.
            try { if (File.Exists(_backup)) File.Delete(_backup); }
            catch { }
        }
    }

    internal sealed class PromptPreset
    {
        public string Id;
        public string Name;
        public string SystemPrompt;
        public string PromptTemplate;
        public bool BuiltIn;
    }

    internal sealed class PromptLibraryStore
    {
        private const string Header = "ORBIPROMPT1";
        private const int MaximumCustomPresets = 40;
        private const int MaximumLibraryBytes = 256 * 1024;
        private readonly string _path;
        private readonly string _temporary;
        private readonly string _backup;
        private readonly List<PromptPreset> _custom = new List<PromptPreset>();

        public PromptLibraryStore(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory))
                throw new ArgumentException("A prompt library directory is required.", "directory");
            Directory.CreateDirectory(directory);
            _path = Path.Combine(directory, "prompt-library.dat");
            _temporary = _path + ".tmp";
            _backup = _path + ".bak";
            Recover();
            Load();
        }

        public IList<PromptPreset> List()
        {
            List<PromptPreset> result = BuiltIns();
            result.AddRange(_custom.Select(Copy));
            return result.AsReadOnly();
        }

        public PromptPreset Save(string name, string systemPrompt, string promptTemplate)
        {
            string cleanName = (name ?? string.Empty).Trim();
            string cleanSystem = (systemPrompt ?? string.Empty).Trim();
            string cleanTemplate = promptTemplate ?? string.Empty;
            if (cleanName.Length == 0 || cleanName.Length > 40 ||
                cleanName.IndexOf('\0') >= 0 ||
                cleanName.IndexOf('\n') >= 0 || cleanName.IndexOf('\r') >= 0)
                throw new InvalidDataException("Preset names must be 1–40 characters without line breaks.");
            if (cleanSystem.Length == 0 || cleanSystem.Length > 2048 ||
                cleanSystem.IndexOf('\0') >= 0)
                throw new InvalidDataException("Assistant instructions must be 1–2048 characters without NUL characters.");
            if (cleanTemplate.Length > 4096 || cleanTemplate.IndexOf('\0') >= 0)
                throw new InvalidDataException("Prompt templates are limited to 4096 characters.");
            try
            {
                UTF8Encoding strictUtf8 = new UTF8Encoding(false, true);
                strictUtf8.GetByteCount(cleanName);
                strictUtf8.GetByteCount(cleanSystem);
                strictUtf8.GetByteCount(cleanTemplate);
            }
            catch (EncoderFallbackException)
            {
                throw new InvalidDataException("Prompt presets must contain valid Unicode text.");
            }
            if (_custom.Count >= MaximumCustomPresets)
                throw new InvalidDataException("The custom prompt limit has been reached.");

            PromptPreset value = new PromptPreset
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = cleanName,
                SystemPrompt = cleanSystem,
                PromptTemplate = cleanTemplate,
                BuiltIn = false
            };
            _custom.Add(value);
            try
            {
                Persist();
            }
            catch
            {
                _custom.Remove(value);
                throw;
            }
            return Copy(value);
        }

        public bool Delete(string id)
        {
            int index = _custom.FindIndex(delegate(PromptPreset item)
            {
                return string.Equals(item.Id, id, StringComparison.Ordinal);
            });
            if (index < 0) return false;
            PromptPreset removed = _custom[index];
            _custom.RemoveAt(index);
            try
            {
                Persist();
            }
            catch
            {
                _custom.Insert(index, removed);
                throw;
            }
            return true;
        }

        private static List<PromptPreset> BuiltIns()
        {
            return new List<PromptPreset>
            {
                new PromptPreset { Id = "balanced", Name = "Balanced Assistant",
                    SystemPrompt = "You are OrbisAI, a helpful offline assistant. Answer clearly and honestly. Do not claim to access the internet or remote services. If unsure, say so.",
                    PromptTemplate = string.Empty, BuiltIn = true },
                new PromptPreset { Id = "concise", Name = "Concise",
                    SystemPrompt = "You are a concise assistant. Give direct answers, keep explanations focused, and include important caveats. You run offline and must not claim internet access.",
                    PromptTemplate = string.Empty, BuiltIn = true },
                new PromptPreset { Id = "tutor", Name = "Patient Tutor",
                    SystemPrompt = "You are a patient tutor. Explain concepts step by step in age-appropriate language, check assumptions, and use a simple example when useful. You run offline and must be honest about uncertainty.",
                    PromptTemplate = string.Empty, BuiltIn = true },
                new PromptPreset { Id = "code-reviewer", Name = "Code Reviewer",
                    SystemPrompt = "You are a careful code reviewer. Prioritize correctness, security, maintainability and tests. Identify evidence versus assumptions. Never claim code was run unless it was actually run.",
                    PromptTemplate = string.Empty, BuiltIn = true },
                new PromptPreset { Id = "writing-partner", Name = "Writing Partner",
                    SystemPrompt = "You are a writing partner. Preserve the author's intent and facts, improve clarity, and explain meaningful edits briefly. Do not invent missing details.",
                    PromptTemplate = string.Empty, BuiltIn = true }
            };
        }

        private static PromptPreset Copy(PromptPreset value)
        {
            return new PromptPreset
            {
                Id = value.Id, Name = value.Name, SystemPrompt = value.SystemPrompt,
                PromptTemplate = value.PromptTemplate, BuiltIn = value.BuiltIn
            };
        }

        private void Load()
        {
            if (!File.Exists(_path)) return;
            if (new FileInfo(_path).Length > MaximumLibraryBytes)
                throw new InvalidDataException("Prompt library exceeds its maximum file size.");
            string[] lines = File.ReadAllLines(_path, new UTF8Encoding(false, true));
            if (lines.Length == 0 || lines[0] != Header || lines.Length - 1 > MaximumCustomPresets)
                throw new InvalidDataException("Prompt library header or entry count is invalid.");
            HashSet<string> identifiers = new HashSet<string>(StringComparer.Ordinal);
            for (int index = 1; index < lines.Length; index++)
            {
                string[] parts = lines[index].Split('\t');
                if (parts.Length != 4)
                    throw new InvalidDataException("Prompt library contains an invalid record.");
                try
                {
                    PromptPreset value = new PromptPreset
                    {
                        Id = Decode(parts[0]), Name = Decode(parts[1]),
                        SystemPrompt = Decode(parts[2]), PromptTemplate = Decode(parts[3]),
                        BuiltIn = false
                    };
                    bool validId = value.Id.Length == 32;
                    for (int character = 0; validId && character < value.Id.Length; character++)
                        validId = Uri.IsHexDigit(value.Id[character]);

                    if (!validId || value.Name.Length == 0 || value.Name.Length > 40 ||
                        value.Name.IndexOf('\0') >= 0 || value.SystemPrompt.IndexOf('\0') >= 0 ||
                        value.PromptTemplate.IndexOf('\0') >= 0 || value.Name != value.Name.Trim() ||
                        value.Name.IndexOf('\n') >= 0 || value.Name.IndexOf('\r') >= 0 ||
                        value.SystemPrompt.Length == 0 || value.SystemPrompt.Length > 2048 ||
                        value.SystemPrompt != value.SystemPrompt.Trim() ||
                        value.PromptTemplate.Length > 4096 || !identifiers.Add(value.Id))
                        throw new InvalidDataException("Prompt library record is invalid or duplicates another preset.");
                    _custom.Add(value);
                }
                catch (FormatException) { throw new InvalidDataException("Prompt library record is not valid Base64."); }
                catch (DecoderFallbackException) { throw new InvalidDataException("Prompt library record contains invalid UTF-8."); }
            }
        }

        private static string Decode(string value)
        {
            return new UTF8Encoding(false, true).GetString(Convert.FromBase64String(value));
        }

        private void Persist()
        {
            Recover();
            StringBuilder content = new StringBuilder(Header).Append('\n');
            foreach (PromptPreset value in _custom)
                content.Append(Encode(value.Id)).Append('\t').Append(Encode(value.Name)).Append('\t')
                    .Append(Encode(value.SystemPrompt)).Append('\t').Append(Encode(value.PromptTemplate)).Append('\n');
            byte[] bytes = new UTF8Encoding(false, true).GetBytes(content.ToString());
            if (bytes.Length > MaximumLibraryBytes)
                throw new InvalidDataException("Prompt library exceeds its maximum file size. Remove large presets before adding another.");
            using (FileStream stream = new FileStream(_temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (File.Exists(_backup)) File.Delete(_backup);
            if (File.Exists(_path)) File.Move(_path, _backup);
            try
            {
                File.Move(_temporary, _path);
            }
            catch
            {
                if (!File.Exists(_path) && File.Exists(_backup)) File.Move(_backup, _path);
                throw;
            }

            // The new file is committed. Failure to remove an obsolete backup
            // must not report a failed save or roll back in-memory state.
            try { if (File.Exists(_backup)) File.Delete(_backup); }
            catch { }
        }

        private static string Encode(string value)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(value ?? string.Empty));
        }

        private void Recover()
        {
            if (File.Exists(_backup))
            {
                if (File.Exists(_path))
                {
                    // The live file is the committed version; stale backup
                    // cleanup is best-effort and must not disable this store.
                    try { File.Delete(_backup); }
                    catch { }
                }
                else
                {
                    File.Move(_backup, _path);
                }
            }
            // A valid live store is usable even if its stale write temp cannot
            // be removed; new writes replace the temp atomically.
            try { if (File.Exists(_temporary)) File.Delete(_temporary); }
            catch { }
        }
    }

    internal sealed class ActiveAssistantStore
    {
        private const string Header = "ORBIACTIVE1";
        private readonly string _path;
        private readonly string _temporary;
        private readonly string _backup;

        public ActiveAssistantStore(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory))
                throw new ArgumentException("An assistant preference directory is required.", "directory");
            Directory.CreateDirectory(directory);
            _path = Path.Combine(directory, "active-assistant.dat");
            _temporary = _path + ".tmp";
            _backup = _path + ".bak";
            Recover();
        }

        public string Load()
        {
            if (!File.Exists(_path))
                return "balanced";
            if (new FileInfo(_path).Length > 256)
                throw new InvalidDataException("Active assistant preference exceeds its size limit.");

            string[] lines = File.ReadAllLines(_path, new UTF8Encoding(false, true));
            if (lines.Length != 2 || lines[0] != Header || !IsValidId(lines[1]))
                throw new InvalidDataException("Active assistant preference is malformed.");
            return lines[1];
        }

        public void Save(string presetId)
        {
            if (!IsValidId(presetId))
                throw new InvalidDataException("Active assistant identifier is invalid.");

            Recover();
            byte[] bytes = new UTF8Encoding(false, true).GetBytes(Header + "\n" + presetId + "\n");
            using (FileStream stream = new FileStream(_temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }

            if (File.Exists(_backup))
                File.Delete(_backup);
            if (File.Exists(_path))
                File.Move(_path, _backup);

            try
            {
                File.Move(_temporary, _path);
            }
            catch
            {
                if (!File.Exists(_path) && File.Exists(_backup))
                    File.Move(_backup, _path);
                throw;
            }

            try { if (File.Exists(_backup)) File.Delete(_backup); }
            catch { }
        }

        private static bool IsValidId(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 64)
                return false;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-'))
                    return false;
            }
            return true;
        }

        private void Recover()
        {
            if (File.Exists(_backup))
            {
                if (File.Exists(_path))
                {
                    try { File.Delete(_backup); }
                    catch { }
                }
                else
                {
                    File.Move(_backup, _path);
                }
            }

            try { if (File.Exists(_temporary)) File.Delete(_temporary); }
            catch { }
        }
    }

    internal sealed class DraftSnapshot
    {
        public ulong ConversationId;
        public string Text;
        public bool IsPromptEdit;
    }

    internal sealed class DraftStore
    {
        private const string LegacyHeader = "ORBIDRAFT1";
        private const string Header = "ORBIDRAFT2";
        private const int MaximumDraftBytes = 16 * 1024;
        private readonly string _directory;

        public DraftStore(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory))
                throw new ArgumentException("A draft directory is required.", "directory");
            _directory = directory;
            Directory.CreateDirectory(_directory);
        }

        private string GetPath(ulong conversationId)
        {
            if (conversationId == 0)
                throw new ArgumentOutOfRangeException("conversationId", "Drafts require a nonzero conversation identifier.");
            return Path.Combine(_directory, "composer-draft-" +
                conversationId.ToString(CultureInfo.InvariantCulture) + ".dat");
        }

        public DraftSnapshot Load(ulong conversationId)
        {
            string path = GetPath(conversationId);
            string temporary = path + ".tmp";
            string backup = path + ".bak";
            Recover(path, temporary, backup);
            if (!File.Exists(path)) return null;
            if (new FileInfo(path).Length > MaximumDraftBytes * 2)
                throw new InvalidDataException("Saved draft exceeds its maximum size.");
            string[] lines = File.ReadAllLines(path, new UTF8Encoding(false, true));
            bool legacy = lines.Length == 3 && lines[0] == LegacyHeader;
            bool current = lines.Length == 4 && lines[0] == Header;
            ulong id;
            if ((!legacy && !current) ||
                !ulong.TryParse(lines[1], NumberStyles.None, CultureInfo.InvariantCulture, out id) ||
                id != conversationId)
                throw new InvalidDataException("Saved draft is malformed or belongs to another conversation.");

            bool isPromptEdit = false;
            int textLine = 2;
            if (current)
            {
                if (lines[2] != "0" && lines[2] != "1")
                    throw new InvalidDataException("Saved draft edit-state flag is invalid.");
                isPromptEdit = lines[2] == "1";
                textLine = 3;
            }

            byte[] bytes;
            try { bytes = Convert.FromBase64String(lines[textLine]); }
            catch (FormatException) { throw new InvalidDataException("Saved draft text is malformed."); }
            if (bytes.Length > MaximumDraftBytes)
                throw new InvalidDataException("Saved draft exceeds its maximum size.");
            string draftText = new UTF8Encoding(false, true).GetString(bytes);
            if (draftText.IndexOf('\0') >= 0)
                throw new InvalidDataException("Saved draft contains an embedded NUL character.");
            return new DraftSnapshot
            {
                ConversationId = id,
                Text = draftText,
                IsPromptEdit = isPromptEdit
            };
        }

        public void Save(ulong conversationId, string text, bool isPromptEdit = false)
        {
            string path = GetPath(conversationId);
            string temporary = path + ".tmp";
            string backup = path + ".bak";
            Recover(path, temporary, backup);
            string value = text ?? string.Empty;
            byte[] raw = new UTF8Encoding(false, true).GetBytes(value);
            if (value.IndexOf('\0') >= 0)
                throw new InvalidDataException("Drafts cannot contain embedded NUL characters.");
            if (raw.Length > MaximumDraftBytes)
                throw new InvalidDataException("Drafts are limited to 16 KiB of UTF-8 text.");
            if (raw.Length == 0) { Clear(conversationId); return; }
            string content = Header + "\n" + conversationId.ToString(CultureInfo.InvariantCulture) +
                "\n" + (isPromptEdit ? "1" : "0") +
                "\n" + Convert.ToBase64String(raw) + "\n";
            byte[] bytes = Encoding.UTF8.GetBytes(content);
            using (FileStream stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (File.Exists(backup)) File.Delete(backup);
            if (File.Exists(path)) File.Move(path, backup);
            try
            {
                File.Move(temporary, path);
            }
            catch
            {
                if (!File.Exists(path) && File.Exists(backup)) File.Move(backup, path);
                throw;
            }

            // A committed draft is valid even when stale-backup cleanup fails.
            try { if (File.Exists(backup)) File.Delete(backup); }
            catch { }
        }

        public void Clear(ulong conversationId)
        {
            string path = GetPath(conversationId);
            string temporary = path + ".tmp";
            string backup = path + ".bak";
            string clearIntent = path + ".clear";

            // Write and flush a tombstone before deleting the draft. If power is
            // lost after this point, recovery finishes the clear instead of
            // treating an old backup or live file as a draft to restore.
            using (FileStream marker = new FileStream(clearIntent, FileMode.Create,
                FileAccess.Write, FileShare.None))
            {
                marker.WriteByte(1);
                marker.Flush(true);
            }

            if (File.Exists(backup)) File.Delete(backup);
            // A stale temp file is never authoritative; failure to remove it
            // must not keep the live draft or clear tombstone around.
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch { }
            if (File.Exists(path)) File.Delete(path);

            // This is the final commit step. If marker deletion fails, the next
            // recovery pass safely repeats the clear operation.
            if (File.Exists(clearIntent)) File.Delete(clearIntent);
        }

        private static void Recover(string path, string temporary, string backup)
        {
            string clearIntent = path + ".clear";
            if (File.Exists(clearIntent))
            {
                // A persisted clear intent takes precedence over backup recovery.
                if (File.Exists(path)) File.Delete(path);
                if (File.Exists(backup)) File.Delete(backup);
                // Temp data is never loaded. A locked stale temp cannot block
                // successful recovery of a committed clear operation.
                try { if (File.Exists(temporary)) File.Delete(temporary); }
                catch { }
                File.Delete(clearIntent);
                return;
            }

            if (File.Exists(backup))
            {
                if (File.Exists(path))
                {
                    try { File.Delete(backup); }
                    catch { }
                }
                else
                {
                    File.Move(backup, path);
                }
            }
            // Stale temp data is not authoritative; keep the live draft usable.
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch { }
        }
    }

    internal sealed class BenchmarkRunRecord
    {
        public string ModelId;
        public long ElapsedMilliseconds;
        public long GeneratedTokens;
        public int ResponseCharacters;
        public string ResponseText;
        public double TokensPerSecond
        {
            get { return GeneratedTokens * 1000.0 / Math.Max(1L, ElapsedMilliseconds); }
        }
    }

    internal sealed class BenchmarkHistoryStore
    {
        private const string Header = "ORBIBENCH2";
        private const string LegacyHeader = "ORBIBENCH1";
        private const int MaximumRecords = 60;
        private const int MaximumHistoryBytes = 512 * 1024;
        private readonly string _path;
        private readonly string _temporary;
        private readonly string _backup;
        private readonly object _sync = new object();
        private readonly List<BenchmarkRunRecord> _records = new List<BenchmarkRunRecord>();

        public BenchmarkHistoryStore(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory))
                throw new ArgumentException("A benchmark history directory is required.", "directory");
            Directory.CreateDirectory(directory);
            _path = Path.Combine(directory, "benchmark-history.dat");
            _temporary = _path + ".tmp";
            _backup = _path + ".bak";
            Recover();
            Load();
        }

        public IList<BenchmarkRunRecord> List()
        {
            lock (_sync)
            {
                return _records.Select(delegate(BenchmarkRunRecord value)
                {
                    return new BenchmarkRunRecord
                    {
                        ModelId = value.ModelId, ElapsedMilliseconds = value.ElapsedMilliseconds,
                        GeneratedTokens = value.GeneratedTokens, ResponseCharacters = value.ResponseCharacters,
                        ResponseText = value.ResponseText
                    };
                }).ToList().AsReadOnly();
            }
        }

        public void Add(BenchmarkRunRecord value)
        {
            if (value == null || ModelCatalog.Find(value.ModelId) == null ||
                value.ElapsedMilliseconds < 0 || value.GeneratedTokens < 0 || value.ResponseCharacters < 0 ||
                (value.ResponseText ?? string.Empty).Length > 4096)
                throw new InvalidDataException("Benchmark result is invalid.");
            try
            {
                UTF8Encoding strictUtf8 = new UTF8Encoding(false, true);
                strictUtf8.GetByteCount(value.ModelId);
                strictUtf8.GetByteCount(value.ResponseText ?? string.Empty);
                if ((value.ResponseText ?? string.Empty).IndexOf('\0') >= 0)
                    throw new EncoderFallbackException("Benchmark response sample contains an embedded NUL.");
            }
            catch (EncoderFallbackException)
            {
                throw new InvalidDataException("Benchmark results must contain valid Unicode text.");
            }
            lock (_sync)
            {
                List<BenchmarkRunRecord> previous = new List<BenchmarkRunRecord>(_records);
                // Do not retain the caller-owned mutable record. The persisted
                // snapshot and the in-memory history must not diverge later.
                _records.Add(new BenchmarkRunRecord
                {
                    ModelId = value.ModelId,
                    ElapsedMilliseconds = value.ElapsedMilliseconds,
                    GeneratedTokens = value.GeneratedTokens,
                    ResponseCharacters = value.ResponseCharacters,
                    ResponseText = value.ResponseText ?? string.Empty
                });
                while (_records.Count > MaximumRecords) _records.RemoveAt(0);
                try
                {
                    Persist();
                }
                catch
                {
                    _records.Clear();
                    _records.AddRange(previous);
                    throw;
                }
            }
        }

        private void Load()
        {
            if (!File.Exists(_path)) return;
            if (new FileInfo(_path).Length > MaximumHistoryBytes)
                throw new InvalidDataException("Benchmark history exceeds its size limit.");
            string[] lines = File.ReadAllLines(_path, new UTF8Encoding(false, true));
            bool legacy = lines.Length > 0 && lines[0] == LegacyHeader;
            if (lines.Length == 0 || (!legacy && lines[0] != Header) || lines.Length - 1 > MaximumRecords)
                throw new InvalidDataException("Benchmark history header or count is invalid.");
            for (int i = 1; i < lines.Length; i++)
            {
                string[] parts = lines[i].Split('\t');
                long elapsed, tokens, characters;
                if (parts.Length != (legacy ? 4 : 5) ||
                    !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out elapsed) ||
                    !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out tokens) ||
                    !long.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out characters))
                    throw new InvalidDataException("Benchmark history contains an invalid record.");
                string modelId;
                byte[] modelIdBytes;
                try { modelIdBytes = Convert.FromBase64String(parts[0]); }
                catch (FormatException) { throw new InvalidDataException("Benchmark model identifier is malformed."); }
                try { modelId = new UTF8Encoding(false, true).GetString(modelIdBytes); }
                catch (DecoderFallbackException) { throw new InvalidDataException("Benchmark model identifier is not valid UTF-8."); }
                string response = string.Empty;
                if (!legacy)
                {
                    byte[] responseBytes;
                    try { responseBytes = Convert.FromBase64String(parts[4]); }
                    catch (FormatException) { throw new InvalidDataException("Benchmark response sample is malformed."); }
                    try { response = new UTF8Encoding(false, true).GetString(responseBytes); }
                    catch (DecoderFallbackException) { throw new InvalidDataException("Benchmark response sample is not valid UTF-8."); }
                    if (response.Length > 4096 || response.IndexOf('\0') >= 0)
                        throw new InvalidDataException("Benchmark response sample exceeds its size limit or contains NUL.");
                }
                if (ModelCatalog.Find(modelId) == null || elapsed < 0 || tokens < 0 || characters < 0)
                    throw new InvalidDataException("Benchmark history contains unsupported values.");
                _records.Add(new BenchmarkRunRecord { ModelId = modelId, ElapsedMilliseconds = elapsed,
                    GeneratedTokens = tokens, ResponseCharacters = (int)Math.Min(int.MaxValue, characters),
                    ResponseText = response });
            }
        }

        private void Persist()
        {
            Recover();
            StringBuilder content = new StringBuilder(Header).Append('\n');
            foreach (BenchmarkRunRecord value in _records)
                content.Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(value.ModelId))).Append('\t')
                    .Append(value.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture)).Append('\t')
                    .Append(value.GeneratedTokens.ToString(CultureInfo.InvariantCulture)).Append('\t')
                    .Append(value.ResponseCharacters.ToString(CultureInfo.InvariantCulture)).Append('\t')
                    .Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(value.ResponseText ?? string.Empty))).Append('\n');
            byte[] bytes = new UTF8Encoding(false, true).GetBytes(content.ToString());
            if (bytes.Length > MaximumHistoryBytes)
                throw new InvalidDataException("Benchmark history exceeds its maximum file size. Remove older results before adding another.");
            using (FileStream stream = new FileStream(_temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (File.Exists(_backup)) File.Delete(_backup);
            if (File.Exists(_path)) File.Move(_path, _backup);
            try
            {
                File.Move(_temporary, _path);
            }
            catch
            {
                if (!File.Exists(_path) && File.Exists(_backup)) File.Move(_backup, _path);
                throw;
            }

            // The new file is committed. Failure to remove an obsolete backup
            // must not report a failed save or roll back in-memory state.
            try { if (File.Exists(_backup)) File.Delete(_backup); }
            catch { }
        }

        private void Recover()
        {
            if (File.Exists(_backup))
            {
                if (File.Exists(_path))
                {
                    // The live file is the committed version; stale backup
                    // cleanup is best-effort and must not disable this store.
                    try { File.Delete(_backup); }
                    catch { }
                }
                else
                {
                    File.Move(_backup, _path);
                }
            }
            // A valid live store is usable even if its stale write temp cannot
            // be removed; new writes replace the temp atomically.
            try { if (File.Exists(_temporary)) File.Delete(_temporary); }
            catch { }
        }
    }

    internal static class ConversationSaveStatus
    {
        public static string Format(string status, string storageError)
        {
            string value = status ?? string.Empty;
            if (storageError != null &&
                storageError.StartsWith("Autosave failed:", StringComparison.Ordinal))
                return value + " · conversation changes not saved";
            return value;
        }
    }

    internal sealed class ToolResultState
    {
        private string _rawText = string.Empty;

        public void Set(string value)
        {
            _rawText = value ?? string.Empty;
        }

        public void Clear()
        {
            _rawText = string.Empty;
        }

        public string GetPromptText()
        {
            string value = _rawText ?? string.Empty;
            return string.IsNullOrWhiteSpace(value) ? string.Empty : value;
        }

        public string GetDisplayText(int maxColumns)
        {
            return string.IsNullOrWhiteSpace(_rawText)
                ? "No result."
                : UiTextLayout.WrapText(_rawText, maxColumns);
        }
    }

    internal static class UiTextLayout
    {
        public static int GetDisplayWidth(string text)
        {
            if (string.IsNullOrEmpty(text))
                return 0;

            int width = 0;
            TextElementEnumerator elements = StringInfo.GetTextElementEnumerator(text);
            while (elements.MoveNext())
                width += GetElementWidth(elements.GetTextElement());
            return width;
        }

        public static string Truncate(string text, int maxColumns)
        {
            text = text ?? string.Empty;
            maxColumns = Math.Max(1, maxColumns);
            if (GetDisplayWidth(text) <= maxColumns)
                return text;

            int remaining = maxColumns - 1;
            StringBuilder result = new StringBuilder();
            TextElementEnumerator elements = StringInfo.GetTextElementEnumerator(text);
            while (elements.MoveNext())
            {
                string element = elements.GetTextElement();
                int elementWidth = GetElementWidth(element);
                if (elementWidth > remaining)
                    break;
                result.Append(element);
                remaining -= elementWidth;
            }
            return result.Append("…").ToString();
        }

        public static string WrapText(string text, int maxColumns)
        {
            maxColumns = Math.Max(1, maxColumns);
            string[] paragraphs = (text ?? string.Empty).Replace("\r", string.Empty).Split('\n');
            List<string> lines = new List<string>();

            foreach (string paragraph in paragraphs)
            {
                if (paragraph.Length == 0)
                {
                    lines.Add(string.Empty);
                    continue;
                }

                List<string> tokens = new List<string>();
                StringBuilder token = new StringBuilder();
                bool tokenIsWhitespace = false;
                bool hasToken = false;
                TextElementEnumerator sourceElements = StringInfo.GetTextElementEnumerator(paragraph);
                while (sourceElements.MoveNext())
                {
                    string element = sourceElements.GetTextElement();
                    bool isWhitespace = element.Length > 0 && char.IsWhiteSpace(element[0]);
                    if (hasToken && isWhitespace != tokenIsWhitespace)
                    {
                        tokens.Add(token.ToString());
                        token.Length = 0;
                        hasToken = false;
                    }

                    if (!hasToken)
                    {
                        tokenIsWhitespace = isWhitespace;
                        hasToken = true;
                    }
                    token.Append(element);
                }
                if (hasToken)
                    tokens.Add(token.ToString());

                StringBuilder line = new StringBuilder();
                int lineWidth = 0;
                foreach (string part in tokens)
                {
                    if (part.Length > 0 && char.IsWhiteSpace(part[0]))
                    {
                        TextElementEnumerator whitespace = StringInfo.GetTextElementEnumerator(part);
                        while (whitespace.MoveNext())
                        {
                            string element = whitespace.GetTextElement();
                            if (element == "\t")
                            {
                                // Expand tabs to four-column stops so code indentation
                                // survives the renderer's text layout.
                                int spaces = 4 - (lineWidth % 4);
                                if (lineWidth > 0 && lineWidth + spaces > maxColumns)
                                {
                                    lines.Add(line.ToString());
                                    line.Length = 0;
                                    lineWidth = 0;
                                }
                                line.Append(' ', spaces);
                                lineWidth += spaces;
                                continue;
                            }

                            int whitespaceWidth = GetElementWidth(element);
                            if (lineWidth > 0 && lineWidth + whitespaceWidth > maxColumns)
                            {
                                lines.Add(line.ToString());
                                line.Length = 0;
                                lineWidth = 0;
                            }
                            line.Append(element);
                            lineWidth += whitespaceWidth;
                        }
                        continue;
                    }

                    int partWidth = GetDisplayWidth(part);
                    if (lineWidth > 0 && lineWidth + partWidth > maxColumns)
                    {
                        lines.Add(line.ToString());
                        line.Length = 0;
                        lineWidth = 0;
                    }

                    TextElementEnumerator wordElements = StringInfo.GetTextElementEnumerator(part);
                    while (wordElements.MoveNext())
                    {
                        string element = wordElements.GetTextElement();
                        int elementWidth = GetElementWidth(element);
                        if (lineWidth > 0 && lineWidth + elementWidth > maxColumns)
                        {
                            lines.Add(line.ToString());
                            line.Length = 0;
                            lineWidth = 0;
                        }

                        line.Append(element);
                        lineWidth += elementWidth;
                    }
                }

                lines.Add(line.ToString());
            }

            return string.Join("\n", lines.ToArray());
        }

        private static int GetElementWidth(string element)
        {
            if (string.IsNullOrEmpty(element))
                return 0;

            int maximumWidth = 0;
            for (int index = 0; index < element.Length; index++)
            {
                int codePoint;
                if (char.IsHighSurrogate(element[index]) && index + 1 < element.Length &&
                    char.IsLowSurrogate(element[index + 1]))
                {
                    codePoint = char.ConvertToUtf32(element[index], element[index + 1]);
                    index++;
                }
                else
                {
                    codePoint = element[index];
                }

                UnicodeCategory category;
                try
                {
                    category = CharUnicodeInfo.GetUnicodeCategory(char.ConvertFromUtf32(codePoint), 0);
                }
                catch (ArgumentException)
                {
                    maximumWidth = Math.Max(maximumWidth, 1);
                    continue;
                }

                if (category == UnicodeCategory.NonSpacingMark ||
                    category == UnicodeCategory.EnclosingMark ||
                    category == UnicodeCategory.Format ||
                    codePoint == 0x200D ||
                    codePoint == 0xFE0E ||
                    codePoint == 0xFE0F)
                    continue;

                maximumWidth = Math.Max(maximumWidth, IsWideCodePoint(codePoint) ? 2 : 1);
            }

            return maximumWidth;
        }

        private static bool IsWideCodePoint(int value)
        {
            return (value >= 0x1100 && value <= 0x115F) ||
                (value >= 0x2E80 && value <= 0xA4CF && value != 0x303F) ||
                (value >= 0xAC00 && value <= 0xD7A3) ||
                (value >= 0xF900 && value <= 0xFAFF) ||
                (value >= 0xFE10 && value <= 0xFE19) ||
                (value >= 0xFE30 && value <= 0xFE6F) ||
                (value >= 0xFF01 && value <= 0xFF60) ||
                (value >= 0xFFE0 && value <= 0xFFE6) ||
                (value >= 0x1F300 && value <= 0x1FAFF) ||
                (value >= 0x20000 && value <= 0x3FFFD);
        }
    }

}