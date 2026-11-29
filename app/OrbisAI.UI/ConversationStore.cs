using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
        public readonly List<StoredMessage> Messages = new List<StoredMessage>();
    }

    // Binary format intentionally matches src/storage/conversation_codec.cpp:
    // ORBA, version 1, id, timestamp, title length, message count, UTF-8 title,
    // then role/length/UTF-8 text records. All integers are little-endian.
    internal sealed class ConversationStore
    {
        private const ushort FormatVersion = 1;
        private const int MaxTitleBytes = 120;
        private const int MaxMessages = 512;
        private const int MaxMessageBytes = 16 * 1024;
        private const int MaxTotalTextBytes = 2 * 1024 * 1024;

        private static readonly byte[] Magic = { (byte)'O', (byte)'R', (byte)'B', (byte)'A' };
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private readonly string _directory;

        public ConversationStore(string directory)
        {
            if (string.IsNullOrEmpty(directory))
                throw new ArgumentException("A conversation directory is required.", "directory");

            _directory = directory;
            Directory.CreateDirectory(_directory);
            RecoverInterruptedWrites();
        }

        public StoredConversation Create(string title)
        {
            ulong id = (ulong)DateTime.UtcNow.Ticks;
            while (File.Exists(GetPath(id)))
                id++;

            return new StoredConversation
            {
                Id = id,
                UpdatedAtUnix = UnixNow(),
                Title = NormalizeTitle(title)
            };
        }

        public IList<StoredConversation> List(out IList<string> warnings)
        {
            List<StoredConversation> result = new List<StoredConversation>();
            List<string> issues = new List<string>();

            foreach (string path in Directory.GetFiles(_directory, "*.orba"))
            {
                try
                {
                    result.Add(ReadConversation(path));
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

            warnings = issues;
            return result;
        }

        public StoredConversation Load(ulong id)
        {
            string path = GetPath(id);
            if (!File.Exists(path))
                return null;

            return ReadConversation(path);
        }

        public void Save(StoredConversation conversation)
        {
            Validate(conversation);
            conversation.UpdatedAtUnix = UnixNow();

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
                writer.Write(conversation.UpdatedAtUnix);
                writer.Write((ushort)titleBytes.Length);
                writer.Write((ushort)conversation.Messages.Count);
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
                    File.Delete(backup);
                }
                catch
                {
                    if (!File.Exists(target) && File.Exists(backup))
                        File.Move(backup, target);
                    throw;
                }
            }
            else
            {
                File.Move(temporary, target);
            }
        }

        public bool Delete(ulong id)
        {
            string path = GetPath(id);
            if (!File.Exists(path))
                return false;

            File.Delete(path);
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
            foreach (string path in Directory.GetFiles(_directory, "*.orba"))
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

            // Validate the source before copying it outside the application's store.
            ReadConversation(source);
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
                throw new IOException("An unfinished export file already exists at the destination.");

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
                if (File.Exists(temporary))
                    File.Delete(temporary);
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
            foreach (StoredMessage message in imported.Messages)
            {
                copy.Messages.Add(new StoredMessage { Role = message.Role, Text = message.Text });
            }
            Save(copy);
            return copy;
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

        private void RecoverInterruptedWrites()
        {
            foreach (string backup in Directory.GetFiles(_directory, "*.orba.bak"))
            {
                string target = backup.Substring(0, backup.Length - 4);
                if (File.Exists(target))
                    File.Delete(backup);
                else
                    File.Move(backup, target);
            }

            foreach (string temporary in Directory.GetFiles(_directory, "*.orba.tmp"))
                File.Delete(temporary);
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

            int titleBytes = StrictUtf8.GetByteCount(conversation.Title ?? string.Empty);
            if (titleBytes > MaxTitleBytes)
                throw new InvalidDataException("Conversation title exceeds 120 UTF-8 bytes.");

            int total = titleBytes;
            foreach (StoredMessage message in conversation.Messages)
            {
                if (message == null || (byte)message.Role > (byte)StoredMessageRole.Assistant)
                    throw new InvalidDataException("Conversation contains an invalid message role.");

                int bytes = StrictUtf8.GetByteCount(message.Text ?? string.Empty);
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
}
