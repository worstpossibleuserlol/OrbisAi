$ErrorActionPreference = "Stop"

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$imageSharp = Join-Path $repoRoot "third_party/OrbisGL/ImageSharp"
$source = Join-Path $imageSharp "src/ImageSharp/Memory/DiscontiguousBuffers/MemoryGroup{T}.cs"

if (-not (Test-Path $source)) {
    throw "Pinned OrbisGL ImageSharp source was not found: $source"
}

$revision = (& git -C $imageSharp rev-parse HEAD).Trim()
$expected = "0bd79e84e9c62093f1012a367e6acba767a692d7"
if ($revision -ne $expected) {
    throw "Unexpected ImageSharp revision $revision; expected $expected. Review this compatibility patch before use."
}

$content = [System.IO.File]::ReadAllText($source)
$old = "return MemoryMarshal.Cast<byte, T>(this.memoryGroupSpanCache.SingleArray).Slice(y * width, width);"
$new = "return MemoryMarshal.Cast<byte, T>(this.memoryGroupSpanCache.SingleArray.AsSpan()).Slice(y * width, width);"

if ($content.Contains($new)) {
    Write-Host "OrbisGL ImageSharp .NET 4.5 Span compatibility patch is already applied."
}
elseif ($content.Contains($old)) {
    $content = $content.Replace($old, $new)
    [System.IO.File]::WriteAllText($source, $content, [System.Text.UTF8Encoding]::new($false))
    Write-Host "Applied the narrow .NET 4.5 writable Span compatibility patch."
}
else {
    throw "Could not find the exact pinned ImageSharp line. Refusing to apply an unreviewed patch."
}


# Apply narrow, revision-pinned fixes to the read-only OrbisGL submodule.
$orbisGl = Join-Path $repoRoot "third_party/OrbisGL"
$orbisGlRevision = (& git -C $orbisGl rev-parse HEAD).Trim()
$expectedOrbisGl = "3f871971ffdc4c32d9b6739269d780f62830ce44"
if ($orbisGlRevision -ne $expectedOrbisGl) {
    throw "Unexpected OrbisGL revision $orbisGlRevision; expected $expectedOrbisGl. Review the UI compatibility patches before use."
}

function Apply-ExactOrbisGlPatch([string]$RelativePath, [string]$Old, [string]$New) {
    $target = Join-Path $orbisGl $RelativePath
    if (-not (Test-Path $target)) {
        throw "Pinned OrbisGL source was not found: $target"
    }

    $raw = [System.IO.File]::ReadAllText($target)
    $crlf = [string][char]13 + [string][char]10
    $lf = [string][char]10
    $usesCrLf = $raw.Contains($crlf)
    $normalized = $raw.Replace($crlf, $lf)
    $trimChars = [char[]]@([char]13, [char]10)
    $oldText = $Old.Replace($crlf, $lf).Trim($trimChars)
    $newText = $New.Replace($crlf, $lf).Trim($trimChars)
    $oldCount = [regex]::Matches($normalized, [regex]::Escape($oldText)).Count
    $newCount = [regex]::Matches($normalized, [regex]::Escape($newText)).Count

    if ($oldCount -eq 0 -and $newCount -eq 1) {
        Write-Host "OrbisGL patch already applied: $RelativePath"
        return
    }
    if ($oldCount -ne 1 -or $newCount -ne 0) {
        throw "OrbisGL patch anchor mismatch in $RelativePath (old=$oldCount, new=$newCount). Refusing an unsafe edit."
    }

    $normalized = $normalized.Replace($oldText, $newText)
    if ($usesCrLf) {
        $normalized = $normalized.Replace($lf, $crlf)
    }
    [System.IO.File]::WriteAllText($target, $normalized, [System.Text.UTF8Encoding]::new($false))
    Write-Host "Applied OrbisGL patch: $RelativePath"
}

Apply-ExactOrbisGlPatch "OrbisGL/Controls/Control.Properties.cs" @'
                if (Visible == value)
                    return;
'@ @'
                if (_Visible == value)
                    return;
'@

Apply-ExactOrbisGlPatch "OrbisGL/Controls/Control.Properties.cs" @'
                GLObject.Width = (int)Size.X;
                GLObject.Height = (int)Size.Y;

                _Size = value;
'@ @'
                GLObject.Width = (int)value.X;
                GLObject.Height = (int)value.Y;

                _Size = value;
'@

Apply-ExactOrbisGlPatch "OrbisGL/Controls/Control.cs" @'
            Disposed = true;
            
            foreach (var Child in Children.ToArray())
'@ @'
            Disposed = true;
            if (CurrentFocus == this)
            {
                try { OnLostFocus(this, EventArgs.Empty); }
                catch { }
                finally { CurrentFocus = null; }
            }

            foreach (var Child in Children.ToArray())
'@

# Use effective enabled/visibility state but ignore clipping rectangles so a Panel
# can still focus a clipped child and scroll it into view.
Apply-ExactOrbisGlPatch "OrbisGL/Controls/Control.cs" @'
        public bool Focus()
'@ @'
        private bool CanReceiveFocus()
        {
            // _Visible ignores clipping; Enabled includes ancestor and disposal state.
            return _Visible && Enabled &&
                (Parent == null || Parent.CanReceiveFocus());
        }

        public bool Focus()
'@

Apply-ExactOrbisGlPatch "OrbisGL/Controls/Control.cs" @'
            if (FocusedControl == this)
'@ @'
            if (!CanReceiveFocus())
                return false;

            if (FocusedControl == this)
'@

Apply-ExactOrbisGlPatch "OrbisGL/Controls/Control.cs" @'
                if (LastChildFocus != null && LastChildFocus.Visible)
'@ @'
                if (LastChildFocus != null && LastChildFocus.CanReceiveFocus() &&
                    LastChildFocus.Focus())
'@

Apply-ExactOrbisGlPatch "OrbisGL/Controls/Control.cs" @'
                    return LastChildFocus.Focus();
'@ @'
                    return true; // LastChildFocus.Focus() already succeeded.
'@

Apply-ExactOrbisGlPatch "OrbisGL/Controls/Control.cs" @'
        public virtual void AddChild(Control Child)
        {
            if (Child.IsAncestorOf(this))
            {
                throw new InvalidOperationException("Unable to add an ancestor as child");
            }

            Child.Parent = this;

            if (!Children.Contains(Child))
                Children.Add(Child);

            Child.OnControlParentChanged?.Invoke(Child, EventArgs.Empty);
        }
'@ @'
        public virtual void AddChild(Control Child)
        {
            if (Child == null)
                throw new ArgumentNullException(nameof(Child));

            if (Child.IsAncestorOf(this))
                throw new InvalidOperationException("Unable to add an ancestor as child");

            if (Child.Parent == this)
            {
                if (!Children.Contains(Child))
                    Children.Add(Child);
                return;
            }

            Child.Parent?.RemoveChild(Child);
            Child.Parent = this;

            if (!Children.Contains(Child))
                Children.Add(Child);

            Child.OnControlParentChanged?.Invoke(Child, EventArgs.Empty);
        }
'@

Apply-ExactOrbisGlPatch "OrbisGL/Controls/Panel.cs" @'
                if (ScrollBar != null && (ScrollBar.TotalHeight != TotalHeight || ScrollBarWidth != (int)ScrollBar.Size.X))
'@ @'
                if (ScrollBar != null &&
                    (ScrollBar.TotalHeight != TotalHeight ||
                     ScrollBar.Size.Y != (int)Size.Y ||
                     ScrollBarWidth != (int)ScrollBar.Size.X))
'@

Apply-ExactOrbisGlPatch "OrbisGL/Controls/Panel.cs" @'
        public override void AddChild(Control Child)
        {
            PositionMap[Child] = Child.Position;
            Child.OnControlMoved += Child_OnControlMoved;
            base.AddChild(Child);
            Invalidate();
        }

        bool Moving;
        private void Child_OnControlMoved(object sender, EventArgs e)
        {
            if (sender == null || Moving)
                return;                          

            var Child = (Control)sender;
            PositionMap[Child] = Child.Position;
        }

        public override void RemoveChild(Control Child)
        {
            if (!PositionMap.ContainsKey(Child))
                base.RemoveChild(Child);

            Child.OnControlMoved -= Child_OnControlMoved;
            PositionMap.Remove(Child);
            base.RemoveChild(Child);
        }

        public override void RemoveChildren(bool Dispose)
        {
            foreach (var Child in Childs)
            {
                Child.OnControlMoved -= Child_OnControlMoved;
            }

            PositionMap.Clear();
'@ @'
        public override void AddChild(Control Child)
        {
            if (Child == null)
                throw new ArgumentNullException(nameof(Child));

            if (!PositionMap.ContainsKey(Child))
            {
                PositionMap[Child] = Child.Position;
                Child.OnControlMoved += Child_OnControlMoved;
                Child.OnControlResized += Child_OnControlResized;
            }
            base.AddChild(Child);
            Invalidate();
        }

        bool Moving;
        private void Child_OnControlMoved(object sender, EventArgs e)
        {
            if (sender == null || Moving)
                return;

            var Child = (Control)sender;
            PositionMap[Child] = Child.Position;
            if (Visible)
                Invalidate();
        }

        private void Child_OnControlResized(object sender, EventArgs e)
        {
            if (sender == null || Moving)
                return;

            Invalidate();
        }

        public override void RemoveChild(Control Child)
        {
            if (Child == null)
                return;

            if (PositionMap.ContainsKey(Child))
            {
                Child.OnControlMoved -= Child_OnControlMoved;
                Child.OnControlResized -= Child_OnControlResized;
                PositionMap.Remove(Child);
            }
            base.RemoveChild(Child);
            if (Visible)
                Invalidate();
        }

        public override void RemoveChildren(bool Dispose)
        {
            foreach (var Child in Childs)
            {
                Child.OnControlMoved -= Child_OnControlMoved;
                Child.OnControlResized -= Child_OnControlResized;
            }

            PositionMap.Clear();
'@

Apply-ExactOrbisGlPatch "OrbisGL/Controls/Button.cs" @'
            get => _Text; 
            set 
            {
                if (_Text == value)
                    return;

                _Text = value;
                Invalidate();
            }
'@ @'
            get => _Text;
            set
            {
                value = value ?? string.Empty;
                if (_Text == value)
                    return;

                _Text = value;
                Invalidate();
            }
'@

Apply-ExactOrbisGlPatch "OrbisGL/Controls/Button.cs" @'
            OnButtonDown += (sender, args) =>
            {
                if (!Focused || args.Button != OrbisPadButton.Cross)
                    return;
'@ @'
            OnButtonDown += (sender, args) =>
            {
                if (!Enabled || !Focused || args.Button != OrbisPadButton.Cross)
                    return;
'@

Apply-ExactOrbisGlPatch "OrbisGL/Controls/Button.cs" @'
            OnButtonPressed += (sender, args) =>
            {
                if (args.Button != OrbisPadButton.Cross)
                    return;
'@ @'
            OnButtonPressed += (sender, args) =>
            {
                if (!Enabled || args.Button != OrbisPadButton.Cross)
                    return;
'@

Apply-ExactOrbisGlPatch "OrbisGL/Controls/Button.cs" @'
            OnMouseClick += (sender, args) =>
            {
                if (!IsMouseHover)
                    return;
'@ @'
            OnMouseClick += (sender, args) =>
            {
                if (!Enabled || !IsMouseHover)
                    return;
'@

Apply-ExactOrbisGlPatch "OrbisGL/Controls/Button.cs" @'
            if (!Enabled)
                CurrentState = ControlState.Disabled;

            Foreground.SetText(Text);
'@ @'
            if (!Enabled)
                CurrentState = ControlState.Disabled;
            else if (CurrentState == ControlState.Disabled)
                CurrentState = ControlState.Normal;

            Foreground.SetText(Text);
'@

Apply-ExactOrbisGlPatch "OrbisGL/Controls/TextBox.cs" @'
            set 
            {
                if (_Text == value)
                    return;

                _Text = value;
                Foreground.SetRichText(value.Replace("<", "<<"));
                TextChanged?.Invoke(this, EventArgs.Empty);
                Invalidate();
            } 
'@ @'
            set
            {
                value = value ?? string.Empty;
                if (_Text == value)
                    return;

                _Text = value;
                Foreground.SetRichText(_Text.Replace("<", "<<"));

                if (TypeWriter != null && TypeWriter.CurrentText != _Text)
                {
                    TypeWriter.CurrentText = _Text;
                    TypeWriter.CurrentAccumulator = string.Empty;
                    SelectionStart = _Text.Length;
                    SelectionLength = 0;
                    TypeWriter.SelectionLength = 0;
                    TypeWriter.CaretPosition = SelectionStart;
                }

                TextChanged?.Invoke(this, EventArgs.Empty);
                Invalidate();
            }
'@

Apply-ExactOrbisGlPatch "OrbisGL/Controls/TextBox.cs" @'
        float CurrentTextXOffset = 0;
'@ @'
        public override void Dispose()
        {
            try { base.Dispose(); }
            finally
            {
                TypeWriter?.Dispose();
                TypeWriter = null;
            }
        }

        float CurrentTextXOffset = 0;
'@

Apply-ExactOrbisGlPatch "OrbisGL/Controls/Label.cs" @'
        public Label(string Text, FontFaceHandler Font) : this(Font)
        {
            Text2D.SetRichText(Text.Replace("<", "<<"));
        }

        public Label(string Text) : this(GL2D.Text2D.GetFont(null, 20, out _))
        {
            Text2D.SetRichText(Text.Replace("<", "<<"));
        }
'@ @'
        public Label(string Text, FontFaceHandler Font) : this(Font)
        {
            Text2D.SetRichText((Text ?? string.Empty).Replace("<", "<<"));
        }

        public Label(string Text) : this(GL2D.Text2D.GetFont(null, 20, out _))
        {
            Text2D.SetRichText((Text ?? string.Empty).Replace("<", "<<"));
        }
'@

Apply-ExactOrbisGlPatch "OrbisGL/Controls/Label.cs" @'
            set {
                if (Text2D.Text == value)
                    return;

                var NewText = value;

                if (!RichText)
                    NewText = NewText.Replace("<", "<<");
'@ @'
            set {
                value = value ?? string.Empty;
                if (Text2D.Text == value)
                    return;

                var NewText = value;

                if (!RichText)
                    NewText = NewText.Replace("<", "<<");
'@

Apply-ExactOrbisGlPatch "OrbisGL/Controls/VerticalScrollBar.cs" @'
            float VisibleProportion = Size.Y / TotalHeight;
            float BarSize = Math.Max(Size.Y * VisibleProportion, 10) - (BarMargin*2);

            SlimBar.Height = FatBarForeground.Height = (int)BarSize;
'@ @'
            float VisibleProportion = Size.Y / TotalHeight;
            float BarSize = Math.Max(1, Math.Max(Size.Y * VisibleProportion, 10) - (BarMargin * 2));

            SlimBar.Height = FatBarForeground.Height = (int)BarSize;
'@

Apply-ExactOrbisGlPatch "OrbisGL/Controls/VerticalScrollBar.cs" @'
        public void SetScrollByScrollValue(float Value)
        {
            Value = Math.Min(MaxScroll, Value);
            Value = Math.Max(0, Value);

            CurrentScroll = Value;

            var BarOffset = Value / MaxScroll;
            var BarY = (BarOffset * BarMaxY) + BarMargin;

            SlimBar.Position = new Vector2(SlimBar.Position.X, BarY);
            FatBarForeground.Position = new Vector2(FatBarForeground.Position.X, BarY);
        }

        private void SetScrollByBarY(float Value)
        {
            Value = Math.Min(Value, BarMaxY);
            Value = Math.Max(Value, 0);
'@ @'
        public void SetScrollByScrollValue(float Value)
        {
            if (MaxScroll <= 0)
            {
                CurrentScroll = 0;
                SlimBar.Position = new Vector2(SlimBar.Position.X, BarMargin);
                FatBarForeground.Position = new Vector2(FatBarForeground.Position.X, BarMargin);
                return;
            }

            Value = Math.Min(MaxScroll, Value);
            Value = Math.Max(0, Value);
            CurrentScroll = Value;

            if (BarMaxY <= 0)
            {
                SlimBar.Position = new Vector2(SlimBar.Position.X, BarMargin);
                FatBarForeground.Position = new Vector2(FatBarForeground.Position.X, BarMargin);
                return;
            }

            var BarOffset = Value / MaxScroll;
            var BarY = (BarOffset * BarMaxY) + BarMargin;

            SlimBar.Position = new Vector2(SlimBar.Position.X, BarY);
            FatBarForeground.Position = new Vector2(FatBarForeground.Position.X, BarY);
        }

        private void SetScrollByBarY(float Value)
        {
            if (MaxScroll <= 0 || BarMaxY <= 0)
            {
                SetScrollByScrollValue(0);
                return;
            }

            Value = Math.Min(Value, BarMaxY);
            Value = Math.Max(Value, 0);
'@

Apply-ExactOrbisGlPatch "OrbisGL/Input/IKeyboard.cs" @'
    public interface IKeyboard
    {
        event KeyboardEventDelegate OnKeyDown;
'@ @'
    public interface IKeyboard : System.IDisposable
    {
        event KeyboardEventDelegate OnKeyDown;
'@

Apply-ExactOrbisGlPatch "OrbisGL/Input/OrbisKeyboard.cs" @'
        private IntPtr pKeyboardEventHandler;
        private OrbisKeyboardEventHandler KeyboardEventHandler;
'@ @'
        private IntPtr pKeyboardEventHandler;
        private IntPtr KeyboardEventArgument = IntPtr.Zero;
        private int InitializedUserId = -1;
        private OrbisKeyboardEventHandler KeyboardEventHandler;
'@

Apply-ExactOrbisGlPatch "OrbisGL/Input/OrbisKeyboard.cs" @'
            return Initialized = true;
'@ @'
            if (KeyboardLayout == null)
                KeyboardLayout = Layouts[0];

            return Initialized = true;
'@

Apply-ExactOrbisGlPatch "OrbisGL/Input/OrbisKeyboard.cs" @'
            KeyboardEventHandler = KeyboardEvent;

            var PtrArg = Marshal.AllocHGlobal(4);
            Marshal.Copy(new byte[4], 0, PtrArg, 4);
            
            OrbisKeyboardParam Param = new OrbisKeyboardParam
            {
                arg = PtrArg,
                handler = pKeyboardEventHandler = Marshal.GetFunctionPointerForDelegate(KeyboardEventHandler)
            };


            if (sceImeKeyboardOpen(UserID, &Param) != Constants.ORBIS_OK)
                return false;
'@ @'
            KeyboardEventHandler = KeyboardEvent;

            KeyboardEventArgument = Marshal.AllocHGlobal(4);
            Marshal.Copy(new byte[4], 0, KeyboardEventArgument, 4);

            OrbisKeyboardParam Param = new OrbisKeyboardParam
            {
                arg = KeyboardEventArgument,
                handler = pKeyboardEventHandler = Marshal.GetFunctionPointerForDelegate(KeyboardEventHandler)
            };

            int openResult;
            try
            {
                openResult = sceImeKeyboardOpen(UserID, &Param);
            }
            catch
            {
                Marshal.FreeHGlobal(KeyboardEventArgument);
                KeyboardEventArgument = IntPtr.Zero;
                pKeyboardEventHandler = IntPtr.Zero;
                KeyboardEventHandler = null;
                throw;
            }

            if (openResult != Constants.ORBIS_OK)
            {
                Marshal.FreeHGlobal(KeyboardEventArgument);
                KeyboardEventArgument = IntPtr.Zero;
                pKeyboardEventHandler = IntPtr.Zero;
                KeyboardEventHandler = null;
                return false;
            }

            InitializedUserId = UserID;
'@

Apply-ExactOrbisGlPatch "OrbisGL/Input/OrbisKeyboard.cs" @'
        public void RefreshData()
        {
            sceImeUpdate(pKeyboardEventHandler);
        }
'@ @'
        public void RefreshData()
        {
            if (Initialized && pKeyboardEventHandler != IntPtr.Zero)
                sceImeUpdate(pKeyboardEventHandler);
        }

        public void Dispose()
        {
            try
            {
                if (Initialized)
                    sceImeKeyboardClose(InitializedUserId);
            }
            finally
            {
                Initialized = false;
                if (KeyboardEventArgument != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(KeyboardEventArgument);
                    KeyboardEventArgument = IntPtr.Zero;
                }

                InitializedUserId = -1;
                pKeyboardEventHandler = IntPtr.Zero;
                KeyboardEventHandler = null;
                Application.PhysicalKeyboardAvailable = false;
            }
        }
'@

Apply-ExactOrbisGlPatch "OrbisGL/Input/OrbisMouse.cs" @'
using OrbisGL.GL2D;
using System.Numerics;
'@ @'
using System;
using OrbisGL.GL2D;
using System.Numerics;
'@

Apply-ExactOrbisGlPatch "OrbisGL/Input/OrbisMouse.cs" @'
        int MouseHandle = 0;
        int CurrentUserID = 0;
        
        MouseButtons CurrentButtons = 0;
        OrbisMouseData* CurrentData = null;
        const int bulkMouseData = 8;
'@ @'
        int MouseHandle = 0;
        int CurrentUserID = 0;
        bool Initialized;
        IntPtr CurrentDataBuffer = IntPtr.Zero;

        MouseButtons CurrentButtons = 0;
        OrbisMouseData* CurrentData = null;
        const int bulkMouseData = 8;
'@

Apply-ExactOrbisGlPatch "OrbisGL/Input/OrbisMouse.cs" @'
        public bool Initialize(int UserID = Constants.ORBIS_USER_SERVICE_USER_ID_ALL_USERS)
        {
            CurrentUserID = UserID;
            
            if (sceMouseInit() != Constants.ORBIS_OK)
                return false;

            var OpenParam = new OrbisMouseOpenParam();
            OpenParam.behaviorFlag = 0; //Constants.ORBIS_MOUSE_OPEN_PARAM_MERGED;

            MouseHandle = sceMouseOpen(CurrentUserID, Constants.ORBIS_MOUSE_PORT_TYPE_STANDARD, 0, OpenParam);

            CurrentX = Coordinates2D.Width / 2;
            CurrentY = Coordinates2D.Height / 2;

            var MouseData = new OrbisMouseData();
            var pMouseData = Marshal.AllocHGlobal(sizeof(OrbisMouseData) * bulkMouseData);
            CurrentData = (OrbisMouseData*)pMouseData.ToPointer();
            for (int i = 0; i < bulkMouseData; i++)
            {
                CurrentData[i] = MouseData;
            }
            
            return true;
        }

        public void Dispose()
        {
            sceMouseClose();
        }
'@ @'
        public bool Initialize(int UserID = Constants.ORBIS_USER_SERVICE_USER_ID_ALL_USERS)
        {
            if (Initialized)
                return true;

            CurrentUserID = UserID;
            if (sceMouseInit() != Constants.ORBIS_OK)
                return false;

            var OpenParam = new OrbisMouseOpenParam();
            OpenParam.behaviorFlag = 0; //Constants.ORBIS_MOUSE_OPEN_PARAM_MERGED;
            MouseHandle = sceMouseOpen(CurrentUserID, Constants.ORBIS_MOUSE_PORT_TYPE_STANDARD, 0, OpenParam);
            if (MouseHandle < 0)
            {
                sceMouseClose();
                MouseHandle = 0;
                return false;
            }

            try
            {
                CurrentX = Coordinates2D.Width / 2;
                CurrentY = Coordinates2D.Height / 2;
                var MouseData = new OrbisMouseData();
                CurrentDataBuffer = Marshal.AllocHGlobal(sizeof(OrbisMouseData) * bulkMouseData);
                CurrentData = (OrbisMouseData*)CurrentDataBuffer.ToPointer();
                for (int i = 0; i < bulkMouseData; i++)
                    CurrentData[i] = MouseData;

                Initialized = true;
                return true;
            }
            catch
            {
                sceMouseClose();
                MouseHandle = 0;
                CurrentData = null;
                if (CurrentDataBuffer != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(CurrentDataBuffer);
                    CurrentDataBuffer = IntPtr.Zero;
                }
                throw;
            }
        }

        public void Dispose()
        {
            try
            {
                if (Initialized)
                    sceMouseClose();
            }
            finally
            {
                Initialized = false;
                MouseHandle = 0;
                CurrentData = null;
                CurrentButtons = 0;
                if (CurrentDataBuffer != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(CurrentDataBuffer);
                    CurrentDataBuffer = IntPtr.Zero;
                }
            }
        }
'@

Apply-ExactOrbisGlPatch "OrbisGL/Input/OSKTypewriter.cs" @'
        ~OSKTypewriter()
        {
            Dispose();
        }
'@ @'
        ~OSKTypewriter()
        {
            // Finalizers must never allow a native dialog failure to terminate
            // the managed process.
            try { Dispose(); }
            catch { }
        }
'@

Apply-ExactOrbisGlPatch "OrbisGL/Input/OSKTypewriter.cs" @'
            IntPtr pStructBuff = Marshal.AllocHGlobal(96);
'@ @'
            IntPtr pStructBuff = Marshal.AllocHGlobal(96);
            int rst;
            try
            {
'@

Apply-ExactOrbisGlPatch "OrbisGL/Input/OSKTypewriter.cs" @'
            Marshal.FreeHGlobal(pStructBuff);
'@ @'
            }
            finally
            {
                Marshal.FreeHGlobal(pStructBuff);
            }
'@

Apply-ExactOrbisGlPatch "OrbisGL/Input/OSKTypewriter.cs" @'
            int rst = sceImeDialogInit(pParam, null);
'@ @'
            rst = sceImeDialogInit(pParam, null);
'@

Apply-ExactOrbisGlPatch "OrbisGL/Input/OSKTypewriter.cs" @'
        public void Dispose()
        {
            if (IMEOpen)
            {
                sceImeDialogAbort();
                sceImeDialogTerm();
            }

            if (Buffer == IntPtr.Zero)
                return;

            Marshal.FreeHGlobal(Buffer);
            Buffer = IntPtr.Zero;
        }
'@ @'
        public void Dispose()
        {
            try
            {
                if (IMEOpen)
                {
                    try { sceImeDialogAbort(); }
                    catch { }
                    IMEOpen = false;
                    try { sceImeDialogTerm(); }
                    catch { }
                }
            }
            finally
            {
                if (Buffer != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(Buffer);
                    Buffer = IntPtr.Zero;
                }
            }
        }
'@

Apply-ExactOrbisGlPatch "OrbisGL/Input/OSKTypewriter.cs" @'
        public void Exit() {
            if (!IMEOpen)
                return;

            sceImeDialogAbort();
            IMEOpen = false;
        }
'@ @'
        public void Exit()
        {
            if (!IMEOpen)
                return;

            try { sceImeDialogAbort(); }
            catch { }
            IMEOpen = false;
            try { sceImeDialogTerm(); }
            catch { }
        }
'@

Apply-ExactOrbisGlPatch "OrbisGL/Input/OSKTypewriter.cs" @'
            if (sceImeDialogGetResult(pResult) != Constants.ORBIS_OK)
                return;
'@ @'
            if (sceImeDialogGetResult(pResult) != Constants.ORBIS_OK)
            {
                try { sceImeDialogTerm(); }
                finally { Marshal.FreeHGlobal(pResultBuff); }
                return;
            }
'@

Apply-ExactOrbisGlPatch "OrbisGL/Input/OSKTypewriter.cs" @'
            sceImeDialogTerm();
'@ @'
            try { sceImeDialogTerm(); }
            catch
            {
                Marshal.FreeHGlobal(pResultBuff);
                throw;
            }
'@

# Release all input devices and render objects when the OrbisGL application is disposed.
Apply-ExactOrbisGlPatch "OrbisGL/GL/Application.cs" @'
        private Control[] ControllersSnaptshot => Controllers.ToArray();

        private bool Initialized;


        #if ORBIS
'@ @'
        private Control[] ControllersSnaptshot => Controllers.ToArray();

        private bool Initialized;
        private bool _Disposed;


        #if ORBIS
'@

Apply-ExactOrbisGlPatch "OrbisGL/GL/Application.cs" @'
            KeyboardEnabled = true;

            KeyboardDriver.Initialize(UserID);

            KeyboardDriver.OnKeyDown += (sender, args) =>
'@ @'
            if (KeyboardDriver == null || !KeyboardDriver.Initialize(UserID))
                return;

            KeyboardEnabled = true;

            KeyboardDriver.OnKeyDown += (sender, args) =>
'@

Apply-ExactOrbisGlPatch "OrbisGL/GL/Application.cs" @'
                if (InitializedMouse != MouseDriver)
                {
                    EnableMouse();
                }

                MouseDriver.RefreshData(Tick);
'@ @'
                if (InitializedMouse != MouseDriver)
                    EnableMouse();

                if (InitializedMouse != MouseDriver)
                {
                    KeyboardDriver?.RefreshData();
                    Gamepad?.RefreshData();
                    return;
                }

                MouseDriver.RefreshData(Tick);
'@

Apply-ExactOrbisGlPatch "OrbisGL/GL/Application.cs" @'
            InitializedMouse = MouseDriver;
            MouseDriver.Initialize(UserID);
            
            Control.Cursor.RefreshVertex();
'@ @'
            if (!MouseDriver.Initialize(UserID))
            {
                InitializedMouse = null;
                return;
            }

            InitializedMouse = MouseDriver;
            Control.Cursor.RefreshVertex();
'@

Apply-ExactOrbisGlPatch "OrbisGL/GL/Application.cs" @'
        public void Dispose()
        {
            foreach (var Object in Objects)
            {
                Object.Dispose();
            }
            
            GLDisplay?.Dispose();
        }
'@ @'
        public void Dispose()
        {
            if (_Disposed)
                return;
            _Disposed = true;

            try { KeyboardDriver?.Dispose(); }
            catch { }
            KeyboardDriver = null;
            KeyboardEnabled = false;

            try { Gamepad?.Dispose(); }
            catch { }
            Gamepad = null;

            try { MouseDriver?.Dispose(); }
            catch { }
            MouseDriver = null;
            InitializedMouse = null;

            foreach (var Object in Objects.ToArray())
            {
                try { Object.Dispose(); }
                catch { }
                Control controller = Object as Control;
                if (controller != null)
                    controller._Application = null;
            }
            _Objects.Clear();

            try { GLDisplay?.Dispose(); }
            catch { }
            if (Control.Cursor != null)
            {
                try { Control.Cursor.Dispose(); }
                catch { }
                Control.Cursor = null;
            }
            Control.LastCursorControl = null;
            Control.MouseInteracted = false;
            Control.CurrentCursorPosition = Vector2.Zero;

            GLDisplay = null;

            if (Default == this)
                Default = null;
        }
'@


# Keep the panel's own scrollbar subscription count stable across child rebuilds.
Apply-ExactOrbisGlPatch "OrbisGL/Controls/Panel.cs" @'
        public override void RemoveChildren(bool Dispose)
        {
            foreach (var Child in Childs)
            {
                Child.OnControlMoved -= Child_OnControlMoved;
                Child.OnControlResized -= Child_OnControlResized;
            }

            PositionMap.Clear();

            if (ScrollBar != null)
                RemoveChild(ScrollBar);

            base.RemoveChildren(Dispose);

            if (ScrollBar != null)
                AddChild(ScrollBar);
        }
'@ @'
        public override void RemoveChildren(bool Dispose)
        {
            // Remove the internal scrollbar while its PositionMap entry still
            // exists, so its move/resize subscriptions are detached exactly once.
            if (ScrollBar != null)
                RemoveChild(ScrollBar);

            foreach (var Child in Childs)
            {
                Child.OnControlMoved -= Child_OnControlMoved;
                Child.OnControlResized -= Child_OnControlResized;
            }

            PositionMap.Clear();
            base.RemoveChildren(Dispose);

            if (ScrollBar != null)
                AddChild(ScrollBar);
        }
'@

# Reuse the global cursor if a physical mouse is absent or fails to initialize.
Apply-ExactOrbisGlPatch "OrbisGL/GL/Application.cs" @'
            Control.Cursor = new Cursor()
            {
                ContourWidth = Coordinates2D.Height / 720f,
                Height = (int)((Coordinates2D.Height / 720f) * 19),
                Visible = false
            };
'@ @'
            if (Control.Cursor == null)
            {
                Control.Cursor = new Cursor()
                {
                    ContourWidth = Coordinates2D.Height / 720f,
                    Height = (int)((Coordinates2D.Height / 720f) * 19),
                    Visible = false
                };
            }
'@



# Keep the PS4 mouse cursor inside the last addressable pixel on each axis.
Apply-ExactOrbisGlPatch "OrbisGL/Input/OrbisMouse.cs" @'
                if (CurrentX >= Coordinates2D.Width)
                    CurrentX = Coordinates2D.Width;

                if (CurrentY >= Coordinates2D.Height)
                    CurrentY = Coordinates2D.Height;
'@ @'
                if (CurrentX >= Coordinates2D.Width)
                    CurrentX = Math.Max(0, Coordinates2D.Width - 1);

                if (CurrentY >= Coordinates2D.Height)
                    CurrentY = Math.Max(0, Coordinates2D.Height - 1);
'@

# Initialize fixed-size native arrays explicitly before P/Invoke marshaling.
Apply-ExactOrbisGlPatch "OrbisGL/Input/OrbisMouse.cs" @'
            var OpenParam = new OrbisMouseOpenParam();
            OpenParam.behaviorFlag = 0; //Constants.ORBIS_MOUSE_OPEN_PARAM_MERGED;
'@ @'
            var OpenParam = new OrbisMouseOpenParam();
            OpenParam.behaviorFlag = 0; //Constants.ORBIS_MOUSE_OPEN_PARAM_MERGED;
            OpenParam.reserve = new byte[7];
'@

Apply-ExactOrbisGlPatch "OrbisGL/Input/Dualshock/Gamepad.cs" @'
            if (!Initialized)
            {
                scePadInit();
                Initialized = true;
            }

            Handler = scePadOpen(UserID, OrbisPadPortType.Standard, 0, new OrbisPadOpenParam());
'@ @'
            if (!Initialized)
            {
                int initializeResult = scePadInit();
                if (initializeResult != Constants.ORBIS_OK)
                    throw new InvalidOperationException(
                        "Failed to initialize the gamepad subsystem (code " + initializeResult + ").");
                Initialized = true;
            }

            Handler = scePadOpen(UserID, OrbisPadPortType.Standard, 0,
                new OrbisPadOpenParam { reserve = new byte[8] });
'@

# Do not leave a previously pressed button/stick/touch active after a pad-read
# failure. Publish a neutral sample so listeners can deliver release events.
Apply-ExactOrbisGlPatch "OrbisGL/Input/Dualshock/Gamepad.cs" @'
            if (scePadReadState(Handler, ref PadData) != Constants.ORBIS_OK)
                return;

            CurrentData = PadData;
'@ @'
            if (scePadReadState(Handler, ref PadData) != Constants.ORBIS_OK)
            {
                CurrentData = default(OrbisPadData);
                return;
            }

            CurrentData = PadData;
'@

# Allocate A and B independently when two new touch contacts arrive in one frame.
# Allocate a single free identity to each new contact, including two contacts
# that appear in the same hardware sample. Never map both contacts to Finger.A.
Apply-ExactOrbisGlPatch "OrbisGL/Input/Dualshock/GamepadListener.cs" @'
                Finger Current = FingerMap.TryGetValue(i, out var value) ? value : FreeFinger;
'@ @'
                Finger Current;
                if (FingerMap.TryGetValue(i, out var value))
                {
                    Current = value;
                }
                else if (FreeFinger.HasFlag(Finger.A))
                {
                    Current = Finger.A;
                    FreeFinger &= ~Finger.A;
                }
                else if (FreeFinger.HasFlag(Finger.B))
                {
                    Current = Finger.B;
                    FreeFinger &= ~Finger.B;
                }
                else
                {
                    continue;
                }
'@

Apply-ExactOrbisGlPatch "OrbisGL/Input/Dualshock/GamepadListener.cs" @'
                if (Current == Finger.Both)
                    Current = Finger.A;
'@ @'
                // Current is always assigned a single free finger identity.
'@

# Map touchpad X/Y using their distinct hardware dimensions and keep the
# emulated cursor on-screen rather than one pixel beyond the UI bounds.
Apply-ExactOrbisGlPatch "OrbisGL/Input/TouchpadMouse.cs" @'
using OrbisGL.Controls.Events;
'@ @'
using System;
using OrbisGL.Controls.Events;
'@

Apply-ExactOrbisGlPatch "OrbisGL/Input/TouchpadMouse.cs" @'
                TouchMax = new Vector2(Constants.MaxTouchX * value, Constants.MaxTouchX * value);
'@ @'
                TouchMax = new Vector2(Constants.MaxTouchX * value, Constants.MaxTouchY * value);
'@

Apply-ExactOrbisGlPatch "OrbisGL/Input/TouchpadMouse.cs" @'
        Vector2 ScreenSize = new Vector2(Width, Height);
'@ @'
        Vector2 ScreenSize = new Vector2(Math.Max(0, Width - 1), Math.Max(0, Height - 1));
'@



# Focus must never report success for a hidden/disabled control. A stale
# LastChildFocus should fall through to the remaining eligible children.
Apply-ExactOrbisGlPatch "OrbisGL/Controls/Control.cs" @'
            OnFocus(this, EventArgs.Empty);
            return true;
        }
'@ @'
            OnFocus(this, EventArgs.Empty);
            return Focused;
        }
'@

# When a focused control or one of its ancestors becomes hidden/disabled,
# move focus to an available sibling; clear stale focus if no target exists.
# Move focus away from controls hidden or disabled at runtime. Use the same
# clipping-safe eligibility test as Focus(), so scrollable controls remain eligible.
Apply-ExactOrbisGlPatch "OrbisGL/Controls/Control.Properties.cs" @'
        bool _Visible = true;
'@ @'
        private void MoveFocusToAvailableControl()
        {
            if (!Focused)
                return;

            Control target = Parent;
            while (target != null && !target.CanReceiveFocus())
                target = target.Parent;

            if (target != null && target.Focus())
                return;

            if (CurrentFocus != null && !CurrentFocus.CanReceiveFocus())
                CurrentFocus = null;
        }

        bool _Visible = true;
'@

Apply-ExactOrbisGlPatch "OrbisGL/Controls/Control.Properties.cs" @'
                _Visible = value;
                Invalidate();
'@ @'
                _Visible = value;
                Invalidate();
                if (!value)
                    MoveFocusToAvailableControl();
'@

Apply-ExactOrbisGlPatch "OrbisGL/Controls/Control.Properties.cs" @'
                _Enabled = value;
                Invalidate();
'@ @'
                _Enabled = value;
                Invalidate();
                if (!value)
                    MoveFocusToAvailableControl();
'@

# Switch a focused text box when a physical keyboard connects or disconnects.
# Preserve visible text, selection and caret; reset backend-specific composition.
Apply-ExactOrbisGlPatch "OrbisGL/Controls/TextBox.cs" @'
        public override void Draw(long Tick)
        {
            Caret.Visible = Focused && (Tick % Second > HalfSecond);
'@ @'
#if ORBIS
        private void EnsureTypeWriterMatchesAvailableInput()
        {
            if (!Focused || Application == null)
                return;

            bool physicalKeyboardAvailable = Application.PhysicalKeyboardAvailable;
            if ((physicalKeyboardAvailable && TypeWriter is KeyboardTypewriter) ||
                (!physicalKeyboardAvailable && TypeWriter is OSKTypewriter))
                return;

            string currentText = Text ?? string.Empty;
            int caret = Math.Max(0, Math.Min(SelectionStart, currentText.Length));
            int selection = Math.Max(0, Math.Min(SelectionLength, currentText.Length - caret));

            if (TypeWriter != null)
            {
                try { TypeWriter.Exit(); }
                finally
                {
                    TypeWriter.Dispose();
                    TypeWriter = null;
                }
            }

            TypeWriter = physicalKeyboardAvailable
                ? (ITypewriter)new KeyboardTypewriter()
                : new OSKTypewriter();
            TypeWriter.OnTextChanged += TypeWriter_OnTextChanged;
            TypeWriter.OnCaretMove += TypeWriter_OnCaretMove;
            TypeWriter.CurrentText = currentText;
            TypeWriter.CurrentAccumulator = string.Empty;
            TypeWriter.SelectionLength = selection;
            TypeWriter.CaretPosition = caret;

            if (physicalKeyboardAvailable)
                TypeWriter.Enter(AbsoluteRectangle);
        }
#endif

        public override void Draw(long Tick)
        {
#if ORBIS
            EnsureTypeWriterMatchesAvailableInput();
#endif
            Caret.Visible = Focused && (Tick % Second > HalfSecond);
'@

Apply-ExactOrbisGlPatch "OrbisGL/Controls/TextBox.cs" @'
            if (!Application.PhysicalKeyboardAvailable && TypeWriter == null)
'@ @'
            if (!Application.PhysicalKeyboardAvailable && !(TypeWriter is OSKTypewriter))
'@

Apply-ExactOrbisGlPatch "OrbisGL/Controls/TextBox.cs" @'
        protected override void OnLostFocus(object Sender, EventArgs Args)
        {
            TypeWriter?.Exit();
            base.OnLostFocus(Sender, Args);
        }
'@ @'
        protected override void OnLostFocus(object Sender, EventArgs Args)
        {
            try { TypeWriter?.Exit(); }
            finally
            {
                try { TypeWriter?.Dispose(); }
                finally
                {
                    TypeWriter = null;
                    base.OnLostFocus(Sender, Args);
                }
            }
        }
'@


# BufferedAmount is the authoritative full/empty discriminator. Pointer equality
# can mean either empty or completely full after a capacity-sized write.
Apply-ExactOrbisGlPatch "OrbisGL/RingBuffer.cs" @'
            if (ReadOffset == WriteOffset && ReadLoop >= WriteLoop)
                return 0;
'@ @'
            if (BufferedAmount <= 0)
                return 0;
'@

# Ignore impossible touch counts rather than indexing past the two-element SDK array.
Apply-ExactOrbisGlPatch "OrbisGL/Input/Dualshock/GamepadListener.cs" @'
            int TotalFingers = Dualshock.CurrentData.Touch.Fingers;
'@ @'
            int TotalFingers = Math.Max(0, Math.Min(
                (int)Dualshock.CurrentData.Touch.Fingers,
                (int)Constants.ORBIS_PAD_MAX_TOUCH_NUM));
'@

# A failed physical mouse read invalidates the button sample. A zero-event read
# is normal and must retain the current button state.
Apply-ExactOrbisGlPatch "OrbisGL/Input/OrbisMouse.cs" @'
            int Count = sceMouseRead(MouseHandle, CurrentData, bulkMouseData);
'@ @'
            int Count = sceMouseRead(MouseHandle, CurrentData, bulkMouseData);
            if (Count < Constants.ORBIS_OK)
                CurrentButtons = 0;
'@

# Track multi-touch gestures explicitly so the last finger lifted from a
# two-finger gesture cannot be misinterpreted as a one-finger click.
Apply-ExactOrbisGlPatch "OrbisGL/Input/TouchpadMouse.cs" @'
        int FingerCount;
'@ @'
        int FingerCount;
        bool MultiTouchGesture;
'@

Apply-ExactOrbisGlPatch "OrbisGL/Input/TouchpadMouse.cs" @'
                RightPressed = true;
                FingerCount = 0;
'@ @'
                RightPressed = true;
                FingerCount = 0;
                MultiTouchGesture = false;
                LeftState = 0;
'@

Apply-ExactOrbisGlPatch "OrbisGL/Input/TouchpadMouse.cs" @'
                RightPressed = false;
                FingerCount = 0;
'@ @'
                RightPressed = false;
                FingerCount = 0;
                MultiTouchGesture = false;
                LeftState = 0;
'@

Apply-ExactOrbisGlPatch "OrbisGL/Input/TouchpadMouse.cs" @'
            if (FingerCount == 0)
            {
                FingerInitialPos = Args.Position;
'@ @'
            if (FingerCount > 0)
            {
                MultiTouchGesture = true;
                LeftState = 0;
            }

            if (FingerCount == 0)
            {
                MultiTouchGesture = false;
                FingerInitialPos = Args.Position;
'@

Apply-ExactOrbisGlPatch "OrbisGL/Input/TouchpadMouse.cs" @'
            if (FingerCount == 1)
'@ @'
            if (FingerCount == 1 && !MultiTouchGesture)
'@

Apply-ExactOrbisGlPatch "OrbisGL/Input/TouchpadMouse.cs" @'
            if (FingerCount < 0)
                FingerCount = 0;
'@ @'
            if (FingerCount < 0)
                FingerCount = 0;
            if (FingerCount == 0)
                MultiTouchGesture = false;
'@


# Normalize null text and never truncate between UTF-16 surrogate halves.
# Avoid writes through a freed native buffer if a stale typewriter reference remains.
Apply-ExactOrbisGlPatch "OrbisGL/Input/OSKTypewriter.cs" @'
                _CurrentText = value;
'@ @'
                _CurrentText = value ?? string.Empty;
'@

Apply-ExactOrbisGlPatch "OrbisGL/Input/OSKTypewriter.cs" @'
                if (CurrentText.Length > Constants.ORBIS_IME_MAX_TEXT_LENGTH)
                    _CurrentText = CurrentText.Substring(0, Constants.ORBIS_IME_MAX_TEXT_LENGTH);

                byte[] Data = Encoding.Unicode.GetBytes(_CurrentText + "\x0");
                Marshal.Copy(Data, 0, Buffer, Data.Length);
'@ @'
                if (_CurrentText.Length > Constants.ORBIS_IME_MAX_TEXT_LENGTH)
                {
                    int length = Constants.ORBIS_IME_MAX_TEXT_LENGTH;
                    if (length > 0 && length < _CurrentText.Length &&
                        char.IsHighSurrogate(_CurrentText[length - 1]) &&
                        char.IsLowSurrogate(_CurrentText[length]))
                        length--;
                    _CurrentText = _CurrentText.Substring(0, length);
                }

                if (Buffer == IntPtr.Zero)
                    return;

                byte[] Data = Encoding.Unicode.GetBytes(_CurrentText + "\x0");
                Marshal.Copy(Data, 0, Buffer, Data.Length);
'@


# Keep audio output formats and buffer sizes in sync. This backend exposes
# stereo (2ch) and 8-channel PS4 formats; other channel counts were previously
# advertised as 8ch while reading a differently-sized block.
Apply-ExactOrbisGlPatch "OrbisGL/Audio/OrbisAudioOut.cs" @'
            if (SamplingRate != 48000)
                throw new ArgumentException("Playstation 4 accept only sampling rates at 48000hz");
'@ @'
            if (SamplingRate != 48000)
                throw new ArgumentException("Playstation 4 accept only sampling rates at 48000hz");

            if (Channels != 2 && Channels != (int)OrbisAudioOutChannel.MAX)
                throw new ArgumentOutOfRangeException(nameof(Channels),
                    "PS4 audio output supports stereo (2ch) or 8-channel PCM.");
'@

Apply-ExactOrbisGlPatch "OrbisGL/Audio/OrbisAudioOut.cs" @'
        private int handle;
'@ @'
        private int handle = int.MinValue;
        private readonly object VolumeSync = new object();
        private int LastAppliedVolume = -1;
'@

Apply-ExactOrbisGlPatch "OrbisGL/Audio/OrbisAudioOut.cs" @'
                handle = sceAudioOutOpen(ORBIS_USER_SERVICE_USER_ID_SYSTEM, ORBIS_AUDIO_OUT_PORT_TYPE_MAIN, 0, Grain, Sampling, Param);
'@ @'
                int openedHandle = sceAudioOutOpen(ORBIS_USER_SERVICE_USER_ID_SYSTEM, ORBIS_AUDIO_OUT_PORT_TYPE_MAIN, 0, Grain, Sampling, Param);
'@

Apply-ExactOrbisGlPatch "OrbisGL/Audio/OrbisAudioOut.cs" @'
                if (handle == Constants.ORBIS_AUDIO_OUT_ERROR_PORT_FULL)
'@ @'
                if (openedHandle == Constants.ORBIS_AUDIO_OUT_ERROR_PORT_FULL)
'@

Apply-ExactOrbisGlPatch "OrbisGL/Audio/OrbisAudioOut.cs" @'
                if (handle < 0)
                {
                    throw new Exception("Failed to Initialize the Audio Driver Instance");
                }

                SetVolume(LastVolume);

                int BlockSize = (int)(Grain * Channels * sizeof(short));
'@ @'
                if (openedHandle < 0)
                    throw new Exception("Failed to Initialize the Audio Driver Instance");

                lock (VolumeSync)
                {
                    handle = openedHandle;
                    LastAppliedVolume = -1;
                    ApplyVolumeLocked();
                }

                int bytesPerSample = FloatSample ? sizeof(float) : sizeof(short);
                int BlockSize = checked((int)(Grain * (uint)Channels * (uint)bytesPerSample));
'@

Apply-ExactOrbisGlPatch "OrbisGL/Audio/OrbisAudioOut.cs" @'
                var WavBufferA = new byte[Grain * (int)OrbisAudioOutChannel.MAX];
                var WavBufferB = new byte[Grain * (int)OrbisAudioOutChannel.MAX];

                var fWavBufferA = new byte[Grain * (int)OrbisAudioOutChannel.MAX];
                var fWavBufferB = new byte[Grain * (int)OrbisAudioOutChannel.MAX];
'@ @'
                int shortBufferBytes = checked((int)(Grain * (uint)OrbisAudioOutChannel.MAX * (uint)sizeof(short)));
                int floatBufferBytes = checked((int)(Grain * (uint)OrbisAudioOutChannel.MAX * (uint)sizeof(float)));
                var WavBufferA = new byte[shortBufferBytes];
                var WavBufferB = new byte[shortBufferBytes];

                var fWavBufferA = new byte[floatBufferBytes];
                var fWavBufferB = new byte[floatBufferBytes];
'@

Apply-ExactOrbisGlPatch "OrbisGL/Audio/OrbisAudioOut.cs" @'
            finally
            {
                sceAudioOutOutput(handle, null);
                sceAudioOutClose(handle);
                
                StopPlayer = false;
                SoundThread = null;
                ResetBuffer = false;
                handle = 0;

                IsRunnning = false;
            }
'@ @'
            finally
            {
                try
                {
                    lock (VolumeSync)
                    {
                        int closingHandle = handle;
                        handle = int.MinValue;
                        LastAppliedVolume = -1;
                        if (closingHandle >= 0)
                        {
                            try { sceAudioOutOutput(closingHandle, null); }
                            finally { sceAudioOutClose(closingHandle); }
                        }
                    }
                }
                finally
                {
                    StopPlayer = false;
                    SoundThread = null;
                    ResetBuffer = false;
                    IsRunnning = false;
                }
            }
'@

Apply-ExactOrbisGlPatch "OrbisGL/Audio/OrbisAudioOut.cs" @'
        private byte LastVolume = 80;
        public void SetVolume(byte Value)
        {
            Value = Math.Min(Value, (byte)100);

            if (LastVolume == Value)
                return;

            LastVolume = Value;

            int[] Volume = new int[(int)OrbisAudioOutChannel.MAX];

            for (int i = 0; i < Volume.Length; i++)
            {
                Volume[i] = (int)(ORBIS_AUDIO_VOLUME_0DB * (Value/100f));
            }

            sceAudioOutSetVolume(handle, ORBIS_AUDIO_VOLUME_FLAG_ALL, Volume);
        }
'@ @'
        private byte LastVolume = 80;

        private void ApplyVolumeLocked()
        {
            if (handle < 0 || LastAppliedVolume == LastVolume)
                return;

            int[] Volume = new int[(int)OrbisAudioOutChannel.MAX];
            for (int i = 0; i < Volume.Length; i++)
                Volume[i] = (int)(ORBIS_AUDIO_VOLUME_0DB * (LastVolume / 100f));

            if (sceAudioOutSetVolume(handle, ORBIS_AUDIO_VOLUME_FLAG_ALL, Volume) >= 0)
                LastAppliedVolume = LastVolume;
        }

        public void SetVolume(byte Value)
        {
            lock (VolumeSync)
            {
                LastVolume = Math.Min(Value, (byte)100);
                ApplyVolumeLocked();
            }
        }
'@

Apply-ExactOrbisGlPatch "OrbisGL/Audio/OrbisAudioOut.cs" @'
            SoundThread.Start(PCMBuffer);
'@ @'
            try
            {
                SoundThread.Start(PCMBuffer);
            }
            catch
            {
                SoundThread = null;
                StopPlayer = false;
                throw;
            }
'@

Apply-ExactOrbisGlPatch "OrbisGL/Audio/OrbisAudioOut.cs" @'
        public void Dispose()
        {
            StopPlayer = true;
            SetVolume(0);
        }
'@ @'
        public void Dispose()
        {
            StopPlayer = true;
            SetVolume(0);

            Thread worker = SoundThread;
            if (worker != null && worker != Thread.CurrentThread)
                worker.Join();
        }
'@


# Clear the full-stop latch on restart, wait for the prior worker to exit, and
# stop waiting forever if the replacement worker fails before audio startup.
Apply-ExactOrbisGlPatch "OrbisGL/Audio/BasePlayer.cs" @'
        public void Resume()
        {
            if (Driver == null)
                throw new Exception("Audio Output Driver Not Set");

            if (!Ready)
                return;

            if (FullStop)
            {
                FullStop = true;
                PlayerThread = null;
            }
            
            if (PlayerThread == null)
            {
                WaitFullStop();
                
                _ThreadStarted = false;
                PlayerThread = new Thread(PlayerEntrypoint);
                PlayerThread.Name = ThreadName;
                PlayerThread.Start();
            } 

            while (!_ThreadStarted && PlayerThread != null)
            {
                Kernel.sceKernelUsleep(1000);
            }
            
            Driver.Resume();
            Paused = false;
        }
'@ @'
        public void Resume()
        {
            if (Driver == null)
                throw new Exception("Audio Output Driver Not Set");

            if (!Ready)
                return;

            Thread previousThread = null;
            if (FullStop)
            {
                FullStop = false;
                previousThread = PlayerThread;
                PlayerThread = null;
            }

            if (PlayerThread == null)
            {
                WaitFullStop();
                if (previousThread != null && previousThread != Thread.CurrentThread)
                    previousThread.Join();

                _ThreadStarted = false;
                Thread newPlayerThread = new Thread(PlayerEntrypoint);
                newPlayerThread.Name = ThreadName;
                PlayerThread = newPlayerThread;
                try
                {
                    newPlayerThread.Start();
                }
                catch
                {
                    if (PlayerThread == newPlayerThread)
                        PlayerThread = null;
                    throw;
                }
            }

            Thread startingThread = PlayerThread;
            while (!_ThreadStarted && startingThread != null && startingThread.IsAlive)
                Kernel.sceKernelUsleep(1000);

            if (!_ThreadStarted)
            {
                if (startingThread != null && PlayerThread == startingThread)
                    PlayerThread = null;
                throw new InvalidOperationException(
                    "The audio player thread exited before the output driver became ready.");
            }

            Driver.Resume();
            Paused = false;
        }
'@


# Parse WAV as binary chunks: respect two-byte RIFF padding, reject truncated
# chunk payloads, and read the actual bits-per-sample field.
Apply-ExactOrbisGlPatch "OrbisGL/Audio/WavePlayer.cs" @'
            while (Stream.PeekChar() != -1)
'@ @'
            while (Stream.BaseStream.Position + 8 <= Stream.BaseStream.Length)
'@

Apply-ExactOrbisGlPatch "OrbisGL/Audio/WavePlayer.cs" @'
            long NextChunkPos = Stream.BaseStream.Position + Info.ChunkSize;
'@ @'
            if (Info.ChunkSize < 0)
                throw new InvalidDataException("WAV chunk has a negative size.");
            long NextChunkPos = Stream.BaseStream.Position + Info.ChunkSize + (Info.ChunkSize & 1);
            if (NextChunkPos > Stream.BaseStream.Length)
                throw new InvalidDataException("WAV chunk extends beyond the end of the file.");
'@

Apply-ExactOrbisGlPatch "OrbisGL/Audio/WavePlayer.cs" @'
                    Format.Data.WBlockAlign = Stream.ReadUInt16();
                    Format.Data.WSamplesPerBlock = Stream.ReadUInt16();

                    this.Format = Format.Data;
'@ @'
                    Format.Data.WBlockAlign = Stream.ReadUInt16();
                    Format.Data.WBitsPerSample = Stream.ReadUInt16();
                    if (Stream.BaseStream.Position + 2 <= NextChunkPos)
                        Format.Data.Wcbsize = Stream.ReadUInt16();

                    if (Format.Data.WFormatTag != 1 || Format.Data.WBitsPerSample != 16)
                        throw new NotSupportedException("Only 16-bit integer PCM WAV files are supported.");
                    if ((Format.Data.WChannels != 2 && Format.Data.WChannels != 8) ||
                        Format.Data.DSamplesPerSec != 48000 ||
                        Format.Data.WBlockAlign != Format.Data.WChannels * 2)
                        throw new NotSupportedException("WAV format must be 48 kHz stereo or 8-channel 16-bit PCM.");

                    this.Format = Format.Data;
'@

Apply-ExactOrbisGlPatch "OrbisGL/Audio/WavePlayer.cs" @'
                    Cue.Data.DwCuePoints = Stream.ReadInt32();

                    Cue.Data.Points = new CUEPOINT[Cue.Data.DwCuePoints];
'@ @'
                    if (Info.ChunkSize < 4)
                        throw new InvalidDataException("WAV cue chunk is shorter than its point-count field.");

                    Cue.Data.DwCuePoints = Stream.ReadInt32();
                    if (Cue.Data.DwCuePoints < 0 ||
                        Cue.Data.DwCuePoints > (Info.ChunkSize - 4) / 24)
                        throw new InvalidDataException("WAV cue-point count exceeds its chunk bounds.");

                    Cue.Data.Points = new CUEPOINT[Cue.Data.DwCuePoints];
'@

Apply-ExactOrbisGlPatch "OrbisGL/Audio/WavePlayer.cs" @'
                    while (Stream.BaseStream.Position < NextChunkPos)
                        List.Data.Subchunks.Add(ReadSubChunk());
'@ @'
                    while (Stream.BaseStream.Position + 8 <= NextChunkPos)
                        List.Data.Subchunks.Add(ReadSubChunk(NextChunkPos));
                    if (Stream.BaseStream.Position != NextChunkPos)
                        throw new InvalidDataException("WAV LIST chunk has an incomplete subchunk header.");
'@

Apply-ExactOrbisGlPatch "OrbisGL/Audio/WavePlayer.cs" @'
        private LISTSUBCHUNK ReadSubChunk()
        {
            CHUNKINFO<LISTSUBCHUNK> Info = ReadChunkInfo();
            var Size = Info.ChunkSize + (Info.ChunkSize % 1);
            long NextChunkPos = Stream.BaseStream.Position + Size;

            Info.Data.ListData = Stream.ReadBytes(Info.ChunkSize);

            Stream.BaseStream.Position = NextChunkPos;

            return Info.Data;
        }
'@ @'
        private LISTSUBCHUNK ReadSubChunk(long ContainerEnd)
        {
            CHUNKINFO<LISTSUBCHUNK> Info = ReadChunkInfo();
            if (Info.ChunkSize < 0)
                throw new InvalidDataException("WAV LIST subchunk has a negative size.");

            long NextChunkPos = Stream.BaseStream.Position + Info.ChunkSize + (Info.ChunkSize & 1);
            if (NextChunkPos > ContainerEnd || NextChunkPos > Stream.BaseStream.Length)
                throw new InvalidDataException("WAV LIST subchunk exceeds its container bounds.");

            Info.Data.ListData = Stream.ReadBytes(Info.ChunkSize);
            if (Info.Data.ListData.Length != Info.ChunkSize)
                throw new InvalidDataException("WAV LIST subchunk is truncated.");

            Stream.BaseStream.Position = NextChunkPos;
            return Info.Data;
        }
'@

Apply-ExactOrbisGlPatch "OrbisGL/Audio/WavePlayer.cs" @'
            // Align the targetBytePosition to the nearest block boundary
            targetBytePosition = (targetBytePosition / BlockSize) * BlockSize;
'@ @'
            // Align to one PCM sample frame, not the one-second streaming buffer.
            targetBytePosition = (targetBytePosition / Format.WBlockAlign) * Format.WBlockAlign;
'@

Apply-ExactOrbisGlPatch "OrbisGL/Audio/WavePlayer.cs" @'
            if (Header.ChunkID != "RIFF" || Header.Data.RiffType != "WAVE")
                throw new NotSupportedException("Invalid or Unsupported WAV file");
'@ @'
            if (Header.ChunkID != "RIFF" || Header.Data.RiffType != "WAVE" || Header.ChunkSize < 4)
                throw new NotSupportedException("Invalid or Unsupported WAV file");
'@


# Audio time advances by the bytes actually consumed, not by a full second
# for every read. A zero-byte read before the declared end must not spin forever.
Apply-ExactOrbisGlPatch "OrbisGL/Audio/BasePlayer.cs" @'
                        int Readed = Input.Read(DataBuffer, 0, DataBuffer.Length);
                        
                        while (Driver.IsRunnning && (Driver.ToBeFlushed || Buffer.CantWrite(Readed)))
'@ @'
                        long remainingBytes = EndPos - Input.Position;
                        if (remainingBytes <= 0)
                            break;

                        int requestedBytes = (int)Math.Min((long)DataBuffer.Length, remainingBytes);
                        int Readed = 0;
                        while (Readed < requestedBytes)
                        {
                            int justRead = Input.Read(DataBuffer, Readed, requestedBytes - Readed);
                            if (justRead <= 0)
                                break;
                            Readed += justRead;
                        }

                        if (Readed != requestedBytes)
                            break;

                        if (SamplesPerSec == 0 || BufferSize <= 0 || BufferSize % SamplesPerSec != 0)
                            break;

                        int bytesPerFrame = (int)(BufferSize / SamplesPerSec);
                        if (bytesPerFrame <= 0 || Readed % bytesPerFrame != 0)
                            break;

                        while (Driver.IsRunnning && (Driver.ToBeFlushed || Buffer.CantWrite(Readed)))
'@

Apply-ExactOrbisGlPatch "OrbisGL/Audio/BasePlayer.cs" @'
                        CurrentTime += TimeSpan.FromSeconds(1);
'@ @'
                        CurrentTime += TimeSpan.FromSeconds(Readed / (double)BufferSize);
'@


# Reject short fmt chunks before reading their fields, and require a complete
# data chunk made of whole PCM sample frames before playback starts.
Apply-ExactOrbisGlPatch "OrbisGL/Audio/WavePlayer.cs" @'
                case "fmt ":
                    var Format = new CHUNKINFO<FORMATCHUNK>();
'@ @'
                case "fmt ":
                    if (Info.ChunkSize < 16)
                        throw new InvalidDataException("WAV fmt chunk is shorter than the PCM format header.");
                    var Format = new CHUNKINFO<FORMATCHUNK>();
'@

Apply-ExactOrbisGlPatch "OrbisGL/Audio/WavePlayer.cs" @'
                        Format.Data.WBlockAlign != Format.Data.WChannels * 2)
'@ @'
                        Format.Data.WBlockAlign != Format.Data.WChannels * 2 ||
                        Format.Data.DAvgBytesPerSec != (uint)Format.Data.WBlockAlign * Format.Data.DSamplesPerSec)
'@

Apply-ExactOrbisGlPatch "OrbisGL/Audio/WavePlayer.cs" @'
            while (Stream.BaseStream.Position + 8 <= Stream.BaseStream.Length)
            {
                ReadChunk();
            }
        }

        private void ReadChunk()
'@ @'
            while (Stream.BaseStream.Position + 8 <= Stream.BaseStream.Length)
            {
                ReadChunk();
            }

            if (Format.WBlockAlign == 0 || DataOffset <= 0 || DataSize <= 0 ||
                DataSize % Format.WBlockAlign != 0)
                throw new InvalidDataException("WAV file is missing valid PCM format or frame-aligned audio data.");
        }

        private void ReadChunk()
'@


# All ring-buffer operations take both locks in the same order. Separate read
# and write locks allowed lost updates to BufferedAmount under concurrent audio
# production/consumption.
Apply-ExactOrbisGlPatch "OrbisGL/RingBuffer.cs" @'
        public override long Length => BufferedAmount;
'@ @'
        public override long Length
        {
            get
            {
                RSemaphore.Wait();
                WSemaphore.Wait();
                try { return BufferedAmount; }
                finally
                {
                    WSemaphore.Release();
                    RSemaphore.Release();
                }
            }
        }
'@

Apply-ExactOrbisGlPatch "OrbisGL/RingBuffer.cs" @'
        public RingBuffer(int Size) { 
            this.Size = Size;
            DataBuffer = new byte[Size];
        }
'@ @'
        public RingBuffer(int Size)
        {
            if (Size <= 0)
                throw new ArgumentOutOfRangeException(nameof(Size), "Ring-buffer size must be positive.");
            this.Size = Size;
            DataBuffer = new byte[Size];
        }
'@

Apply-ExactOrbisGlPatch "OrbisGL/RingBuffer.cs" @'
        public override void Flush()
        {
            RSemaphore.Wait();
            WSemaphore.Wait();
            BufferedAmount = 0;
            ReadOffset = 0;
            WriteOffset = 0;
            RSemaphore.Release();
            WSemaphore.Release();
        }
'@ @'
        public override void Flush()
        {
            RSemaphore.Wait();
            WSemaphore.Wait();
            try
            {
                if (DataBuffer == null)
                    return;

                BufferedAmount = 0;
                ReadOffset = 0;
                WriteOffset = 0;
                ReadLoop = 0;
                WriteLoop = 0;
            }
            finally
            {
                WSemaphore.Release();
                RSemaphore.Release();
            }
        }
'@

Apply-ExactOrbisGlPatch "OrbisGL/RingBuffer.cs" @'
        public override int Read(byte[] buffer, int offset, int count)
        {
            RSemaphore.Wait();

            try
            {
                return DoRead(buffer, offset, count);
            }
            finally { RSemaphore.Release(); }
        }
'@ @'
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (buffer == null)
                throw new ArgumentNullException(nameof(buffer));
            if (offset < 0 || count < 0 || offset > buffer.Length - count)
                throw new ArgumentOutOfRangeException();

            RSemaphore.Wait();
            WSemaphore.Wait();
            try
            {
                return DoRead(buffer, offset, count);
            }
            finally
            {
                WSemaphore.Release();
                RSemaphore.Release();
            }
        }
'@

Apply-ExactOrbisGlPatch "OrbisGL/RingBuffer.cs" @'
        public void Write(Span<byte> buffer, int inOffset, int count)
        {
            if (count > Size)
                throw new ArgumentOutOfRangeException("count");

            if (WriteOffset >= Size)
            {
                WriteOffset = 0;
                WriteLoop++;
            }

            while (CantWrite(count))
            {
                Thread.Sleep(100);
            }

            WSemaphore.Wait();

            try
            {
                DoWrite(buffer, inOffset, count);
            } finally { WSemaphore.Release(); }
        }
'@ @'
        public void Write(Span<byte> buffer, int inOffset, int count)
        {
            if (inOffset < 0 || count < 0 || inOffset > buffer.Length - count)
                throw new ArgumentOutOfRangeException();
            if (count > Size)
                throw new ArgumentOutOfRangeException(nameof(count));
            if (count == 0)
                return;

            while (true)
            {
                RSemaphore.Wait();
                WSemaphore.Wait();
                try
                {
                    if (DataBuffer == null)
                        throw new ObjectDisposedException(nameof(RingBuffer));

                    if (BufferedAmount + count <= Size)
                    {
                        if (WriteOffset >= Size)
                        {
                            WriteOffset = 0;
                            WriteLoop++;
                        }

                        DoWrite(buffer, inOffset, count);
                        return;
                    }
                }
                finally
                {
                    WSemaphore.Release();
                    RSemaphore.Release();
                }

                Thread.Sleep(10);
            }
        }
'@

Apply-ExactOrbisGlPatch "OrbisGL/RingBuffer.cs" @'
        public bool CantWrite(int count)
        {
            return BufferedAmount + count >= Size;
        }
'@ @'
        public bool CantWrite(int count)
        {
            if (count < 0 || count > Size)
                throw new ArgumentOutOfRangeException(nameof(count));

            RSemaphore.Wait();
            WSemaphore.Wait();
            try { return DataBuffer == null || BufferedAmount + count > Size; }
            finally
            {
                WSemaphore.Release();
                RSemaphore.Release();
            }
        }
'@

Apply-ExactOrbisGlPatch "OrbisGL/RingBuffer.cs" @'
        protected override void Dispose(bool disposing)
        {
            DataBuffer = null;
            base.Dispose(disposing);
        }
'@ @'
        protected override void Dispose(bool disposing)
        {
            RSemaphore.Wait();
            WSemaphore.Wait();
            try
            {
                DataBuffer = null;
                BufferedAmount = 0;
                ReadOffset = 0;
                WriteOffset = 0;
                ReadLoop = 0;
                WriteLoop = 0;
            }
            finally
            {
                WSemaphore.Release();
                RSemaphore.Release();
            }
            base.Dispose(disposing);
        }
'@


# Texture loading owns the LoadFile stream. Dispose the source exactly once,
# and free a partially-created GPU texture if image decoding/upload or atlas
# metadata parsing fails before ownership transfers to SpriteView.
Apply-ExactOrbisGlPatch "OrbisGL/GL2D/SpriteAtlas2D.cs" @'
            Texture SpriteTex = new Texture(true);

            MemoryStream Buffer = null;
'@ @'
            Texture SpriteTex = new Texture(true);
            bool TextureTransferred = false;

            MemoryStream Buffer = null;
'@

Apply-ExactOrbisGlPatch "OrbisGL/GL2D/SpriteAtlas2D.cs" @'
                    SpriteTex.SetDDS(Stream, EnableFiltering);
                    Stream.Dispose();
'@ @'
                    SpriteTex.SetDDS(Stream, EnableFiltering); // Source stream is disposed by the outer finally.
'@

Apply-ExactOrbisGlPatch "OrbisGL/GL2D/SpriteAtlas2D.cs" @'
                        Stream.CopyTo(Buffer);

                        Stream.Dispose();
'@ @'
                        Stream.CopyTo(Buffer); // Source stream is disposed by the outer finally.
'@

Apply-ExactOrbisGlPatch "OrbisGL/GL2D/SpriteAtlas2D.cs" @'
            }
            finally {
                Buffer?.Dispose();
            }

            LoadSprite(Document, SpriteTex);
'@ @'
                LoadSprite(Document, SpriteTex);
                TextureTransferred = true;
            }
            finally
            {
                try { Buffer?.Dispose(); }
                finally
                {
                    try
                    {
                        if (!ReferenceEquals(Buffer, Stream))
                            Stream.Dispose();
                    }
                    finally
                    {
                        if (!TextureTransferred)
                            SpriteTex.Dispose();
                    }
                }
            }
'@


# If a WAV is malformed, close the reader created by Open() and clear parser
# state so later operations cannot accidentally reuse offsets from an old file.
Apply-ExactOrbisGlPatch "OrbisGL/Audio/WavePlayer.cs" @'
        public override void Open(Stream File)
        {
            File.Position = 0;
            Stream = new BinaryReader(File);
            ParseHeader();
            base.Open(File);
        }
'@ @'
        public override void Open(Stream File)
        {
            if (File == null)
                throw new ArgumentNullException(nameof(File));
            if (!File.CanRead || !File.CanSeek)
                throw new NotSupportedException("WAV input must be a readable, seekable stream.");

            Stream = new BinaryReader(File);
            Header = default(WAVRIFFHEADER);
            Format = default(FORMATCHUNK);
            List = null;
            Cue = null;
            Fact = null;
            DataOffset = 0;
            DataSize = 0;

            try
            {
                File.Position = 0;
                ParseHeader();
                base.Open(File);
            }
            catch
            {
                try { Stream.Dispose(); }
                finally
                {
                    Stream = null;
                    Format = default(FORMATCHUNK);
                    DataOffset = 0;
                    DataSize = 0;
                }
                throw;
            }
        }
'@

Apply-ExactOrbisGlPatch "OrbisGL/Audio/WavePlayer.cs" @'
        public override void Dispose()
        {
            Stream?.Dispose();
            base.Dispose();
        }
'@ @'
        public override void Dispose()
        {
            try { base.Dispose(); }
            finally
            {
                if (Stream != null)
                {
                    Stream.Dispose();
                    Stream = null;
                }
            }
        }
'@


# Stop the decoding worker before disposing its WAV stream. Do not enqueue a
# final block after the output consumer has stopped, or the ring-buffer writer
# can wait forever for space that will never be freed.
Apply-ExactOrbisGlPatch "OrbisGL/Audio/BasePlayer.cs" @'
        public virtual void Dispose()
        {
            Close();
            Driver?.Dispose();
        }
'@ @'
        public virtual void Dispose()
        {
            Close();
            try
            {
                Driver?.Dispose();
            }
            finally
            {
                Thread worker = PlayerThread;
                if (worker != null && worker != Thread.CurrentThread)
                    worker.Join();
            }
        }
'@

Apply-ExactOrbisGlPatch "OrbisGL/Audio/BasePlayer.cs" @'
                        while (Driver.IsRunnning && (Driver.ToBeFlushed || Buffer.CantWrite(Readed)))
                        {
                            Thread.Sleep(10);
                        }
                        
                        Buffer.Write(DataBuffer, 0, Readed);
'@ @'
                        while (Driver.IsRunnning && (Driver.ToBeFlushed || Buffer.CantWrite(Readed)))
                        {
                            Thread.Sleep(10);
                        }

                        if (Stopped || !Driver.IsRunnning)
                            break;

                        Buffer.Write(DataBuffer, 0, Readed);
'@


# Respect the RIFF container's declared size. Appended bytes after the RIFF
# form must never be interpreted as WAVE chunks.
Apply-ExactOrbisGlPatch "OrbisGL/Audio/WavePlayer.cs" @'
        WAVRIFFHEADER Header;
'@ @'
        WAVRIFFHEADER Header;
        long RiffEndPosition;
'@

Apply-ExactOrbisGlPatch "OrbisGL/Audio/WavePlayer.cs" @'
            if (Header.ChunkID != "RIFF" || Header.Data.RiffType != "WAVE" || Header.ChunkSize < 4)
                throw new NotSupportedException("Invalid or Unsupported WAV file");
'@ @'
            if (Header.ChunkID != "RIFF" || Header.Data.RiffType != "WAVE" || Header.ChunkSize < 4)
                throw new NotSupportedException("Invalid or Unsupported WAV file");

            RiffEndPosition = checked(8L + Header.ChunkSize);
            if (RiffEndPosition < Stream.BaseStream.Position ||
                RiffEndPosition > Stream.BaseStream.Length)
                throw new InvalidDataException("RIFF container size exceeds the stream bounds.");
'@

Apply-ExactOrbisGlPatch "OrbisGL/Audio/WavePlayer.cs" @'
            while (Stream.BaseStream.Position + 8 <= Stream.BaseStream.Length)
            {
                ReadChunk();
            }
'@ @'
            while (Stream.BaseStream.Position + 8 <= RiffEndPosition)
            {
                ReadChunk();
            }

            if (Stream.BaseStream.Position != RiffEndPosition)
                throw new InvalidDataException("RIFF container ends with an incomplete chunk header.");
'@

Apply-ExactOrbisGlPatch "OrbisGL/Audio/WavePlayer.cs" @'
            if (NextChunkPos > Stream.BaseStream.Length)
                throw new InvalidDataException("WAV chunk extends beyond the end of the file.");
'@ @'
            if (NextChunkPos > RiffEndPosition || NextChunkPos > Stream.BaseStream.Length)
                throw new InvalidDataException("WAV chunk extends beyond its RIFF container or stream.");
'@


# Validate LIST and fact chunk payload sizes before reading their 4-byte fields.
Apply-ExactOrbisGlPatch "OrbisGL/Audio/WavePlayer.cs" @'
                case "LIST":
                    var List = new CHUNKINFO<LISTCHUNK>();
'@ @'
                case "LIST":
                    if (Info.ChunkSize < 4)
                        throw new InvalidDataException("WAV LIST chunk is shorter than its list type.");
                    var List = new CHUNKINFO<LISTCHUNK>();
'@

Apply-ExactOrbisGlPatch "OrbisGL/Audio/WavePlayer.cs" @'
                case "fact":
                    var Fact = new CHUNKINFO<FACTCHUNK>();
'@ @'
                case "fact":
                    if (Info.ChunkSize < 4)
                        throw new InvalidDataException("WAV fact chunk is shorter than its sample-count field.");
                    var Fact = new CHUNKINFO<FACTCHUNK>();
'@


# Make the disposed state observable through the Stream contract. A disposed
# ring buffer is neither readable nor writable; operations fail explicitly.
Apply-ExactOrbisGlPatch "OrbisGL/RingBuffer.cs" @'
        public override bool CanRead => true;
'@ @'
        public override bool CanRead => DataBuffer != null;
'@

Apply-ExactOrbisGlPatch "OrbisGL/RingBuffer.cs" @'
        public override bool CanWrite => true;
'@ @'
        public override bool CanWrite => DataBuffer != null;
'@

Apply-ExactOrbisGlPatch "OrbisGL/RingBuffer.cs" @'
                try { return BufferedAmount; }
'@ @'
                try
                {
                    if (DataBuffer == null)
                        throw new ObjectDisposedException(nameof(RingBuffer));
                    return BufferedAmount;
                }
'@

Apply-ExactOrbisGlPatch "OrbisGL/RingBuffer.cs" @'
                if (DataBuffer == null)
                    return;

                BufferedAmount = 0;
'@ @'
                if (DataBuffer == null)
                    throw new ObjectDisposedException(nameof(RingBuffer));

                BufferedAmount = 0;
'@

Apply-ExactOrbisGlPatch "OrbisGL/RingBuffer.cs" @'
            if (DataBuffer == null)
                return 0;

            if (ReadOffset >= Size)
'@ @'
            if (DataBuffer == null)
                throw new ObjectDisposedException(nameof(RingBuffer));

            if (ReadOffset >= Size)
'@

Apply-ExactOrbisGlPatch "OrbisGL/RingBuffer.cs" @'
        public override long Position { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }
'@ @'
        public override long Position
        {
            get { throw new NotSupportedException("RingBuffer does not support seeking."); }
            set { throw new NotSupportedException("RingBuffer does not support seeking."); }
        }
'@

Apply-ExactOrbisGlPatch "OrbisGL/RingBuffer.cs" @'
        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotImplementedException();
        }
'@ @'
        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException("RingBuffer does not support seeking.");
        }
'@

Apply-ExactOrbisGlPatch "OrbisGL/RingBuffer.cs" @'
        public override void SetLength(long value)
        {
            throw new NotImplementedException();
        }
'@ @'
        public override void SetLength(long value)
        {
            throw new NotSupportedException("RingBuffer does not support changing its length.");
        }
'@

# Bound the wait for the audio output driver to become ready. A live worker
# can otherwise wait forever in Player() when the output device never starts.
Apply-ExactOrbisGlPatch "OrbisGL/Audio/BasePlayer.cs" @'
            Thread startingThread = PlayerThread;
            while (!_ThreadStarted && startingThread != null && startingThread.IsAlive)
                Kernel.sceKernelUsleep(1000);

            if (!_ThreadStarted)
            {
                if (startingThread != null && PlayerThread == startingThread)
                    PlayerThread = null;
                throw new InvalidOperationException(
                    "The audio player thread exited before the output driver became ready.");
            }
'@ @'
            Thread startingThread = PlayerThread;
            DateTime startupDeadline = DateTime.UtcNow.AddSeconds(15);
            while (!_ThreadStarted && startingThread != null && startingThread.IsAlive &&
                DateTime.UtcNow < startupDeadline)
                Kernel.sceKernelUsleep(1000);

            if (!_ThreadStarted)
            {
                bool workerStillAlive = startingThread != null && startingThread.IsAlive;
                Close();
                try { Driver.Stop(); }
                catch { }

                if (startingThread != null && startingThread != Thread.CurrentThread)
                    startingThread.Join(2000);

                if (startingThread != null && !startingThread.IsAlive &&
                    PlayerThread == startingThread)
                    PlayerThread = null;

                if (workerStillAlive)
                    throw new TimeoutException(
                        "The audio output driver did not become ready within 15 seconds.");
                throw new InvalidOperationException(
                    "The audio player thread exited before the output driver became ready.");
            }
'@

Write-Host "Applied and verified pinned OrbisGL focus, scrolling, text, input and lifecycle patches."
