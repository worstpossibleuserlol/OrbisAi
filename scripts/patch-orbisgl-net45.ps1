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
            OnFocus(this, EventArgs.Empty);
            return true;
'@ @'
            OnFocus(this, EventArgs.Empty);
            return Focused;
'@

# Move focus away from controls hidden or disabled at runtime. The fallback uses
# CanReceiveFocus rather than Visible so partially clipped controls remain eligible.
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
# Preserve the text, selection, caret and unfinished combining sequence.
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
            string accumulator = TypeWriter == null ? string.Empty : TypeWriter.CurrentAccumulator;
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
            TypeWriter.CurrentAccumulator = accumulator;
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


# Ignore impossible touch counts rather than indexing past the two-element SDK array.
Apply-ExactOrbisGlPatch "OrbisGL/Input/Dualshock/GamepadListener.cs" @'
            int TotalFingers = Dualshock.CurrentData.Touch.Fingers;
'@ @'
            int TotalFingers = Math.Max(0, Math.Min(
                Dualshock.CurrentData.Touch.Fingers, Constants.ORBIS_PAD_MAX_TOUCH_NUM));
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

Write-Host "Applied and verified pinned OrbisGL focus, scrolling, text, input and lifecycle patches."
