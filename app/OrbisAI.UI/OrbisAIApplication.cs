using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.IO;
using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Threading;
using System.Text;
using OrbisGL;
using OrbisGL.Controls;
using OrbisGL.Controls.Events;
using OrbisGL.GL;
using OrbisGL.GL2D;
using OrbisGL.Input;
using SharpGLES;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
#if ORBIS
using Orbis.Internals;
#endif

namespace OrbisAI.UI
{
    internal enum UiPage { Chat, History, Models, Storage, Tools, Diagnostics, Settings, About }
    internal enum MessageKind { User, Assistant, System }

    internal interface ILocalInferenceBackend
    {
        bool IsReady { get; }
        string RuntimeVersion { get; }
        bool LoadModel(string modelPath, RuntimeInferenceSettings settings, out string error);
        bool LoadModel(string modelPath, RuntimeInferenceSettings settings, string expectedArchitecture, out string error);
        bool TryGenerate(string prompt, out string response, out string error);
        bool TryGenerateChat(IList<InferenceMessage> messages, out string response, out string error);
        bool TryGenerateChat(IList<InferenceMessage> messages, Action<string> onToken, out string response, out string error);
        void ResetCancellation(); void Cancel(); bool UnloadModel(out string error);
    }

    internal sealed class UnavailableInferenceBackend : ILocalInferenceBackend
    {
        public bool IsReady { get { return false; } }
        public string RuntimeVersion { get { return "unavailable"; } }
        public bool LoadModel(string path, RuntimeInferenceSettings settings, out string error) { error = "The native local inference module is unavailable in this build."; return false; }
        public bool LoadModel(string path, RuntimeInferenceSettings settings, string architecture, out string error) { return LoadModel(path, settings, out error); }
        public bool TryGenerate(string prompt, out string response, out string error) { response = null; error = "The native local inference engine is unavailable. Your prompt remains local."; return false; }
        public bool TryGenerateChat(IList<InferenceMessage> messages, out string response, out string error) { return TryGenerate(string.Empty, out response, out error); }
        public bool TryGenerateChat(IList<InferenceMessage> messages, Action<string> onToken, out string response, out string error) { return TryGenerate(string.Empty, out response, out error); }
        public bool UnloadModel(out string error) { error = "The native local inference engine is unavailable."; return false; }
        public void ResetCancellation() { } public void Cancel() { }
    }

    public sealed class OrbisAIApplication : Application
    {
        private const int ScreenWidth = 1920;
        private const int ScreenHeight = 1080;
        private const int MaxPromptCharacters = 4096;
        private const string AppVersion = "4.0.0";

        private readonly CancellationTokenSource _shutdown = new CancellationTokenSource();
        private readonly ConcurrentQueue<Action> _uiActions = new ConcurrentQueue<Action>();
        private ILocalInferenceBackend _inference;
        private Thread _inferenceThread;
        private bool _inferenceBusy;
        private int _operationCancellationRequested;
        private int _operationId;
        private string _inferenceInitializationError;
        private Button _modelLoadButton;
        private Label _selectedModelLabel;
        private string _selectedModelId = "orbis-nano";
        private string _loadedModelId;
        private string _lastSubmittedPrompt;
        private bool _editingLastPrompt;
        private Label _modelRuntimeStatus;
        private TextBox _threadsBox;
        private TextBox _contextTokensBox;
        private TextBox _maxNewTokensBox;
        private TextBox _temperatureBox;
        private TextBox _topPBox;
        private TextBox _topKBox;
        private TextBox _repeatPenaltyBox;
        private TextBox _repeatLastNBox;
        private TextBox _historyFolderBox;
        private Button _saveSettingsButton;
        private Label _settingsStatus;
        private RuntimeInferenceSettings _runtimeSettings = RuntimeInferenceSettings.Defaults();
        private RuntimeInferenceSettings _loadedRuntimeSettings;
        private RuntimeSettingsStore _settingsStore;
        private WorkspaceMetadataStore _workspaceMetadataStore;
        private PromptLibraryStore _promptLibraryStore;
        private ActiveAssistantStore _activeAssistantStore;
        private DraftStore _draftStore;
        private BenchmarkHistoryStore _benchmarkHistoryStore;
        private string _activeSystemPrompt;
        private string _lastPersistedDraft;
        private ulong _lastPersistedDraftConversationId;
        private bool _lastPersistedDraftIsPromptEdit;
        private int _draftFrameCounter;
        private ConversationStore _conversationStore;
        private StoredConversation _currentConversation;
        private List<StoredMessage> _pendingEditHistory;
        private ulong _selectedHistoryId;
        private int _historyPageIndex;
        private string _storageError;
#if ORBIS
        private Ps4ConversationStorage _ps4Storage;
#endif
        private readonly List<Button> _historyButtons = new List<Button>();
        private string _profileDisplayName = "Local profile";
        private bool _hasActivePs4User;
        private Panel _streamingBubble;
        private Label _streamingLabel;
        private StringBuilder _streamingBuilder;
        private int _streamingBubbleHeight;

        private Panel _root;
        private Panel _sidebar;
        private Panel _chatPage;
        private Panel _historyPage;
        private Panel _modelsPage;
        private Panel _settingsPage;
        private Panel _storagePage;
        private Panel _toolsPage;
        private Panel _diagnosticsPage;
        private Panel _aboutPage;
        private Panel _chatTranscript;
        private Panel _historyEntries;
        private Panel _exitOverlay;
        private Panel _renameOverlay;
        private Panel _deleteOverlay;
        private Panel _profileOverlay;
        private Panel _promptLibraryOverlay;
        private Panel _promptLibraryEntries;

        private Button _navChat;
        private Button _navHistory;
        private Button _navModels;
        private Button _navStorage;
        private Button _navTools;
        private Button _navDiagnostics;
        private Button _navSettings;
        private Button _navAbout;
        private readonly List<Button> _modelChoiceButtons = new List<Button>();
        private Button _profileButton;
        private Button _modelSelectorButton;
        private Button _profileSettingsButton;
        private Button _profileExitButton;
        private Button _profileCloseButton;
        private Button _sendButton;
        private Button _editLastPromptButton;
        private Button _regenerateButton;
        private Button _historyBackButton;
        private Button _historyPreviousButton;
        private Button _historyNextButton;
        private Button _historyOpenButton;
        private Button _historySearchButton;
        private Button _historyClearSearchButton;
        private TextBox _historySearchBox;
        private Button _historyRenameButton;
        private Button _historyDeleteButton;
        private Button _historyPinButton;
        private Button _historyFolderSaveButton;
        private Button _promptsButton;
        private Button _savePromptButton;
        private Button _promptLibraryCloseButton;
        private Button _saveCustomPresetButton;
        private TextBox _customPresetNameBox;
        private TextBox _customSystemPromptBox;
        private Button _benchmarkButton;
        private Button _selfTestButton;
        private Button _exitConfirmButton;
        private Button _exitCancelButton;
        private Button _renameSaveButton;
        private Button _renameCancelButton;
        private Button _deleteConfirmButton;
        private Button _deleteCancelButton;
        private readonly List<Button> _toolButtons = new List<Button>();
        private readonly List<Button> _promptPresetButtons = new List<Button>();
        private readonly ToolResultState _toolResult = new ToolResultState();
        private Button _toolRunButton;
        private Button _toolClearButton;
        private Button _toolUseResultButton;
        private Button _storageImportButton;
        private Button _storageExportButton;
        private Button _diagnosticsRefreshButton;

        private TextBox _promptBox;
        private TextBox _renameBox;
        private TextBox _toolInputBox;
        private TextBox _toolLanguageBox;
        private TextBox _storagePathBox;
        private Label _chatTitle;
        private Label _runtimeStatus;
        private Label _historySummary;
        private Label _toolStatusLabel;
        private Label _toolResultLabel;
        private Label _storageSummaryLabel;
        private Label _diagnosticsSummaryLabel;
        private Label _benchmarkSummaryLabel;
        private Label _selfTestStatusLabel;
        private BuiltInToolKind _activeToolKind = BuiltInToolKind.Calculator;

        private UiPage _currentPage = UiPage.Chat;
        private int _messageY = 18;
        private int _messageCount;
        private bool _hasGenerationMetrics;
        private long _lastGenerationMilliseconds;
        private int _lastResponseCharacters;
        private double _lastCharactersPerSecond;
        private long _lastGeneratedTokens;
        private double _lastTokensPerSecond;

        private static readonly RGBColor Canvas = new RGBColor("#07101F");
        private static readonly RGBColor Header = new RGBColor("#0C1930");
        private static readonly RGBColor Surface = new RGBColor("#101E35");
        private static readonly RGBColor SurfaceRaised = new RGBColor("#142641");
        private static readonly RGBColor SurfaceUser = new RGBColor("#153E8B");
        private static readonly RGBColor SurfaceAssistant = new RGBColor("#12243D");
        private static readonly RGBColor SurfaceWarning = new RGBColor("#392A1B");
        private static readonly RGBColor TextPrimary = new RGBColor("#F4F7FF");
        private static readonly RGBColor TextMuted = new RGBColor("#9BAAC5");
        private static readonly RGBColor Accent = new RGBColor("#17B8E8");
        private static readonly RGBColor AccentBlue = new RGBColor("#1748B8");

        public OrbisAIApplication() : base(ScreenWidth, ScreenHeight, 60)
        {
            // Start with a safe built-in assistant even when Savedata or the
            // persisted preference is unavailable. A valid stored preset replaces it.
            _activeSystemPrompt = PromptLibraryStoreDefaultSystemPrompt();
            try
            {
                EnableDualshock(new DualshockSettings
                {
                    LeftAnalogAsPad = true,
                    PadAsSelector = true,
                    Mouse = VirtualMouse.Disabled
                });

                InitializeLocalStorage();
                InitializeInferenceBackend();
                BuildInterface();
                OpenMostRecentOrStart();
                BeginModelLoad();
            }
            catch
            {
                // If construction fails after opening native/PS4 resources,
                // RunApplication() is never entered and cannot perform its normal
                // finally cleanup. Release anything acquired so far here.
                try { CancelActiveOperation(true); }
                catch (Exception cancelError)
                {
                    Debugger.Log(0, "OrbisAI", "Inference cancellation during failed startup failed: " + cancelError + Environment.NewLine);
                }
                if (_inferenceThread != null && _inferenceThread.IsAlive)
                {
                    try { _inferenceThread.Join(); }
                    catch { }
                }

                IDisposable inferenceLifetime = _inference as IDisposable;
                if (inferenceLifetime != null)
                {
                    try { inferenceLifetime.Dispose(); }
                    catch { }
                }
#if ORBIS
                if (_ps4Storage != null)
                {
                    try { _ps4Storage.Dispose(); }
                    catch { }
                    _ps4Storage = null;
                }
#endif
                try { base.Dispose(); }
                catch { }
                try { _shutdown.Dispose(); }
                catch { }
                throw;
            }
        }

        public void RunApplication()
        {
            try
            {
                Run(_shutdown.Token);
            }
            finally
            {
                // The periodic draft timer may not have fired yet (for example,
                // on a quick exit). Flush the composer before unmounting storage.
                try { PersistComposerDraft(); }
                catch (Exception draftError)
                {
                    Debugger.Log(0, "OrbisAI", "Final composer draft flush failed: " + draftError + Environment.NewLine);
                }

                // A failed native cancel call must not skip worker joining,
                // inference disposal, Savedata unmounting or base cleanup.
                try { CancelActiveOperation(true); }
                catch (Exception cancelError)
                {
                    Debugger.Log(0, "OrbisAI", "Inference cancellation during shutdown failed: " + cancelError + Environment.NewLine);
                }

                if (_inferenceThread != null && _inferenceThread.IsAlive)
                {
                    try { _inferenceThread.Join(); }
                    catch (Exception joinError)
                    {
                        Debugger.Log(0, "OrbisAI", "Inference worker join failed: " + joinError + Environment.NewLine);
                    }
                }

                IDisposable inferenceLifetime = _inference as IDisposable;
                if (inferenceLifetime != null)
                {
                    try { inferenceLifetime.Dispose(); }
                    catch (Exception error)
                    {
                        Debugger.Log(0, "OrbisAI", "Inference shutdown failed: " + error + Environment.NewLine);
                    }
                }
#if ORBIS
                if (_ps4Storage != null)
                {
                    try { _ps4Storage.Dispose(); }
                    catch (Exception error)
                    {
                        Debugger.Log(0, "OrbisAI", "Savedata unmount failed: " + error + Environment.NewLine);
                    }
                    _ps4Storage = null;
                }
#endif
                try { base.Dispose(); }
                catch (Exception disposeError)
                {
                    Debugger.Log(0, "OrbisAI", "Application resource cleanup failed: " + disposeError + Environment.NewLine);
                }
                finally
                {
                    try { _shutdown.Dispose(); }
                    catch (Exception shutdownError)
                    {
                        Debugger.Log(0, "OrbisAI", "Shutdown token cleanup failed: " + shutdownError + Environment.NewLine);
                    }
                }
            }
        }

        public override void Draw(long tick)
        {
            Action action;
            int processed = 0;
            while (processed < 64 && _uiActions.TryDequeue(out action))
            {
                try { action(); }
                catch (Exception error)
                {
                    Debugger.Log(0, "OrbisAI", "UI completion callback failed: " + error + Environment.NewLine);
                }
                processed++;
            }

            _draftFrameCounter++;
            if (_draftFrameCounter >= 120)
            {
                _draftFrameCounter = 0;
                PersistComposerDraft();
            }

            base.Draw(tick);
        }

        private void InitializeInferenceBackend()
        {
#if ORBIS
            try
            {
                _inference = new NativeInferenceBackend();
                _inferenceInitializationError = null;
            }
            catch (Exception error)
            {
                _inference = new UnavailableInferenceBackend();
                _inferenceInitializationError = "Native module unavailable: " + error.Message;
                Debugger.Log(0, "OrbisAI", _inferenceInitializationError + Environment.NewLine);
            }
#else
            _inference = new UnavailableInferenceBackend();
            _inferenceInitializationError = "Native inference requires a PS4 ORBIS build.";
#endif
        }

        private void InitializeLocalStorage()
        {
#if ORBIS
            try
            {
                _ps4Storage = new Ps4ConversationStorage();
                _conversationStore = _ps4Storage.Conversations;
                _settingsStore = _ps4Storage.Settings;
                _storageError = null;
                try
                {
                    _runtimeSettings = _settingsStore.Load();
                    _selectedModelId = _runtimeSettings.ModelId;
                }
                catch (Exception settingsError)
                {
                    _runtimeSettings = RuntimeInferenceSettings.Defaults();
                    _storageError = "Saved settings were invalid; defaults are active: " + settingsError.Message;
                }

                // Resolving /app0 is independent of reading the persisted settings.
                // A path lookup failure must not discard otherwise valid preferences.
                try { _runtimeSettings.ModelLibraryRoot = GetApplicationRoot(); }
                catch (Exception rootError)
                {
                    RecordStorageWarning("The bundled model directory could not be resolved: " + rootError.Message);
                }

                string workspaceDirectory = _ps4Storage.WorkspaceDirectory;
                try { _workspaceMetadataStore = new WorkspaceMetadataStore(workspaceDirectory); }
                catch (Exception metadataError)
                {
                    RecordStorageWarning("Conversation metadata is unavailable: " + metadataError.Message);
                }
                try { _promptLibraryStore = new PromptLibraryStore(workspaceDirectory); }
                catch (Exception promptError)
                {
                    RecordStorageWarning("Prompt Library is unavailable: " + promptError.Message);
                }
                try
                {
                    _activeAssistantStore = new ActiveAssistantStore(workspaceDirectory);
                    if (_promptLibraryStore != null)
                    {
                        string activePresetId = _activeAssistantStore.Load();
                        IList<PromptPreset> presets = _promptLibraryStore.List();
                        PromptPreset activePreset = null;
                        foreach (PromptPreset preset in presets)
                        {
                            if (string.Equals(preset.Id, activePresetId, StringComparison.Ordinal))
                            {
                                activePreset = preset;
                                break;
                            }
                        }

                        if (activePreset != null)
                        {
                            _activeSystemPrompt = activePreset.SystemPrompt;
                        }
                        else
                        {
                            // A stale or missing custom preset must not block startup.
                            _activeSystemPrompt = PromptLibraryStoreDefaultSystemPrompt();
                            _activeAssistantStore.Save("balanced");
                            RecordStorageWarning("The previously active assistant was unavailable; Balanced Assistant was restored.");
                        }
                    }
                }
                catch (Exception assistantError)
                {
                    _activeAssistantStore = null;
                    RecordStorageWarning("Active assistant preference is unavailable: " + assistantError.Message);
                }
                try { _draftStore = new DraftStore(workspaceDirectory); }
                catch (Exception draftError)
                {
                    RecordStorageWarning("Composer draft recovery is unavailable: " + draftError.Message);
                }
                try { _benchmarkHistoryStore = new BenchmarkHistoryStore(workspaceDirectory); }
                catch (Exception benchmarkError)
                {
                    RecordStorageWarning("Benchmark history is unavailable: " + benchmarkError.Message);
                }
            }
            catch (Exception error)
            {
                _storageError = "PS4 Savedata unavailable: " + error.Message;
                Debugger.Log(0, "OrbisAI", _storageError + Environment.NewLine);
            }
#else
            _storageError = "Persistent PS4 storage requires an ORBIS build.";
#endif
        }

        private void RecordStorageWarning(string message)
        {
            if (string.IsNullOrEmpty(_storageError))
                _storageError = message;
            else
                _storageError += " | " + message;
        }

        private string GetApplicationRoot()
        {
#if ORBIS
            return IO.GetAppBaseDirectory();
#else
            return AppDomain.CurrentDomain.BaseDirectory;
#endif
        }

        private void BuildInterface()
        {
            _root = new Panel(ScreenWidth, ScreenHeight);
            _root.BackgroundColor = Canvas;
            _root.SetBackground(new Rectangle2D(ScreenWidth, ScreenHeight, true) { Color = Canvas });

            BuildHeader();
            BuildSidebar();
            BuildChatPage();
            BuildHistoryPage();
            BuildModelsPage();
            BuildStoragePage();
            BuildToolsPage();
            BuildDiagnosticsPage();
            BuildSettingsPage();
            BuildAboutPage();
            BuildExitOverlay();
            BuildRenameOverlay();
            BuildDeleteOverlay();
            BuildProfileOverlay();
            BuildNavigationLinks();

            _root.OnButtonPressed += HandleGlobalControllerButton;
            AddObject(_root);
            TryAddEmbeddedLogo();

            ShowPage(UiPage.Chat);
            _navChat.Focus();
        }

        private void BuildHeader()
        {
            Panel header = AddPanel(_root, 48, 48, 1824, 72, Header, 1.6f);
            // The embedded logo is drawn at x=64 in screen coordinates.
            // Keep the wordmark clear of it inside this header panel.
            AddText(header, "OrbisAI", 106, 8, 36, TextPrimary);
            AddText(header, "YOUR PRIVATE AI WORKSPACE", 108, 47, 13, TextMuted);

            _modelSelectorButton = AddButton(header, "Select model", 1550, 4, 245, 64, false,
                delegate { ShowPage(UiPage.Models); });
        }

        private void BuildSidebar()
        {
            _sidebar = AddPanel(_root, 48, 145, 300, 880, Surface, 1.7f);
            AddText(_sidebar, "MENU", 24, 24, 14, TextMuted);

            _navChat = AddButton(_sidebar, "New chat", 16, 56, 268, 58, true, delegate { CreateNewConversation(); });
            _navHistory = AddButton(_sidebar, "Conversations", 16, 122, 268, 58, false, delegate { ShowPage(UiPage.History); });
            _navModels = AddButton(_sidebar, "Models", 16, 188, 268, 58, false, delegate { ShowPage(UiPage.Models); });
            _navStorage = AddButton(_sidebar, "Storage", 16, 254, 268, 58, false, delegate { ShowPage(UiPage.Storage); });
            _navTools = AddButton(_sidebar, "Tools", 16, 320, 268, 58, false, delegate { ShowPage(UiPage.Tools); });
            _navDiagnostics = AddButton(_sidebar, "Diagnostics", 16, 386, 268, 58, false, delegate { ShowPage(UiPage.Diagnostics); });
            _navSettings = AddButton(_sidebar, "Settings", 16, 452, 268, 58, false, delegate { ShowPage(UiPage.Settings); });
            _navAbout = AddButton(_sidebar, "About", 16, 518, 268, 58, false, delegate { ShowPage(UiPage.About); });

            _profileDisplayName = ResolveActiveProfileLabel();
            AddText(_sidebar, "ACTIVE USER", 22, 686, 12, TextMuted);
            Panel avatar = AddPanel(_sidebar, 18, 731, 54, 54, SurfaceRaised, 2.0f);
            AddText(avatar, "P", 17, 11, 22, Accent);
            _profileButton = AddButton(_sidebar, _profileDisplayName, 80, 727, 204, 62,
                false, delegate { ShowProfileMenu(); });
        }

        private string ResolveActiveProfileLabel()
        {
#if ORBIS
            try
            {
                int initializeResult = UserService.Initialize();
                if (initializeResult == 0)
                {
                    int userId;
                    int result = UserService.GetForegroundUser(out userId);
                    if (result != 0)
                        result = UserService.GetInitialUser(out userId);

                    if (result == 0 && userId >= 0)
                    {
                        _hasActivePs4User = true;
                        return "PS4 user";
                    }
                }
            }
            catch (Exception error)
            {
                Debugger.Log(0, "OrbisAI", "PS4 profile lookup unavailable: " + error + Environment.NewLine);
            }
#endif
            return "Local profile";
        }

        private void BuildNavigationLinks()
        {
            _navChat.Links = new ControlLink { Up = _navAbout, Down = _navHistory, Right = _modelSelectorButton };
            _navHistory.Links = new ControlLink { Up = _navChat, Down = _navModels, Right = _historySearchBox };
            _navModels.Links = new ControlLink { Up = _navHistory, Down = _navStorage, Right = _modelChoiceButtons[0] };
            _navStorage.Links = new ControlLink { Up = _navModels, Down = _navTools, Right = _storagePathBox };
            _navTools.Links = new ControlLink { Up = _navStorage, Down = _navDiagnostics, Right = _toolButtons[0] };
            _navDiagnostics.Links = new ControlLink { Up = _navTools, Down = _navSettings, Right = _diagnosticsRefreshButton };
            _navSettings.Links = new ControlLink { Up = _navDiagnostics, Down = _navAbout, Right = _threadsBox };
            _navAbout.Links = new ControlLink { Up = _navSettings, Down = _profileButton };
            _profileButton.Links = new ControlLink { Up = _navAbout, Down = _navChat };

            _modelSelectorButton.Links = new ControlLink { Left = _navChat, Down = _promptBox };
            _historyBackButton.Links = new ControlLink { Left = _navHistory, Up = _navHistory, Down = _navChat };
            _historyFolderSaveButton.Links = new ControlLink { Left = _historyFolderBox, Right = _historyPreviousButton, Up = _historyOpenButton };
            _historyPreviousButton.Links = new ControlLink { Left = _historyFolderSaveButton, Right = _historyNextButton, Up = _historyOpenButton };
            _historyNextButton.Links = new ControlLink { Left = _historyPreviousButton, Up = _historyOpenButton };
            _promptBox.Links = new ControlLink { Left = _modelSelectorButton, Right = _sendButton, Up = _modelSelectorButton, Down = _sendButton };
            _sendButton.Links = new ControlLink { Left = _promptBox, Right = _editLastPromptButton, Up = _promptBox, Down = _promptBox };
            _editLastPromptButton.Links = new ControlLink { Left = _sendButton, Right = _regenerateButton, Up = _promptBox, Down = _promptBox };
            _regenerateButton.Links = new ControlLink { Left = _editLastPromptButton, Right = _promptsButton, Up = _promptBox, Down = _promptBox };
            _promptsButton.Links = new ControlLink { Left = _regenerateButton, Right = _savePromptButton, Up = _promptBox, Down = _promptBox };
            _savePromptButton.Links = new ControlLink { Left = _promptsButton, Up = _promptBox, Down = _promptBox };
            _historySearchBox.Links = new ControlLink { Left = _navHistory, Right = _historySearchButton, Down = _historyButtons.Count > 0 ? _historyButtons[0] : _historyOpenButton };
            _historySearchButton.Links = new ControlLink { Left = _historySearchBox, Right = _historyClearSearchButton, Down = _historyButtons.Count > 0 ? _historyButtons[0] : _historyOpenButton };
            _historyClearSearchButton.Links = new ControlLink { Left = _historySearchButton, Down = _historyButtons.Count > 0 ? _historyButtons[0] : _historyOpenButton };
            _historyOpenButton.Links = new ControlLink { Up = _historyButtons.Count > 0 ? (Control)_historyButtons[0] : _historySearchBox, Right = _historyRenameButton };
            _historyRenameButton.Links = new ControlLink { Left = _historyOpenButton, Right = _historyDeleteButton };
            _historyDeleteButton.Links = new ControlLink { Left = _historyRenameButton, Right = _historyBackButton };
            _historyBackButton.Links = new ControlLink { Left = _historyDeleteButton, Up = _navHistory };

            _storagePathBox.Links = new ControlLink { Left = _navStorage, Right = _storageImportButton, Down = _storageImportButton };
            _storageImportButton.Links = new ControlLink { Left = _storagePathBox, Down = _storageExportButton };
            _storageExportButton.Links = new ControlLink { Up = _storageImportButton, Left = _storagePathBox };

            for (int i = 0; i < _toolButtons.Count; i++)
                _toolButtons[i].Links = new ControlLink
                {
                    Left = i == 0 ? (Control)_navTools : _toolButtons[i - 1],
                    Right = i + 1 < _toolButtons.Count ? (Control)_toolButtons[i + 1] : (Control)_toolInputBox,
                    Down = _toolInputBox
                };
            _toolInputBox.Links = new ControlLink { Left = _navTools, Right = _toolLanguageBox, Up = _toolButtons[0], Down = _toolRunButton };
            _toolLanguageBox.Links = new ControlLink { Left = _toolInputBox, Up = _toolButtons[0], Down = _toolRunButton };
            _toolRunButton.Links = new ControlLink { Left = _navTools, Right = _toolClearButton, Up = _toolInputBox, Down = _toolUseResultButton };
            _toolClearButton.Links = new ControlLink { Left = _toolRunButton, Right = _toolUseResultButton, Up = _toolInputBox, Down = _toolUseResultButton };
            _toolUseResultButton.Links = new ControlLink { Left = _toolClearButton, Up = _toolRunButton };

            _diagnosticsRefreshButton.Links = new ControlLink
            {
                Left = _navDiagnostics,
                Up = _navDiagnostics,
                Down = _navSettings,
                Right = _benchmarkButton
            };
            _benchmarkButton.Links = new ControlLink
            {
                Left = _diagnosticsRefreshButton,
                Up = _diagnosticsRefreshButton,
                Down = _navSettings
            };
            _threadsBox.Links = new ControlLink { Left = _navSettings, Right = _contextTokensBox, Down = _temperatureBox };
            _contextTokensBox.Links = new ControlLink { Left = _threadsBox, Right = _maxNewTokensBox, Down = _topPBox };
            _maxNewTokensBox.Links = new ControlLink { Left = _contextTokensBox, Down = _saveSettingsButton };
            _temperatureBox.Links = new ControlLink { Up = _threadsBox, Right = _topPBox, Down = _saveSettingsButton };
            _topPBox.Links = new ControlLink { Left = _temperatureBox, Up = _contextTokensBox, Right = _topKBox };
            _topKBox.Links = new ControlLink { Left = _topPBox, Up = _maxNewTokensBox, Down = _repeatPenaltyBox };
            _repeatPenaltyBox.Links = new ControlLink { Left = _navSettings, Right = _repeatLastNBox, Up = _topKBox, Down = _saveSettingsButton };
            _repeatLastNBox.Links = new ControlLink { Left = _repeatPenaltyBox, Up = _topKBox, Down = _saveSettingsButton };
            _saveSettingsButton.Links = new ControlLink { Up = _repeatLastNBox, Left = _repeatPenaltyBox, Down = _navAbout };
        }

                private void BuildChatPage()
        {
            _chatPage = AddPanel(_root, 380, 145, 1492, 880, Surface, 1.7f);

            Panel pageHeader = AddPanel(_chatPage, 18, 18, 1456, 82, SurfaceRaised, 1.6f);
            _chatTitle = AddText(pageHeader, "New conversation", 24, 22, 28, TextPrimary);
            _runtimeStatus = AddText(pageHeader,
                _inference != null && _inference.IsReady ? "Ready" : "Starting bundled Orbis Nano...",
                24, 56, 14, TextMuted);

            _chatTranscript = AddPanel(_chatPage, 18, 116, 1456, 530, Canvas, 1.5f);
            _chatTranscript.AllowScroll = true;
            _chatTranscript.ScrollBarWidth = 8;

            Panel composerPanel = AddPanel(_chatPage, 18, 662, 1456, 132, SurfaceRaised, 1.6f);

            _promptBox = new TextBox(625, 25);
            _promptBox.Position = new Vector2(22, 49);
            _promptBox.BackgroundColor = Canvas;
            _promptBox.ForegroundColor = TextPrimary;
            _promptBox.PrimaryBackgroundColor = AccentBlue;
            _promptBox.PrimaryForegroundColor = TextPrimary;
            composerPanel.AddChild(_promptBox);

            _sendButton = AddButton(composerPanel, "Send", 664, 40, 120, 68, true, SubmitPrompt);
            _editLastPromptButton = AddButton(composerPanel, "Edit Last", 794, 40, 120, 68, false,
                delegate { EditLastPrompt(); });
            _regenerateButton = AddButton(composerPanel, "Regenerate", 924, 40, 145, 68, false,
                delegate { RegenerateLastResponse(); });
            _promptsButton = AddButton(composerPanel, "Prompts", 1079, 40, 150, 68, false,
                delegate { OpenPromptLibrary(); });
            _savePromptButton = AddButton(composerPanel, "Save Prompt", 1239, 40, 195, 68, false,
                delegate { SaveCurrentPromptPreset(); });
            _promptBox.Links = new ControlLink { Left = _modelSelectorButton, Right = _sendButton, Up = _modelSelectorButton, Down = _sendButton };
            _sendButton.Links = new ControlLink { Left = _promptBox, Right = _editLastPromptButton, Up = _promptBox, Down = _promptBox };
            _editLastPromptButton.Links = new ControlLink { Left = _sendButton, Right = _regenerateButton, Up = _promptBox, Down = _promptBox };
            _regenerateButton.Links = new ControlLink { Left = _editLastPromptButton, Right = _promptsButton, Up = _promptBox, Down = _promptBox };
            _promptsButton.Links = new ControlLink { Left = _regenerateButton, Right = _savePromptButton, Up = _promptBox, Down = _promptBox };
            _savePromptButton.Links = new ControlLink { Left = _promptsButton, Up = _promptBox, Down = _promptBox };
            BuildPromptLibraryOverlay();

            AddText(_chatPage, "CROSS  SELECT     CIRCLE  BACK     OPTIONS  SETTINGS",
                26, 817, 14, TextMuted);

            RenderMessageBubble(MessageKind.Assistant,
                "Welcome to OrbisAI. Your bundled local model is starting. You can switch assistants in Model Center.");
        }

        private void BuildHistoryPage()
        {
            _historyPage = AddPanel(_root, 380, 145, 1492, 880, Surface, 1.7f);
            AddText(_historyPage, "Chat History", 34, 28, 36, TextPrimary);
            AddText(_historyPage, "Saved conversations on this console", 36, 80, 19, TextMuted);

            Panel card = AddPanel(_historyPage, 28, 140, 1436, 480, SurfaceRaised, 1.7f);
            AddText(card, "LOCAL CONVERSATIONS", 24, 18, 17, Accent);
            _historySummary = AddText(card, "Checking PS4 Savedata...", 24, 48, 18, TextPrimary);
            _historySearchBox = new TextBox(850, 20);
            _historySearchBox.Position = new Vector2(24, 82);
            _historySearchBox.BackgroundColor = Canvas;
            _historySearchBox.ForegroundColor = TextPrimary;
            _historySearchBox.PrimaryBackgroundColor = AccentBlue;
            _historySearchBox.PrimaryForegroundColor = TextPrimary;
            card.AddChild(_historySearchBox);
            _historySearchButton = AddButton(card, "Search", 900, 78, 210, 58, true,
                delegate
                {
                    _historyPageIndex = 0;
                    RefreshHistory();
                });
            _historyClearSearchButton = AddButton(card, "Clear", 1124, 78, 210, 58, false,
                delegate
                {
                    _historySearchBox.Text = string.Empty;
                    _historyPageIndex = 0;
                    RefreshHistory();
                    _historySearchBox.Focus();
                });
            _historyEntries = AddPanel(card, 18, 148, 1400, 310, Canvas, 1.4f);
            _historyEntries.AllowScroll = true;
            _historyEntries.ScrollBarWidth = 10;

            _historyOpenButton = AddButton(_historyPage, "Open", 28, 650, 190, 70, true,
                delegate { OpenSelectedConversation(); });
            _historyRenameButton = AddButton(_historyPage, "Rename", 230, 650, 190, 70, false,
                delegate { ShowRenameConversation(); });
            _historyDeleteButton = AddButton(_historyPage, "Delete", 432, 650, 190, 70, false,
                delegate { ShowDeleteConfirmation(); });
            _historyBackButton = AddButton(_historyPage, "Return to Chat", 634, 650, 260, 70, false,
                delegate { ShowPage(UiPage.Chat); });
            _historyPinButton = AddButton(_historyPage, "Pin Conversation", 28, 738, 250, 62, false,
                delegate { ToggleSelectedConversationPin(); });
            _historyFolderBox = new TextBox(620, 22);
            _historyFolderBox.Position = new Vector2(300, 758);
            _historyFolderBox.BackgroundColor = Canvas;
            _historyFolderBox.ForegroundColor = TextPrimary;
            _historyFolderBox.PrimaryBackgroundColor = AccentBlue;
            _historyFolderBox.PrimaryForegroundColor = TextPrimary;
            _historyPage.AddChild(_historyFolderBox);
            _historyFolderSaveButton = AddButton(_historyPage, "Save Folder", 940, 738, 260, 62, false,
                delegate { SaveSelectedConversationFolder(); });
            _historyPreviousButton = AddButton(_historyPage, "Previous", 1216, 738, 120, 62, false,
                delegate
                {
                    if (_historyPageIndex > 0)
                    {
                        _historyPageIndex--;
                        RefreshHistory();
                        FocusAfterHistoryPageChange(_historyPreviousButton);
                    }
                });
            _historyNextButton = AddButton(_historyPage, "Next", 1344, 738, 120, 62, false,
                delegate
                {
                    if (_historyNextButton.Enabled)
                    {
                        _historyPageIndex++;
                        RefreshHistory();
                        FocusAfterHistoryPageChange(_historyNextButton);
                    }
                });
            _historyPreviousButton.Enabled = false;
            _historyNextButton.Enabled = false;
            _historyPinButton.Links = new ControlLink { Right = _historyFolderBox, Up = _historyOpenButton };
            _historyFolderBox.Links = new ControlLink { Left = _historyPinButton, Right = _historyFolderSaveButton, Up = _historyOpenButton };
            _historyFolderSaveButton.Links = new ControlLink { Left = _historyFolderBox, Right = _historyPreviousButton, Up = _historyOpenButton };
            _historyPreviousButton.Links = new ControlLink { Left = _historyFolderSaveButton, Right = _historyNextButton, Up = _historyOpenButton };
            _historyNextButton.Links = new ControlLink { Left = _historyPreviousButton, Up = _historyOpenButton };

            AddText(_historyPage, "Pin important chats or assign a folder. Search also matches folder names.",
                32, 820, 17, TextMuted);
        }

        private void BuildModelsPage()
        {
            _modelsPage = AddPanel(_root, 380, 145, 1492, 880, Surface, 1.7f);
            AddText(_modelsPage, "Model Center", 34, 28, 36, TextPrimary);
            AddText(_modelsPage, "Three offline AI models. All GGUF weights are included in this single app package.",
                36, 80, 19, TextMuted);

            ModelDefinition selected = ModelCatalog.Find(_selectedModelId);
            if (selected == null)
            {
                selected = ModelCatalog.Find("orbis-nano");
                _selectedModelId = selected.Id;
                _runtimeSettings.ModelId = selected.Id;
            }

            Panel model = AddPanel(_modelsPage, 28, 140, 1436, 420, SurfaceRaised, 1.7f);
            AddText(model, "BUILT-IN MODEL LIBRARY", 28, 18, 16, Accent);
            Button nano = AddButton(model, "Orbis Nano  ·  360M", 28, 54, 435, 62, true,
                delegate { SelectModel("orbis-nano"); });
            nano.Primary = _selectedModelId == "orbis-nano";
            _modelChoiceButtons.Add(nano);

            Button lite = AddButton(model, "Orbis Lite  ·  0.6B", 500, 54, 435, 62, false,
                delegate { SelectModel("orbis-lite"); });
            lite.Primary = _selectedModelId == "orbis-lite";
            _modelChoiceButtons.Add(lite);

            Button plus = AddButton(model, "Orbis Plus  ·  1.5B", 972, 54, 435, 62, false,
                delegate { SelectModel("orbis-plus"); });
            plus.Primary = _selectedModelId == "orbis-plus";
            _modelChoiceButtons.Add(plus);

            _selectedModelLabel = AddText(model, selected.DisplayName + "  •  " + selected.BaseModel +
                "  •  " + selected.Quantization + "  •  " +
                (selected.FileSizeBytes / (1024L * 1024L)).ToString(CultureInfo.InvariantCulture) + " MiB",
                30, 146, 20, TextPrimary);

            AddText(model, "Bundled location: /app0/models  •  no import, file picker, separate model installer, or network download.",
                30, 198, 17, TextMuted);
            _modelLoadButton = AddButton(model, "Load Selected Model", 30, 250, 410, 72, true,
                delegate { BeginModelLoad(); });
            AddText(model, "Only one model is loaded into memory at a time. Switching models unloads the current model first.",
                30, 344, 18, TextMuted);

            _modelLoadButton.Links = new ControlLink { Up = nano, Left = _navModels, Down = _navSettings };
            nano.Links = new ControlLink { Left = _navModels, Right = lite, Down = _modelLoadButton };
            lite.Links = new ControlLink { Left = nano, Right = plus, Down = _modelLoadButton };
            plus.Links = new ControlLink { Left = lite, Down = _modelLoadButton };

            Panel runtime = AddPanel(_modelsPage, 28, 590, 1436, 160, Canvas, 1.5f);
            AddText(runtime, "RUNTIME STATUS", 26, 18, 16, Accent);
            _modelRuntimeStatus = AddText(runtime, _inferenceInitializationError ??
                (_inference != null && _inference.IsReady ? "MODEL READY" : "STARTING LOCAL ENGINE"),
                26, 58, 22, TextPrimary);
            AddText(runtime, "Bundled GGUF files are checked against pinned SHA-256 hashes before native loading. Inference runs locally.",
                26, 104, 17, TextMuted);
            UpdateRuntimeStatus();
        }

        private void SelectModel(string modelId)
        {
            if (_inferenceBusy)
            {
                _modelRuntimeStatus.Text = "Please wait for the current model operation to finish before switching.";
                return;
            }

            ModelDefinition model = ModelCatalog.Find(modelId);
            if (model == null)
                return;

            string applicationRoot;
            try
            {
                applicationRoot = GetApplicationRoot();
                if (string.IsNullOrWhiteSpace(applicationRoot))
                    throw new IOException("The installed application directory is unavailable.");
            }
            catch (Exception rootError)
            {
                _modelRuntimeStatus.Text = "Could not resolve bundled model directory: " + rootError.Message;
                return;
            }

            _selectedModelId = model.Id;
            _runtimeSettings.ModelId = model.Id;
            _runtimeSettings.ModelLibraryRoot = applicationRoot;

            IList<ModelDefinition> definitions = ModelCatalog.All;
            for (int i = 0; i < _modelChoiceButtons.Count && i < definitions.Count; i++)
                _modelChoiceButtons[i].Primary = definitions[i].Id == model.Id;

            if (_settingsStore != null)
            {
                try { _settingsStore.Save(_runtimeSettings); }
                catch (Exception saveError)
                {
                    RecordStorageWarning("Model selection preference could not be saved: " + saveError.Message);
                }
            }

            _selectedModelLabel.Text = model.DisplayName + "  •  " + model.BaseModel +
                "  •  " + model.Quantization + "  •  " +
                (model.FileSizeBytes / (1024L * 1024L)).ToString(CultureInfo.InvariantCulture) + " MiB";
            _modelRuntimeStatus.Text = string.Equals(_loadedModelId, model.Id, StringComparison.Ordinal)
                ? model.DisplayName + " is loaded and ready."
                : "Selected " + model.DisplayName + ". Choose Load Selected Model to switch locally.";
            _modelLoadButton.Text = "Load " + model.DisplayName;
            _modelLoadButton.Focus();
        }

        private void BuildStoragePage()
        {
            _storagePage = AddPanel(_root, 380, 145, 1492, 880, Surface, 1.7f);
            AddText(_storagePage, "Storage Center", 34, 28, 36, TextPrimary);
            AddText(_storagePage, "Manage local conversation archives without using model Savedata space", 36, 80, 19, TextMuted);
            Panel status = AddPanel(_storagePage, 28, 140, 1436, 190, SurfaceRaised, 1.7f);
            AddText(status, "LOCAL CONVERSATION STORAGE", 26, 18, 16, Accent);
            _storageSummaryLabel = AddText(status, "Checking local conversation storage...", 26, 58, 21, TextPrimary);
            AddText(status, "Conversation files use ORBA v1. Model weights are stored separately from PS4 Savedata.", 26, 112, 17, TextMuted);
            Panel archive = AddPanel(_storagePage, 28, 360, 1436, 360, SurfaceRaised, 1.7f);
            AddText(archive, "IMPORT / EXPORT ORBA ARCHIVES", 26, 18, 16, Accent);
            AddText(archive, "Enter a full path on storage that is already mounted and writable. Export never overwrites an existing file.", 26, 56, 17, TextMuted);
            _storagePathBox = new TextBox(1340, 22);
            _storagePathBox.Position = new Vector2(26, 112);
            _storagePathBox.BackgroundColor = Canvas;
            _storagePathBox.ForegroundColor = TextPrimary;
            _storagePathBox.PrimaryBackgroundColor = AccentBlue;
            _storagePathBox.PrimaryForegroundColor = TextPrimary;
            archive.AddChild(_storagePathBox);
            _storageImportButton = AddButton(archive, "Import Archive", 26, 172, 300, 66, true,
                delegate { ImportConversationArchive(); });
            _storageExportButton = AddButton(archive, "Export Selected History Item", 346, 172, 430, 66, false,
                delegate { ExportSelectedConversationArchive(); });
            AddText(archive, "Select an item in Conversations before exporting it. Imports receive a new ID and preserve the existing archive.", 26, 260, 17, TextMuted);
            RefreshStorageStatus();
        }

        private void RefreshStorageStatus()
        {
            if (_storageSummaryLabel == null) return;
            if (_conversationStore == null)
            {
                _storageSummaryLabel.Text = WrapText(_storageError ?? "PS4 Savedata is unavailable in this build.", 128);
                return;
            }
            try
            {
                IList<string> warnings;
                IList<StoredConversation> conversations = _conversationStore.List(out warnings);
                long usedBytes = _conversationStore.GetUsedBytes();
                _storageSummaryLabel.Text = WrapText(conversations.Count + " valid conversation(s)  •  " +
                    usedBytes.ToString("N0", CultureInfo.InvariantCulture) + " bytes in ORBA records  •  " +
                    warnings.Count + " unreadable record(s)", 128);
            }
            catch (Exception error)
            {
                _storageSummaryLabel.Text = WrapText("Storage inspection failed: " + error.Message, 128);
            }
        }

        private void ImportConversationArchive()
        {
            if (_conversationStore == null)
            {
                _storageSummaryLabel.Text = _storageError ?? "Conversation storage is unavailable.";
                return;
            }
            string path = (_storagePathBox.Text ?? string.Empty).Trim();
            try
            {
                StoredConversation imported = _conversationStore.Import(path);
                _selectedHistoryId = imported.Id;
                string importMessage = "Imported \"" + imported.Title + "\" as a new local conversation.";
                RefreshStorageStatus();
                _storageSummaryLabel.Text = WrapText(importMessage + "\n" + _storageSummaryLabel.Text, 128);
                _historySearchBox.Text = string.Empty;
                _historyPageIndex = 0;
                RefreshHistory();
            }
            catch (Exception error)
            {
                _storageSummaryLabel.Text = WrapText("Import failed safely: " + error.Message, 128);
            }
        }

        private void ExportSelectedConversationArchive()
        {
            if (_conversationStore == null || _selectedHistoryId == 0)
            {
                _storageSummaryLabel.Text = "Open Conversations and select an item before exporting.";
                return;
            }
            string path = (_storagePathBox.Text ?? string.Empty).Trim();
            try
            {
                string exported = _conversationStore.Export(_selectedHistoryId, path);
                RefreshStorageStatus();
                _storageSummaryLabel.Text = WrapText("Conversation exported to " + exported +
                    "\n" + _storageSummaryLabel.Text, 128);
            }
            catch (Exception error)
            {
                _storageSummaryLabel.Text = WrapText("Export failed safely: " + error.Message, 128);
            }
        }

        private void BuildToolsPage()
        {
            _toolsPage = AddPanel(_root, 380, 145, 1492, 880, Surface, 1.7f);
            AddText(_toolsPage, "Built-in Tools", 34, 28, 36, TextPrimary);
            AddText(_toolsPage, "Local-only utilities. Language tools require the active on-device model.", 36, 80, 19, TextMuted);
            Panel selector = AddPanel(_toolsPage, 28, 130, 1436, 90, SurfaceRaised, 1.7f);
            AddText(selector, "CHOOSE A TOOL", 22, 10, 13, TextMuted);
            string[] toolNames = { "Calculator", "Summarize", "Translate", "Writing", "Explain Code" };
            BuiltInToolKind[] kinds = { BuiltInToolKind.Calculator, BuiltInToolKind.Summarize,
                BuiltInToolKind.Translate, BuiltInToolKind.WritingAssistant, BuiltInToolKind.CodeExplanation };
            for (int i = 0; i < kinds.Length; i++)
            {
                BuiltInToolKind kind = kinds[i];
                Button button = AddButton(selector, toolNames[i], 18 + i * 282, 34, 264, 48,
                    i == 0, delegate { SelectBuiltInTool(kind); });
                _toolButtons.Add(button);
            }

            Panel input = AddPanel(_toolsPage, 28, 240, 1436, 192, SurfaceRaised, 1.7f);
            AddText(input, "INPUT", 22, 12, 14, Accent);
            _toolInputBox = new TextBox(1020, 22);
            _toolInputBox.Position = new Vector2(22, 52);
            _toolInputBox.BackgroundColor = Canvas;
            _toolInputBox.ForegroundColor = TextPrimary;
            _toolInputBox.PrimaryBackgroundColor = AccentBlue;
            _toolInputBox.PrimaryForegroundColor = TextPrimary;
            input.AddChild(_toolInputBox);
            AddText(input, "Target language (Translate)", 1080, 16, 14, TextMuted);
            _toolLanguageBox = new TextBox(300, 22);
            _toolLanguageBox.Position = new Vector2(1080, 52);
            _toolLanguageBox.Text = "English";
            _toolLanguageBox.BackgroundColor = Canvas;
            _toolLanguageBox.ForegroundColor = TextPrimary;
            _toolLanguageBox.PrimaryBackgroundColor = AccentBlue;
            _toolLanguageBox.PrimaryForegroundColor = TextPrimary;
            input.AddChild(_toolLanguageBox);
            _toolStatusLabel = AddText(input, "Calculator runs locally without a model.", 22, 104, 17, TextMuted);

            _toolRunButton = AddButton(_toolsPage, "Run Tool", 28, 450, 250, 62, true,
                delegate { RunSelectedTool(); });
            _toolClearButton = AddButton(_toolsPage, "Clear", 300, 450, 210, 62, false,
                delegate
                {
                    _toolInputBox.Text = string.Empty;
                    _toolResult.Clear();
                    _toolResultLabel.Text = "Result will appear here.";
                    _toolStatusLabel.Text = "Input cleared.";
                });
            _toolUseResultButton = AddButton(_toolsPage, "Use Result in Chat", 532, 450, 300, 62, false,
                delegate
                {
                    string value = _toolResult.GetPromptText();
                    if (value.Length == 0) return;
                    ShowPage(UiPage.Chat);
                    _promptBox.Text = value;
                    _promptBox.Focus();
                });
            Panel output = AddPanel(_toolsPage, 28, 535, 1436, 300, Canvas, 1.5f);
            output.AllowScroll = true;
            output.ScrollBarWidth = 8;
            AddText(output, "RESULT", 22, 14, 14, Accent);
            _toolResultLabel = AddText(output, "Result will appear here.", 22, 52, 21, TextPrimary);
            SelectBuiltInTool(BuiltInToolKind.Calculator);
        }

        private void SelectBuiltInTool(BuiltInToolKind kind)
        {
            _activeToolKind = kind;
            for (int i = 0; i < _toolButtons.Count; i++)
                _toolButtons[i].Primary = i == (int)kind;
            switch (kind)
            {
                case BuiltInToolKind.Calculator:
                    _toolStatusLabel.Text = "Deterministic arithmetic. No model or network required.";
                    break;
                case BuiltInToolKind.Summarize:
                    _toolStatusLabel.Text = "Summarizes only the text you provide using the loaded local model.";
                    break;
                case BuiltInToolKind.Translate:
                    _toolStatusLabel.Text = "Translate provided text into the target language using the loaded local model.";
                    break;
                case BuiltInToolKind.WritingAssistant:
                    _toolStatusLabel.Text = "Revises supplied writing while preserving its intent and facts.";
                    break;
                case BuiltInToolKind.CodeExplanation:
                    _toolStatusLabel.Text = "Explains supplied code. Code is never executed by OrbisAI.";
                    break;
            }
        }

        private void SetToolControlsEnabled(bool enabled)
        {
            for (int i = 0; i < _toolButtons.Count; i++)
                _toolButtons[i].Enabled = enabled;

            if (_toolInputBox != null) _toolInputBox.Enabled = enabled;
            if (_toolLanguageBox != null) _toolLanguageBox.Enabled = enabled;
            if (_toolRunButton != null) _toolRunButton.Enabled = enabled;
            if (_toolClearButton != null) _toolClearButton.Enabled = enabled;
            if (_toolUseResultButton != null) _toolUseResultButton.Enabled = enabled;

            // The sidebar must not point back into the tool selector row while
            // those controls are disabled for an in-flight model operation.
            if (_navTools != null)
                _navTools.Links = new ControlLink
                {
                    Up = _navStorage,
                    Down = _navDiagnostics,
                    Right = enabled ? (Control)_toolButtons[0] : (Control)_navDiagnostics
                };
        }

        private void RunSelectedTool()
        {
            string input = _toolInputBox.Text ?? string.Empty;
            if (_activeToolKind == BuiltInToolKind.Calculator)
            {
                string result, error;
                if (BuiltInToolService.TryCalculate(input, out result, out error))
                {
                    _toolResult.Set(result);
                    _toolResultLabel.Text = _toolResult.GetDisplayText(92);
                    _toolStatusLabel.Text = "Calculated locally.";
                }
                else
                {
                    _toolResult.Clear();
                    _toolResultLabel.Text = _toolResult.GetDisplayText(92);
                    _toolStatusLabel.Text = error;
                }
                return;
            }
            if (_inferenceBusy)
            {
                _toolStatusLabel.Text = "Another local inference operation is active.";
                return;
            }
            if (_inference == null || !_inference.IsReady)
            {
                _toolStatusLabel.Text = "Load a local model in Model Center before using this tool.";
                return;
            }

            string promptError;
            IList<ToolPromptMessage> toolPrompt = BuiltInToolService.BuildPrompt(
                _activeToolKind, input, _toolLanguageBox.Text, out promptError);
            if (toolPrompt == null)
            {
                _toolStatusLabel.Text = promptError;
                return;
            }
            List<InferenceMessage> messages = new List<InferenceMessage>();
            foreach (ToolPromptMessage message in toolPrompt)
                messages.Add(new InferenceMessage { Role = message.Role, Content = message.Content });
            try { _inference.ResetCancellation(); }
            catch (Exception resetError)
            {
                _toolStatusLabel.Text = "Could not prepare local tool: " + resetError.Message;
                return;
            }

            Interlocked.Exchange(ref _operationCancellationRequested, 0);
            _inferenceBusy = true;
            _sendButton.Text = "Stop";
            SetToolControlsEnabled(false);
            // Tool selectors are all disabled during inference. Move controller
            // focus to the still-enabled sidebar so a focused non-first selector
            // cannot become a directional-navigation dead end.
            _navTools.Focus();
            _toolStatusLabel.Text = "Running with the active local model...";
            _toolResult.Clear();
            _toolResultLabel.Text = "Working...";
            int operation = Interlocked.Increment(ref _operationId);
            _inferenceThread = new Thread(delegate()
            {
                string response = null;
                string error = null;
                bool succeeded = false;
                try { succeeded = _inference.TryGenerateChat(messages, out response, out error); }
                catch (Exception workerError) { error = "Local tool failed: " + workerError.Message; }
                _uiActions.Enqueue(delegate
                {
                    _inferenceBusy = false;
                    _inferenceThread = null;
                    _sendButton.Text = "Send";
                    SetToolControlsEnabled(true);
                    if (operation != _operationId) return;
                    if (succeeded)
                    {
                        _toolResult.Set(response);
                        _toolResultLabel.Text = _toolResult.GetDisplayText(92);
                        _toolStatusLabel.Text = "Finished locally. Review the result before using it.";
                    }
                    else
                    {
                        _toolResult.Set(response);
                        _toolResultLabel.Text = _toolResult.GetDisplayText(92);
                        _toolStatusLabel.Text = error ?? "The local tool could not complete.";
                    }
                    UpdateDiagnostics();
                });
            });
            _inferenceThread.IsBackground = true;
            _inferenceThread.Name = "OrbisAI built-in local tool";
            try
            {
                _inferenceThread.Start();
            }
            catch (Exception startError)
            {
                _inferenceBusy = false;
                _inferenceThread = null;
                _sendButton.Text = "Send";
                SetToolControlsEnabled(true);
                _toolResult.Clear();
                _toolResultLabel.Text = _toolResult.GetDisplayText(92);
                _toolStatusLabel.Text = "Could not start local tool: " + startError.Message;
                UpdateDiagnostics();
            }
        }

        private void BuildDiagnosticsPage()
        {
            _diagnosticsPage = AddPanel(_root, 380, 145, 1492, 880, Surface, 1.7f);
            AddText(_diagnosticsPage, "Diagnostics", 34, 28, 36, TextPrimary);
            AddText(_diagnosticsPage, "Local runtime and storage state. No prompt telemetry is collected.", 36, 80, 19, TextMuted);
            Panel card = AddPanel(_diagnosticsPage, 28, 140, 1436, 560, SurfaceRaised, 1.7f);
            AddText(card, "LOCAL RUNTIME STATUS", 26, 20, 16, Accent);
            _diagnosticsSummaryLabel = AddText(card, "Collecting local diagnostics...", 26, 62, 20, TextPrimary);
            _benchmarkSummaryLabel = AddText(card, "Benchmark Center: run the same local test set with each bundled model to compare results.", 26, 410, 17, TextMuted);
            _diagnosticsRefreshButton = AddButton(_diagnosticsPage, "Refresh Diagnostics", 28, 730, 300, 66,
                true, delegate { UpdateDiagnostics(); });
            _benchmarkButton = AddButton(_diagnosticsPage, "Run Model Benchmark", 350, 730, 360, 66,
                false, delegate { RunModelBenchmark(); });
            _selfTestButton = AddButton(_diagnosticsPage, "Run AI Self-Test", 720, 730, 320, 66,
                false, delegate { RunAiSelfTest(); });
            _selfTestStatusLabel = AddText(_diagnosticsPage,
                "AI Self-Test checks the active model locally. It does not create a chat or send data over a network.",
                28, 812, 16, TextMuted);
            _diagnosticsRefreshButton.Links = new ControlLink
            {
                Left = _navDiagnostics, Up = _navDiagnostics, Down = _navSettings, Right = _benchmarkButton
            };
            _benchmarkButton.Links = new ControlLink
            {
                Left = _diagnosticsRefreshButton, Up = _navDiagnostics, Down = _navSettings, Right = _selfTestButton
            };
            _selfTestButton.Links = new ControlLink
            {
                Left = _benchmarkButton, Up = _navDiagnostics, Down = _navSettings, Right = _navDiagnostics
            };
            RefreshBenchmarkSummary();
            UpdateDiagnostics();
        }

        private void UpdateDiagnostics()
        {
            if (_diagnosticsSummaryLabel == null) return;
            ModelDefinition selected = ModelCatalog.Find(_selectedModelId);
            string loaded = string.IsNullOrEmpty(_loadedModelId) ? "none" : _loadedModelId;
            string engineVersion = _inference == null ? "unavailable" : _inference.RuntimeVersion;
            string engineReady = _inference != null && _inference.IsReady ? "ready" : "not ready";
            string storage = "unavailable";
            try
            {
                if (_conversationStore != null)
                    storage = "mounted; " + _conversationStore.GetUsedBytes().ToString("N0", CultureInfo.InvariantCulture) + " bytes of conversation files";
            }
            catch (Exception error) { storage = "inspection failed: " + error.Message; }
            string[] lines =
            {
                "Application: OrbisAI " + AppVersion,
                "Native engine: " + engineVersion + " (" + engineReady + ")",
                "Selected model: " + (selected == null ? _selectedModelId : selected.DisplayName + " [" + selected.Id + "]"),
                "Loaded model: " + loaded,
                "Inference operation: " + (_inferenceBusy ? "busy" : "idle"),
                "Last local output: " + (!_hasGenerationMetrics ? "not run" :
                    _lastGeneratedTokens + " generated tokens in " + _lastGenerationMilliseconds + " ms (" +
                    _lastTokensPerSecond.ToString("0.0", CultureInfo.InvariantCulture) + " tokens/s; " +
                    Math.Round(_lastCharactersPerSecond).ToString("N0", CultureInfo.InvariantCulture) + " chars/s)"),
                "Settings: " + _runtimeSettings.Threads + " threads  •  " + _runtimeSettings.ContextTokens +
                    " context tokens  •  " + _runtimeSettings.MaxNewTokens + " output tokens  •  top-k " + _runtimeSettings.TopK +
                    "  •  repeat penalty " + _runtimeSettings.RepeatPenalty.ToString("0.##", CultureInfo.InvariantCulture) +
                    " / " + _runtimeSettings.RepeatLastN + " tokens",
                "Conversation storage: " + storage,
                "Storage warning: " + (_storageError ?? "none"),
                "Native initialization: " + (_inferenceInitializationError ?? "none"),
                "Network inference: disabled"
            };
            _diagnosticsSummaryLabel.Text = WrapText(string.Join("\n", lines), 118);
        }

        private void RefreshBenchmarkSummary()
        {
            if (_benchmarkSummaryLabel == null) return;
            if (_benchmarkHistoryStore == null)
            {
                _benchmarkSummaryLabel.Text = "Benchmark history is unavailable until PS4 workspace storage is mounted.";
                return;
            }

            IList<BenchmarkRunRecord> records;
            try { records = _benchmarkHistoryStore.List(); }
            catch (Exception error)
            {
                _benchmarkSummaryLabel.Text = "Benchmark history could not be read: " + error.Message;
                return;
            }

            string[] ids = { "orbis-nano", "orbis-lite", "orbis-plus" };
            List<string> lines = new List<string>();
            lines.Add("Same three prompts, run locally. Select each model in Model Center and run again to compare:");
            foreach (string id in ids)
            {
                List<BenchmarkRunRecord> recent = new List<BenchmarkRunRecord>();
                for (int i = records.Count - 1; i >= 0 && recent.Count < 3; i--)
                    if (records[i].ModelId == id) recent.Add(records[i]);
                ModelDefinition model = ModelCatalog.Find(id);
                string name = model == null ? id : model.DisplayName;
                if (recent.Count == 0)
                {
                    lines.Add(name + ": not benchmarked yet");
                }
                else
                {
                    long tokens = 0;
                    long milliseconds = 0;
                    foreach (BenchmarkRunRecord record in recent)
                    {
                        tokens += record.GeneratedTokens;
                        milliseconds += record.ElapsedMilliseconds;
                    }
                    string sample = (recent[0].ResponseText ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
                    if (sample.Length > 64)
                    {
                        int previewLength = 64;
                        if (char.IsHighSurrogate(sample[previewLength - 1]) &&
                            char.IsLowSurrogate(sample[previewLength]))
                            previewLength--;
                        sample = sample.Substring(0, previewLength) + "…";
                    }
                    lines.Add(name + ": " +
                        (tokens * 1000.0 / Math.Max(1L, milliseconds)).ToString("0.0", CultureInfo.InvariantCulture) +
                        " tokens/s avg (" + recent.Count + " tests) · sample: " +
                        (sample.Length == 0 ? "no saved output" : sample));
                }
            }
            _benchmarkSummaryLabel.Text = WrapText(string.Join("\n", lines), 124);
        }

        private void SetBenchmarkBusy(bool busy)
        {
            // Both diagnostics actions share the single native inference worker.
            // Disable both while either action owns it to prevent overlapping calls.
            if (_benchmarkButton != null)
                _benchmarkButton.Enabled = !busy;
            if (_selfTestButton != null)
                _selfTestButton.Enabled = !busy;

            if (_diagnosticsRefreshButton != null)
                _diagnosticsRefreshButton.Links = new ControlLink
                {
                    Left = _navDiagnostics,
                    Up = _navDiagnostics,
                    Down = _navSettings,
                    Right = busy ? (Control)_navDiagnostics : (Control)_benchmarkButton
                };
            if (_benchmarkButton != null)
                _benchmarkButton.Links = new ControlLink
                {
                    Left = _diagnosticsRefreshButton,
                    Up = _navDiagnostics,
                    Down = _navSettings,
                    Right = busy ? (Control)_navDiagnostics : (Control)_selfTestButton
                };
            if (_selfTestButton != null)
                _selfTestButton.Links = new ControlLink
                {
                    Left = busy ? (Control)_navDiagnostics : (Control)_benchmarkButton,
                    Up = _navDiagnostics,
                    Down = _navSettings,
                    Right = _navDiagnostics
                };
        }

        private void RunAiSelfTest()
        {
            if (_selfTestStatusLabel == null)
                return;
            if (_inferenceBusy)
            {
                _selfTestStatusLabel.Text = "AI Self-Test unavailable: another inference operation is already running.";
                return;
            }
            if (_inference == null || !_inference.IsReady)
            {
                _selfTestStatusLabel.Text = "Load a bundled model in Model Center before running the AI Self-Test.";
                return;
            }

            try
            {
                _inference.ResetCancellation();
            }
            catch (Exception resetError)
            {
                _selfTestStatusLabel.Text = "Could not prepare AI Self-Test: " + resetError.Message;
                return;
            }

            List<InferenceMessage> messages = new List<InferenceMessage>
            {
                new InferenceMessage
                {
                    Role = "system",
                    Content = "You are OrbisAI running locally. Reply with the exact marker ORBISAI_OK and nothing else."
                },
                new InferenceMessage { Role = "user", Content = "Return the marker now." }
            };
            string modelId = string.IsNullOrEmpty(_loadedModelId) ? _selectedModelId : _loadedModelId;
            Interlocked.Exchange(ref _operationCancellationRequested, 0);
            int operation = Interlocked.Increment(ref _operationId);
            _inferenceBusy = true;
            _sendButton.Text = "Stop";
            SetBenchmarkBusy(true);
            _navDiagnostics.Focus();
            _selfTestStatusLabel.Text = "Running local prompt formatting and inference checks with " + modelId + "...";
            UpdateDiagnostics();

            _inferenceThread = new Thread(delegate()
            {
                string response = null;
                string error = null;
                bool succeeded = false;
                StringBuilder streamedResponse = new StringBuilder();
                Stopwatch timer = Stopwatch.StartNew();
                try
                {
                    // Exercise the same streaming overload used by the chat UI,
                    // while keeping the self-test transcript out of chat history.
                    succeeded = _inference.TryGenerateChat(messages, delegate(string chunk)
                    {
                        if (!string.IsNullOrEmpty(chunk))
                            streamedResponse.Append(chunk);
                    }, out response, out error);
                }
                catch (Exception workerError)
                {
                    error = "AI Self-Test failed unexpectedly: " + workerError.Message;
                }
                timer.Stop();

                bool receivedResponse = succeeded && !string.IsNullOrWhiteSpace(response);
                bool markerReturned = receivedResponse &&
                    response.IndexOf("ORBISAI_OK", StringComparison.OrdinalIgnoreCase) >= 0;
                bool streamMatches = receivedResponse &&
                    string.Equals(streamedResponse.ToString(), response, StringComparison.Ordinal);
                string resultText = markerReturned && streamMatches
                    ? "PASS: " + modelId + " passed chat formatting, inference and token-stream checks in " +
                      Math.Max(1L, timer.ElapsedMilliseconds) + " ms. No conversation was saved."
                    : "NOT PASSED: " + (error ?? (receivedResponse
                        ? (!markerReturned
                            ? "The model generated text but did not return the required ORBISAI_OK marker."
                            : "The streamed response did not match the completed response.")
                        : "The model returned no response.")) +
                      " No conversation was saved.";

                _uiActions.Enqueue(delegate
                {
                    _inferenceBusy = false;
                    _inferenceThread = null;
                    _sendButton.Text = "Send";
                    SetBenchmarkBusy(false);
                    _selfTestStatusLabel.Text = WrapText(
                        operation == _operationId ? resultText : "AI Self-Test was interrupted. " + resultText, 124);
                    UpdateDiagnostics();
                    UpdateRuntimeStatus();
                });
            });
            _inferenceThread.IsBackground = true;
            _inferenceThread.Name = "OrbisAI AI self-test";
            try
            {
                _inferenceThread.Start();
            }
            catch (Exception startError)
            {
                _inferenceBusy = false;
                _inferenceThread = null;
                _sendButton.Text = "Send";
                SetBenchmarkBusy(false);
                _selfTestStatusLabel.Text = "Could not start AI Self-Test: " + startError.Message;
                UpdateDiagnostics();
            }
        }

        private void RunModelBenchmark()
        {
            if (_benchmarkHistoryStore == null)
            {
                _benchmarkSummaryLabel.Text = "Benchmark Center requires PS4 workspace storage.";
                return;
            }
            if (_inferenceBusy)
            {
                _benchmarkSummaryLabel.Text = "Wait for the active inference operation to finish.";
                return;
            }
            if (_inference == null || !_inference.IsReady)
            {
                _benchmarkSummaryLabel.Text = "Load a bundled model in Model Center before benchmarking.";
                return;
            }

            try
            {
                // Reset once before the entire benchmark. Resetting before every
                // prompt could erase a stop request made between test runs.
                _inference.ResetCancellation();
            }
            catch (Exception resetError)
            {
                _benchmarkSummaryLabel.Text = "Could not prepare benchmark: " + resetError.Message;
                return;
            }

            string modelId = string.IsNullOrEmpty(_loadedModelId) ? _selectedModelId : _loadedModelId;
            string[] prompts =
            {
                "Explain in three clear steps how a bicycle's gears help a rider climb a hill.",
                "Summarize the difference between RAM and storage in two short paragraphs.",
                "A library has 24 shelves with 18 books on each shelf. How many books are there? Show the calculation."
            };
            SetBenchmarkBusy(true);
            // Keep controller navigation on the enabled sidebar.
            _navDiagnostics.Focus();
            _benchmarkSummaryLabel.Text = "Running three fixed prompts against " + modelId +
                ". Keep the app open; cancel is available through the normal stop control.";
            Interlocked.Exchange(ref _operationCancellationRequested, 0);
            _inferenceBusy = true;
            _sendButton.Text = "Stop";
            int operation = Interlocked.Increment(ref _operationId);

            _inferenceThread = new Thread(delegate()
            {
                List<string> runLines = new List<string>();
                int successful = 0;
                long totalTokens = 0;
                long totalMilliseconds = 0;
                try
                {
                    for (int index = 0; index < prompts.Length; index++)
                    {
                        List<InferenceMessage> messages = new List<InferenceMessage>
                        {
                            new InferenceMessage
                            {
                                Role = "system",
                                Content = "You are a helpful offline assistant. Answer the task accurately and clearly. Do not claim internet access."
                            },
                            new InferenceMessage { Role = "user", Content = prompts[index] }
                        };
                        int generatedTokens = 0;
                        string response = null;
                        string error = null;
                        Stopwatch timer = Stopwatch.StartNew();
                        bool ok = _inference.TryGenerateChat(messages,
                            delegate(string chunk) { Interlocked.Increment(ref generatedTokens); },
                            out response, out error);
                        timer.Stop();

                        if (!ok)
                        {
                            runLines.Add("Test " + (index + 1) + " failed: " + (error ?? "no response"));
                            break;
                        }

                        int sampleLength = response == null ? 0 : Math.Min(4096, response.Length);
                        if (response != null && sampleLength > 0 && sampleLength < response.Length &&
                            char.IsHighSurrogate(response[sampleLength - 1]) &&
                            char.IsLowSurrogate(response[sampleLength]))
                            sampleLength--;

                        BenchmarkRunRecord record = new BenchmarkRunRecord
                        {
                            ModelId = modelId,
                            ElapsedMilliseconds = Math.Max(1L, timer.ElapsedMilliseconds),
                            GeneratedTokens = generatedTokens,
                            ResponseCharacters = response == null ? 0 : response.Length,
                            ResponseText = response == null ? string.Empty : response.Substring(0, sampleLength)
                        };
                        _benchmarkHistoryStore.Add(record);
                        successful++;
                        totalTokens += record.GeneratedTokens;
                        totalMilliseconds += record.ElapsedMilliseconds;
                        runLines.Add("Test " + (index + 1) + ": " +
                            record.TokensPerSecond.ToString("0.0", CultureInfo.InvariantCulture) +
                            " tokens/s · " + record.GeneratedTokens + " generated tokens");
                    }
                }
                catch (Exception error)
                {
                    runLines.Add("Benchmark stopped: " + error.Message);
                }

                string resultText = successful == 0
                    ? string.Join("\n", runLines)
                    : "Model: " + modelId + "\nCompleted: " + successful + "/3 tests\n" +
                      "Combined throughput: " +
                      (totalTokens * 1000.0 / Math.Max(1L, totalMilliseconds)).ToString("0.0", CultureInfo.InvariantCulture) +
                      " generated tokens/s\n" + string.Join("\n", runLines);

                _uiActions.Enqueue(delegate
                {
                    _inferenceBusy = false;
                    _inferenceThread = null;
                    _sendButton.Text = "Send";
                    SetBenchmarkBusy(false);
                    RefreshBenchmarkSummary();
                    if (operation == _operationId)
                        _benchmarkSummaryLabel.Text = WrapText(resultText + "\n\n" + _benchmarkSummaryLabel.Text, 124);
                    UpdateDiagnostics();
                });
            });
            _inferenceThread.IsBackground = true;
            _inferenceThread.Name = "OrbisAI model benchmark";
            try
            {
                _inferenceThread.Start();
            }
            catch (Exception startError)
            {
                _inferenceBusy = false;
                _inferenceThread = null;
                _sendButton.Text = "Send";
                SetBenchmarkBusy(false);
                _benchmarkSummaryLabel.Text = "Could not start benchmark: " + startError.Message;
                UpdateDiagnostics();
            }
        }

        private void BuildSettingsPage()
        {
            _settingsPage = AddPanel(_root, 380, 145, 1492, 880, Surface, 1.7f);
            AddText(_settingsPage, "Settings", 34, 28, 36, TextPrimary);
            AddText(_settingsPage, "Runtime values are saved locally and applied on the next model load", 36, 80, 19, TextMuted);

            Panel runtime = AddPanel(_settingsPage, 28, 135, 1436, 500, SurfaceRaised, 1.7f);
            AddText(runtime, "LOCAL INFERENCE CONFIGURATION", 26, 20, 16, Accent);
            AddSettingField(runtime, "CPU THREADS  (1–16)", "4", 26, 72, 400, out _threadsBox);
            AddSettingField(runtime, "CONTEXT TOKENS  (128–4096)", "512", 500, 72, 400, out _contextTokensBox);
            AddSettingField(runtime, "MAX OUTPUT TOKENS  (1–1024)", "192", 974, 72, 400, out _maxNewTokensBox);
            AddSettingField(runtime, "TEMPERATURE  (0–2)", "0.7", 26, 235, 400, out _temperatureBox);
            AddSettingField(runtime, "TOP-P  (>0–1)", "0.9", 500, 235, 400, out _topPBox);
            AddSettingField(runtime, "TOP-K  (1–1000)", "40", 974, 235, 400, out _topKBox);
            AddSettingField(runtime, "REPEAT PENALTY  (1.0–1.5)", "1.1", 26, 340, 400, out _repeatPenaltyBox);
            AddSettingField(runtime, "REPEAT WINDOW  (0–4096)", "64", 500, 340, 400, out _repeatLastNBox);

            _saveSettingsButton = AddButton(runtime, "Save Settings", 974, 340, 400, 72, true,
                delegate { SaveRuntimeSettings(); });
            _settingsStatus = AddText(runtime, "Sampling controls adjust output variety and repetition. Changes apply on the next model load.", 28, 420, 18, TextMuted);

            _threadsBox.Links = new ControlLink { Right = _contextTokensBox, Down = _temperatureBox, Left = _navSettings };
            _contextTokensBox.Links = new ControlLink { Left = _threadsBox, Right = _maxNewTokensBox, Down = _topPBox };
            _maxNewTokensBox.Links = new ControlLink { Left = _contextTokensBox, Down = _saveSettingsButton };
            _temperatureBox.Links = new ControlLink { Up = _threadsBox, Right = _topPBox, Down = _saveSettingsButton };
            _topPBox.Links = new ControlLink { Left = _temperatureBox, Up = _contextTokensBox, Right = _topKBox };
            _topKBox.Links = new ControlLink { Left = _topPBox, Up = _maxNewTokensBox, Down = _repeatPenaltyBox };
            _repeatPenaltyBox.Links = new ControlLink { Left = _navSettings, Right = _repeatLastNBox, Up = _topKBox, Down = _saveSettingsButton };
            _repeatLastNBox.Links = new ControlLink { Left = _repeatPenaltyBox, Up = _topKBox, Down = _saveSettingsButton };
            _saveSettingsButton.Links = new ControlLink { Up = _repeatLastNBox, Left = _repeatPenaltyBox, Down = _navAbout };

            AddInfoCard(_settingsPage, "DISPLAY", "1920 × 1080 target canvas  •  60 FPS render-loop target", 28, 660, 690, 90);
            AddInfoCard(_settingsPage, "CONTROLLER / PRIVACY", "DualShock 4  •  no login  •  no API key  •  no cloud endpoint", 740, 660, 724, 90);
            PopulateSettingsFields();
        }

        private void AddSettingField(Panel parent, string title, string initialValue,
            int x, int y, int width, out TextBox textBox)
        {
            AddText(parent, title, x, y, 15, TextMuted);
            textBox = new TextBox(width, 22);
            textBox.Position = new Vector2(x, y + 28);
            textBox.BackgroundColor = Canvas;
            textBox.ForegroundColor = TextPrimary;
            textBox.PrimaryBackgroundColor = AccentBlue;
            textBox.PrimaryForegroundColor = TextPrimary;
            textBox.Text = initialValue;
            parent.AddChild(textBox);
        }

        private void PopulateSettingsFields()
        {
            if (_threadsBox == null)
                return;

            _threadsBox.Text = _runtimeSettings.Threads.ToString(CultureInfo.InvariantCulture);
            _contextTokensBox.Text = _runtimeSettings.ContextTokens.ToString(CultureInfo.InvariantCulture);
            _maxNewTokensBox.Text = _runtimeSettings.MaxNewTokens.ToString(CultureInfo.InvariantCulture);
            _temperatureBox.Text = _runtimeSettings.Temperature.ToString("0.##", CultureInfo.InvariantCulture);
            _topPBox.Text = _runtimeSettings.TopP.ToString("0.##", CultureInfo.InvariantCulture);
            _topKBox.Text = _runtimeSettings.TopK.ToString(CultureInfo.InvariantCulture);
            _repeatPenaltyBox.Text = _runtimeSettings.RepeatPenalty.ToString("0.##", CultureInfo.InvariantCulture);
            _repeatLastNBox.Text = _runtimeSettings.RepeatLastN.ToString(CultureInfo.InvariantCulture);
        }

        private void SaveRuntimeSettings()
        {
            int threads;
            uint contextTokens;
            uint maxNewTokens;
            float temperature;
            float topP;
            int topK;
            float repeatPenalty;
            int repeatLastN;

            if (!int.TryParse(_threadsBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out threads) ||
                !uint.TryParse(_contextTokensBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out contextTokens) ||
                !uint.TryParse(_maxNewTokensBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out maxNewTokens) ||
                !float.TryParse(_temperatureBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out temperature) ||
                !float.TryParse(_topPBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out topP) ||
                !int.TryParse(_topKBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out topK) ||
                !float.TryParse(_repeatPenaltyBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out repeatPenalty) ||
                !int.TryParse(_repeatLastNBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out repeatLastN))
            {
                _settingsStatus.Text = "Invalid value. Use numbers and a dot for decimal values.";
                return;
            }

            string modelLibraryRoot;
            try
            {
                modelLibraryRoot = _runtimeSettings.ModelLibraryRoot;
                if (string.IsNullOrWhiteSpace(modelLibraryRoot))
                    modelLibraryRoot = GetApplicationRoot();
            }
            catch (Exception rootError)
            {
                _settingsStatus.Text = "Could not resolve the model library directory: " + rootError.Message;
                return;
            }

            RuntimeInferenceSettings candidate = new RuntimeInferenceSettings
            {
                Threads = threads,
                ContextTokens = contextTokens,
                MaxNewTokens = maxNewTokens,
                Temperature = temperature,
                TopP = topP,
                TopK = topK,
                RepeatPenalty = repeatPenalty,
                RepeatLastN = repeatLastN,
                ModelId = _selectedModelId,
                ModelLibraryRoot = modelLibraryRoot
            };

            string validationError;
            if (!candidate.Validate(out validationError))
            {
                _settingsStatus.Text = validationError;
                return;
            }

            try
            {
                if (_settingsStore != null)
                    _settingsStore.Save(candidate);

                _runtimeSettings = candidate;
                _settingsStatus.Text = _settingsStore != null
                    ? "Settings saved locally. Reload the selected model to apply these values."
                    : "Settings updated for this session only. Reload the selected model to apply these values.";
            }
            catch (Exception error)
            {
                _settingsStatus.Text = "Could not save settings: " + error.Message;
            }
        }

        private void BuildPromptLibraryOverlay()
        {
            _promptLibraryOverlay = AddPanel(_chatPage, 520, 80, 900, 720, SurfaceRaised, 2.0f);
            _promptLibraryOverlay.Visible = false;
            AddText(_promptLibraryOverlay, "Prompt Library & Assistant Presets", 28, 22, 27, TextPrimary);
            AddText(_promptLibraryOverlay, "Choose a ready-made assistant, a saved prompt, or create your own personality.", 30, 68, 17, TextMuted);
            _promptLibraryEntries = AddPanel(_promptLibraryOverlay, 20, 112, 860, 300, Canvas, 1.5f);
            _promptLibraryEntries.AllowScroll = true;
            _promptLibraryEntries.ScrollBarWidth = 8;

            AddText(_promptLibraryOverlay, "CREATE A CUSTOM ASSISTANT", 22, 430, 15, Accent);
            AddText(_promptLibraryOverlay, "Name", 22, 462, 14, TextMuted);
            _customPresetNameBox = new TextBox(350, 22);
            _customPresetNameBox.Position = new Vector2(22, 485);
            _customPresetNameBox.Text = "My Assistant";
            _customPresetNameBox.BackgroundColor = Canvas;
            _customPresetNameBox.ForegroundColor = TextPrimary;
            _customPresetNameBox.PrimaryBackgroundColor = AccentBlue;
            _customPresetNameBox.PrimaryForegroundColor = TextPrimary;
            _promptLibraryOverlay.AddChild(_customPresetNameBox);

            AddText(_promptLibraryOverlay, "Personality / system instructions", 396, 462, 14, TextMuted);
            _customSystemPromptBox = new TextBox(480, 22);
            _customSystemPromptBox.Position = new Vector2(396, 485);
            _customSystemPromptBox.Text = PromptLibraryStoreDefaultSystemPrompt();
            _customSystemPromptBox.BackgroundColor = Canvas;
            _customSystemPromptBox.ForegroundColor = TextPrimary;
            _customSystemPromptBox.PrimaryBackgroundColor = AccentBlue;
            _customSystemPromptBox.PrimaryForegroundColor = TextPrimary;
            _promptLibraryOverlay.AddChild(_customSystemPromptBox);

            _saveCustomPresetButton = AddButton(_promptLibraryOverlay, "Save Custom Assistant", 22, 555, 410, 62, true,
                delegate { SaveCustomAssistantPreset(); });
            _promptLibraryCloseButton = AddButton(_promptLibraryOverlay, "Close", 456, 555, 420, 62, false,
                delegate { _promptLibraryOverlay.Visible = false; _promptsButton.Focus(); });
            _customPresetNameBox.Links = new ControlLink { Up = _promptPresetButtons.Count > 0 ? _promptPresetButtons[0] : _promptLibraryCloseButton, Right = _customSystemPromptBox, Down = _saveCustomPresetButton };
            _customSystemPromptBox.Links = new ControlLink { Left = _customPresetNameBox, Down = _saveCustomPresetButton };
            _saveCustomPresetButton.Links = new ControlLink { Up = _customPresetNameBox, Right = _promptLibraryCloseButton };
            _promptLibraryCloseButton.Links = new ControlLink { Left = _saveCustomPresetButton, Up = _customSystemPromptBox };
            RefreshPromptLibrary();
        }

        private void OpenPromptLibrary()
        {
            if (_promptLibraryStore == null)
            {
                _runtimeStatus.Text = "Prompt Library requires PS4 Savedata workspace storage.";
                return;
            }
            if (string.IsNullOrWhiteSpace(_customPresetNameBox.Text))
                _customPresetNameBox.Text = "My Assistant";
            if (string.IsNullOrWhiteSpace(_customSystemPromptBox.Text))
                _customSystemPromptBox.Text = PromptLibraryStoreDefaultSystemPrompt();
            RefreshPromptLibrary();
            _promptLibraryOverlay.Visible = true;
            if (_promptPresetButtons.Count > 0) _promptPresetButtons[0].Focus();
            else _promptLibraryCloseButton.Focus();
        }

        private void ActivateAssistantPreset(PromptPreset preset)
        {
            if (preset == null)
                return;

            _activeSystemPrompt = preset.SystemPrompt;
            if (_activeAssistantStore == null)
                return;

            try { _activeAssistantStore.Save(preset.Id); }
            catch (Exception error)
            {
                RecordStorageWarning("Active assistant preference could not be saved: " + error.Message);
            }
        }

        private void RefreshPromptLibrary()
        {
            if (_promptLibraryEntries == null || _promptLibraryStore == null) return;
            _promptLibraryEntries.RemoveChildren(true);
            _promptPresetButtons.Clear();
            IList<PromptPreset> presets = _promptLibraryStore.List();
            for (int i = 0; i < presets.Count; i++)
            {
                PromptPreset preset = presets[i];
                Button entry = AddButton(_promptLibraryEntries,
                    preset.Name + (preset.BuiltIn ? "  ·  built-in" : "  ·  saved"),
                    14, 10 + i * 48, 780, 42, false,
                    delegate
                    {
                        ActivateAssistantPreset(preset);
                        if (!string.IsNullOrEmpty(preset.PromptTemplate))
                            _promptBox.Text = preset.PromptTemplate;
                        _runtimeStatus.Text = "Assistant preset applied: " + preset.Name;
                        _promptLibraryOverlay.Visible = false;
                        _promptBox.Focus();
                    });
                _promptPresetButtons.Add(entry);
            }
            for (int i = 0; i < _promptPresetButtons.Count; i++)
                _promptPresetButtons[i].Links = new ControlLink
                {
                    Up = i == 0 ? (Control)_promptLibraryCloseButton : _promptPresetButtons[i - 1],
                    Down = i + 1 < _promptPresetButtons.Count ? (Control)_promptPresetButtons[i + 1] : (Control)_customPresetNameBox
                };
            _customPresetNameBox.Links = new ControlLink
            {
                Up = _promptPresetButtons.Count > 0 ? (Control)_promptPresetButtons[_promptPresetButtons.Count - 1] : (Control)_promptLibraryCloseButton,
                Right = _customSystemPromptBox,
                Down = _saveCustomPresetButton
            };
        }

        private void SaveCurrentPromptPreset()
        {
            if (_promptLibraryStore == null)
            {
                _runtimeStatus.Text = "Prompt Library requires PS4 Savedata workspace storage.";
                return;
            }
            string prompt = _promptBox.Text ?? string.Empty;
            if (string.IsNullOrWhiteSpace(prompt))
            {
                _runtimeStatus.Text = "Type a prompt before saving it to your library.";
                _promptBox.Focus();
                return;
            }
            try
            {
                int number = _promptLibraryStore.List().Count;
                string system = string.IsNullOrWhiteSpace(_activeSystemPrompt)
                    ? PromptLibraryStoreDefaultSystemPrompt() : _activeSystemPrompt;
                PromptPreset saved = _promptLibraryStore.Save("My Prompt " + number.ToString(CultureInfo.InvariantCulture),
                    system, prompt);
                _runtimeStatus.Text = "Saved prompt preset: " + saved.Name;
                RefreshPromptLibrary();
            }
            catch (Exception error)
            {
                _runtimeStatus.Text = "Could not save prompt: " + error.Message;
            }
        }

        private void SaveCustomAssistantPreset()
        {
            if (_promptLibraryStore == null)
            {
                _runtimeStatus.Text = "Custom assistants require PS4 workspace storage.";
                return;
            }
            try
            {
                PromptPreset preset = _promptLibraryStore.Save(
                    _customPresetNameBox.Text, _customSystemPromptBox.Text, string.Empty);
                ActivateAssistantPreset(preset);
                _runtimeStatus.Text = "Custom assistant saved and activated: " + preset.Name;
                RefreshPromptLibrary();
                _customPresetNameBox.Text = string.Empty;
                _customSystemPromptBox.Text = string.Empty;
                _promptLibraryOverlay.Visible = false;
                _promptBox.Focus();
            }
            catch (Exception error)
            {
                _runtimeStatus.Text = "Custom assistant was not saved: " + error.Message;
            }
        }

        private static string PromptLibraryStoreDefaultSystemPrompt()
        {
            return "You are OrbisAI, a helpful offline assistant. Answer clearly and honestly. Do not claim to access the internet or remote services. If unsure, say so.";
        }

        private void PersistComposerDraft()
        {
            if (_draftStore == null || _promptBox == null || _currentConversation == null) return;
            string text = _promptBox.Text ?? string.Empty;
            ulong conversationId = _currentConversation.Id;
            bool isPromptEdit = _pendingEditHistory != null;
            if (conversationId == _lastPersistedDraftConversationId &&
                _lastPersistedDraftIsPromptEdit == isPromptEdit &&
                string.Equals(text, _lastPersistedDraft, StringComparison.Ordinal)) return;
            try
            {
                _draftStore.Save(conversationId, text, isPromptEdit);
                _lastPersistedDraft = text;
                _lastPersistedDraftConversationId = conversationId;
                _lastPersistedDraftIsPromptEdit = isPromptEdit;
            }
            catch (Exception error)
            {
                _storageError = "Draft autosave failed: " + error.Message;
            }
        }

        private void ClearSavedDraft()
        {
            if (_draftStore == null || _currentConversation == null) return;
            ulong conversationId = _currentConversation.Id;
            try
            {
                _draftStore.Clear(conversationId);
                _lastPersistedDraft = string.Empty;
                _lastPersistedDraftConversationId = conversationId;
                _lastPersistedDraftIsPromptEdit = false;
            }
            catch (Exception error) { _storageError = "Draft cleanup failed: " + error.Message; }
        }

        private void RestoreComposerDraft()
        {
            if (_draftStore == null || _promptBox == null || _currentConversation == null) return;
            try
            {
                ulong currentId = _currentConversation.Id;
                DraftSnapshot draft = _draftStore.Load(currentId);
                if (draft != null && draft.ConversationId == currentId && !string.IsNullOrEmpty(draft.Text))
                {
                    _promptBox.Text = draft.Text;
                    _lastPersistedDraft = draft.Text;
                    _lastPersistedDraftConversationId = currentId;
                    _lastPersistedDraftIsPromptEdit = draft.IsPromptEdit;
                    if (draft.IsPromptEdit)
                    {
                        List<StoredMessage> candidateHistory =
                            new List<StoredMessage>(_currentConversation.Messages);
                        string originalPrompt;
                        if (ConversationTurnEditor.TryRemoveLastUserTurn(candidateHistory, out originalPrompt))
                        {
                            _pendingEditHistory = candidateHistory;
                            _editingLastPrompt = true;
                            _runtimeStatus.Text = "Recovered an unfinished edit to the last prompt.";
                        }
                        else
                        {
                            _pendingEditHistory = null;
                            _editingLastPrompt = false;
                            _runtimeStatus.Text = "Recovered the draft as a new prompt because its original turn is unavailable.";
                        }
                    }
                    else
                    {
                        _pendingEditHistory = null;
                        _editingLastPrompt = false;
                        _runtimeStatus.Text = "Recovered an unfinished local draft.";
                    }
                }
                else
                {
                    _promptBox.Text = string.Empty;
                    _lastPersistedDraft = string.Empty;
                    _lastPersistedDraftConversationId = currentId;
                    _lastPersistedDraftIsPromptEdit = false;
                    _pendingEditHistory = null;
                    _editingLastPrompt = false;
                }
            }
            catch (Exception error)
            {
                _storageError = "Saved draft could not be recovered: " + error.Message;
            }
        }

        private void UpdateHistoryMetadataControls(ulong id)
        {
            bool hasSelection = id != 0;
            bool hasMetadata = hasSelection && _workspaceMetadataStore != null;

            if (_historyOpenButton != null) _historyOpenButton.Enabled = hasSelection;
            if (_historyRenameButton != null) _historyRenameButton.Enabled = hasSelection;
            if (_historyDeleteButton != null) _historyDeleteButton.Enabled = hasSelection;
            if (_historyPinButton != null) _historyPinButton.Enabled = hasMetadata;
            if (_historyFolderBox != null) _historyFolderBox.Enabled = hasMetadata;
            if (_historyFolderSaveButton != null) _historyFolderSaveButton.Enabled = hasMetadata;

            if (!hasMetadata)
            {
                if (_historyPinButton != null) _historyPinButton.Text = "Pin Conversation";
                if (_historyFolderBox != null) _historyFolderBox.Text = string.Empty;
            }
            else
            {
                ConversationWorkspaceMetadata metadata = _workspaceMetadataStore.Get(id);
                _historyPinButton.Text = metadata.Pinned ? "Unpin Conversation" : "Pin Conversation";
                _historyFolderBox.Text = metadata.Folder ?? string.Empty;
            }

            // Rebuild the complete focus graph whenever selection changes. With
            // no selected item, no visible control navigates into disabled actions.
            Control lastEntry = _historyButtons.Count > 0
                ? (Control)_historyButtons[_historyButtons.Count - 1] : (Control)_historySearchBox;
            Control entryTarget = hasSelection
                ? (Control)_historyOpenButton : (Control)_historyBackButton;

            if (_historySearchBox != null)
                _historySearchBox.Links = new ControlLink
                {
                    Left = _navHistory,
                    Right = _historySearchButton,
                    Down = _historyButtons.Count > 0 ? (Control)_historyButtons[0] : entryTarget
                };
            if (_historySearchButton != null)
                _historySearchButton.Links = new ControlLink
                {
                    Left = _historySearchBox,
                    Right = _historyClearSearchButton,
                    Down = _historyButtons.Count > 0 ? (Control)_historyButtons[0] : entryTarget
                };
            if (_historyClearSearchButton != null)
                _historyClearSearchButton.Links = new ControlLink
                {
                    Left = _historySearchButton,
                    Down = _historyButtons.Count > 0 ? (Control)_historyButtons[0] : entryTarget
                };

            for (int index = 0; index < _historyButtons.Count; index++)
            {
                _historyButtons[index].Links = new ControlLink
                {
                    Left = index == 0 ? (Control)_historySearchBox : _historyButtons[index - 1],
                    Up = index == 0 ? (Control)_historySearchBox : _historyButtons[index - 1],
                    Down = index + 1 < _historyButtons.Count
                        ? (Control)_historyButtons[index + 1] : entryTarget,
                    Right = entryTarget
                };
            }

            if (_historyOpenButton != null)
                _historyOpenButton.Links = new ControlLink
                {
                    Left = _navHistory,
                    Up = lastEntry,
                    Right = _historyRenameButton,
                    Down = _historyDeleteButton
                };
            if (_historyRenameButton != null)
                _historyRenameButton.Links = new ControlLink
                {
                    Left = _historyOpenButton,
                    Up = _historyOpenButton,
                    Right = _historyDeleteButton,
                    Down = _historyBackButton
                };
            if (_historyDeleteButton != null)
                _historyDeleteButton.Links = new ControlLink
                {
                    Left = _historyRenameButton,
                    Up = _historyRenameButton,
                    Right = _historyBackButton,
                    Down = hasMetadata ? (Control)_historyPinButton : (Control)_historyBackButton
                };

            Control paginationEntry = _historyNextButton != null && _historyNextButton.Enabled
                ? (Control)_historyNextButton
                : _historyPreviousButton != null && _historyPreviousButton.Enabled
                    ? (Control)_historyPreviousButton : (Control)_navHistory;

            if (_historyBackButton != null)
                _historyBackButton.Links = new ControlLink
                {
                    Left = hasSelection ? (Control)_historyDeleteButton : (Control)_navHistory,
                    Up = hasSelection ? (Control)_historyOpenButton : lastEntry,
                    Down = hasMetadata ? (Control)_historyPinButton : paginationEntry
                };

            if (hasMetadata)
            {
                _historyPinButton.Links = new ControlLink
                {
                    Left = _historyDeleteButton,
                    Right = _historyFolderBox,
                    Up = _historyDeleteButton,
                    Down = _historyFolderBox
                };
                _historyFolderBox.Links = new ControlLink
                {
                    Left = _historyPinButton,
                    Right = _historyFolderSaveButton,
                    Up = _historyBackButton
                };
                _historyFolderSaveButton.Links = new ControlLink
                {
                    Left = _historyFolderBox,
                    Right = _historyPreviousButton,
                    Up = _historyPinButton
                };
                _historyPreviousButton.Links = new ControlLink
                {
                    Left = _historyFolderSaveButton,
                    Right = _historyNextButton,
                    Up = _historyPinButton
                };
                _historyNextButton.Links = new ControlLink
                {
                    Left = _historyPreviousButton,
                    Up = _historyPinButton
                };
            }
            else
            {
                if (_historyPreviousButton != null)
                    _historyPreviousButton.Links = new ControlLink
                    {
                        Left = _historyBackButton,
                        Right = _historyNextButton,
                        Up = _historyBackButton
                    };
                if (_historyNextButton != null)
                    _historyNextButton.Links = new ControlLink
                    {
                        Left = _historyPreviousButton != null && _historyPreviousButton.Enabled
                            ? (Control)_historyPreviousButton : (Control)_historyBackButton,
                        Up = _historyBackButton
                    };
            }
        }

        private void ToggleSelectedConversationPin()
        {
            if (_selectedHistoryId == 0 || _workspaceMetadataStore == null) return;
            try
            {
                ConversationWorkspaceMetadata metadata = _workspaceMetadataStore.Get(_selectedHistoryId);
                _workspaceMetadataStore.SetPinned(_selectedHistoryId, !metadata.Pinned);
                RefreshHistory();
                FocusSelectedHistoryEntry();
            }
            catch (Exception error) { _historySummary.Text = "Pin update failed: " + error.Message; }
        }

        private void SaveSelectedConversationFolder()
        {
            if (_selectedHistoryId == 0 || _workspaceMetadataStore == null) return;
            try
            {
                _workspaceMetadataStore.SetFolder(_selectedHistoryId, _historyFolderBox.Text);
                RefreshHistory();
                // A folder change can remove the current row from an active
                // folder search. Return focus to a visible row or the search box.
                FocusSelectedHistoryEntry();
                _historySummary.Text = "Folder saved for the selected conversation.";
            }
            catch (Exception error) { _historySummary.Text = "Folder save failed: " + error.Message; }
        }

        private void BuildAboutPage()
        {
            _aboutPage = AddPanel(_root, 380, 145, 1492, 880, Surface, 1.7f);
            AddText(_aboutPage, "About OrbisAI", 34, 28, 36, TextPrimary);
            AddText(_aboutPage, "Local intelligence. Console-first design.", 36, 80, 19, TextMuted);

            Panel about = AddPanel(_aboutPage, 28, 140, 1436, 390, SurfaceRaised, 1.7f);
            AddText(about, "ORBISAI  •  VERSION " + AppVersion, 28, 25, 17, Accent);
            AddText(about, "Offline-first AI assistant for PlayStation 4.", 28, 78, 28, TextPrimary);
            AddText(about, "No account. No provider API key. No cloud generation.", 28, 132, 20, TextMuted);
            AddText(about, "UI framework: OrbisGL (MIT).", 28, 205, 20, TextPrimary);
            AddText(about, "Design reference: Ps4-UI by d4v1-sudo (MIT, HTML/CSS/JavaScript).",
                28, 250, 18, TextMuted);
            AddText(about, "Only the interface design ideas are referenced; its browser implementation is not bundled.",
                28, 292, 17, TextMuted);

            Panel status = AddPanel(_aboutPage, 28, 560, 1436, 150, Canvas, 1.5f);
            AddText(status, "IMPORTANT", 26, 22, 16, Accent);
            AddText(status, WrapText("This is an unsigned PS4 package. CI validates builds and host-side inference; physical installation, firmware compatibility, console inference and long-session stability still require PS4 testing.", 112),
                26, 66, 20, TextPrimary);
        }

        private void BuildExitOverlay()
        {
            _exitOverlay = AddPanel(_root, 560, 350, 800, 330, SurfaceRaised, 2.0f);
            _exitOverlay.Visible = false;

            AddText(_exitOverlay, "Exit OrbisAI?", 36, 32, 32, TextPrimary);
            AddText(_exitOverlay, "Your current conversation is autosaved when storage is available.", 38, 92, 19, TextMuted);

            _exitConfirmButton = AddButton(_exitOverlay, "Exit Application", 38, 205, 315, 76, true,
                delegate { SaveCurrentConversation(); PersistComposerDraft(); _shutdown.Cancel(); });
            _exitCancelButton = AddButton(_exitOverlay, "Stay Here", 390, 205, 315, 76, false,
                delegate { HideExitConfirmation(); });

            _exitConfirmButton.Links = new ControlLink { Right = _exitCancelButton, Down = _exitCancelButton };
            _exitCancelButton.Links = new ControlLink { Left = _exitConfirmButton, Up = _exitConfirmButton };
        }

        private void BuildRenameOverlay()
        {
            _renameOverlay = AddPanel(_root, 500, 315, 920, 450, SurfaceRaised, 2.0f);
            _renameOverlay.Visible = false;
            AddText(_renameOverlay, "Rename conversation", 34, 28, 30, TextPrimary);
            AddText(_renameOverlay, "Press Cross on the text field to open the PS4 on-screen keyboard.", 36, 86, 18, TextMuted);

            _renameBox = new TextBox(830, 32);
            _renameBox.Position = new Vector2(36, 150);
            _renameBox.BackgroundColor = Canvas;
            _renameBox.ForegroundColor = TextPrimary;
            _renameBox.PrimaryBackgroundColor = AccentBlue;
            _renameBox.PrimaryForegroundColor = TextPrimary;
            _renameOverlay.AddChild(_renameBox);

            _renameSaveButton = AddButton(_renameOverlay, "Save Name", 36, 285, 350, 78, true,
                delegate { CommitConversationRename(); });
            _renameCancelButton = AddButton(_renameOverlay, "Cancel", 420, 285, 350, 78, false,
                delegate { HideRenameOverlay(); });
            _renameBox.Links = new ControlLink { Down = _renameSaveButton, Right = _renameSaveButton };
            _renameSaveButton.Links = new ControlLink { Right = _renameCancelButton, Up = _renameBox };
            _renameCancelButton.Links = new ControlLink { Left = _renameSaveButton, Up = _renameBox };
        }

        private void BuildDeleteOverlay()
        {
            _deleteOverlay = AddPanel(_root, 500, 335, 920, 410, SurfaceRaised, 2.0f);
            _deleteOverlay.Visible = false;
            AddText(_deleteOverlay, "Delete conversation?", 34, 30, 30, TextPrimary);
            AddText(_deleteOverlay, "This permanently removes the selected local conversation from PS4 Savedata.",
                36, 98, 19, TextMuted);

            _deleteConfirmButton = AddButton(_deleteOverlay, "Delete Permanently", 36, 250, 390, 78, true,
                delegate { DeleteSelectedConversation(); });
            _deleteCancelButton = AddButton(_deleteOverlay, "Cancel", 460, 250, 350, 78, false,
                delegate { HideDeleteConfirmation(); });
            _deleteConfirmButton.Links = new ControlLink { Right = _deleteCancelButton, Down = _deleteCancelButton };
            _deleteCancelButton.Links = new ControlLink { Left = _deleteConfirmButton, Up = _deleteConfirmButton };
        }

        private void BuildProfileOverlay()
        {
            _profileOverlay = AddPanel(_root, 380, 620, 440, 360, SurfaceRaised, 2.0f);
            _profileOverlay.Visible = false;

            AddText(_profileOverlay, "Profile", 28, 24, 30, TextPrimary);
            AddText(_profileOverlay, _profileDisplayName, 30, 78, 22, TextPrimary);
            AddText(_profileOverlay, _hasActivePs4User
                ? "Using the active PS4 local user session."
                : "PS4 profile details are unavailable; using a local profile.",
                30, 122, 16, TextMuted);
            AddText(_profileOverlay, "No separate OrbisAI account is required.", 30, 158, 16, TextMuted);

            _profileSettingsButton = AddButton(_profileOverlay, "Settings", 24, 218, 180, 62, true,
                delegate
                {
                    HideProfileMenu();
                    ShowPage(UiPage.Settings);
                });
            _profileExitButton = AddButton(_profileOverlay, "Exit OrbisAI", 220, 218, 196, 62, false,
                delegate
                {
                    HideProfileMenu();
                    ShowExitConfirmation();
                });
            _profileCloseButton = AddButton(_profileOverlay, "Close", 24, 294, 392, 48, false,
                delegate { HideProfileMenu(); });

            _profileSettingsButton.Links = new ControlLink { Right = _profileExitButton, Down = _profileCloseButton };
            _profileExitButton.Links = new ControlLink { Left = _profileSettingsButton, Down = _profileCloseButton };
            _profileCloseButton.Links = new ControlLink { Up = _profileSettingsButton, Left = _profileSettingsButton };
        }

        private void ShowProfileMenu()
        {
            _profileOverlay.Visible = true;
            _profileSettingsButton.Focus();
        }

        private void HideProfileMenu()
        {
            _profileOverlay.Visible = false;
            _profileButton.Focus();
        }

        private void AddInfoCard(Panel parent, string title, string detail, int x, int y, int width, int height)
        {
            Panel card = AddPanel(parent, x, y, width, height, SurfaceRaised, 1.6f);
            AddText(card, title, 24, 16, 15, Accent);
            AddText(card, detail, 24, 50, 20, TextPrimary);
        }

        private void TryAddEmbeddedLogo()
        {
            try
            {
                using (Stream stream = Assembly.GetExecutingAssembly()
                    .GetManifestResourceStream("OrbisAI.UI.Assets.orbisai-logo.jpg.base64"))
                {
                    if (stream == null)
                        return;

                    string encoded;
                    using (StreamReader reader = new StreamReader(stream))
                        encoded = reader.ReadToEnd();

                    byte[] imageBytes = Convert.FromBase64String(encoded);
                    using (Image<Rgba32> image = Image.Load<Rgba32>(imageBytes))
                    {
                        byte[] pixels = new byte[image.Width * image.Height * 4];
                        image.CopyPixelDataTo(pixels);

                        Texture2D logo = new Texture2D(image.Width, image.Height, pixels, PixelFormat.RGBA, true);
                        logo.AutoSize = false;
                        logo.Width = 58;
                        logo.Height = 58;
                        logo.RefreshVertex();
                        logo.Position = new Vector2(64, 55);
                        AddObject(logo);
                    }
                }
            }
            catch (Exception error)
            {
                System.Diagnostics.Debugger.Log(0, "OrbisAI", "Logo load failed: " + error + Environment.NewLine);
            }
        }

        private static Panel AddPanel(Panel parent, int x, int y, int width, int height,
            RGBColor color, float roundLevel)
        {
            Panel panel = new Panel(width, height);
            panel.Position = new Vector2(x, y);
            panel.BackgroundColor = color;
            panel.SetBackground(new RoundedRectangle2D(width, height, true)
            {
                Color = color,
                RoundLevel = roundLevel
            });
            parent.AddChild(panel);
            return panel;
        }

        private static Label AddText(Panel parent, string text, int x, int y, int fontSize, RGBColor color)
        {
            Label label = new Label(text);
            label.Position = new Vector2(x, y);
            label.FontSize = fontSize;
            label.ForegroundColor = color;
            label.BackgroundColor = null;
            parent.AddChild(label);
            return label;
        }

        private static Button AddButton(Panel parent, string text, int x, int y, int width, int height,
            bool primary, EventHandler clicked)
        {
            Button button = new Button(width, height, 22);
            button.Position = new Vector2(x, y);
            button.Size = new Vector2(width, height);
            button.AutoSize = false;
            button.Text = text;
            button.Primary = primary;
            button.BackgroundColor = Header;
            button.ForegroundColor = TextPrimary;
            button.PrimaryBackgroundColor = AccentBlue;
            button.PrimaryForegroundColor = TextPrimary;
            parent.AddChild(button);
            button.OnClicked += clicked;
            return button;
        }

        private void ShowPage(UiPage page)
        {
            // Page navigation can also come from mouse input while a modal is
            // open. Dismiss transient overlays before changing the page so an
            // old dialog cannot remain on top of a different screen.
            if (_renameOverlay != null) _renameOverlay.Visible = false;
            if (_deleteOverlay != null) _deleteOverlay.Visible = false;
            if (_exitOverlay != null) _exitOverlay.Visible = false;
            if (_profileOverlay != null) _profileOverlay.Visible = false;
            if (_promptLibraryOverlay != null)
                _promptLibraryOverlay.Visible = false;

            _currentPage = page;
            _chatPage.Visible = page == UiPage.Chat;
            _historyPage.Visible = page == UiPage.History;
            _modelsPage.Visible = page == UiPage.Models;
            _storagePage.Visible = page == UiPage.Storage;
            _toolsPage.Visible = page == UiPage.Tools;
            _diagnosticsPage.Visible = page == UiPage.Diagnostics;
            _settingsPage.Visible = page == UiPage.Settings;
            _aboutPage.Visible = page == UiPage.About;

            _navChat.Primary = page == UiPage.Chat;
            _navHistory.Primary = page == UiPage.History;
            _navModels.Primary = page == UiPage.Models;
            _navStorage.Primary = page == UiPage.Storage;
            _navTools.Primary = page == UiPage.Tools;
            _navDiagnostics.Primary = page == UiPage.Diagnostics;
            _navSettings.Primary = page == UiPage.Settings;
            _navAbout.Primary = page == UiPage.About;

            if (page == UiPage.History && _historySummary != null) RefreshHistory();
            if (page == UiPage.Models) UpdateRuntimeStatus();
            if (page == UiPage.Storage) RefreshStorageStatus();
            if (page == UiPage.Diagnostics) UpdateDiagnostics();
            if (page == UiPage.Settings) PopulateSettingsFields();

            if (page == UiPage.Chat) _navChat.Focus();
            else if (page == UiPage.History) _historySearchBox.Focus();
            else if (page == UiPage.Models) _modelChoiceButtons[0].Focus();
            else if (page == UiPage.Storage) _storagePathBox.Focus();
            else if (page == UiPage.Tools)
            {
                // Model-assisted tools temporarily disable every tool control.
                // Re-entering the page during that operation must not try to
                // focus a disabled selector and leave focus on a hidden page.
                if (_toolRunButton != null && !_toolRunButton.Enabled)
                    _navTools.Focus();
                else
                    _toolButtons[0].Focus();
            }
            else if (page == UiPage.Diagnostics) _diagnosticsRefreshButton.Focus();
            else if (page == UiPage.Settings) _threadsBox.Focus();
            else if (page == UiPage.About) _navAbout.Focus();
        }

                private bool CreateNewConversation()
        {
            if (_chatTranscript == null)
                return false;

            // Reserve the new conversation before touching the current transcript.
            // A full or unavailable save area must not destroy the visible chat.
            StoredConversation newConversation;
            if (_conversationStore != null)
            {
                try
                {
                    newConversation = _conversationStore.Create("New conversation");
                }
                catch (Exception error)
                {
                    _storageError = "Could not create a new conversation: " + error.Message;
                    _runtimeStatus.Text = _storageError;
                    return false;
                }
            }
            else
            {
                newConversation = new StoredConversation { Title = "New conversation" };
            }

            PersistComposerDraft();
            CancelActiveOperation(true);
            ClearTranscript();
            _currentConversation = newConversation;
            // Persist the empty conversation so its per-conversation draft can be
            // restored after a restart even before the first prompt is submitted.
            SaveCurrentConversation();
            _lastSubmittedPrompt = null;
            _editingLastPrompt = false;
            _pendingEditHistory = null;
            _promptBox.Text = string.Empty;
            // ClearSavedDraft updates the cache after a successful delete. On failure,
            // keep the prior cache so a later autosave retries the new conversation's draft.
            ClearSavedDraft();
            _chatTitle.Text = "New conversation";
            _runtimeStatus.Text = _inference != null && _inference.IsReady
                ? "Ready" : "Choose a model to begin";
            RenderMessageBubble(MessageKind.Assistant,
                "New conversation started. Load a local model in Model Center to begin.");
            ShowPage(UiPage.Chat);
            _promptBox.Focus();
            return true;
        }

        private void ClearTranscript()
        {
            _chatTranscript.RemoveChildren(true);
            _chatTranscript.ScrollY = 0;
            _messageY = 18;
            _messageCount = 0;
            // A cancelled worker can still have a queued token callback. Detach old
            // controls so delayed chunks cannot mutate a different conversation.
            _streamingBubble = null;
            _streamingLabel = null;
            _streamingBuilder = null;
            _streamingBubbleHeight = 0;
        }

        private void OpenMostRecentOrStart()
        {
            if (_conversationStore == null)
            {
                // Savedata can be unavailable while the local native engine is
                // still usable. Keep a session-only transcript so chat context
                // continues working instead of treating every prompt as new.
                _currentConversation = new StoredConversation { Title = "New conversation" };
                ClearTranscript();
                _chatTitle.Text = _currentConversation.Title;
                RenderMessageBubble(MessageKind.Assistant,
                    "Welcome to OrbisAI. PS4 Savedata is unavailable, so this chat will remain in memory for this session only.");
                if (!string.IsNullOrEmpty(_storageError))
                    RenderMessageBubble(MessageKind.System, _storageError);
                return;
            }

            try
            {
                IList<string> warnings;
                IList<StoredConversation> conversations = _conversationStore.List(out warnings);
                bool opened = false;
                int unreadableStartupEntries = 0;

                // The index validates archive headers and metadata, but opening a
                // transcript also validates every message body. Skip a damaged
                // newest archive instead of leaving startup without an active chat.
                foreach (StoredConversation candidate in conversations)
                {
                    try
                    {
                        OpenConversation(candidate.Id);
                        if (_currentConversation != null && _currentConversation.Id == candidate.Id)
                        {
                            opened = true;
                            break;
                        }
                        unreadableStartupEntries++;
                    }
                    catch (Exception openError)
                    {
                        unreadableStartupEntries++;
                        RecordStorageWarning("A recent conversation could not be opened: " + openError.Message);
                    }
                }

                if (!opened)
                {
                    _currentConversation = _conversationStore.Create("New conversation");
                    SaveCurrentConversation();
                    RestoreComposerDraft();
                    ClearTranscript();
                    _chatTitle.Text = _currentConversation.Title;
                    RenderMessageBubble(MessageKind.Assistant,
                        "Welcome to OrbisAI. Your conversations are saved locally on this PS4. Choose a model to begin.");
                    if (unreadableStartupEntries > 0)
                        RenderMessageBubble(MessageKind.System,
                            unreadableStartupEntries + " damaged conversation(s) were skipped. Other saved chats remain in History.");
                }

                if (warnings.Count > 0)
                    RecordStorageWarning(warnings.Count + " saved conversation file(s) could not be read.");
                if (unreadableStartupEntries > 0 && opened)
                    RecordStorageWarning(unreadableStartupEntries + " damaged recent conversation(s) were skipped during startup.");
                RefreshHistory();
            }
            catch (Exception error)
            {
                _storageError = "Conversation storage error: " + error.Message;
                if (_currentConversation == null)
                {
                    // A failed history index/list should degrade to a session-only
                    // chat rather than leaving the composer without conversation
                    // state or silently dropping all prior turns.
                    _currentConversation = new StoredConversation { Title = "New conversation" };
                    ClearTranscript();
                    _chatTitle.Text = _currentConversation.Title;
                    RenderMessageBubble(MessageKind.Assistant,
                        "Welcome to OrbisAI. Conversation storage could not be opened, so this chat will remain in memory for this session only.");
                }
                RenderMessageBubble(MessageKind.System, _storageError);
            }
        }

        private void OpenConversation(ulong id)
        {
            if (_conversationStore == null)
                return;

            PersistComposerDraft();

            StoredConversation conversation;
            try
            {
                conversation = _conversationStore.Load(id);
            }
            catch (Exception error)
            {
                _storageError = "Could not open conversation: " + error.Message;
                RefreshHistory();
                if (_currentPage == UiPage.History)
                    FocusSelectedHistoryEntry();
                return;
            }
            if (conversation == null)
            {
                _storageError = "The selected conversation no longer exists.";
                RefreshHistory();
                if (_currentPage == UiPage.History)
                    FocusSelectedHistoryEntry();
                return;
            }

            CancelActiveOperation(true);
            _currentConversation = conversation;
            ClearTranscript();
            _chatTitle.Text = conversation.Title;
            _promptBox.Text = string.Empty;
            _lastSubmittedPrompt = null;
            _editingLastPrompt = false;
            _pendingEditHistory = null;
            _lastPersistedDraft = string.Empty;
            _lastPersistedDraftConversationId = id;
            _lastPersistedDraftIsPromptEdit = false;
            RestoreComposerDraft();
            _runtimeStatus.Text = _inference != null && _inference.IsReady
                ? "Ready" : "Choose a model to begin";

            foreach (StoredMessage message in conversation.Messages)
            {
                if (message.Role == StoredMessageRole.User)
                    _lastSubmittedPrompt = message.Text;
                MessageKind kind = message.Role == StoredMessageRole.User
                    ? MessageKind.User
                    : message.Role == StoredMessageRole.System ? MessageKind.System : MessageKind.Assistant;
                RenderMessageBubble(kind, message.Text);
            }

            ShowPage(UiPage.Chat);
            _promptBox.Focus();
        }

        private void RefreshHistory()
        {
            if (_historyEntries == null || _historySummary == null)
                return;

            ulong previouslySelectedHistoryId = _selectedHistoryId;
            _historyEntries.RemoveChildren(true);
            _historyEntries.ScrollY = 0;
            _historyButtons.Clear();
            _selectedHistoryId = 0;
            if (_historyPreviousButton != null) _historyPreviousButton.Enabled = false;
            if (_historyNextButton != null) _historyNextButton.Enabled = false;
            UpdateHistoryMetadataControls(0);

            if (_conversationStore == null)
            {
                _historySummary.Text = _storageError ?? "PS4 Savedata is unavailable in this build.";
                AddText(_historyEntries, "Conversation history cannot be accessed.", 26, 28, 22, TextMuted);
                return;
            }

            try
            {
                IList<string> warnings;
                IList<StoredConversation> allConversations = _conversationStore.List(out warnings);
                List<StoredConversation> conversations = new List<StoredConversation>();
                string query = (_historySearchBox == null ? string.Empty : _historySearchBox.Text ?? string.Empty).Trim();

                int unreadableSearchTranscripts = 0;
                foreach (StoredConversation candidate in allConversations)
                {
                    ConversationWorkspaceMetadata metadata = _workspaceMetadataStore == null
                        ? new ConversationWorkspaceMetadata() : _workspaceMetadataStore.Get(candidate.Id);
                    bool matches = query.Length == 0 ||
                        (candidate.Title ?? string.Empty).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        (metadata.Folder ?? string.Empty).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;

                    if (!matches && query.Length > 0)
                    {
                        try
                        {
                            StoredConversation fullConversation = _conversationStore.Load(candidate.Id);
                            if (fullConversation != null)
                            {
                                foreach (StoredMessage message in fullConversation.Messages)
                                {
                                    if ((message.Text ?? string.Empty).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                                    {
                                        matches = true;
                                        break;
                                    }
                                }
                            }
                        }
                        catch (Exception searchError)
                        {
                            // One damaged transcript must not abort search across
                            // all other valid history entries.
                            unreadableSearchTranscripts++;
                            RecordStorageWarning("A conversation could not be searched: " + searchError.Message);
                        }
                    }

                    if (matches)
                        conversations.Add(candidate);
                }

                conversations.Sort(delegate(StoredConversation left, StoredConversation right)
                {
                    bool leftPinned = _workspaceMetadataStore != null && _workspaceMetadataStore.Get(left.Id).Pinned;
                    bool rightPinned = _workspaceMetadataStore != null && _workspaceMetadataStore.Get(right.Id).Pinned;
                    if (leftPinned != rightPinned) return rightPinned.CompareTo(leftPinned);
                    return right.UpdatedAtUnix.CompareTo(left.UpdatedAtUnix);
                });
                _historySummary.Text = query.Length == 0
                    ? allConversations.Count + " saved conversation(s)  •  PS4 SAVEDATA"
                    : conversations.Count + " match(es) from " + allConversations.Count + " saved conversation(s)";
                if (unreadableSearchTranscripts > 0)
                    _historySummary.Text += "  •  " + unreadableSearchTranscripts + " transcript(s) could not be searched";

                if (conversations.Count == 0)
                    AddText(_historyEntries,
                        query.Length == 0
                            ? "No saved conversations yet. Start a new chat to create one."
                            : "No conversations match this search. Try another phrase or clear the search.",
                        26, 30, 22, TextMuted);

                const int historyPageSize = 100;
                int pageCount = Math.Max(1, (conversations.Count + historyPageSize - 1) / historyPageSize);
                if (_historyPageIndex >= pageCount)
                    _historyPageIndex = pageCount - 1;
                if (_historyPageIndex < 0)
                    _historyPageIndex = 0;

                int startIndex = _historyPageIndex * historyPageSize;
                int visible = Math.Min(historyPageSize, Math.Max(0, conversations.Count - startIndex));
                _selectedHistoryId = ConversationHistorySelection.PreserveVisibleSelection(
                    previouslySelectedHistoryId, conversations, startIndex, visible);
                _historyPreviousButton.Enabled = _historyPageIndex > 0;
                _historyNextButton.Enabled = _historyPageIndex + 1 < pageCount;
                _historySummary.Text += "  ·  Page " + (_historyPageIndex + 1).ToString(CultureInfo.InvariantCulture) +
                    "/" + pageCount.ToString(CultureInfo.InvariantCulture);

                for (int i = 0; i < visible; i++)
                {
                    StoredConversation item = conversations[startIndex + i];
                    ConversationWorkspaceMetadata itemMetadata = _workspaceMetadataStore == null
                        ? new ConversationWorkspaceMetadata() : _workspaceMetadataStore.Get(item.Id);
                    string label = (itemMetadata.Pinned ? "★  " : string.Empty) + item.Title +
                        (string.IsNullOrEmpty(itemMetadata.Folder) ? string.Empty : "  ·  " + itemMetadata.Folder) +
                        "   ·   " + item.MessageCount + " messages";
                    label = UiTextLayout.Truncate(label, 108);
                    Button entry = null;
                    entry = AddButton(_historyEntries, label, 18, 14 + i * 49, 1360, 42,
                        false, delegate
                        {
                            _selectedHistoryId = item.Id;
                            for (int j = 0; j < _historyButtons.Count; j++)
                                _historyButtons[j].Primary = _historyButtons[j] == entry;
                            _historySummary.Text = WrapText(item.Title + "  •  " + item.MessageCount + " message(s)" +
                                "  ·  Page " + (_historyPageIndex + 1).ToString(CultureInfo.InvariantCulture) +
                                "/" + pageCount.ToString(CultureInfo.InvariantCulture), 128);
                            UpdateHistoryMetadataControls(item.Id);
                        });
                    entry.Primary = item.Id == _selectedHistoryId;
                    _historyButtons.Add(entry);
                }

                if (warnings.Count > 0)
                    _historySummary.Text += "  •  " + warnings.Count + " unreadable file(s)";
                _historySummary.Text = WrapText(_historySummary.Text, 128);
                // UpdateHistoryMetadataControls builds the complete selection-aware
                // controller graph. Do not overwrite it with a second legacy graph.
                UpdateHistoryMetadataControls(_selectedHistoryId);
            }
            catch (Exception error)
            {
                _storageError = "History read failed: " + error.Message;
                _historySummary.Text = WrapText(_storageError, 128);
                AddText(_historyEntries, "Saved conversations could not be listed.", 26, 28, 22, TextMuted);
            }
        }

        private void OpenSelectedConversation()
        {
            if (_conversationStore == null || _selectedHistoryId == 0)
                return;
            OpenConversation(_selectedHistoryId);
        }

        private void ShowRenameConversation()
        {
            if (_conversationStore == null || _selectedHistoryId == 0)
                return;

            StoredConversation selected;
            try { selected = _conversationStore.Load(_selectedHistoryId); }
            catch (Exception error)
            {
                _historySummary.Text = "Could not read selected conversation: " + error.Message;
                return;
            }
            if (selected == null)
                return;

            _renameBox.Text = selected.Title;
            _renameOverlay.Visible = true;
            _renameBox.Focus();
        }

        private void CommitConversationRename()
        {
            if (_conversationStore == null || _selectedHistoryId == 0)
                return;

            try
            {
                _conversationStore.Rename(_selectedHistoryId, _renameBox.Text);
                if (_currentConversation != null && _currentConversation.Id == _selectedHistoryId)
                {
                    StoredConversation renamedConversation = _conversationStore.Load(_selectedHistoryId);
                    if (renamedConversation == null)
                        throw new InvalidOperationException("The renamed conversation could not be reloaded.");
                    _currentConversation = renamedConversation;
                    _chatTitle.Text = _currentConversation.Title;
                }
                _renameOverlay.Visible = false;
                RefreshHistory();
                if (_currentPage == UiPage.History)
                    FocusSelectedHistoryEntry();
            }
            catch (Exception error)
            {
                _historySummary.Text = "Rename failed: " + error.Message;
                HideRenameOverlay();
            }
        }

        private void HideRenameOverlay()
        {
            _renameOverlay.Visible = false;
            _historyRenameButton.Focus();
        }

        private void ShowDeleteConfirmation()
        {
            if (_conversationStore == null || _selectedHistoryId == 0)
                return;
            _deleteOverlay.Visible = true;
            _deleteCancelButton.Focus();
        }

        private void DeleteSelectedConversation()
        {
            if (_conversationStore == null || _selectedHistoryId == 0)
                return;

            ulong deletingId = _selectedHistoryId;
            bool deleted;
            try
            {
                deleted = _conversationStore.Delete(deletingId);
            }
            catch (Exception error)
            {
                _storageError = "Delete failed: " + error.Message;
                _deleteOverlay.Visible = false;
                RefreshHistory();
                if (_currentPage == UiPage.History)
                    FocusSelectedHistoryEntry();
                return;
            }

            _deleteOverlay.Visible = false;
            if (!deleted)
            {
                _storageError = "The selected conversation was already deleted or is no longer available.";
                RefreshHistory();
                if (_currentPage == UiPage.History)
                    FocusSelectedHistoryEntry();
                return;
            }

            // The ORBA archive deletion is the commit point. Metadata and drafts
            // are separate optional stores; their cleanup must never leave the UI
            // pointing at a conversation that has already been removed.
            if (_workspaceMetadataStore != null)
            {
                try { _workspaceMetadataStore.Remove(deletingId); }
                catch (Exception metadataError)
                {
                    RecordStorageWarning("Deleted conversation metadata could not be cleared: " + metadataError.Message);
                }
            }

            bool draftCleared = false;
            if (_draftStore != null)
            {
                try
                {
                    _draftStore.Clear(deletingId);
                    draftCleared = true;
                }
                catch (Exception draftError)
                {
                    RecordStorageWarning("A deleted conversation's draft could not be cleared: " + draftError.Message);
                }
            }

            if (_currentConversation != null && _currentConversation.Id == deletingId)
            {
                // Do not let CreateNewConversation autosave text belonging to the
                // conversation the user just deleted. Also discard pending edit
                // context even when reserving the replacement chat later fails.
                _promptBox.Text = string.Empty;
                _lastSubmittedPrompt = null;
                _editingLastPrompt = false;
                _pendingEditHistory = null;
                if (draftCleared)
                {
                    _lastPersistedDraft = string.Empty;
                    _lastPersistedDraftConversationId = deletingId;
                }
                _currentConversation = null;
                if (!CreateNewConversation())
                {
                    // CreateNewConversation returns before cancelling when the
                    // replacement archive cannot be reserved. Invalidate the
                    // deleted chat's worker here so a late completion cannot
                    // appear in the cleared conversation view.
                    try { CancelActiveOperation(true); }
                    catch (Exception cancelError)
                    {
                        Debugger.Log(0, "OrbisAI", "Inference cancellation after conversation deletion failed: " + cancelError + Environment.NewLine);
                    }

                    _storageError = "The conversation was deleted. A new conversation could not be created. " +
                        (_storageError ?? string.Empty);
                    ClearTranscript();
                    _chatTitle.Text = "No active conversation";
                    AddMessageBubble(MessageKind.System, _storageError);
                    ShowPage(UiPage.Chat);
                }
            }
            RefreshHistory();
            if (_currentPage == UiPage.History)
                FocusSelectedHistoryEntry();
        }

        private void FocusAfterHistoryPageChange(Button preferredButton)
        {
            // The previous/next control can become disabled on the new boundary
            // page. Never leave controller focus parked on that disabled control.
            if (preferredButton != null && preferredButton.Enabled && preferredButton.Focus())
                return;

            if (_historyButtons.Count > 0 && _historyButtons[0].Enabled &&
                _historyButtons[0].Focus())
                return;

            if (_historySearchBox != null && _historySearchBox.Enabled)
                _historySearchBox.Focus();
        }

        private void FocusSelectedHistoryEntry()
        {
            for (int i = 0; i < _historyButtons.Count; i++)
            {
                Button entry = _historyButtons[i];
                if (entry.Primary && entry.Enabled && entry.Focus())
                    return;
            }

            if (_historySearchBox != null && _historySearchBox.Enabled)
                _historySearchBox.Focus();
        }

        private void HideDeleteConfirmation()
        {
            _deleteOverlay.Visible = false;
            _historyDeleteButton.Focus();
        }

        private void SaveCurrentConversation()
        {
            if (_conversationStore == null || _currentConversation == null)
                return;

            try
            {
                _conversationStore.Save(_currentConversation);
                // A successful transcript write only resolves transcript autosave
                // failures. Do not erase unrelated warnings from drafts, prompts,
                // model preferences or other workspace stores.
                if (_storageError != null &&
                    _storageError.StartsWith("Autosave failed:", StringComparison.Ordinal))
                    _storageError = null;
            }
            catch (Exception error)
            {
                _storageError = "Autosave failed: " + error.Message;
                if (_runtimeStatus != null)
                    _runtimeStatus.Text = ConversationSaveStatus.Format("Conversation updated", _storageError);
                Debugger.Log(0, "OrbisAI", _storageError + Environment.NewLine);
                UpdateDiagnostics();
            }
        }

        private static string MakeConversationTitle(string prompt)
        {
            string title = (prompt ?? string.Empty).Replace('\n', ' ').Replace('\r', ' ').Trim();
            if (title.Length > 36)
            {
                int length = 36;
                if (length > 0 && char.IsHighSurrogate(title[length - 1]) &&
                    length < title.Length && char.IsLowSurrogate(title[length]))
                    length--;
                title = title.Substring(0, length).Trim();
            }
            return title.Length == 0 ? "New conversation" : title;
        }


        private bool TryPrepareLastPromptForEdit(out string prompt)
        {
            prompt = null;
            if (_inferenceBusy)
            {
                _runtimeStatus.Text = "Wait for the current local operation to finish first.";
                return false;
            }

            _pendingEditHistory = null;
            if (_currentConversation != null)
            {
                // Build a private snapshot for context generation. Do not mutate
                // or save the current conversation until the edited prompt is sent.
                List<StoredMessage> candidateHistory = new List<StoredMessage>(_currentConversation.Messages);
                if (ConversationTurnEditor.TryRemoveLastUserTurn(candidateHistory, out prompt))
                    _pendingEditHistory = candidateHistory;
            }

            if (string.IsNullOrWhiteSpace(prompt))
                prompt = _lastSubmittedPrompt;
            if (string.IsNullOrWhiteSpace(prompt))
            {
                AddMessageBubble(MessageKind.System,
                    "There is no previous user prompt to edit or regenerate yet.");
                return false;
            }

            _lastSubmittedPrompt = prompt;
            _editingLastPrompt = true;
            return true;
        }

        private void EditLastPrompt()
        {
            if (_editingLastPrompt)
            {
                _promptBox.Focus();
                return;
            }

            string prompt;
            if (!TryPrepareLastPromptForEdit(out prompt))
                return;

            _promptBox.Text = prompt;
            _runtimeStatus.Text = "Last prompt restored. Edit it, then select Send.";
            _promptBox.Focus();
        }

        private void RegenerateLastResponse()
        {
            if (_inference == null || !_inference.IsReady)
            {
                AddMessageBubble(MessageKind.System,
                    "Load a local model before regenerating the last response.");
                return;
            }

            string prompt;
            if (_editingLastPrompt)
            {
                prompt = _promptBox.Text ?? string.Empty;
                if (string.IsNullOrWhiteSpace(prompt))
                {
                    _runtimeStatus.Text = "Enter a prompt before regenerating.";
                    _promptBox.Focus();
                    return;
                }
            }
            else if (!TryPrepareLastPromptForEdit(out prompt))
            {
                return;
            }

            _promptBox.Text = prompt;
            _lastSubmittedPrompt = prompt;
            SubmitPrompt(this, EventArgs.Empty);
        }

        private void SubmitPrompt(object sender, EventArgs args)
        {
            if (_inferenceBusy)
            {
                CancelActiveOperation(false);
                _runtimeStatus.Text = "Stopping…";
                _sendButton.Text = "Stopping";
                return;
            }

            string prompt = _promptBox.Text ?? string.Empty;
            if (string.IsNullOrWhiteSpace(prompt))
                return;

            if (prompt.IndexOf('\0') >= 0)
            {
                AddMessageBubble(MessageKind.System, "Prompts cannot contain embedded NUL characters.");
                return;
            }

            if (prompt.Length > MaxPromptCharacters)
            {
                AddMessageBubble(MessageKind.System,
                    "This UI limits a single prompt to " + MaxPromptCharacters + " characters.");
                return;
            }

            // A user turn needs room for both the user message and its assistant
            // response. Do not accept another prompt when autosave can no longer
            // persist it; otherwise it would appear successful and vanish on restart.
            int effectiveHistoryCount = _pendingEditHistory != null
                ? _pendingEditHistory.Count
                : _currentConversation == null ? 0 : _currentConversation.Messages.Count;
            if (_currentConversation != null &&
                !ConversationStore.CanAppendTurn(effectiveHistoryCount))
            {
                const string historyLimitMessage =
                    "This conversation reached its saved-history limit. Start a new conversation to keep future messages saved.";
                RenderMessageBubble(MessageKind.System, historyLimitMessage);
                _runtimeStatus.Text = "Conversation history is full";
                return;
            }

            if (_inference == null || !_inference.IsReady)
            {
                AddMessageBubble(MessageKind.System, _inferenceInitializationError ??
                    "No local model is loaded. Open Model Center to load a GGUF file.");
                return;
            }

            string promptError;
            IList<InferenceMessage> chatMessages = BuildConversationMessages(prompt, out promptError);
            if (chatMessages == null)
            {
                AddMessageBubble(MessageKind.System, promptError);
                _runtimeStatus.Text = "Prompt is too long for this chat";
                return;
            }

            try
            {
                _inference.ResetCancellation();
            }
            catch (Exception resetError)
            {
                AddMessageBubble(MessageKind.System,
                    "Could not prepare local inference: " + resetError.Message);
                _runtimeStatus.Text = "Something went wrong";
                return;
            }

            Interlocked.Exchange(ref _operationCancellationRequested, 0);
            _lastSubmittedPrompt = prompt;
            bool replacingEditedTurn = _pendingEditHistory != null && _currentConversation != null;
            if (replacingEditedTurn)
            {
                if (!CommitPendingEdit(prompt))
                    return;
                RenderCurrentConversationTranscript();
            }
            else
            {
                AddMessageBubble(MessageKind.User, prompt);
            }
            _editingLastPrompt = false;
            BeginAssistantStream();
            _promptBox.Text = string.Empty;
            ClearSavedDraft();
            // ClearSavedDraft updates its cache only after disk deletion succeeds.
            // Leave the old cache intact on failure so the next autosave retries it.
            _runtimeStatus.Text = ConversationSaveStatus.Format("Thinking…", _storageError);
            _sendButton.Text = "Stop";
            _inferenceBusy = true;
            int operation = Interlocked.Increment(ref _operationId);
            Stopwatch generationTimer = Stopwatch.StartNew();

            _inferenceThread = new Thread(delegate()
            {
                string response = null;
                string error = null;
                bool succeeded = false;
                int generatedTokens = 0;
                try
                {
                    succeeded = _inference.TryGenerateChat(chatMessages, delegate(string chunk)
                    {
                        Interlocked.Increment(ref generatedTokens);
                        if (string.IsNullOrEmpty(chunk))
                            return;

                        _uiActions.Enqueue(delegate
                        {
                            // A queued chunk may outlive its conversation if the
                            // user switches chats before the UI queue drains.
                            if (operation == _operationId)
                                AppendAssistantStream(chunk);
                        });
                    }, out response, out error);
                }
                catch (Exception workerError)
                {
                    error = "Local generation failed unexpectedly: " + workerError.Message;
                }

                generationTimer.Stop();
                long generationMilliseconds = generationTimer.ElapsedMilliseconds;
                int responseCharacters = response == null ? 0 : response.Length;
                double charactersPerSecond = responseCharacters * 1000.0 / Math.Max(1L, generationMilliseconds);

                _uiActions.Enqueue(delegate
                {
                    _hasGenerationMetrics = true;
                    _lastGenerationMilliseconds = generationMilliseconds;
                    _lastResponseCharacters = responseCharacters;
                    _lastCharactersPerSecond = charactersPerSecond;
                    _lastGeneratedTokens = generatedTokens;
                    _lastTokensPerSecond = generatedTokens * 1000.0 / Math.Max(1L, generationMilliseconds);
                    _inferenceBusy = false;
                    _inferenceThread = null;
                    _sendButton.Text = "Send";

                    if (operation != _operationId)
                    {
                        UpdateRuntimeStatus();
                        UpdateDiagnostics();
                        return;
                    }

                    if (succeeded)
                    {
                        FinishAssistantStream(response, true);
                        _runtimeStatus.Text = ConversationSaveStatus.Format("Ready", _storageError);
                    }
                    else
                    {
                        if (InferenceResponseText.HasContent(response))
                            FinishAssistantStream(response, true);
                        else
                            FinishAssistantStream("Generation stopped before a response was produced.", false);

                        AddMessageBubble(MessageKind.System, error ??
                            "Local generation failed. No network request was made.");
                        _runtimeStatus.Text = ConversationSaveStatus.Format(
                            error != null && error.IndexOf("cancel", StringComparison.OrdinalIgnoreCase) >= 0
                                ? "Generation stopped" : "Couldn't generate a response", _storageError);
                    }
                    UpdateDiagnostics();
                });
            });
            _inferenceThread.IsBackground = true;
            _inferenceThread.Name = "OrbisAI local generation";
            try
            {
                _inferenceThread.Start();
            }
            catch (Exception startError)
            {
                _inferenceBusy = false;
                _inferenceThread = null;
                _sendButton.Text = "Send";
                FinishAssistantStream("The local inference worker could not start.", false);
                AddMessageBubble(MessageKind.System,
                    "Could not start local generation: " + startError.Message);
                _runtimeStatus.Text = ConversationSaveStatus.Format("Could not start generation", _storageError);
                UpdateDiagnostics();
            }
        }

        private bool CommitPendingEdit(string prompt)
        {
            if (_pendingEditHistory == null || _currentConversation == null)
                return false;

            List<StoredMessage> originalMessages = new List<StoredMessage>(_currentConversation.Messages);
            string originalTitle = _currentConversation.Title;
            try
            {
                _currentConversation.Messages.Clear();
                _currentConversation.Messages.AddRange(_pendingEditHistory);
                UpdateConversationTitleForUserMessage(prompt);
                _currentConversation.Messages.Add(new StoredMessage
                {
                    Role = StoredMessageRole.User,
                    Text = prompt ?? string.Empty
                });

                // The replacement prompt and trimmed history are committed together.
                // A failed archive write restores the exact original in-memory history.
                if (_conversationStore != null)
                    _conversationStore.Save(_currentConversation);

                _pendingEditHistory = null;
                _chatTitle.Text = _currentConversation.Title;
                return true;
            }
            catch (Exception saveError)
            {
                _currentConversation.Messages.Clear();
                _currentConversation.Messages.AddRange(originalMessages);
                _currentConversation.Title = originalTitle;
                _chatTitle.Text = originalTitle;
                _storageError = "Could not save the edited conversation: " + saveError.Message;
                _runtimeStatus.Text = _storageError;
                return false;
            }
        }

        private void UpdateConversationTitleForUserMessage(string text)
        {
            if (_currentConversation == null || _currentConversation.Title != "New conversation")
                return;

            foreach (StoredMessage existing in _currentConversation.Messages)
            {
                if (existing != null && existing.Role == StoredMessageRole.User)
                    return;
            }

            _currentConversation.Title = MakeConversationTitle(text);
        }

        private void RenderCurrentConversationTranscript()
        {
            if (_currentConversation == null)
                return;

            ClearTranscript();
            foreach (StoredMessage message in _currentConversation.Messages)
            {
                MessageKind kind = message.Role == StoredMessageRole.User
                    ? MessageKind.User
                    : message.Role == StoredMessageRole.System ? MessageKind.System : MessageKind.Assistant;
                RenderMessageBubble(kind, message.Text);
            }
        }

        private IList<InferenceMessage> BuildConversationMessages(string currentPrompt, out string error)
        {
            string systemPrompt = string.IsNullOrWhiteSpace(_activeSystemPrompt)
                ? null : _activeSystemPrompt;
            IList<StoredMessage> history = _pendingEditHistory != null
                ? (IList<StoredMessage>)_pendingEditHistory
                : _currentConversation == null ? null : _currentConversation.Messages;
            uint activeContextTokens = _inference != null && _inference.IsReady && _loadedRuntimeSettings != null
                ? _loadedRuntimeSettings.ContextTokens
                : _runtimeSettings.ContextTokens;
            return ConversationContextBuilder.Build(history, currentPrompt,
                activeContextTokens, systemPrompt, out error);
        }

        

        

        private void BeginModelLoad()
        {
            if (_inferenceBusy)
            {
                _modelRuntimeStatus.Text = "The local engine is finishing its current operation.";
                return;
            }
            if (_inference == null || !string.IsNullOrEmpty(_inferenceInitializationError))
            {
                _modelRuntimeStatus.Text = _inferenceInitializationError ?? "The local engine is unavailable.";
                _runtimeStatus.Text = "Native inference unavailable";
                return;
            }

            ModelDefinition selectedModel = ModelCatalog.Find(_selectedModelId);
            if (selectedModel == null)
            {
                _modelRuntimeStatus.Text = "Select a model from the built-in library.";
                return;
            }
            if (_inference.IsReady &&
                string.Equals(_loadedModelId, selectedModel.Id, StringComparison.Ordinal) &&
                _loadedRuntimeSettings != null &&
                _loadedRuntimeSettings.HasSameValues(_runtimeSettings))
            {
                _modelRuntimeStatus.Text = selectedModel.DisplayName + " is already loaded with the selected settings.";
                return;
            }

            string applicationRoot;
            try
            {
                applicationRoot = GetApplicationRoot();
                if (string.IsNullOrWhiteSpace(applicationRoot))
                    throw new IOException("The installed application directory is unavailable.");
            }
            catch (Exception rootError)
            {
                _modelRuntimeStatus.Text = "Could not locate bundled model files: " + rootError.Message;
                return;
            }

            _runtimeSettings.ModelId = selectedModel.Id;
            _runtimeSettings.ModelLibraryRoot = applicationRoot;
            if (_settingsStore != null)
            {
                try { _settingsStore.Save(_runtimeSettings); }
                catch (Exception saveError)
                {
                    // Preference persistence is optional for this session. A full
                    // or read-only save area must not prevent a verified bundled
                    // model from loading with the already validated in-memory values.
                    RecordStorageWarning("Model preference could not be saved: " + saveError.Message);
                    _modelRuntimeStatus.Text = "Preference not saved; continuing with this session's model selection.";
                }
            }

            try { _inference.ResetCancellation(); }
            catch (Exception resetError)
            {
                _modelRuntimeStatus.Text = "Could not prepare the local engine: " + resetError.Message;
                return;
            }

            // Snapshot the requested settings before background verification starts.
            // Settings edits made while loading will then apply to the next load.
            RuntimeInferenceSettings loadSettings = _runtimeSettings.Copy();

            _modelLoadButton.Text = "Loading...";
            _modelLoadButton.Enabled = false;
            // Do not leave controller focus on the disabled Load button.
            _navModels.Focus();
            _modelRuntimeStatus.Text = "Verifying and loading " + selectedModel.DisplayName + " from this app...";
            _runtimeStatus.Text = "Loading " + selectedModel.DisplayName;
            Interlocked.Exchange(ref _operationCancellationRequested, 0);
            _inferenceBusy = true;
            _sendButton.Text = "Stop";
            int operation = Interlocked.Increment(ref _operationId);

            _inferenceThread = new Thread(delegate()
            {
                string error = null;
                string modelPath = null;
                bool loaded = false;
                bool cancelled = false;
                try
                {
                    if (!BundledModelVerifier.Verify(applicationRoot, selectedModel,
                        delegate
                        {
                            return Interlocked.CompareExchange(
                                ref _operationCancellationRequested, 0, 0) != 0;
                        }, out modelPath, out error))
                    {
                        if (IsCancellationRequested() || IsCancellationError(error))
                            throw new OperationCanceledException("Model verification was cancelled.");
                        throw new InvalidDataException(error ?? "Bundled model verification failed.");
                    }

                    if (IsCancellationRequested())
                        throw new OperationCanceledException("Model verification was cancelled before switching.");

                    // Native LoadModel already performs the checked replacement:
                    // it refuses a pending cancellation before releasing the old
                    // model. A separate UnloadModel here created a destructive gap
                    // where Stop could leave the engine with no working model.
                    loaded = _inference.LoadModel(modelPath, loadSettings,
                        selectedModel.Architecture, out error);
                    if (!loaded && (IsCancellationRequested() || IsCancellationError(error)))
                        throw new OperationCanceledException("Model loading was cancelled.");
                }
                catch (OperationCanceledException)
                {
                    cancelled = true;
                    error = "Model loading cancelled.";
                }
                catch (Exception workerError)
                {
                    cancelled = IsCancellationRequested() || IsCancellationError(workerError.Message);
                    error = cancelled
                        ? "Model loading cancelled."
                        : "Model startup failed: " + workerError.Message;
                }

                _uiActions.Enqueue(delegate
                {
                    _inferenceBusy = false;
                    _inferenceThread = null;
                    _modelLoadButton.Enabled = true;
                    _modelLoadButton.Text = "Load Selected Model";
                    if (loaded)
                    {
                        _loadedModelId = selectedModel.Id;
                        _loadedRuntimeSettings = loadSettings.Copy();
                    }
                    else if (!_inference.IsReady)
                    {
                        _loadedModelId = null;
                        _loadedRuntimeSettings = null;
                    }

                    _sendButton.Text = "Send";
                    if (operation != _operationId)
                    {
                        UpdateRuntimeStatus();
                        return;
                    }

                    if (loaded)
                        UpdateRuntimeStatus();
                    else if (cancelled)
                        _modelRuntimeStatus.Text = "Model loading cancelled.";
                    else
                        _modelRuntimeStatus.Text = "Could not load " + selectedModel.DisplayName + ": " + (error ?? "Unknown model error.");
                    if (loaded)
                    {
                        _runtimeStatus.Text = "Ready · " + selectedModel.DisplayName;
                    }
                    else if (_inference.IsReady && !string.IsNullOrEmpty(_loadedModelId))
                    {
                        ModelDefinition stillLoaded = ModelCatalog.Find(_loadedModelId);
                        _runtimeStatus.Text = stillLoaded == null
                            ? "Ready" : "Ready · " + stillLoaded.DisplayName;
                    }
                    else
                    {
                        _runtimeStatus.Text = cancelled ? "Model loading cancelled" : "Model unavailable";
                    }
                    UpdateDiagnostics();
                });
            });
            _inferenceThread.IsBackground = true;
            _inferenceThread.Name = "OrbisAI bundled model loader";
            try
            {
                _inferenceThread.Start();
            }
            catch (Exception startError)
            {
                _inferenceBusy = false;
                _inferenceThread = null;
                _sendButton.Text = "Send";
                _modelLoadButton.Enabled = true;
                _modelLoadButton.Text = "Load Selected Model";
                _modelRuntimeStatus.Text = "Could not start model loading: " + startError.Message +
                    (_inference.IsReady ? " The previously loaded model is still available." : string.Empty);
                ModelDefinition stillLoaded = ModelCatalog.Find(_loadedModelId);
                _runtimeStatus.Text = _inference.IsReady && stillLoaded != null
                    ? "Ready · " + stillLoaded.DisplayName : "Model unavailable";
                UpdateDiagnostics();
            }
        }

        private bool IsCancellationRequested()
        {
            return Interlocked.CompareExchange(ref _operationCancellationRequested, 0, 0) != 0;
        }

        private static bool IsCancellationError(string error)
        {
            return !string.IsNullOrEmpty(error) &&
                error.IndexOf("cancel", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void CancelActiveOperation(bool invalidate)
        {
            if (invalidate)
                Interlocked.Increment(ref _operationId);

            if (_inferenceBusy)
            {
                Interlocked.Exchange(ref _operationCancellationRequested, 1);
                if (_inference != null)
                    _inference.Cancel();
            }
        }

        private void UpdateRuntimeStatus()
        {
            if (_modelRuntimeStatus == null || _inferenceBusy)
                return;

            if (_inference != null && _inference.IsReady)
            {
                ModelDefinition loaded = ModelCatalog.Find(_loadedModelId);
                ModelDefinition selected = ModelCatalog.Find(_selectedModelId);
                if (loaded != null && selected != null && loaded.Id != selected.Id)
                    _modelRuntimeStatus.Text = WrapText(loaded.DisplayName + " is loaded. " + selected.DisplayName + " is selected; load it to switch.", 112);
                else
                    _modelRuntimeStatus.Text = (loaded == null ? "MODEL READY" : loaded.DisplayName + " READY") + "  •  CPU INFERENCE";
            }
            else if (!string.IsNullOrEmpty(_inferenceInitializationError))
            {
                _modelRuntimeStatus.Text = WrapText(_inferenceInitializationError, 112);
            }
            else
            {
                _modelRuntimeStatus.Text = "LOCAL ENGINE READY  •  NO MODEL LOADED";
            }
        }

        private void BeginAssistantStream()
        {
            if (_chatTranscript == null)
                return;

            _streamingBuilder = new StringBuilder();
            _streamingBubbleHeight = 100;
            _streamingBubble = AddPanel(_chatTranscript, 26, _messageY, 1280,
                _streamingBubbleHeight, SurfaceAssistant, 1.7f);
            AddText(_streamingBubble, "ORBISAI", 22, 14, 14, TextMuted);
            _streamingLabel = AddText(_streamingBubble, "…", 22, 42, 24, TextPrimary);
            _messageY += _streamingBubbleHeight + 16;
            _messageCount++;
            _chatTranscript.ScrollY = _chatTranscript.MaxScrollY;
        }

        private void AppendAssistantStream(string chunk)
        {
            if (_streamingBubble == null || string.IsNullOrEmpty(chunk))
                return;

            _streamingBuilder.Append(chunk);
            UpdateAssistantStreamBubble();
        }

        private void FinishAssistantStream(string response, bool persist)
        {
            if (_streamingBubble == null)
            {
                if (persist)
                    AddMessageBubble(MessageKind.Assistant, response);
                return;
            }

            if (response != null)
            {
                _streamingBuilder.Length = 0;
                _streamingBuilder.Append(response);
            }
            if (_streamingBuilder.Length == 0)
                _streamingBuilder.Append("No response was generated.");

            UpdateAssistantStreamBubble();

            if (persist && _currentConversation != null)
            {
                _currentConversation.Messages.Add(new StoredMessage
                {
                    Role = StoredMessageRole.Assistant,
                    Text = _streamingBuilder.ToString()
                });
                // SaveCurrentConversation is a no-op when Savedata is unavailable;
                // the session-only transcript still feeds subsequent prompts.
                SaveCurrentConversation();
            }

            _streamingBubble = null;
            _streamingLabel = null;
            _streamingBuilder = null;
            _streamingBubbleHeight = 0;
        }

        private void UpdateAssistantStreamBubble()
        {
            if (_streamingBubble == null || _streamingLabel == null || _streamingBuilder == null)
                return;

            string wrapped = WrapText(MarkdownDisplayFormatter.Format(_streamingBuilder.ToString()), 74);
            _streamingLabel.Text = wrapped.Length == 0 ? "…" : wrapped;
            int lineCount = Math.Max(1, wrapped.Split(new[] { '\n' }, StringSplitOptions.None).Length);
            int newHeight = Math.Max(100, 64 + lineCount * 36);
            int delta = newHeight - _streamingBubbleHeight;
            if (delta != 0)
            {
                _streamingBubble.Size = new Vector2(1280, newHeight);
                _streamingBubbleHeight = newHeight;
                _messageY += delta;
            }

            _chatTranscript.ScrollY = _chatTranscript.MaxScrollY;
        }

        private void AddMessageBubble(MessageKind kind, string text)
        {
            RenderMessageBubble(kind, text);

            if (_currentConversation == null)
                return;

            if (!ConversationStore.CanAppendMessage(_currentConversation.Messages.Count))
            {
                _runtimeStatus.Text = "Conversation history is full. This status message was shown but not saved.";
                return;
            }

            StoredMessageRole role = kind == MessageKind.User
                ? StoredMessageRole.User
                : kind == MessageKind.System ? StoredMessageRole.System : StoredMessageRole.Assistant;

            if (kind == MessageKind.User)
            {
                UpdateConversationTitleForUserMessage(text);
                _chatTitle.Text = _currentConversation.Title;
            }

            _currentConversation.Messages.Add(new StoredMessage { Role = role, Text = text ?? string.Empty });
            SaveCurrentConversation();
        }

        private void RenderMessageBubble(MessageKind kind, string text)
        {
            if (_chatTranscript == null)
                return;

            string role;
            RGBColor background;
            RGBColor foreground;
            int width;
            int x;

            switch (kind)
            {
                case MessageKind.User:
                    role = "YOU";
                    background = SurfaceUser;
                    foreground = TextPrimary;
                    width = 1030;
                    x = 1456 - width - 26;
                    break;
                case MessageKind.System:
                    role = "SYSTEM STATUS";
                    background = SurfaceWarning;
                    foreground = new RGBColor("#FFE4B5");
                    width = 1280;
                    x = 26;
                    break;
                default:
                    role = "ORBISAI";
                    background = SurfaceAssistant;
                    foreground = TextPrimary;
                    width = 1280;
                    x = 26;
                    break;
            }

            string wrapped = WrapText(MarkdownDisplayFormatter.Format(text), 74);
            int lineCount = wrapped.Split(new[] { '\n' }, StringSplitOptions.None).Length;
            int height = Math.Max(100, 64 + lineCount * 36);

            Panel bubble = AddPanel(_chatTranscript, x, _messageY, width, height, background, 1.7f);
            AddText(bubble, role, 22, 14, 14, kind == MessageKind.System ? Accent : TextMuted);
            AddText(bubble, wrapped, 22, 42, 24, foreground);

            _messageY += height + 16;
            _messageCount++;
            _chatTranscript.ScrollY = _chatTranscript.MaxScrollY;
        }

        private static string WrapText(string text, int maxCharacters)
        {
            return UiTextLayout.WrapText(text, maxCharacters);
        }

        private void ShowExitConfirmation()
        {
            _exitOverlay.Visible = true;
            _exitCancelButton.Focus();
        }

        private void HideExitConfirmation()
        {
            _exitOverlay.Visible = false;
            _navChat.Focus();
        }

        private void HandleGlobalControllerButton(object sender, ButtonEventArgs args)
        {
            if (args.Button.HasFlag(OrbisPadButton.Circle))
            {
                if (_profileOverlay.Visible)
                    HideProfileMenu();
                else if (_renameOverlay.Visible)
                    HideRenameOverlay();
                else if (_deleteOverlay.Visible)
                    HideDeleteConfirmation();
                else if (_promptLibraryOverlay != null && _promptLibraryOverlay.Visible)
                {
                    _promptLibraryOverlay.Visible = false;
                    _promptsButton.Focus();
                }
                else if (_exitOverlay.Visible)
                    HideExitConfirmation();
                else if (_currentPage != UiPage.Chat)
                    ShowPage(UiPage.Chat);
                else
                    ShowExitConfirmation();
            }
            else if (args.Button.HasFlag(OrbisPadButton.Triangle))
            {
                if (_profileOverlay.Visible)
                {
                    HideProfileMenu();
                    return;
                }
                if (_renameOverlay.Visible || _deleteOverlay.Visible || _exitOverlay.Visible ||
                    (_promptLibraryOverlay != null && _promptLibraryOverlay.Visible))
                    return;
                CreateNewConversation();
            }
            else if (args.Button.HasFlag(OrbisPadButton.Options))
            {
                if (_profileOverlay.Visible)
                    HideProfileMenu();
                if (_renameOverlay.Visible || _deleteOverlay.Visible || _exitOverlay.Visible)
                    return;
                if (_promptLibraryOverlay != null && _promptLibraryOverlay.Visible)
                {
                    _promptLibraryOverlay.Visible = false;
                    _promptsButton.Focus();
                }
                ShowPage(UiPage.Settings);
            }
            else if (args.Button.HasFlag(OrbisPadButton.Square))
            {
                if (_inferenceBusy)
                {
                    CancelActiveOperation(false);
                    _runtimeStatus.Text = "Stopping…";
                    _sendButton.Text = "Stopping";
                    if (_toolStatusLabel != null && _currentPage == UiPage.Tools)
                        _toolStatusLabel.Text = "Stopping local tool...";
                }
                else
                {
                    _runtimeStatus.Text = "Nothing to stop";
                }
            }
        }
    }
}
