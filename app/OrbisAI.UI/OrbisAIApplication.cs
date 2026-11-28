using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Reflection;
using System.Threading;
using OrbisGL;
using OrbisGL.Controls;
using OrbisGL.Controls.Events;
using OrbisGL.GL;
using OrbisGL.GL2D;
using OrbisGL.Input;
using SharpGLES;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace OrbisAI.UI
{
    internal enum UiPage { Chat, History, Models, Settings, About }
    internal enum MessageKind { User, Assistant, System }

    // The UI depends on this boundary, not on a cloud provider. Replace this
    // implementation when the native C/C++ inference engine has an Orbis bridge.
    internal interface ILocalInferenceBackend
    {
        bool IsReady { get; }
        bool TryGenerate(string prompt, out string response, out string error);
        void Cancel();
    }

    internal sealed class UnavailableInferenceBackend : ILocalInferenceBackend
    {
        public bool IsReady { get { return false; } }

        public bool TryGenerate(string prompt, out string response, out string error)
        {
            response = null;
            error = "The native local inference engine is not connected to this UI build. " +
                    "Your prompt remains in this session and was not sent anywhere.";
            return false;
        }

        public void Cancel() { }
    }

    public sealed class OrbisAIApplication : Application
    {
        private const int ScreenWidth = 1920;
        private const int ScreenHeight = 1080;
        private const int MaxPromptCharacters = 4096;

        private readonly CancellationTokenSource _shutdown = new CancellationTokenSource();
        private readonly ILocalInferenceBackend _inference = new UnavailableInferenceBackend();

        private Panel _root;
        private Panel _sidebar;
        private Panel _chatPage;
        private Panel _historyPage;
        private Panel _modelsPage;
        private Panel _settingsPage;
        private Panel _aboutPage;
        private Panel _chatTranscript;
        private Panel _exitOverlay;

        private Button _navChat;
        private Button _navHistory;
        private Button _navModels;
        private Button _navSettings;
        private Button _navAbout;
        private Button _navExit;
        private Button _sendButton;
        private Button _historyBackButton;
        private Button _exitConfirmButton;
        private Button _exitCancelButton;

        private TextBox _promptBox;
        private Label _chatTitle;
        private Label _runtimeStatus;
        private Label _historySummary;

        private UiPage _currentPage = UiPage.Chat;
        private int _messageY = 18;
        private int _messageCount;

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
            EnableDualshock(new DualshockSettings
            {
                LeftAnalogAsPad = true,
                PadAsSelector = true,
                Mouse = VirtualMouse.Disabled
            });

            BuildInterface();
        }

        public void RunApplication()
        {
            Run(_shutdown.Token);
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
            BuildSettingsPage();
            BuildAboutPage();
            BuildExitOverlay();
            BuildNavigationLinks();

            _root.OnButtonPressed += HandleGlobalControllerButton;
            AddObject(_root);
            TryAddEmbeddedLogo();

            ShowPage(UiPage.Chat);
            _navChat.Focus();
        }

        private void BuildHeader()
        {
            Panel header = AddPanel(_root, 48, 24, 1824, 96, Header, 1.6f);
            AddText(header, "OrbisAI", 150, 12, 36, TextPrimary);
            AddText(header, "LOCAL INTELLIGENCE  /  PLAYSTATION 4", 152, 57, 16, TextMuted);

            Panel state = AddPanel(header, 1390, 16, 405, 64, SurfaceRaised, 1.6f);
            AddText(state, "OFFLINE UI BUILD", 22, 8, 18, Accent);
            AddText(state, "NO LOGIN  •  NO API KEY  •  NO CLOUD", 22, 34, 13, TextMuted);
        }

        private void BuildSidebar()
        {
            _sidebar = AddPanel(_root, 48, 145, 300, 880, Surface, 1.7f);
            AddText(_sidebar, "WORKSPACE", 24, 25, 17, TextMuted);

            _navChat = AddButton(_sidebar, "New Chat", 20, 78, 260, 70, true, delegate { CreateNewConversation(); });
            _navHistory = AddButton(_sidebar, "Chat History", 20, 162, 260, 70, false, delegate { ShowPage(UiPage.History); });
            _navModels = AddButton(_sidebar, "Model Center", 20, 246, 260, 70, false, delegate { ShowPage(UiPage.Models); });
            _navSettings = AddButton(_sidebar, "Settings", 20, 330, 260, 70, false, delegate { ShowPage(UiPage.Settings); });
            _navAbout = AddButton(_sidebar, "About OrbisAI", 20, 414, 260, 70, false, delegate { ShowPage(UiPage.About); });
            _navExit = AddButton(_sidebar, "Exit OrbisAI", 20, 746, 260, 70, false, delegate { ShowExitConfirmation(); });

        }

        private void BuildNavigationLinks()
        {
            _navChat.Links = new ControlLink { Up = _navExit, Down = _navHistory, Right = _promptBox };
            _navHistory.Links = new ControlLink { Up = _navChat, Down = _navModels, Right = _historyBackButton };
            _navModels.Links = new ControlLink { Up = _navHistory, Down = _navSettings };
            _navSettings.Links = new ControlLink { Up = _navModels, Down = _navAbout };
            _navAbout.Links = new ControlLink { Up = _navSettings, Down = _navExit };
            _navExit.Links = new ControlLink { Up = _navAbout, Down = _navChat };
            _historyBackButton.Links = new ControlLink { Left = _navHistory, Up = _navHistory, Down = _navChat };
            _promptBox.Links = new ControlLink { Left = _navChat, Right = _sendButton, Up = _navChat, Down = _sendButton };
            _sendButton.Links = new ControlLink { Left = _promptBox, Right = _navHistory, Up = _promptBox, Down = _promptBox };
        }

        private void BuildChatPage()
        {
            _chatPage = AddPanel(_root, 380, 145, 1492, 880, Surface, 1.7f);

            Panel pageHeader = AddPanel(_chatPage, 18, 18, 1456, 94, SurfaceRaised, 1.6f);
            _chatTitle = AddText(pageHeader, "New conversation", 24, 13, 28, TextPrimary);
            _runtimeStatus = AddText(pageHeader, "ENGINE NOT CONNECTED", 24, 53, 16, TextMuted);
            AddText(pageHeader, "SMOLLM2 135M  •  MODEL CANDIDATE", 980, 31, 16, Accent);

            _chatTranscript = AddPanel(_chatPage, 18, 128, 1456, 518, Canvas, 1.5f);
            _chatTranscript.AllowScroll = true;
            _chatTranscript.ScrollBarWidth = 12;

            Panel composerPanel = AddPanel(_chatPage, 18, 662, 1456, 132, SurfaceRaised, 1.6f);
            AddText(composerPanel, "MESSAGE", 24, 10, 13, TextMuted);

            _promptBox = new TextBox(1180, 25);
            _promptBox.Position = new Vector2(22, 49);
            _promptBox.BackgroundColor = Canvas;
            _promptBox.ForegroundColor = TextPrimary;
            _promptBox.PrimaryBackgroundColor = AccentBlue;
            _promptBox.PrimaryForegroundColor = TextPrimary;
            composerPanel.AddChild(_promptBox);

            _sendButton = AddButton(composerPanel, "Send", 1220, 40, 190, 68, true, SubmitPrompt);
            _promptBox.Links = new ControlLink { Left = _navChat, Right = _sendButton, Up = _navChat, Down = _sendButton };
            _sendButton.Links = new ControlLink { Left = _promptBox, Right = _navHistory, Up = _promptBox, Down = _promptBox };

            AddText(_chatPage,
                "CROSS  SELECT     CIRCLE  BACK     SQUARE  STOP     TRIANGLE  NEW CHAT     OPTIONS  SETTINGS",
                26, 817, 15, TextMuted);

            AddMessageBubble(MessageKind.Assistant,
                "Welcome to OrbisAI. This is the controller-first local chat interface. " +
                "The visual shell is ready for the native inference bridge.");
            AddMessageBubble(MessageKind.System,
                "Development status: the C++ inference engine is not connected yet. Prompts are not sent to a server.");
        }

        private void BuildHistoryPage()
        {
            _historyPage = AddPanel(_root, 380, 145, 1492, 880, Surface, 1.7f);
            AddText(_historyPage, "Chat History", 34, 28, 36, TextPrimary);
            AddText(_historyPage, "Your conversations belong on your console.", 36, 80, 19, TextMuted);

            Panel card = AddPanel(_historyPage, 28, 140, 1436, 250, SurfaceRaised, 1.7f);
            AddText(card, "LOCAL CONVERSATION STORAGE", 28, 25, 17, Accent);
            _historySummary = AddText(card, "No saved conversations are available in this UI build.", 28, 75, 24, TextPrimary);
            AddText(card,
                "The portable C++ conversation codec exists in the foundation branch, but the OrbisGL app does not yet have a PS4 storage adapter.",
                28, 132, 18, TextMuted);

            _historyBackButton = AddButton(_historyPage, "Return to Chat", 30, 435, 260, 72, true,
                delegate { ShowPage(UiPage.Chat); });
            AddText(_historyPage, "Current session message count is shown above. It is lost when the application closes.",
                32, 545, 18, TextMuted);
        }

        private void BuildModelsPage()
        {
            _modelsPage = AddPanel(_root, 380, 145, 1492, 880, Surface, 1.7f);
            AddText(_modelsPage, "Model Center", 34, 28, 36, TextPrimary);
            AddText(_modelsPage, "Local model information", 36, 80, 19, TextMuted);

            Panel model = AddPanel(_modelsPage, 28, 140, 1436, 330, SurfaceRaised, 1.7f);
            AddText(model, "DEFAULT MODEL CANDIDATE", 28, 25, 16, Accent);
            AddText(model, "SmolLM2 135M Instruct", 28, 70, 32, TextPrimary);
            AddText(model, "GGUF  •  Q4_K_M  •  APPROX. 105 MB  •  APACHE-2.0", 30, 124, 18, TextMuted);
            AddText(model, "Status: weights are not bundled and no model is loaded.", 30, 180, 21, TextPrimary);
            AddText(model, "The manifest is metadata only. Model compatibility and performance on PS4 remain unverified.",
                30, 232, 18, TextMuted);

            Panel runtime = AddPanel(_modelsPage, 28, 500, 1436, 170, Canvas, 1.5f);
            AddText(runtime, "RUNTIME STATUS", 26, 22, 16, Accent);
            AddText(runtime, "Local CPU inference backend: not connected to this UI build.", 26, 67, 22, TextPrimary);
            AddText(runtime, "No model download or network fallback is performed by this screen.", 26, 112, 17, TextMuted);
        }

        private void BuildSettingsPage()
        {
            _settingsPage = AddPanel(_root, 380, 145, 1492, 880, Surface, 1.7f);
            AddText(_settingsPage, "Settings", 34, 28, 36, TextPrimary);
            AddText(_settingsPage, "Current interface and runtime configuration", 36, 80, 19, TextMuted);

            AddInfoCard(_settingsPage, "DISPLAY", "1920 × 1080 target canvas  •  60 FPS render-loop target", 28, 140, 1436, 112);
            AddInfoCard(_settingsPage, "CONTROLLER", "DualShock 4  •  D-pad / left stick navigation  •  Cross confirm", 28, 270, 1436, 112);
            AddInfoCard(_settingsPage, "PRIVACY", "No sign-in screen, API-key field, cloud endpoint, or remote inference fallback.", 28, 400, 1436, 112);
            AddInfoCard(_settingsPage, "ENGINE", "Thread count, context length, and model loading become configurable after the native bridge is integrated.", 28, 530, 1436, 132);
            AddText(_settingsPage, "These are status panels, not pretend controls. Runtime tuning is not exposed until it changes the actual engine.",
                32, 715, 17, TextMuted);
        }

        private void BuildAboutPage()
        {
            _aboutPage = AddPanel(_root, 380, 145, 1492, 880, Surface, 1.7f);
            AddText(_aboutPage, "About OrbisAI", 34, 28, 36, TextPrimary);
            AddText(_aboutPage, "Local intelligence. Console-first design.", 36, 80, 19, TextMuted);

            Panel about = AddPanel(_aboutPage, 28, 140, 1436, 390, SurfaceRaised, 1.7f);
            AddText(about, "ORBISAI  •  DEVELOPMENT UI", 28, 25, 17, Accent);
            AddText(about, "Offline-first AI assistant for PlayStation 4.", 28, 78, 28, TextPrimary);
            AddText(about, "No account. No provider API key. No cloud generation.", 28, 132, 20, TextMuted);
            AddText(about, "UI framework: OrbisGL (MIT).", 28, 205, 20, TextPrimary);
            AddText(about, "Design reference: Ps4-UI by d4v1-sudo (MIT, HTML/CSS/JavaScript).",
                28, 250, 18, TextMuted);
            AddText(about, "Only the interface design ideas are referenced; its browser implementation is not bundled.",
                28, 292, 17, TextMuted);

            Panel status = AddPanel(_aboutPage, 28, 560, 1436, 150, Canvas, 1.5f);
            AddText(status, "IMPORTANT", 26, 22, 16, Accent);
            AddText(status, "This branch adds the OrbisGL application shell. It is not a verified PS4 build or PKG.",
                26, 66, 20, TextPrimary);
        }

        private void BuildExitOverlay()
        {
            _exitOverlay = AddPanel(_root, 560, 350, 800, 330, SurfaceRaised, 2.0f);
            _exitOverlay.Visible = false;

            AddText(_exitOverlay, "Exit OrbisAI?", 36, 32, 32, TextPrimary);
            AddText(_exitOverlay, "The current chat is not saved by this UI build.", 38, 92, 19, TextMuted);

            _exitConfirmButton = AddButton(_exitOverlay, "Exit Application", 38, 205, 315, 76, true,
                delegate { _shutdown.Cancel(); });
            _exitCancelButton = AddButton(_exitOverlay, "Stay Here", 390, 205, 315, 76, false,
                delegate { HideExitConfirmation(); });

            _exitConfirmButton.Links = new ControlLink { Right = _exitCancelButton, Down = _exitCancelButton };
            _exitCancelButton.Links = new ControlLink { Left = _exitConfirmButton, Up = _exitConfirmButton };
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
                        logo.Position = new Vector2(64, 43);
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
            _currentPage = page;
            _chatPage.Visible = page == UiPage.Chat;
            _historyPage.Visible = page == UiPage.History;
            _modelsPage.Visible = page == UiPage.Models;
            _settingsPage.Visible = page == UiPage.Settings;
            _aboutPage.Visible = page == UiPage.About;

            _navChat.Primary = page == UiPage.Chat;
            _navHistory.Primary = page == UiPage.History;
            _navModels.Primary = page == UiPage.Models;
            _navSettings.Primary = page == UiPage.Settings;
            _navAbout.Primary = page == UiPage.About;

            if (page == UiPage.History && _historySummary != null)
                _historySummary.Text = "Current session: " + _messageCount +
                    " message(s). Persistent history is not connected.";
        }

        private void CreateNewConversation()
        {
            if (_chatTranscript == null)
                return;

            _chatTranscript.RemoveChildren(true);
            _chatTranscript.ScrollY = 0;
            _messageY = 18;
            _messageCount = 0;
            _promptBox.Text = string.Empty;
            _chatTitle.Text = "New conversation";
            _runtimeStatus.Text = "ENGINE NOT CONNECTED";
            AddMessageBubble(MessageKind.Assistant,
                "New conversation started. The local engine adapter is still awaiting integration.");
            ShowPage(UiPage.Chat);
            _promptBox.Focus();
        }

        private void SubmitPrompt(object sender, EventArgs args)
        {
            string prompt = (_promptBox.Text ?? string.Empty).Trim();
            if (prompt.Length == 0)
                return;

            if (prompt.Length > MaxPromptCharacters)
            {
                AddMessageBubble(MessageKind.System,
                    "This UI limits a single prompt to " + MaxPromptCharacters + " characters.");
                return;
            }

            AddMessageBubble(MessageKind.User, prompt);
            _promptBox.Text = string.Empty;

            string response;
            string error;
            if (_inference.IsReady && _inference.TryGenerate(prompt, out response, out error))
            {
                AddMessageBubble(MessageKind.Assistant, response);
            }
            else
            {
                AddMessageBubble(MessageKind.System, error ??
                    "The native inference engine is not connected. No network request was made.");
                _runtimeStatus.Text = "ENGINE NOT CONNECTED  •  PROMPT NOT SENT TO A MODEL";
            }
        }

        private void AddMessageBubble(MessageKind kind, string text)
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

            string wrapped = WrapText(text, 78);
            int lineCount = wrapped.Split(new[] { '\n' }, StringSplitOptions.None).Length;
            int height = Math.Max(90, 58 + lineCount * 30);

            Panel bubble = AddPanel(_chatTranscript, x, _messageY, width, height, background, 1.7f);
            AddText(bubble, role, 22, 12, 13, kind == MessageKind.System ? Accent : TextMuted);
            AddText(bubble, wrapped, 22, 38, 21, foreground);

            _messageY += height + 16;
            _messageCount++;
            _chatTranscript.ScrollY = _chatTranscript.MaxScrollY;
        }

        private static string WrapText(string text, int maxCharacters)
        {
            string[] paragraphs = (text ?? string.Empty).Replace("\r", string.Empty).Split('\n');
            List<string> result = new List<string>();

            foreach (string paragraph in paragraphs)
            {
                string line = string.Empty;
                string[] words = paragraph.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);

                foreach (string word in words)
                {
                    if (word.Length > maxCharacters)
                    {
                        if (line.Length > 0)
                        {
                            result.Add(line);
                            line = string.Empty;
                        }

                        for (int offset = 0; offset < word.Length; offset += maxCharacters)
                            result.Add(word.Substring(offset, Math.Min(maxCharacters, word.Length - offset)));
                        continue;
                    }

                    int proposedLength = line.Length == 0 ? word.Length : line.Length + 1 + word.Length;
                    if (proposedLength > maxCharacters)
                    {
                        result.Add(line);
                        line = word;
                    }
                    else
                    {
                        line = line.Length == 0 ? word : line + " " + word;
                    }
                }

                result.Add(line);
            }

            return string.Join("\n", result.ToArray());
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
                if (_exitOverlay.Visible)
                    HideExitConfirmation();
                else if (_currentPage != UiPage.Chat)
                    ShowPage(UiPage.Chat);
                else
                    ShowExitConfirmation();
            }
            else if (args.Button.HasFlag(OrbisPadButton.Triangle))
            {
                CreateNewConversation();
            }
            else if (args.Button.HasFlag(OrbisPadButton.Options))
            {
                ShowPage(UiPage.Settings);
            }
            else if (args.Button.HasFlag(OrbisPadButton.Square))
            {
                _inference.Cancel();
                _runtimeStatus.Text = "NO ACTIVE GENERATION  •  ENGINE NOT CONNECTED";
            }
        }
    }
}
