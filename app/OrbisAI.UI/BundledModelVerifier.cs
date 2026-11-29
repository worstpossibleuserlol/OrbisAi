using System;
using System.IO;
using System.Security.Cryptography;

namespace OrbisAI.UI
{
    // Runtime-only verifier for GGUF weights embedded in the installed /app0 tree.
    // The application does not expose model import, copying, deletion or downloads.
    internal static class BundledModelVerifier
    {
        internal static string ComputeSha256(Stream stream, Func<bool> isCancellationRequested)
        {
            if (stream == null)
                throw new ArgumentNullException("stream");
            using (SHA256 sha = SHA256.Create())
            {
                byte[] buffer = new byte[1024 * 1024];
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (isCancellationRequested != null && isCancellationRequested())
                        throw new OperationCanceledException("Model verification was cancelled.");
                    sha.TransformBlock(buffer, 0, read, buffer, 0);
                }
                if (isCancellationRequested != null && isCancellationRequested())
                    throw new OperationCanceledException("Model verification was cancelled.");
                sha.TransformFinalBlock(new byte[0], 0, 0);
                return BitConverter.ToString(sha.Hash).Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        public static bool Verify(string applicationRoot, ModelDefinition model,
            out string modelPath, out string error)
        {
            return Verify(applicationRoot, model, null, out modelPath, out error);
        }

        public static bool Verify(string applicationRoot, ModelDefinition model,
            Func<bool> isCancellationRequested, out string modelPath, out string error)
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
                    throw new InvalidDataException("Bundled model path escapes the application directory.");
                if (!File.Exists(path))
                    throw new FileNotFoundException("This model is missing from the installed application package.", path);

                FileInfo file = new FileInfo(path);
                if (file.Length != model.FileSizeBytes)
                    throw new InvalidDataException("Bundled model size does not match its pinned catalog value.");

                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    byte[] magic = new byte[4];
                    if (stream.Read(magic, 0, magic.Length) != magic.Length ||
                        magic[0] != (byte)'G' || magic[1] != (byte)'G' ||
                        magic[2] != (byte)'U' || magic[3] != (byte)'F')
                        throw new InvalidDataException("The bundled model does not have a valid GGUF header.");
                }

                string actualHash;
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                    actualHash = ComputeSha256(stream, isCancellationRequested);

                if (string.IsNullOrEmpty(model.ExpectedSha256) ||
                    !string.Equals(actualHash, model.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Bundled model SHA-256 does not match its pinned catalog value.");

                modelPath = path;
                return true;
            }
            catch (OperationCanceledException)
            {
                error = "Model verification was cancelled.";
                return false;
            }
            catch (Exception failure)
            {
                error = failure.Message;
                return false;
            }
        }
    }
}
