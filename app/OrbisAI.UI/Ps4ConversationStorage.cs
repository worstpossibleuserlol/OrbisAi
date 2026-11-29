#if ORBIS
using System;
using System.IO;
using OrbisGL.Storage;

namespace OrbisAI.UI
{
    // Owns the OrbisGL Savedata mount for the lifetime of the application.
    // Conversation files are stored inside the PS4-managed OrbisAI save folder.
    internal sealed class Ps4ConversationStorage : IDisposable
    {
        private OrbisSaveData _saveData;

        public ConversationStore Conversations { get; private set; }
        public RuntimeSettingsStore Settings { get; private set; }
        public string WorkspaceDirectory { get; private set; }

        public Ps4ConversationStorage()
        {
            const string saveIdentifier = "ORBISAI";
            const int saveCapacityBytes = 16 * 1024 * 1024;

            OrbisSaveManager manager = new OrbisSaveManager(saveCapacityBytes);
            OrbisSaveManager.Initialize();

            try
            {
                if (manager.Exists(saveIdentifier, true))
                {
                    // Open() in OrbisGL mounts Savedata with RDONLY. This app
                    // writes conversations, settings and workspace files, so
                    // existing saves must use Update(false) (RDWR) instead.
                    _saveData = manager.Update(false, saveIdentifier);
                }
                else
                {
                    _saveData = manager.Create(false, saveIdentifier);
                    if (_saveData != null)
                    {
                        _saveData.SetTitle("OrbisAI");
                        _saveData.SetSubTitle("Offline AI Assistant");
                        _saveData.SetDetail("Local conversations and settings");
                    }
                }

                if (_saveData == null)
                    throw new IOException("PS4 Savedata could not be mounted for OrbisAI.");
                if (_saveData.ReadOnly)
                    throw new IOException("PS4 Savedata was mounted read-only; OrbisAI requires read/write access.");

                string saveRoot = _saveData.AbsoluteMountedPath;
                string conversationDirectory = Path.Combine(saveRoot, "conversations");
                Conversations = new ConversationStore(conversationDirectory);
                Settings = new RuntimeSettingsStore(saveRoot);
                WorkspaceDirectory = Path.Combine(saveRoot, "workspace");
                Directory.CreateDirectory(WorkspaceDirectory);
            }
            catch
            {
                // A throwing constructor is never assigned to the app's storage
                // field, so it must release any mount it acquired itself.
                if (_saveData != null)
                {
                    try { _saveData.Unmount(); }
                    catch { }
                    _saveData = null;
                }
                throw;
            }
        }

        public void Dispose()
        {
            if (_saveData == null)
                return;

            _saveData.Unmount();
            _saveData = null;
        }
    }
}
#endif
