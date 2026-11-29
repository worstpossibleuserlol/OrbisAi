using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace OrbisAI.UI
{
    internal enum StoredMessageRole : byte
    {
        System = 0,
        User = 1,
        Assistant = 2
    }

    internal sealed class StoredMessage
    {
        public StoredMessageRole Role;
        public string Text;
    }

    internal sealed class StoredConversation
    {
        public ulong Id;
        public ulong UpdatedAtUnix;
        public string Title;
        // Loaded from ORBA headers or populated by the lightweight history index.
        public int MessageCount;
        public readonly List<StoredMessage> Messages = new List<StoredMessage>();
    }

    // Binary format intentionally matches src/storage/conversation_codec.cpp:
    // ORBA, version 1, id, timestamp, title length, message count, UTF-8 title,
    // then role/length/UTF-8 text records. All integers are little-endian.
    internal sealed class ConversationStore
    {
        private const ushort FormatVersion = 1;
        private const int MaxTitleBytes = 120;
        internal const int MaxMessages = 512;
        private const int MaxMessageBytes = 256 * 1024;
        private const int MaxTotalTextBytes = 2 * 1024 * 1024;

        private static readonly byte[] Magic = { (byte)'O', (byte)'R', (byte)'B', (byte)'A' };
        private static readonly byte[] IndexMagic = { (byte)'O', (byte)'R', (byte)'B', (byte)'I' };
        private const ushort IndexFormatVersion = 1;
        private const int MaximumIndexedConversations = 100000;
        private const int IndexDigestBytes = 32;
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private readonly string _directory;
        private readonly string _indexPath;
        private readonly HashSet<ulong> _reservedIds = new HashSet<ulong>();
        private readonly List<string> _indexWarnings = new List<string>();

        public ConversationStore(string directory)
        {
            if (string.IsNullOrEmpty(directory))
                throw new ArgumentException("A conversation directory is required.", "directory");

            _directory = directory;
            _indexPath = Path.Combine(_directory, "index.orbi");
            Directory.CreateDirectory(_directory);
            RecoverInterruptedWrites();
            RecoverIndex();
        }

        internal static bool CanAppendMessage(int currentMessageCount)
        {
            return currentMessageCount >= 0 && currentMessageCount < MaxMessages;
        }

        internal static bool CanAppendTurn(int currentMessageCount)
        {
            return currentMessageCount >= 0 && currentMessageCount <= MaxMessages - 2;
        }

        public StoredConversation Create(string title)
        {
            // Validate/normalize user text before reserving an identifier. Invalid
            // Unicode must not leave an unreachable reservation in this store.
            string normalizedTitle = NormalizeTitle(title);
            ulong id;
            do
            {
                id = BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(), 0);
            }
            while (id == 0 || File.Exists(GetPath(id)) || !_reservedIds.Add(id));

            return new StoredConversation
            {
                Id = id,
                UpdatedAtUnix = UnixNow(),
                Title = normalizedTitle
            };
        }

        // Return compact metadata from the checksummed index. Transcript bodies are
        // loaded only when a History search needs them or the user opens a conversation.
        public IList<StoredConversation> List(out IList<string> warnings)
        {
            List<StoredConversation> result;
            string error;
            if (!TryReadIndex(true, out result, out error))
                result = RebuildIndex();

            warnings = new List<string>(_indexWarnings).AsReadOnly();
            result.Sort(delegate(StoredConversation left, StoredConversation right)
            {
                return right.UpdatedAtUnix.CompareTo(left.UpdatedAtUnix);
            });
            return result.AsReadOnly();
        }

        public StoredConversation Load(ulong id)
        {
            string path = GetPath(id);
            if (!File.Exists(path))
                return null;

            StoredConversation conversation = ReadConversation(path);
            if (conversation.Id != id)
                throw new InvalidDataException("Conversation filename does not match its stored identifier.");
            return conversation;
        }

        public void Save(StoredConversation conversation)
        {
            Validate(conversation);
            // Resolve any interrupted earlier save before starting a replacement;
            // otherwise a retry could delete the only remaining committed backup.
            RecoverInterruptedWrites();
            // Keep caller-visible metadata unchanged until the archive replacement
            // has committed. Encoding or filesystem failures must not mutate the
            // in-memory conversation timestamp/message count.
            ulong updatedAtUnix = UnixNow();
            int messageCount = conversation.Messages.Count;

            string target = GetPath(conversation.Id);
            string temporary = target + ".tmp";
            string backup = target + ".bak";

            byte[] titleBytes = StrictUtf8.GetBytes(conversation.Title ?? string.Empty);
            int totalTextBytes = titleBytes.Length;
            List<byte[]> messageBytes = new List<byte[]>(conversation.Messages.Count);

            foreach (StoredMessage message in conversation.Messages)
            {
                byte[] bytes = StrictUtf8.GetBytes(message.Text ?? string.Empty);
                totalTextBytes += bytes.Length;
                if (bytes.Length > MaxMessageBytes || totalTextBytes > MaxTotalTextBytes)
                    throw new InvalidDataException("Conversation text exceeds storage limits.");
                messageBytes.Add(bytes);
            }

            using (FileStream stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            using (BinaryWriter writer = new BinaryWriter(stream, StrictUtf8))
            {
                writer.Write(Magic);
                writer.Write(FormatVersion);
                writer.Write(conversation.Id);
                writer.Write(updatedAtUnix);
                writer.Write((ushort)titleBytes.Length);
                writer.Write((ushort)messageCount);
                writer.Write(titleBytes);

                for (int i = 0; i < conversation.Messages.Count; i++)
                {
                    writer.Write((byte)conversation.Messages[i].Role);
                    writer.Write((uint)messageBytes[i].Length);
                    writer.Write(messageBytes[i]);
                }

                writer.Flush();
                stream.Flush(true);
            }

            // Use a same-directory backup transaction rather than deleting the old
            // conversation first. RecoverInterruptedWrites restores the backup if
            // power is lost between the two renames.
            if (File.Exists(backup))
                File.Delete(backup);

            if (File.Exists(target))
            {
                File.Move(target, backup);
                try
                {
                    File.Move(temporary, target);
                }
                catch
                {
                    if (!File.Exists(target) && File.Exists(backup))
                        File.Move(backup, target);
                    throw;
                }

                // A committed ORBA record remains authoritative if obsolete
                // backup cleanup fails after the atomic rename.
                try { if (File.Exists(backup)) File.Delete(backup); }
                catch { }
            }
            else
            {
                File.Move(temporary, target);
            }

            conversation.UpdatedAtUnix = updatedAtUnix;
            conversation.MessageCount = messageCount;
            _reservedIds.Remove(conversation.Id);

            // ORBA is authoritative. If the derived index cannot be updated,
            // discard it so the next List() call rebuilds rather than serving stale data.
            UpdateIndexEntry(conversation);
        }

        public bool Delete(ulong id)
        {
            string path = GetPath(id);
            string backup = path + ".bak";
            string temporary = path + ".tmp";
            if (!File.Exists(path) && !File.Exists(backup))
                return false;

            // Delete the backup first. RecoverInterruptedWrites treats a backup
            // without a live archive as the last committed copy and would otherwise
            // resurrect a conversation deleted after a best-effort backup cleanup.
            if (File.Exists(backup))
                File.Delete(backup);
            if (File.Exists(path))
                File.Delete(path);

            // A temp archive is never committed data and can be discarded best-effort.
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch { }

            _reservedIds.Remove(id);
            RemoveIndexEntry(id);
            return true;
        }

        public void Rename(ulong id, string newTitle)
        {
            StoredConversation conversation = Load(id);
            if (conversation == null)
                throw new FileNotFoundException("Conversation was not found.", GetPath(id));

            conversation.Title = NormalizeTitle(newTitle);
            Save(conversation);
        }

        public long GetUsedBytes()
        {
            long total = 0;
            string[] patterns = { "*.orba", "*.orba.bak", "*.orba.tmp" };
            foreach (string pattern in patterns)
                foreach (string path in Directory.GetFiles(_directory, pattern))
                    total = checked(total + new FileInfo(path).Length);

            string[] indexFiles = { _indexPath, _indexPath + ".bak", _indexPath + ".tmp" };
            foreach (string path in indexFiles)
                if (File.Exists(path))
                    total = checked(total + new FileInfo(path).Length);
            return total;
        }

        public string Export(ulong id, string destinationPath)
        {
            string source = GetPath(id);
            if (!File.Exists(source))
                throw new FileNotFoundException("Conversation was not found.", source);
            if (string.IsNullOrWhiteSpace(destinationPath))
                throw new ArgumentException("An export destination is required.", "destinationPath");

            // Validate both the archive structure and its filename/ID pairing
            // before copying it outside the application's store.
            StoredConversation archived = ReadConversation(source);
            if (archived.Id != id)
                throw new InvalidDataException("Conversation filename does not match its stored identifier.");
            string destination = Path.GetFullPath(destinationPath);
            if (!string.Equals(Path.GetExtension(destination), ".orba", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Conversation exports must use the .orba extension.");
            if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase))
                throw new IOException("The export destination cannot replace the source conversation.");
            string directory = Path.GetDirectoryName(destination);
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
                throw new DirectoryNotFoundException("The export destination folder does not exist.");
            if (File.Exists(destination))
                throw new IOException("The export destination already exists.");
            string temporary = destination + ".tmp";
            if (File.Exists(temporary))
            {
                try { File.Delete(temporary); }
                catch (Exception cleanupError)
                {
                    throw new IOException("An unfinished export file could not be cleared from the destination.", cleanupError);
                }
            }

            try
            {
                using (FileStream input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (FileStream output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    input.CopyTo(output);
                    output.Flush(true);
                }
                File.Move(temporary, destination);
                return destination;
            }
            finally
            {
                // Temp cleanup must not mask an export/write failure. Leftovers
                // are disposable and are ignored by committed-file readers.
                try { if (File.Exists(temporary)) File.Delete(temporary); }
                catch { }
            }
        }

        public StoredConversation Import(string sourcePath)
        {
            if (string.IsNullOrWhiteSpace(sourcePath))
                throw new ArgumentException("An import source is required.", "sourcePath");
            string source = Path.GetFullPath(sourcePath);
            if (!File.Exists(source))
                throw new FileNotFoundException("The conversation archive does not exist.", source);
            if (!string.Equals(Path.GetExtension(source), ".orba", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Only ORBA conversation archives can be imported.");

            FileInfo info = new FileInfo(source);
            if (info.Length < 24 || info.Length > 10L * 1024L * 1024L)
                throw new InvalidDataException("The conversation archive has an invalid size.");

            // ReadConversation validates magic, version, UTF-8, message roles,
            // per-message limits and the complete file before the new record is saved.
            StoredConversation imported = ReadConversation(source);
            StoredConversation copy = Create(BuildImportedTitle(imported.Title));
            try
            {
                foreach (StoredMessage message in imported.Messages)
                {
                    copy.Messages.Add(new StoredMessage { Role = message.Role, Text = message.Text });
                }
                Save(copy);
                return copy;
            }
            catch
            {
                // Imports are one-shot operations. If persistence fails, release
                // the ID reserved by Create() so repeated failed imports do not
                // grow the in-memory reservation set indefinitely.
                if (!File.Exists(GetPath(copy.Id)))
                    _reservedIds.Remove(copy.Id);
                throw;
            }
        }

        private static string BuildImportedTitle(string originalTitle)
        {
            const string suffix = " (imported)";
            int maxPrefixBytes = MaxTitleBytes - StrictUtf8.GetByteCount(suffix);
            string value = (originalTitle ?? string.Empty).Trim();
            StringBuilder prefix = new StringBuilder();
            int byteCount = 0;

            // Preserve complete UTF-8 characters while reserving room for the suffix.
            for (int index = 0; index < value.Length;)
            {
                int characterLength = char.IsHighSurrogate(value[index]) &&
                    index + 1 < value.Length && char.IsLowSurrogate(value[index + 1]) ? 2 : 1;
                string character = value.Substring(index, characterLength);
                int characterBytes = StrictUtf8.GetByteCount(character);
                if (byteCount + characterBytes > maxPrefixBytes)
                    break;

                prefix.Append(character);
                byteCount += characterBytes;
                index += characterLength;
            }

            return NormalizeTitle(prefix.ToString() + suffix);
        }

        private StoredConversation ReadConversation(string path)
        {
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (BinaryReader reader = new BinaryReader(stream, StrictUtf8))
            {
                byte[] magic = reader.ReadBytes(4);
                if (magic.Length != 4 || !Magic.SequenceEqual(magic))
                    throw new InvalidDataException("Invalid conversation header.");

                ushort version = reader.ReadUInt16();
                if (version != FormatVersion)
                    throw new InvalidDataException("Unsupported conversation version.");

                StoredConversation conversation = new StoredConversation();
                conversation.Id = reader.ReadUInt64();
                conversation.UpdatedAtUnix = reader.ReadUInt64();

                ushort titleLength = reader.ReadUInt16();
                ushort messageCount = reader.ReadUInt16();
                if (titleLength > MaxTitleBytes || messageCount > MaxMessages)
                    throw new InvalidDataException("Conversation header exceeds storage limits.");

                conversation.MessageCount = messageCount;
                conversation.Title = StrictUtf8.GetString(ReadExact(reader, titleLength));
                int totalTextBytes = titleLength;

                for (int i = 0; i < messageCount; i++)
                {
                    byte role = reader.ReadByte();
                    uint length = reader.ReadUInt32();
                    if (role > (byte)StoredMessageRole.Assistant ||
                        length > MaxMessageBytes ||
                        length > MaxTotalTextBytes - totalTextBytes)
                        throw new InvalidDataException("Conversation message is invalid or too large.");

                    byte[] text = ReadExact(reader, (int)length);
                    totalTextBytes += text.Length;
                    conversation.Messages.Add(new StoredMessage
                    {
                        Role = (StoredMessageRole)role,
                        Text = StrictUtf8.GetString(text)
                    });
                }

                if (stream.Position != stream.Length)
                    throw new InvalidDataException("Unexpected trailing data.");

                Validate(conversation);
                return conversation;
            }
        }

        private static byte[] ReadExact(BinaryReader reader, int length)
        {
            byte[] bytes = reader.ReadBytes(length);
            if (bytes.Length != length)
                throw new EndOfStreamException("Conversation data is truncated.");
            return bytes;
        }

        private void RecoverIndex()
        {
            string temporary = _indexPath + ".tmp";
            string backup = _indexPath + ".bak";
            // The index is derived data and can be rebuilt from ORBA files.
            // Stale temp/backup cleanup must not block history startup.
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch { }
            try { if (File.Exists(backup)) File.Delete(backup); }
            catch { }

            string error;
            List<StoredConversation> ignored;
            if (!TryReadIndex(true, out ignored, out error))
                RebuildIndex();
        }

        private List<StoredConversation> RebuildIndex()
        {
            List<StoredConversation> result = new List<StoredConversation>();
            List<string> issues = new List<string>();
            foreach (string path in Directory.GetFiles(_directory, "*.orba"))
            {
                try
                {
                    StoredConversation conversation = ReadConversation(path);
                    if (!string.Equals(Path.GetFullPath(path), Path.GetFullPath(GetPath(conversation.Id)),
                        StringComparison.Ordinal))
                        throw new InvalidDataException("Conversation filename does not match its stored identifier.");
                    result.Add(CreateSummary(conversation));
                }
                catch (Exception error)
                {
                    issues.Add(Path.GetFileName(path) + ": " + error.Message);
                }
            }

            result.Sort(delegate(StoredConversation left, StoredConversation right)
            {
                return right.UpdatedAtUnix.CompareTo(left.UpdatedAtUnix);
            });

            _indexWarnings.Clear();
            _indexWarnings.AddRange(issues);
            try
            {
                WriteIndex(result);
            }
            catch (Exception error)
            {
                _indexWarnings.Add("Conversation index could not be saved; history will be rebuilt when needed: " + error.Message);
                try { if (File.Exists(_indexPath)) File.Delete(_indexPath); } catch { }
            }
            return result;
        }

        private bool TryReadIndex(bool verifyFiles, out List<StoredConversation> entries, out string error)
        {
            entries = new List<StoredConversation>();
            error = null;
            if (!File.Exists(_indexPath))
            {
                error = "Conversation index is missing.";
                return false;
            }

            try
            {
                byte[] bytes = File.ReadAllBytes(_indexPath);
                if (bytes.Length < 4 + 2 + 4 + IndexDigestBytes || bytes.Length > 16 * 1024 * 1024)
                    throw new InvalidDataException("Conversation index size is invalid.");

                int payloadLength = bytes.Length - IndexDigestBytes;
                byte[] payload = new byte[payloadLength];
                Buffer.BlockCopy(bytes, 0, payload, 0, payloadLength);
                byte[] expectedDigest = new byte[IndexDigestBytes];
                Buffer.BlockCopy(bytes, payloadLength, expectedDigest, 0, IndexDigestBytes);
                byte[] actualDigest;
                using (SHA256 sha = SHA256.Create())
                    actualDigest = sha.ComputeHash(payload);
                if (!ByteArraysEqual(expectedDigest, actualDigest))
                    throw new InvalidDataException("Conversation index checksum mismatch.");

                using (MemoryStream memory = new MemoryStream(payload, false))
                using (BinaryReader reader = new BinaryReader(memory, StrictUtf8))
                {
                    byte[] magic = reader.ReadBytes(4);
                    if (magic.Length != 4 || !IndexMagic.SequenceEqual(magic))
                        throw new InvalidDataException("Invalid conversation index header.");
                    if (reader.ReadUInt16() != IndexFormatVersion)
                        throw new InvalidDataException("Unsupported conversation index version.");

                    uint count = reader.ReadUInt32();
                    if (count > MaximumIndexedConversations)
                        throw new InvalidDataException("Conversation index contains too many entries.");

                    HashSet<ulong> identifiers = new HashSet<ulong>();
                    for (uint i = 0; i < count; i++)
                    {
                        ulong id = reader.ReadUInt64();
                        ulong updatedAt = reader.ReadUInt64();
                        long fileLength = reader.ReadInt64();
                        long lastWriteTicks = reader.ReadInt64();
                        ushort messageCount = reader.ReadUInt16();
                        ushort titleLength = reader.ReadUInt16();
                        if (id == 0 || fileLength <= 0 || messageCount > MaxMessages ||
                            titleLength > MaxTitleBytes || !identifiers.Add(id))
                            throw new InvalidDataException("Conversation index contains an invalid entry.");

                        string title = StrictUtf8.GetString(ReadExact(reader, titleLength));
                        if (verifyFiles)
                        {
                            string path = GetPath(id);
                            if (!File.Exists(path))
                                throw new InvalidDataException("Conversation index references a missing file.");
                            FileInfo info = new FileInfo(path);
                            if (info.Length != fileLength || info.LastWriteTimeUtc.Ticks != lastWriteTicks)
                                throw new InvalidDataException("Conversation index is stale.");
                            using (FileStream headerStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                            using (BinaryReader headerReader = new BinaryReader(headerStream, StrictUtf8))
                            {
                                byte[] headerMagic = headerReader.ReadBytes(4);
                                if (headerMagic.Length != 4 || !Magic.SequenceEqual(headerMagic) ||
                                    headerReader.ReadUInt16() != FormatVersion ||
                                    headerReader.ReadUInt64() != id ||
                                    headerReader.ReadUInt64() != updatedAt)
                                    throw new InvalidDataException("Conversation index does not match the ORBA file header.");
                            }
                        }

                        entries.Add(new StoredConversation
                        {
                            Id = id,
                            UpdatedAtUnix = updatedAt,
                            Title = title,
                            MessageCount = messageCount
                        });
                    }

                    if (memory.Position != memory.Length)
                        throw new InvalidDataException("Conversation index contains trailing data.");
                }

                if (verifyFiles && Directory.GetFiles(_directory, "*.orba").Length != entries.Count)
                    throw new InvalidDataException("Conversation index does not cover every stored file.");

                entries.Sort(delegate(StoredConversation left, StoredConversation right)
                {
                    return right.UpdatedAtUnix.CompareTo(left.UpdatedAtUnix);
                });
                return true;
            }
            catch (Exception exception)
            {
                entries.Clear();
                error = exception.Message;
                return false;
            }
        }

        private void UpdateIndexEntry(StoredConversation conversation)
        {
            try
            {
                List<StoredConversation> entries;
                string error;
                if (!TryReadIndex(false, out entries, out error))
                {
                    RebuildIndex();
                    return;
                }

                entries.RemoveAll(delegate(StoredConversation entry) { return entry.Id == conversation.Id; });
                entries.Add(CreateSummary(conversation));
                WriteIndex(entries);
            }
            catch (Exception error)
            {
                _indexWarnings.Add("Conversation index update failed: " + error.Message);
                try { if (File.Exists(_indexPath)) File.Delete(_indexPath); } catch { }
            }
        }

        private void RemoveIndexEntry(ulong id)
        {
            try
            {
                List<StoredConversation> entries;
                string error;
                if (!TryReadIndex(false, out entries, out error))
                {
                    RebuildIndex();
                    return;
                }

                entries.RemoveAll(delegate(StoredConversation entry) { return entry.Id == id; });
                WriteIndex(entries);
            }
            catch (Exception error)
            {
                _indexWarnings.Add("Conversation index update failed: " + error.Message);
                try { if (File.Exists(_indexPath)) File.Delete(_indexPath); } catch { }
            }
        }

        private void WriteIndex(IList<StoredConversation> entries)
        {
            if (entries.Count > MaximumIndexedConversations)
                throw new InvalidDataException("Too many conversations to index.");

            byte[] payload;
            using (MemoryStream memory = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(memory, StrictUtf8))
            {
                writer.Write(IndexMagic);
                writer.Write(IndexFormatVersion);
                writer.Write((uint)entries.Count);
                List<StoredConversation> ordered = entries.OrderByDescending(
                    delegate(StoredConversation item) { return item.UpdatedAtUnix; }).ToList();
                foreach (StoredConversation entry in ordered)
                {
                    if (entry.Id == 0 || entry.MessageCount < 0 || entry.MessageCount > MaxMessages)
                        throw new InvalidDataException("Cannot index an invalid conversation summary.");
                    byte[] titleBytes = StrictUtf8.GetBytes(entry.Title ?? string.Empty);
                    if (titleBytes.Length > MaxTitleBytes)
                        throw new InvalidDataException("Cannot index an oversized conversation title.");
                    string path = GetPath(entry.Id);
                    FileInfo info = new FileInfo(path);
                    if (!info.Exists)
                        throw new FileNotFoundException("Conversation disappeared while the index was being written.", path);
                    writer.Write(entry.Id);
                    writer.Write(entry.UpdatedAtUnix);
                    writer.Write(info.Length);
                    writer.Write(info.LastWriteTimeUtc.Ticks);
                    writer.Write((ushort)entry.MessageCount);
                    writer.Write((ushort)titleBytes.Length);
                    writer.Write(titleBytes);
                }
                writer.Flush();
                payload = memory.ToArray();
            }

            byte[] digest;
            using (SHA256 sha = SHA256.Create())
                digest = sha.ComputeHash(payload);

            string temporary = _indexPath + ".tmp";
            string backup = _indexPath + ".bak";
            try
            {
                using (FileStream stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    stream.Write(payload, 0, payload.Length);
                    stream.Write(digest, 0, digest.Length);
                    stream.Flush(true);
                }

                if (File.Exists(backup))
                    File.Delete(backup);
                if (File.Exists(_indexPath))
                    File.Move(_indexPath, backup);
                try
                {
                    File.Move(temporary, _indexPath);
                }
                catch
                {
                    if (!File.Exists(_indexPath) && File.Exists(backup))
                        File.Move(backup, _indexPath);
                    throw;
                }

                // The index is derived data; failed backup cleanup must not turn
                // a successful index replacement into a failed conversation save.
                try { if (File.Exists(backup)) File.Delete(backup); }
                catch { }
            }
            finally
            {
                // Temp cleanup must not mask an export/write failure. Leftovers
                // are disposable and are ignored by committed-file readers.
                try { if (File.Exists(temporary)) File.Delete(temporary); }
                catch { }
            }
        }

        private static StoredConversation CreateSummary(StoredConversation conversation)
        {
            return new StoredConversation
            {
                Id = conversation.Id,
                UpdatedAtUnix = conversation.UpdatedAtUnix,
                Title = conversation.Title,
                MessageCount = conversation.Messages.Count > 0
                    ? conversation.Messages.Count : conversation.MessageCount
            };
        }

        private static bool ByteArraysEqual(byte[] left, byte[] right)
        {
            if (left == null || right == null || left.Length != right.Length)
                return false;
            for (int i = 0; i < left.Length; i++)
                if (left[i] != right[i])
                    return false;
            return true;
        }

        private void RecoverInterruptedWrites()
        {
            foreach (string backup in Directory.GetFiles(_directory, "*.orba.bak"))
            {
                string target = backup.Substring(0, backup.Length - 4);
                if (File.Exists(target))
                {
                    try { File.Delete(backup); }
                    catch { }
                }
                else
                {
                    File.Move(backup, target);
                }
            }

            foreach (string temporary in Directory.GetFiles(_directory, "*.orba.tmp"))
            {
                // A stale temp file is never authoritative; the committed ORBA
                // file remains usable even if the filesystem refuses cleanup.
                try { File.Delete(temporary); }
                catch { }
            }
        }

        private string GetPath(ulong id)
        {
            if (id == 0)
                throw new ArgumentOutOfRangeException("id", "Conversation ID must be non-zero.");
            return Path.Combine(_directory, id.ToString("D20") + ".orba");
        }

        private static void Validate(StoredConversation conversation)
        {
            if (conversation == null)
                throw new ArgumentNullException("conversation");
            if (conversation.Id == 0)
                throw new InvalidDataException("Conversation ID must be non-zero.");
            if (conversation.Messages.Count > MaxMessages)
                throw new InvalidDataException("Conversation contains too many messages.");

            string title = conversation.Title ?? string.Empty;
            if (title.IndexOf('\0') >= 0)
                throw new InvalidDataException("Conversation titles cannot contain embedded NUL characters.");
            int titleBytes = StrictUtf8.GetByteCount(title);
            if (titleBytes > MaxTitleBytes)
                throw new InvalidDataException("Conversation title exceeds 120 UTF-8 bytes.");

            int total = titleBytes;
            foreach (StoredMessage message in conversation.Messages)
            {
                if (message == null || (byte)message.Role > (byte)StoredMessageRole.Assistant)
                    throw new InvalidDataException("Conversation contains an invalid message role.");

                string messageText = message.Text ?? string.Empty;
                if (messageText.IndexOf('\0') >= 0)
                    throw new InvalidDataException("Conversation messages cannot contain embedded NUL characters.");
                int bytes = StrictUtf8.GetByteCount(messageText);
                total += bytes;
                if (bytes > MaxMessageBytes || total > MaxTotalTextBytes)
                    throw new InvalidDataException("Conversation text exceeds storage limits.");
            }
        }

        private static string NormalizeTitle(string title)
        {
            string value = (title ?? string.Empty).Trim();
            if (value.Length == 0)
                value = "New conversation";
            if (value.IndexOf('\0') >= 0 || value.IndexOf('\r') >= 0 ||
                value.IndexOf('\n') >= 0 || value.IndexOf('\t') >= 0)
                throw new InvalidDataException("Conversation titles cannot contain NUL characters or line breaks.");

            if (StrictUtf8.GetByteCount(value) <= MaxTitleBytes)
                return value;

            StringBuilder safe = new StringBuilder();
            int byteCount = 0;
            for (int index = 0; index < value.Length;)
            {
                int characterLength = char.IsHighSurrogate(value[index]) &&
                    index + 1 < value.Length && char.IsLowSurrogate(value[index + 1]) ? 2 : 1;
                string character = value.Substring(index, characterLength);
                int characterBytes = StrictUtf8.GetByteCount(character);
                if (byteCount + characterBytes > MaxTitleBytes)
                    break;

                safe.Append(character);
                byteCount += characterBytes;
                index += characterLength;
            }

            return safe.Length == 0 ? "New conversation" : safe.ToString();
        }

        private static ulong UnixNow()
        {
            return (ulong)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        }
    }

    // Removes the most recent user turn and all subsequent messages so an edit
    // or retry reuses earlier conversation context instead of duplicating a turn.
    internal static class ConversationTurnEditor
    {
        public static bool TryRemoveLastUserTurn(IList<StoredMessage> messages, out string prompt)
        {
            prompt = null;
            if (messages == null || messages.Count == 0)
                return false;

            int lastUserIndex = -1;
            for (int index = messages.Count - 1; index >= 0; index--)
            {
                if (messages[index] != null && messages[index].Role == StoredMessageRole.User)
                {
                    lastUserIndex = index;
                    break;
                }
            }

            if (lastUserIndex < 0)
                return false;

            prompt = messages[lastUserIndex].Text ?? string.Empty;
            for (int index = messages.Count - 1; index >= lastUserIndex; index--)
                messages.RemoveAt(index);

            return true;
        }
    }


    // Preserve a selection only while its record remains in the current
    // filtered, paged history window.
    internal static class ConversationHistorySelection
    {
        public static ulong PreserveVisibleSelection(
            ulong previousSelectedId,
            IList<StoredConversation> conversations,
            int visibleLimit)
        {
            return PreserveVisibleSelection(previousSelectedId, conversations, 0, visibleLimit);
        }

        public static ulong PreserveVisibleSelection(
            ulong previousSelectedId,
            IList<StoredConversation> conversations,
            int startIndex,
            int visibleCount)
        {
            if (previousSelectedId == 0 || conversations == null ||
                startIndex < 0 || visibleCount <= 0 || startIndex >= conversations.Count)
                return 0;

            int count = Math.Min(visibleCount, conversations.Count - startIndex);
            for (int index = 0; index < count; index++)
            {
                StoredConversation conversation = conversations[startIndex + index];
                if (conversation != null && conversation.Id == previousSelectedId)
                    return previousSelectedId;
            }

            return 0;
        }
    }

}
