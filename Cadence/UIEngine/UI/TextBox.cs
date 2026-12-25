using Engine.Text;
using Engine.Utilities;
using FontStashSharp;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using System.Text;
using UIEngine.Fonts;
using UIEngine.Rendering;
using UIEngine.UI.ColorPalettes;
using UIEngine.UI.Content;

namespace UIEngine.UI;

/// <summary>
/// An editable TextWindow with cursor-addressable editing (insert/delete at an arbitrary
/// caret position, not just the end), full selection support (click-to-position,
/// double/triple-click word/line select, Shift+click, Shift+arrow/Home/End/Ctrl+Home/End,
/// click-drag via UiInputController, Ctrl+A), Ctrl+word-deletion, key-repeat on held
/// Backspace/Delete/arrows, typing/Backspace/Delete replacing an active selection, and
/// Ctrl+C/Ctrl+X/Ctrl+V clipboard support (SystemClipboard, over SDL3 -- no
/// new dependency; always the characters alone, without formatting), Ctrl+Z undo and Ctrl+Y/Ctrl+Shift+Z redo (a run of typing or deleting is
/// one step), Page Up/Page Down (a page of lines, or the start and end of a single line), an
/// optional MaximumLength and an optional MaskCharacter. Enter submits
/// (TextSubmitted) and, if a sibling TextBox exists under the same parent, asks
/// UiInputController to hand focus to it. Shift+Enter inserts a newline at the caret
/// instead (replacing any active selection first), but only when Multiline -- a
/// single-line box treats Shift+Enter the same as a plain Enter.
/// </summary>
/// <remarks>
/// SetText can show formatted text, and editing keeps it: what is typed or pasted is never read as markup, and takes the
/// style of the character before it (none at the very start). Deleting shortens a style, and undo restores both text and
/// styles. A masked box ignores formatting. The caret and the ends of the selection are never inside a character
/// (TextCharacters), so an emoji made of several chars is moved over, selected and deleted as one.
/// </remarks>
public class TextBox(ElementServices services, CursorTextContent? cursorTextContent = null, ContextMenuController? contextMenuController = null) : TextWindow(services)
{
    /// <summary>Multiline boxes start tall enough for exactly this many lines and never shrink below it, regardless of how little text is in the box. See AutoSizeToContent.</summary>
    private const int MinimumVisibleLines = 2;

    /// <summary>Same delay-gated frame-counter idiom as PopupChrome.HoverTooltipDelayFrames/DebouncedTextFilter -- toggles CaretVisible every half-second while focused.</summary>
    private static readonly int CaretBlinkIntervalFrames = GameTiming.FramesForSeconds(0.5f);

    /// <summary>Roughly standard OS double-click timing -- a second click on (near) the same character within this window counts as a double-click; a third, a triple-click. See RegisterClickForMultiClick.</summary>
    private static readonly int MultiClickWindowFrames = GameTiming.FramesForSeconds(0.4f);

    /// <summary>How long a repeatable key (Backspace/Delete/Left/Right/Up/Down) must be held before it starts auto-repeating -- see ShouldFire.</summary>
    private static readonly int KeyRepeatInitialDelayFrames = GameTiming.FramesForSeconds(0.4f);

    /// <summary>How often a held repeatable key re-fires once past the initial delay -- see ShouldFire.</summary>
    private static readonly int KeyRepeatIntervalFrames = GameTiming.FramesForSeconds(0.05f);

    private static Color SelectionColor => WindowPalette.TextSelectionColor;

    private const int CaretWidth = 2;

    private bool _multiline;


    /// <summary>OriginalText index the caret currently sits at, 0..OriginalText.Length. See MoveCaretTo.</summary>
    private int _caretIndex;

    /// <summary>
    /// Single-line only: the OriginalText index of the first character currently drawn --
    /// advances/retreats in EnsureCaretVisible to keep the caret within the box's own width,
    /// the same "scroll to keep the caret visible" behavior every standard single-line text
    /// input has. Multiline doesn't need this -- word-wrap already keeps every line within the
    /// content width, and it scrolls vertically instead via the inherited CanUserScrollVertical.
    /// </summary>
    private int _visibleStartIndex;

    /// <summary>
    /// The horizontal pixel position Up/Down should aim for, preserved across consecutive
    /// vertical moves so stepping through shorter lines doesn't permanently snap the column back
    /// -- standard editor behavior. Null means "derive it fresh from the current caret position,"
    /// which every non-vertical caret move resets it to (see MoveCaretTo).
    /// </summary>
    private float? _desiredCaretPixelX;

    private int _caretBlinkFrames;
    private bool _caretVisible = true;

    /// <summary>
    /// The other end of the current selection, if any -- OriginalText index. The selection range
    /// is always [min(anchor, _caretIndex), max(anchor, _caretIndex)). Null means no selection.
    /// MoveCaretTo always clears this; any operation that wants to create or extend a selection
    /// (double/triple-click, Shift+click) re-sets it immediately after calling MoveCaretTo, so a
    /// plain caret move (typing, a bare arrow key, a plain click) always collapses whatever
    /// selection existed -- standard behavior in every text field.
    /// </summary>
    private int? _selectionAnchor;

    /// <summary>Per-key held-frame counters driving ShouldFire's repeat timing -- see its own doc comment.</summary>
    private readonly Dictionary<Keys, int> _heldFramesByRepeatableKey = new();

    private int _framesSinceLastClick = int.MaxValue;
    private int _consecutiveClickCount;
    private int _lastClickIndex = -1;

    /// <summary>How many steps Ctrl+Z can go back; the oldest is dropped past it.</summary>
    private const int MaximumUndoSteps = 100;

    /// <summary>The text, caret and selection one edit and its undo restore.</summary>
    private readonly record struct TextEditSnapshot(FormattedText Text, int CaretIndex, int? SelectionAnchor);

    /// <summary>What an edit was, so a run of typing or of deleting at one place undoes as one step.</summary>
    private enum TextEditKind : byte
    {
        None,
        Typing,
        Deleting,
        Other,
    }

    private readonly List<TextEditSnapshot> _undoSnapshots = [];
    private readonly List<TextEditSnapshot> _redoSnapshots = [];
    private TextEditSnapshot? _snapshotBeforeEdit;
    private TextEditKind _lastEditKind;
    private int _caretIndexAfterLastEdit = -1;

    /// <summary>Raised when Enter (or Shift+Enter on a non-multiline box) submits the current text.</summary>
    public event Action<string>? TextSubmitted;

    /// <summary>Raised whenever the characters change, typed or set from outside the box, with the new ones; a change of formatting alone isn't one.</summary>
    public event Action<string>? TextChanged;

    /// <summary>The OS clipboard, swappable in tests so they never read or replace the user's.</summary>
    internal Func<string?> ReadClipboard = static () => SystemClipboard.Instance.GetText();

    /// <summary>See ReadClipboard.</summary>
    internal Action<string> WriteClipboard = static text => SystemClipboard.Instance.SetText(text);

    /// <summary>See ReadClipboard.</summary>
    internal Func<bool> HasClipboardText = static () => SystemClipboard.Instance.HasText();

    /// <summary>Placeholder text shown whenever the box is both empty and unfocused (see DrawContent) -- null (the default) draws nothing, so every existing TextBox usage is unaffected.</summary>
    public FormattedText? GhostText { get; set; }

    /// <summary>The colour of ghost text with none of its own.</summary>
    public Color GhostTextColor { get; set; } = WindowPalette.GhostText;

    private readonly TextLayoutCache _ghostTextLayout = new();

    /// <summary>True to show text the user can select and copy but not change: typing, Backspace, Delete, Cut and Paste do nothing, and SetText still replaces it.</summary>
    public bool IsReadOnly { get; set; }

    /// <summary>The most characters typing and pasting may leave in the box, counting an emoji as one (TextCharacters); null for no limit. SetText is not limited.</summary>
    public int? MaximumLength { get; set; }

    /// <summary>
    /// The character every character of the text is shown as (a password); null shows the text itself. A masked box is
    /// one word to Ctrl+arrows and double-click, and never copies or cuts its text to the clipboard.
    /// </summary>
    public char? MaskCharacter
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            UpdateTextLayout();
        }
    }

    /// <summary>Whether Ctrl+Z has an edit to take back.</summary>
    public bool CanUndo => AcceptsEdits && _undoSnapshots.Count > 0;

    /// <summary>Whether Ctrl+Y has an undone edit to put back.</summary>
    public bool CanRedo => AcceptsEdits && _redoSnapshots.Count > 0;

    /// <summary>The text as drawn and measured: the box's own with its formatting, or when masked as many plain mask characters as it has chars, so every index lines up with OriginalText's.</summary>
    private FormattedText ShownText => MaskCharacter is { } mask
        ? _maskedText.Get((OriginalText.Length, mask), 0, static (key, _) => new string(key.Mask, key.Length))
        : FormattedText;

    /// <summary>ShownText's mask characters, kept until the length or the mask changes.</summary>
    private readonly KeyedCache<(int Length, char Mask), string> _maskedText = new();

    /// <summary>Whether typing, Backspace, Delete, Cut and Paste change the text: enabled and not read-only.</summary>
    protected bool AcceptsEdits => Enabled && !IsReadOnly;

    /// <summary>A disabled box keeps its text, draws its content background darkened (WindowPalette.DisabledBackground), and takes a press without being focused, typed into or selected.</summary>
    protected override bool IsHitTestable => base.IsHitTestable && Enabled;

    public override bool IsTabStop => AcceptsEdits;

    public override bool IsTabStart => Enabled;

    protected override Color ContentBackgroundColor => Enabled ? base.ContentBackgroundColor : WindowPalette.DisabledBackground(base.ContentBackgroundColor);

    public override void Build(Element? parent, ElementOptions options)
    {
        base.Build(parent, options);

        _multiline = options.Text?.Multiline ?? false;

        // TextBox instances are pooled and reused -- Build is where OriginalText itself already resets for a fresh use, so
        // every bit of caret state derived from a previous use needs to reset here too, or a
        // reopened box would start with a stale caret position from whatever it last held.
        _caretIndex = 0;
        _visibleStartIndex = 0;
        _desiredCaretPixelX = null;
        _caretBlinkFrames = 0;
        _caretVisible = true;
        _selectionAnchor = null;
        _heldFramesByRepeatableKey.Clear();
        _framesSinceLastClick = int.MaxValue;
        _consecutiveClickCount = 0;
        _lastClickIndex = -1;
        GhostText = null;
        GhostTextColor = WindowPalette.GhostText;
        IsReadOnly = false;
        MaximumLength = null;
        MaskCharacter = null;
        Enabled = true;
        ClearUndoHistory();
    }

    public override void Initialize()
    {
        base.Initialize();

        AutoSizeToContent();
    }

    /// <summary>Blinks the caret while focused (regaining focus always starts from a solid, visible caret rather than resuming mid-blink), and ages out the double/triple-click window -- see RegisterClickForMultiClick.</summary>
    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        if (_framesSinceLastClick < int.MaxValue)
        {
            _framesSinceLastClick++;
        }

        if (!IsFocused)
        {
            _caretBlinkFrames = 0;
            _caretVisible = true;
            _heldFramesByRepeatableKey.Clear();
            return;
        }

        _caretBlinkFrames++;
        if (_caretBlinkFrames < CaretBlinkIntervalFrames)
        {
            return;
        }

        _caretBlinkFrames = 0;
        _caretVisible = !_caretVisible;
    }

    public override bool TakesTypedText => true;

    protected override void OnTextInputAction(string text) =>
        InsertText(KeepAcceptedCharacters(text, keepsLineBreaks: false), TextEditKind.Typing);

    /// <summary>Puts text in place of the selection, or at the caret, and the caret after it: as much of it as MaximumLength allows, as one edit, in the style of the character before it.</summary>
    private void InsertText(string text, TextEditKind kind)
    {
        if (!AcceptsEdits)
        {
            return;
        }

        var selectionStart = SelectionStart;
        var insertedText = CutToMaximumLength(text, selectionStart, SelectionEnd);
        if (insertedText.Length == 0)
        {
            return;
        }

        BeginEdit();
        SetTextAndAutoSize(FormattedText.ReplaceText(selectionStart, SelectionEnd - selectionStart, insertedText));

        // The text after it may have joined it into one character; the caret goes past that too.
        MoveCaretTo(TextCharacters.EndOf(OriginalText, selectionStart + insertedText.Length));
        EndEdit(kind);
    }

    /// <summary>As many of text's characters, from its start, as can replace those from start up to end within MaximumLength.</summary>
    private string CutToMaximumLength(string text, int start, int end)
    {
        if (MaximumLength is not { } maximumLength)
        {
            return text;
        }

        var textKept = OriginalText.Remove(start, end - start);
        var insertedEnd = TextCharacters.IndexAfter(text, System.Math.Max(0, maximumLength - TextCharacters.Count(textKept)));

        // One that joins a character beside it, such as an accent, takes no room of its own.
        while (insertedEnd < text.Length)
        {
            var nextEnd = TextCharacters.Next(text, insertedEnd);
            if (TextCharacters.Count(textKept.Insert(start, text[..nextEnd])) > maximumLength)
            {
                break;
            }

            insertedEnd = nextEnd;
        }

        return text[..insertedEnd];
    }

    /// <summary>text without its control characters and those AcceptsCharacter refuses; its "\n"s are kept when keepsLineBreaks.</summary>
    private string KeepAcceptedCharacters(string text, bool keepsLineBreaks)
    {
        var accepted = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            if (character == '\n' ? keepsLineBreaks : !char.IsControl(character) && AcceptsCharacter(character))
            {
                accepted.Append(character);
            }
        }

        return accepted.ToString();
    }

    private bool HasSelection => _selectionAnchor is { } anchor && anchor != _caretIndex;

    /// <summary>Where the selection starts; the caret when nothing is selected.</summary>
    private int SelectionStart => System.Math.Min(_selectionAnchor ?? _caretIndex, _caretIndex);

    /// <summary>Where the selection ends; the caret when nothing is selected.</summary>
    private int SelectionEnd => System.Math.Max(_selectionAnchor ?? _caretIndex, _caretIndex);

    private TextEditSnapshot CurrentSnapshot() => new(FormattedText, _caretIndex, _selectionAnchor);

    /// <summary>Remembers the text before an edit, for EndEdit to keep as an undo step if the edit changes it.</summary>
    private void BeginEdit() => _snapshotBeforeEdit = CurrentSnapshot();

    /// <summary>
    /// Keeps the text from before the edit BeginEdit started as an undo step, unless the edit changed nothing or continues
    /// the last one -- typing, or deleting, again where the last edit of that kind left the caret, with nothing selected.
    /// Any new edit clears what Ctrl+Y could put back.
    /// </summary>
    private void EndEdit(TextEditKind kind)
    {
        if (_snapshotBeforeEdit is not { } before)
        {
            return;
        }

        _snapshotBeforeEdit = null;
        if (before.Text == FormattedText)
        {
            return;
        }

        var continuesLastEdit = kind != TextEditKind.Other
            && kind == _lastEditKind
            && before.CaretIndex == _caretIndexAfterLastEdit
            && before.SelectionAnchor is null
            && _undoSnapshots.Count > 0;
        if (!continuesLastEdit)
        {
            PushSnapshot(_undoSnapshots, before);
        }

        _redoSnapshots.Clear();
        _lastEditKind = kind;
        _caretIndexAfterLastEdit = _caretIndex;
    }

    private static void PushSnapshot(List<TextEditSnapshot> snapshots, TextEditSnapshot snapshot)
    {
        if (snapshots.Count == MaximumUndoSteps)
        {
            snapshots.RemoveAt(0);
        }

        snapshots.Add(snapshot);
    }

    /// <summary>Takes back the last edit (Ctrl+Z), restoring its text and styles, caret and selection.</summary>
    public void Undo() => StepThroughHistory(_undoSnapshots, _redoSnapshots);

    /// <summary>Puts back the last edit Undo took back (Ctrl+Y or Ctrl+Shift+Z).</summary>
    public void Redo() => StepThroughHistory(_redoSnapshots, _undoSnapshots);

    private void StepThroughHistory(List<TextEditSnapshot> takenFrom, List<TextEditSnapshot> keptIn)
    {
        if (!AcceptsEdits || takenFrom.Count == 0)
        {
            return;
        }

        var restored = takenFrom[^1];
        takenFrom.RemoveAt(takenFrom.Count - 1);
        PushSnapshot(keptIn, CurrentSnapshot());
        SetTextAndAutoSize(restored.Text);
        MoveCaretTo(restored.CaretIndex);
        _selectionAnchor = restored.SelectionAnchor;
        _lastEditKind = TextEditKind.None;
    }

    private void ClearUndoHistory()
    {
        _undoSnapshots.Clear();
        _redoSnapshots.Clear();
        _snapshotBeforeEdit = null;
        _lastEditKind = TextEditKind.None;
        _caretIndexAfterLastEdit = -1;
    }

    /// <summary>Selects the whole text with the caret at its end, as Ctrl+A does.</summary>
    public void SelectAll()
    {
        MoveCaretTo(OriginalText.Length);
        _selectionAnchor = 0;
    }

    /// <summary>Raises TextSubmitted with the current text, as Enter does, leaving focus where it is.</summary>
    public void Submit() => TextSubmitted?.Invoke(OriginalText);

    /// <summary>A focused text box keeps every key it is pressed with: its own keys (OnHotkeysAction) are the caret's and the text's, and none goes on to what holds it.</summary>
    protected override bool OnKeyPressAction(Keys key) => true;

    protected override void OnHotkeysAction(KeyboardState keyboardState, KeyboardState previousKeyboardState)
    {
        var ctrlHeld = keyboardState.IsKeyDown(Keys.LeftControl) || keyboardState.IsKeyDown(Keys.RightControl);
        var shiftHeld = keyboardState.IsKeyDown(Keys.LeftShift) || keyboardState.IsKeyDown(Keys.RightShift);

        if (WasKeyPressed(keyboardState, previousKeyboardState, Keys.Enter))
        {
            if (shiftHeld && _multiline)
            {
                InsertText("\n", TextEditKind.Typing);
            }
            else
            {
                Submit();

                var next = ParentElement?.NextFocusableDescendant(this);
                if (next is not null)
                {
                    RequestFocus(next);
                }
            }

            return;
        }

        if (ctrlHeld && WasKeyPressed(keyboardState, previousKeyboardState, Keys.A))
        {
            SelectAll();
            return;
        }

        if (ctrlHeld && WasKeyPressed(keyboardState, previousKeyboardState, Keys.C))
        {
            CopySelectionToClipboard();
            return;
        }

        if (ctrlHeld && WasKeyPressed(keyboardState, previousKeyboardState, Keys.X))
        {
            CutSelection();
            return;
        }

        if (ctrlHeld && WasKeyPressed(keyboardState, previousKeyboardState, Keys.V))
        {
            if (AcceptsEdits)
            {
                PasteFromClipboard();
            }

            return;
        }

        if (ctrlHeld && WasKeyPressed(keyboardState, previousKeyboardState, Keys.Z))
        {
            if (shiftHeld)
            {
                Redo();
            }
            else
            {
                Undo();
            }

            return;
        }

        if (ctrlHeld && WasKeyPressed(keyboardState, previousKeyboardState, Keys.Y))
        {
            Redo();
            return;
        }

        // Backspace/Delete/Left/Right/Up/Down all repeat while held (ShouldFire), instead of the
        // edit-hook's own edge-triggered HandleKeyPress -- see ShouldFire's own doc comment for
        // why Backspace/Delete moved here alongside the arrows rather than staying split across
        // two different input hooks with two different repeat behaviors.
        if (ShouldFire(Keys.Back, keyboardState) && AcceptsEdits)
        {
            BeginEdit();
            if (!TryDeleteSelection())
            {
                DeleteBeforeCaret(wholeWord: ctrlHeld);
            }

            EndEdit(TextEditKind.Deleting);
        }

        if (ShouldFire(Keys.Delete, keyboardState) && AcceptsEdits)
        {
            BeginEdit();
            if (!TryDeleteSelection())
            {
                DeleteAfterCaret(wholeWord: ctrlHeld);
            }

            EndEdit(TextEditKind.Deleting);
        }

        if (ShouldFire(Keys.Left, keyboardState))
        {
            MoveCaretPossiblyExtendingSelection(ctrlHeld ? FindPreviousWordBoundary(_caretIndex) : TextCharacters.Previous(OriginalText, _caretIndex), shiftHeld);
        }

        if (ShouldFire(Keys.Right, keyboardState))
        {
            MoveCaretPossiblyExtendingSelection(ctrlHeld ? FindNextWordBoundary(_caretIndex) : NextCharacter(_caretIndex), shiftHeld);
        }

        if (_multiline && ShouldFire(Keys.Up, keyboardState))
        {
            MoveCaretPossiblyExtendingSelection(ComputeVerticalCaretMove(-1), shiftHeld, preserveDesiredPixelX: true);
        }

        if (_multiline && ShouldFire(Keys.Down, keyboardState))
        {
            MoveCaretPossiblyExtendingSelection(ComputeVerticalCaretMove(1), shiftHeld, preserveDesiredPixelX: true);
        }

        if (ShouldFire(Keys.PageUp, keyboardState))
        {
            MoveCaretPossiblyExtendingSelection(_multiline ? ComputeVerticalCaretMove(-LinesPerPage) : 0, shiftHeld, preserveDesiredPixelX: _multiline);
        }

        if (ShouldFire(Keys.PageDown, keyboardState))
        {
            MoveCaretPossiblyExtendingSelection(_multiline ? ComputeVerticalCaretMove(LinesPerPage) : OriginalText.Length, shiftHeld, preserveDesiredPixelX: _multiline);
        }

        if (WasKeyPressed(keyboardState, previousKeyboardState, Keys.Home))
        {
            MoveCaretPossiblyExtendingSelection(ctrlHeld ? 0 : CurrentLineStart(), shiftHeld);
        }

        if (WasKeyPressed(keyboardState, previousKeyboardState, Keys.End))
        {
            MoveCaretPossiblyExtendingSelection(ctrlHeld ? OriginalText.Length : CurrentLineEnd(), shiftHeld);
        }
    }

    /// <summary>How many lines Page Up and Page Down move a multiline box's caret: the lines it shows at once, at least one.</summary>
    private int LinesPerPage => System.Math.Max(1, (int)((_contentState.Size.Y - LinePadding * 2) / ContentFont.LineHeight));

    /// <summary>The index after the character at index, or the end of the text.</summary>
    private int NextCharacter(int index) => index >= OriginalText.Length ? OriginalText.Length : TextCharacters.Next(OriginalText, index);

    /// <summary>Deletes the characters from start up to end, leaving the caret where they were.</summary>
    private void DeleteRange(int start, int end)
    {
        SetTextAndAutoSize(FormattedText.ReplaceText(start, end - start, string.Empty));
        MoveCaretTo(start);
    }

    /// <summary>Backspace: deletes the character before the caret, or with Ctrl the word.</summary>
    private void DeleteBeforeCaret(bool wholeWord)
    {
        if (_caretIndex == 0)
        {
            return;
        }

        DeleteRange(wholeWord ? FindPreviousWordBoundary(_caretIndex) : TextCharacters.Previous(OriginalText, _caretIndex), _caretIndex);
    }

    /// <summary>Delete: deletes the character after the caret, or with Ctrl the word.</summary>
    private void DeleteAfterCaret(bool wholeWord)
    {
        if (_caretIndex == OriginalText.Length)
        {
            return;
        }

        DeleteRange(_caretIndex, wholeWord ? FindNextWordBoundary(_caretIndex) : NextCharacter(_caretIndex));
    }

    /// <summary>Copies the selection to the clipboard and deletes it, as one undo step; nothing when the box takes no edits or nothing could be copied.</summary>
    private void CutSelection()
    {
        if (!AcceptsEdits)
        {
            CopySelectionToClipboard();
            return;
        }

        BeginEdit();
        if (CopySelectionToClipboard())
        {
            TryDeleteSelection();
        }

        EndEdit(TextEditKind.Other);
    }

    /// <summary>
    /// The shared shape behind every Shift+navigation combo (Shift+Left/Right/Up/Down/Home/End,
    /// Shift+Ctrl+Home/End): moves the caret exactly like the plain key would, but if Shift is
    /// held, first captures the current selection's far end (or the caret itself if there's no
    /// selection yet) and restores it as the anchor afterward -- MoveCaretTo always clears
    /// _selectionAnchor, see its own doc comment. Without Shift this is just MoveCaretTo.
    /// </summary>
    private void MoveCaretPossiblyExtendingSelection(int newIndex, bool shiftHeld, bool preserveDesiredPixelX = false)
    {
        if (!shiftHeld)
        {
            MoveCaretTo(newIndex, preserveDesiredPixelX);
            return;
        }

        var anchor = _selectionAnchor ?? _caretIndex;
        MoveCaretTo(newIndex, preserveDesiredPixelX);
        _selectionAnchor = anchor;
    }

    /// <summary>Deletes the current selection (if any) and collapses the caret to where it started, for Backspace, Delete and Cut; InsertText replaces it itself. Returns false (no-op) when there's no selection, so callers can fall through to their own single-character/word behavior.</summary>
    private bool TryDeleteSelection()
    {
        if (!HasSelection)
        {
            return false;
        }

        DeleteRange(SelectionStart, SelectionEnd);
        return true;
    }

    /// <summary>
    /// Copies the current selection to the OS clipboard (WriteClipboard, SystemClipboard) and shows a brief "Copied" confirmation near the cursor
    /// (CursorTextContent) -- a silent clipboard write would otherwise give no feedback at all
    /// that anything happened. No-op (including no toast) when nothing is selected, matching how
    /// most plain-text fields treat Ctrl+C with no selection -- not "copy the whole field."
    /// Returns whether anything was actually copied, so Ctrl+X can gate its own delete on it.
    /// </summary>
    private bool CopySelectionToClipboard()
    {
        if (MaskCharacter is not null || !HasSelection)
        {
            return false;
        }

        WriteClipboard(OriginalText[SelectionStart..SelectionEnd]);
        cursorTextContent?.Show("Copied");
        return true;
    }

    /// <summary>
    /// Inserts the OS clipboard's text at the caret, replacing the current selection first if
    /// any. Filters the same way OnTextInputAction filters typed characters, so '\r' is always
    /// dropped (Windows clipboard text carries CRLF line endings, and nothing in this codebase's
    /// font rendering has a glyph for a bare carriage return), but '\n' is kept when Multiline --
    /// a single-line box should never end up with an embedded newline no matter what's on the
    /// clipboard.
    /// </summary>
    private void PasteFromClipboard() =>
        InsertText(KeepAcceptedCharacters(ReadClipboard() ?? string.Empty, keepsLineBreaks: _multiline), TextEditKind.Other);

    /// <summary>Opens an Undo/Redo/Cut/Copy/Paste/Select All context menu at mousePosition -- see BuildContextMenuOptions for the actual option list. No-op if no ContextMenuController was wired (test setups that don't build one, matching cursorTextContent's own optional-dependency convention above).</summary>
    protected override bool OnRightClickTapAction(Point mousePosition)
    {
        contextMenuController?.Open(new Vector2(mousePosition.X, mousePosition.Y), BuildContextMenuOptions());
        return true;
    }

    /// <summary>
    /// Undo/Redo/Cut/Copy/Paste/Select All, with the same standard Windows hotkey text shown alongside
    /// each label -- internal, not private, so tests can inspect the exact option list/enabled
    /// state without a live ContextMenuController. Each OnSelect calls the exact same private
    /// method its own Ctrl+Z/Y/X/C/V/A handler in OnHotkeysAction already does -- this is a second
    /// trigger for existing behavior, not a second implementation of it. Undo/Redo are enabled while there is a step to take, Cut/Copy
    /// only with an active selection in an unmasked box (the same check TryDeleteSelection/CopySelectionToClipboard
    /// already gate on), Paste only when the clipboard actually has text, and Select All whenever
    /// there's anything to select.
    /// </summary>
    internal IReadOnlyList<DropdownOption> BuildContextMenuOptions()
    {
        var hasCopyableSelection = HasSelection && MaskCharacter is null;

        return
        [
            new DropdownOption("Undo", "Ctrl+Z", CanUndo, Undo),
            new DropdownOption("Redo", "Ctrl+Y", CanRedo, Redo),
            new DropdownOption("Cut", "Ctrl+X", hasCopyableSelection && AcceptsEdits, CutSelection),
            new DropdownOption("Copy", "Ctrl+C", hasCopyableSelection, () => CopySelectionToClipboard()),
            new DropdownOption("Paste", "Ctrl+V", AcceptsEdits && HasClipboardText(), PasteFromClipboard),
            new DropdownOption("Select All", "Ctrl+A", OriginalText.Length > 0, SelectAll),
        ];
    }

    /// <summary>
    /// True the frame a repeatable key is first pressed, then again after
    /// KeyRepeatInitialDelayFrames, then every KeyRepeatIntervalFrames while still held -- the
    /// standard press-then-repeat shape every OS text field uses, applied uniformly to
    /// Backspace/Delete/Left/Right/Up/Down (the TODO's key-repeat item only calls out
    /// Backspace/Delete explicitly, but every OS text field also repeats held arrow-key
    /// navigation, so building one shared mechanism now avoids redoing this the first time
    /// arrow-hold is noticed not to repeat). Always called once per repeatable key per frame
    /// (even when its own action wouldn't fire, e.g. Backspace at index 0) so held-frame
    /// tracking stays accurate regardless of what the caller does with the result.
    /// </summary>
    protected bool ShouldFire(Keys key, KeyboardState keyboardState)
    {
        if (!keyboardState.IsKeyDown(key))
        {
            _heldFramesByRepeatableKey.Remove(key);
            return false;
        }

        if (!_heldFramesByRepeatableKey.TryGetValue(key, out var heldFrames))
        {
            _heldFramesByRepeatableKey[key] = 0;
            return true;
        }

        heldFrames++;
        _heldFramesByRepeatableKey[key] = heldFrames;

        if (heldFrames < KeyRepeatInitialDelayFrames)
        {
            return false;
        }

        return (heldFrames - KeyRepeatInitialDelayFrames) % KeyRepeatIntervalFrames == 0;
    }

    /// <summary>
    /// Click-to-position-cursor, double-click-selects-word, triple-click-selects-line, and
    /// Shift+click-extends-selection, all sharing the same hit-tested index. Shift+click never
    /// counts toward the double/triple-click sequence -- matches standard OS behavior, where
    /// shift-click is always a plain extend regardless of how many plain clicks preceded it.
    /// </summary>
    protected override bool OnContentClickAction(Point mousePosition)
    {
        var clickedIndex = HitTestCaretIndex(mousePosition, roundToNearest: true);
        var clickedCharacterIndex = HitTestCaretIndex(mousePosition, roundToNearest: false);
        var keyboardState = Keyboard.GetState();
        var shiftHeld = keyboardState.IsKeyDown(Keys.LeftShift) || keyboardState.IsKeyDown(Keys.RightShift);

        if (shiftHeld)
        {
            _consecutiveClickCount = 0;
            var anchor = _selectionAnchor ?? _caretIndex;
            MoveCaretTo(clickedIndex);
            _selectionAnchor = anchor;
            return true;
        }

        switch (RegisterClickForMultiClick(clickedCharacterIndex))
        {
            case 2:
                SelectWord(clickedCharacterIndex);
                break;
            case 3:
                SelectLine(clickedCharacterIndex);
                break;
            default:
                MoveCaretTo(clickedIndex);
                break;
        }

        return true;
    }

    /// <summary>
    /// Maps an absolute screen-space click position (see Element.OnContentClickAction's own
    /// contract) to an OriginalText index. Multiline reads in local (Viewport-relative)
    /// coordinates -- it's drawn through RequiresContentViewport's CameraTransform, which
    /// translates by -ScrollOffset, so a click needs the same offset added back to land in the
    /// same coordinate space the layout is in. Single-line has no such transform (see
    /// the class doc comment on why it deliberately avoids RequiresContentViewport) and measures
    /// from _visibleStartIndex instead, since that's where drawing actually starts.
    /// </summary>
    /// <remarks>roundToNearest picks the caret boundary nearest the pointer; false picks the character under it (word and line selection).</remarks>
    private int HitTestCaretIndex(Point mousePosition, bool roundToNearest)
    {
        if (_multiline)
        {
            var localX = mousePosition.X - ContentAbsolutePosition.X + ScrollOffset.X - LinePadding;
            var localY = mousePosition.Y - ContentAbsolutePosition.Y + ScrollOffset.Y - LinePadding;
            return TextLayout.IndexAt(localX, localY, roundToNearest);
        }

        var visibleX = mousePosition.X - ContentAbsolutePosition.X - LinePadding;
        return TextMeasurement.FindIndexAt(ContentTextMeasurer, ShownText, _visibleStartIndex, OriginalText.Length, visibleX, roundToNearest);
    }

    /// <summary>
    /// Tracks consecutive clicks landing on (near) the same character within MultiClickWindowFrames
    /// of each other -- returns 1 for a plain click, 2 for a double-click, capped at 3 for a
    /// triple-click (and every further rapid click at the same spot, rather than cycling back to
    /// 1). A 1-character tolerance stands in for pixel proximity: a real second click on the same
    /// intended spot almost always resolves to the same or an adjacent character.
    /// </summary>
    private int RegisterClickForMultiClick(int clickedIndex)
    {
        if (_framesSinceLastClick <= MultiClickWindowFrames && System.Math.Abs(clickedIndex - _lastClickIndex) <= 1)
        {
            _consecutiveClickCount = System.Math.Min(3, _consecutiveClickCount + 1);
        }
        else
        {
            _consecutiveClickCount = 1;
        }

        _framesSinceLastClick = 0;
        _lastClickIndex = clickedIndex;
        return _consecutiveClickCount;
    }

    /// <summary>Selects the run of the character under the pointer -- a word, or the whitespace between two words -- never crossing a line break.</summary>
    /// <remarks>A click past the end of a line (on its '\n' or past the end of the text) selects the run the line ends with.</remarks>
    private void SelectWord(int clickedCharacterIndex)
    {
        var shownText = ShownText.Text;
        var index = clickedCharacterIndex;
        if (index > 0 && (index >= shownText.Length || shownText[index] == '\n') && shownText[index - 1] != '\n')
        {
            index--;
        }

        if (index >= shownText.Length || shownText[index] == '\n')
        {
            MoveCaretTo(index);
            return;
        }

        var isWhiteSpace = char.IsWhiteSpace(shownText[index]);
        var wordStart = index;
        while (wordStart > 0 && IsSameRun(shownText[wordStart - 1], isWhiteSpace))
        {
            wordStart--;
        }

        var wordEnd = index + 1;
        while (wordEnd < shownText.Length && IsSameRun(shownText[wordEnd], isWhiteSpace))
        {
            wordEnd++;
        }

        MoveCaretTo(TextCharacters.EndOf(OriginalText, wordEnd));
        _selectionAnchor = TextCharacters.StartOf(OriginalText, wordStart);
    }

    private static bool IsSameRun(char character, bool runIsWhiteSpace) => character != '\n' && char.IsWhiteSpace(character) == runIsWhiteSpace;

    private void SelectLine(int clickedIndex)
    {
        var line = TextLayout.Lines[TextLayout.LineIndexOf(clickedIndex)];
        MoveCaretTo(line.End);
        _selectionAnchor = TextCharacters.StartOf(OriginalText, line.Start);
    }

    /// <summary>
    /// Starts a click-drag text selection at the press position -- called by UiInputController
    /// once a left-button press on this box's content has moved past its own drag tap threshold
    /// (see HandleTextSelectionDrag). Caret and anchor both start at the same hit-tested
    /// position, the same "zero-length selection to begin with" shape a plain click already
    /// produces -- ExtendSelectionDrag is what actually grows it from here.
    /// </summary>
    internal void BeginSelectionDrag(Point pressPosition)
    {
        MoveCaretTo(HitTestCaretIndex(pressPosition, roundToNearest: true));
        _selectionAnchor = _caretIndex;
    }

    /// <summary>Extends the selection anchored by BeginSelectionDrag to currentPosition -- called every frame the drag continues, the click-drag equivalent of Shift+click's own anchor-capture/MoveCaretTo/anchor-restore shape.</summary>
    internal void ExtendSelectionDrag(Point currentPosition)
    {
        var anchor = _selectionAnchor ?? _caretIndex;
        MoveCaretTo(HitTestCaretIndex(currentPosition, roundToNearest: true));
        _selectionAnchor = anchor;
    }

    /// <summary>
    /// Moves the caret to newIndex, within OriginalText's bounds and back to the start of the
    /// character there when it is inside one, and resets the blink timer to a
    /// solid, visible caret -- otherwise it could sit invisible for up to half the blink interval
    /// right after an edit or a navigation key, reading as unresponsive. preserveDesiredPixelX is
    /// true only for the Up/Down callers immediately below (see _desiredCaretPixelX's own doc
    /// comment); every other caller re-derives it fresh from wherever the caret actually lands.
    /// Always clears _selectionAnchor -- see its own doc comment for why every selection-creating
    /// caller re-sets it immediately afterward instead of this method taking an opt-out flag.
    /// </summary>
    private void MoveCaretTo(int newIndex, bool preserveDesiredPixelX = false)
    {
        _caretIndex = TextCharacters.StartOf(OriginalText, System.Math.Clamp(newIndex, 0, OriginalText.Length));
        _selectionAnchor = null;

        if (!preserveDesiredPixelX)
        {
            _desiredCaretPixelX = null;
        }

        _caretBlinkFrames = 0;
        _caretVisible = true;

        if (_multiline)
        {
            EnsureCaretVisibleMultiline();
        }
        else
        {
            EnsureCaretVisible();
        }
    }

    /// <summary>
    /// Scrolls _visibleStartIndex just far enough to keep the caret on-screen -- left if the
    /// caret moved before the current window, right (via binary search for the smallest fitting
    /// start index, since width shrinks monotonically as _visibleStartIndex advances toward
    /// _caretIndex) if the substring from the window's start to the caret no longer fits -- then
    /// back left as far as the rest of the text still fits, so text deleted from the end or a
    /// wider box never leaves earlier text hidden beside empty space.
    /// Single-line only; see _visibleStartIndex's own doc comment.
    /// </summary>
    /// <remarks>
    /// Also runs from UpdateTextLayout, between an edit's UpdateText and its MoveCaretTo, so the caret and the visible start
    /// are fitted to the new text here. A visible start found inside a character moves past it, so what is shown still fits.
    /// </remarks>
    private void EnsureCaretVisible()
    {
        var textLength = OriginalText.Length;
        var caretIndex = TextCharacters.StartOf(OriginalText, System.Math.Min(_caretIndex, textLength));
        var maximumWidth = TextAreaWidth;
        _visibleStartIndex = TextCharacters.StartOf(OriginalText, System.Math.Clamp(_visibleStartIndex, 0, textLength));

        if (caretIndex < _visibleStartIndex)
        {
            _visibleStartIndex = caretIndex;
        }
        else if (MeasureShownText(_visibleStartIndex, caretIndex) > maximumWidth)
        {
            var low = _visibleStartIndex;
            var high = caretIndex;
            while (low < high)
            {
                var mid = low + (high - low) / 2;
                if (MeasureShownText(mid, caretIndex) > maximumWidth)
                {
                    low = mid + 1;
                }
                else
                {
                    high = mid;
                }
            }

            _visibleStartIndex = TextCharacters.EndOf(OriginalText, low);
            return;
        }

        if (_visibleStartIndex == 0 || MeasureShownText(_visibleStartIndex, textLength) > maximumWidth)
        {
            return;
        }

        var retreatLow = 0;
        var retreatHigh = _visibleStartIndex;
        while (retreatLow < retreatHigh)
        {
            var mid = retreatLow + (retreatHigh - retreatLow) / 2;
            if (MeasureShownText(mid, textLength) > maximumWidth)
            {
                retreatLow = mid + 1;
            }
            else
            {
                retreatHigh = mid;
            }
        }

        _visibleStartIndex = TextCharacters.EndOf(OriginalText, retreatLow);
    }

    /// <summary>Multiline analogue of EnsureCaretVisible -- scrolls vertically (ScrollBy) just far enough to keep the caret's own visual line, with the LinePadding it is drawn inside, within the currently visible content height.</summary>
    private void EnsureCaretVisibleMultiline()
    {
        var caretTop = ContentFont.LineHeight * TextLayout.LineIndexOf(_caretIndex);
        var caretBottom = caretTop + ContentFont.LineHeight + LinePadding * 2;

        if (caretTop < ScrollOffset.Y)
        {
            ScrollBy(new Vector2(0, caretTop - ScrollOffset.Y));
        }
        else if (caretBottom > ScrollOffset.Y + _contentState.Size.Y)
        {
            ScrollBy(new Vector2(0, caretBottom - _contentState.Size.Y - ScrollOffset.Y));
        }
    }

    private int CurrentLineStart() => TextLayout.Lines[TextLayout.LineIndexOf(_caretIndex)].Start;

    private int CurrentLineEnd() => TextLayout.Lines[TextLayout.LineIndexOf(_caretIndex)].End;

    /// <summary>
    /// Where the caret should land after an Up/Down press: the same desired pixel X (see its own
    /// doc comment) mapped onto the target line. Returns the current
    /// caret position unchanged if already on the first/last line -- Up/Down doesn't wrap or hand
    /// off to anything else.
    /// </summary>
    private int ComputeVerticalCaretMove(int lineDelta)
    {
        var lineIndex = TextLayout.LineIndexOf(_caretIndex);
        var targetLineIndex = System.Math.Clamp(lineIndex + lineDelta, 0, TextLayout.LineCount - 1);

        if (targetLineIndex == lineIndex)
        {
            return _caretIndex;
        }

        var desiredX = _desiredCaretPixelX ?? TextLayout.XOf(_caretIndex);
        _desiredCaretPixelX = desiredX;

        return TextLayout.IndexOnLine(targetLineIndex, desiredX, roundToNearest: true);
    }

    /// <summary>Skips any whitespace immediately before fromIndex, then the contiguous non-whitespace run before that -- the standard Ctrl+Left word-jump shape, also shared by Ctrl+Backspace.</summary>
    private int FindPreviousWordBoundary(int fromIndex)
    {
        var shownText = ShownText.Text;
        var index = fromIndex;

        while (index > 0 && char.IsWhiteSpace(shownText[index - 1]))
        {
            index--;
        }
        while (index > 0 && !char.IsWhiteSpace(shownText[index - 1]))
        {
            index--;
        }

        return TextCharacters.StartOf(OriginalText, index);
    }

    /// <summary>Mirrors FindPreviousWordBoundary forward -- skips whitespace at fromIndex, then the contiguous non-whitespace run after that.</summary>
    private int FindNextWordBoundary(int fromIndex)
    {
        var shownText = ShownText.Text;
        var index = fromIndex;

        while (index < shownText.Length && char.IsWhiteSpace(shownText[index]))
        {
            index++;
        }
        while (index < shownText.Length && !char.IsWhiteSpace(shownText[index]))
        {
            index++;
        }

        return TextCharacters.EndOf(OriginalText, index);
    }

    /// <summary>How wide the text may be drawn: the content width less what TrailingReservedWidth keeps at the right.</summary>
    private float TextAreaWidth => _contentState.Size.X - ContentPadding.X * 2 - TrailingReservedWidth;

    /// <summary>Width kept free of text at the content's right edge, for something a derived box draws there (a number field's spinner); none by default.</summary>
    protected virtual float TrailingReservedWidth => 0f;

    /// <summary>Whether the pointer at position (screen coordinates) shows the text cursor: over the box, except what TrailingReservedWidth keeps for something else, a spinner, which shows the arrow.</summary>
    internal bool ShowsTextCursorAt(Point position) =>
        TrailingReservedWidth == 0f || ToContentLocal(new Vector2(position.X, position.Y)).X < LocalContentRectangle.Right - TrailingReservedWidth;

    /// <summary>Whether a typed or pasted char goes into the text -- every printable one by default, both halves of a surrogate pair included; a number field takes only what a number is written with.</summary>
    protected virtual bool AcceptsCharacter(char character) => true;

    /// <summary>Replaces the whole text and its formatting, clearing any selection, the undo history and putting the caret at the end -- for a value set from outside the box.</summary>
    public void SetText(FormattedText text)
    {
        SetTextAndAutoSize(text);
        MoveCaretTo(text.Length);
        ClearUndoHistory();
    }

    /// <summary>Replaces the whole text as SetText does, but with the caret at the start, so a value too long for the box shows its beginning -- for a field showing a value rather than text being typed on.</summary>
    public void SetTextShowingStart(FormattedText text)
    {
        SetTextAndAutoSize(text);
        MoveCaretTo(0);
        ClearUndoHistory();
    }

    private void SetTextAndAutoSize(FormattedText newText)
    {
        var charactersChanged = newText.Text != OriginalText;
        UpdateText(newText);
        AutoSizeToContent();
        if (charactersChanged)
        {
            TextChanged?.Invoke(newText.Text);
        }
    }

    /// <summary>
    /// Ghost text hides the moment the box has real content OR gains focus (not just once
    /// something's typed) -- click a search box and the placeholder is
    /// gone immediately, even before the first keystroke. A single-line box with overflowing real
    /// text draws only the window starting at _visibleStartIndex that fits (VisibleTextLayout)
    /// instead of the full line, so it clips at its own left edge and keeps scrolling to follow
    /// the caret -- matching standard text-input behavior. The caret itself (DrawCaretIfFocused)
    /// draws last so it's never hidden behind either branch's text.
    /// </summary>
    /// <remarks>
    /// Doesn't use the shared scrollable-window scroll and clip (Element.Draw's
    /// RequiresContentViewport path, driven by CanUserScrollHorizontal/Vertical) for the
    /// single-line case: it scrolls its text itself. Multiline opts into that
    /// machinery via CanUserScrollVertical (word-wrap already keeps every line within the content width, so
    /// there's nothing horizontal left to clip). Both draw in local coordinates, like every DrawContent.
    /// </remarks>
    public override void DrawContent(GameTime gameTime)
    {
        var spriteBatch = Render.Batch;

        if (string.IsNullOrEmpty(OriginalText) && !IsFocused && GhostText is { IsEmpty: false } ghostText)
        {
            var ghostTextLayout = _ghostTextLayout.Get(ContentTextMeasurer, ghostText, float.PositiveInfinity, TextLayoutMode.WrapExact);
            DrawTextLayout(ContentTextMeasurer, ghostTextLayout, new Vector2(LinePadding, LinePadding), GhostTextColor);
            return;
        }

        DrawSelectionIfAny(spriteBatch);

        if (_multiline)
        {
            base.DrawContent(gameTime);
        }
        else
        {
            DrawTextLayout(ContentTextMeasurer, VisibleTextLayout, new Vector2(LinePadding, LinePadding), TextColor);
        }

        DrawCaretIfFocused(spriteBatch);
    }

    /// <summary>Draws a translucent highlight behind the current selection, if any -- called before the text itself so the highlight sits behind the glyphs, not on top of them.</summary>
    /// <remarks>Drawn in DrawContent's local coordinates. The rectangles are kept until the text, its wrapping, the selection, the scroll, the width or the font changes.</remarks>
    private void DrawSelectionIfAny(SpriteEffectBatch spriteBatch)
    {
        foreach (var rectangle in SelectionRectangles)
        {
            spriteBatch.FillRectangle(rectangle, SelectionColor);
        }
    }

    /// <summary>The selection's highlights as drawn, relative to the content origin; none when nothing is selected.</summary>
    internal Rectangle[] SelectionRectangles => HasSelection
        ? _selectionRectangles.Get(
            (TextLayout, _multiline, _visibleStartIndex, SelectionStart, SelectionEnd, _multiline ? MultilineRightEdge : TextAreaWidth),
            this,
            static (key, textBox) => key.Multiline
                ? textBox.BuildMultilineSelectionRectangles(key.SelectionStart, key.SelectionEnd, key.MaximumWidth)
                : textBox.BuildSingleLineSelectionRectangles(key.SelectionStart, key.SelectionEnd, key.MaximumWidth))
        : [];

    /// <summary>The furthest right a multiline box shows, scrolled as far as it can be, from the content origin; the spaces that end a paragraph can run past it.</summary>
    private float MultilineRightEdge => _contentState.Size.X + (CanUserScrollHorizontal ? MaxScrollOffset.X : 0f);

    /// <summary>The current selection's highlight relative to the content origin -- none, or one rectangle clipped to the visible window.</summary>
    private Rectangle[] BuildSingleLineSelectionRectangles(int selectionStart, int selectionEnd, float maximumWidth)
    {
        var visibleSelectionStart = System.Math.Max(selectionStart, _visibleStartIndex);
        if (visibleSelectionStart >= selectionEnd)
        {
            return [];
        }

        var startX = System.Math.Min(MeasureShownText(_visibleStartIndex, visibleSelectionStart), maximumWidth);
        var endX = System.Math.Min(MeasureShownText(_visibleStartIndex, selectionEnd), maximumWidth);

        if (endX <= startX)
        {
            return [];
        }

        return [new Rectangle((int)(LinePadding + startX), LinePadding, (int)(endX - startX), (int)ContentFont.LineHeight)];
    }

    /// <summary>One highlight rectangle for each line that shows any of the selection, relative to the content origin and ending by rightEdge.</summary>
    private Rectangle[] BuildMultilineSelectionRectangles(int selectionStart, int selectionEnd, float rightEdge)
    {
        var lineHeight = ContentFont.LineHeight;
        var selectionRectangles = new List<Rectangle>();
        foreach (var part in TextLayout.GetRangeParts(selectionStart, selectionEnd))
        {
            var left = LinePadding + part.StartX;
            var right = System.Math.Min(LinePadding + part.EndX, rightEdge);
            if (right > left)
            {
                selectionRectangles.Add(new Rectangle((int)left, LinePadding + lineHeight * part.LineIndex, (int)(right - left), lineHeight));
            }
        }

        return [.. selectionRectangles];
    }

    /// <summary>DrawSelectionIfAny's last rectangles, keyed on what they were built from; a layout stands for its text and font.</summary>
    private readonly KeyedCache<(TextLayout TextLayout, bool Multiline, int VisibleStartIndex, int SelectionStart, int SelectionEnd, float MaximumWidth), Rectangle[]> _selectionRectangles = new();

    /// <summary>A single line's text from _visibleStartIndex on, as much of it as fits: whichever part holds the caret (EnsureCaretVisible), rather than always the text's start.</summary>
    internal TextLayout VisibleTextLayout => _visibleTextLayout.Get(
        (ShownText, _visibleStartIndex, TextAreaWidth, ContentTextMeasurer),
        static key =>
        {
            var end = TextMeasurement.FindIndexAt(key.FontMeasurer, key.Text, key.VisibleStartIndex, key.Text.Length, key.MaximumWidth, roundToNearest: false);
            return key.FontMeasurer.LayOut(key.Text.Slice(key.VisibleStartIndex, end - key.VisibleStartIndex), float.PositiveInfinity, TextLayoutMode.SingleLine);
        });

    private readonly KeyedCache<(FormattedText Text, int VisibleStartIndex, float MaximumWidth, FontStashTextMeasurer FontMeasurer), TextLayout> _visibleTextLayout = new();

    /// <summary>ContentFont's text measurer, looked up again only when ContentFont changes.</summary>
    private FontStashTextMeasurer ContentTextMeasurer
    {
        get
        {
            if (_contentTextMeasurer is null || !ReferenceEquals(_contentTextMeasurerFont, ContentFont))
            {
                _contentTextMeasurerFont = ContentFont;
                _contentTextMeasurer = FontService.GetTextMeasurer(ContentFont);
            }

            return _contentTextMeasurer;
        }
    }

    private SpriteFontBase? _contentTextMeasurerFont;
    private FontStashTextMeasurer? _contentTextMeasurer;

    /// <summary>Pixel width of ShownText[startIndex..endIndex], without allocating the substring.</summary>
    private float MeasureShownText(int startIndex, int endIndex) =>
        TextMeasurement.MeasureRange(ContentTextMeasurer, ShownText, startIndex, endIndex);

    /// <summary>
    /// A thin vertical bar at the caret's current pixel position, only while focused and mid-blink
    /// -- drawn in TextColor so it reads correctly against every box's own text/background combo
    /// (white-on-dark search boxes and the default palette alike)
    /// rather than one fixed color that might blend into either.
    /// </summary>
    /// <remarks>The offset from the content origin is kept until the text, its wrapping, the scroll, the caret or the font changes.</remarks>
    private void DrawCaretIfFocused(SpriteEffectBatch spriteBatch)
    {
        if (!IsFocused || !_caretVisible)
        {
            return;
        }

        spriteBatch.FillRectangle(CaretRectangle, TextColor);
    }

    /// <summary>Where the caret is drawn, relative to the content origin.</summary>
    internal Rectangle CaretRectangle
    {
        get
        {
            var position = _caretOffset.Get(
                (TextLayout, _multiline, _visibleStartIndex, _caretIndex, MultilineRightEdge),
                this,
                static (key, textBox) => textBox.ComputeCaretOffset(key.MultilineRightEdge));
            return new Rectangle((int)MathF.Round(position.X), (int)MathF.Round(position.Y), CaretWidth, (int)ContentFont.LineHeight);
        }
    }

    /// <summary>
    /// The caret's position relative to the content origin, in DrawContent's local coordinates like
    /// the text it sits in; single-line measures from
    /// _visibleStartIndex (the window's own scrolled start) rather than 0 -- a caret past the
    /// visible window's start needs its X measured from where drawing actually begins, not from
    /// the start of the whole line. Multiline is held inside multilineRightEdge, so the caret is
    /// still seen among the spaces that run past it.
    /// </summary>
    private Vector2 ComputeCaretOffset(float multilineRightEdge)
    {
        if (_multiline)
        {
            var x = System.Math.Min(LinePadding + TextLayout.XOf(_caretIndex), multilineRightEdge - CaretWidth);
            var y = ContentFont.LineHeight * TextLayout.LineIndexOf(_caretIndex);
            return new Vector2(System.Math.Max(0f, x), LinePadding + y);
        }

        var visibleX = MeasureShownText(_visibleStartIndex, _caretIndex);
        return new Vector2(LinePadding + visibleX, LinePadding);
    }

    /// <summary>DrawCaretIfFocused's last offset, keyed on what it was computed from; a layout stands for its text and font.</summary>
    private readonly KeyedCache<(TextLayout TextLayout, bool Multiline, int VisibleStartIndex, int CaretIndex, float MultilineRightEdge), Vector2> _caretOffset = new();

    /// <summary>The window height that shows a multiline box's lines as laid out at its width now, never fewer than MinimumVisibleLines nor more than maximumLines -- what an owner that sizes the box gives it.</summary>
    public float HeightForLines(int maximumLines) =>
        ContentFont.LineHeight * System.Math.Clamp(TextLayout.LineCount, MinimumVisibleLines, System.Math.Max(MinimumVisibleLines, maximumLines)) + LinePadding * 2 + BorderInsetDoubled.Y + HeaderInsetHeight;

    /// <summary>
    /// Grows/shrinks a multiline box's own window height, one line at a time, to exactly fit
    /// its lines -- never below MinimumVisibleLines, capped by the window's own
    /// WindowMaximumSize (already enforced by RecalculateFixedWindowSize's existing min/max
    /// clamp; CanUserScrollVertical, set by whoever constructs a multiline TextBox, is what
    /// makes content beyond the cap still reachable). Deliberately not called from within
    /// UpdateTextLayout itself -- SetSize triggers a fresh MeasureAndArrange (and so a
    /// fresh UpdateTextLayout) of its own, which would make that call re-entrant. Called
    /// once after Initialize and again after every edit instead.
    /// </summary>
    /// <remarks>Only the height changes: the width stays the one the box was given (OriginalSize), never a width a measure clamped it to. SetSize re-fits a WrapContent parent itself.</remarks>
    private void AutoSizeToContent()
    {
        if (!_multiline)
        {
            return;
        }

        var desiredContentHeight = ContentFont.LineHeight * System.Math.Max(MinimumVisibleLines, TextLayout.LineCount) + LinePadding * 2;
        var desiredWindowHeight = desiredContentHeight + BorderInsetDoubled.Y + HeaderInsetHeight;

        if (desiredWindowHeight != OriginalSize.Y)
        {
            SetSize(new Vector2(OriginalSize.X, desiredWindowHeight));
        }
    }

    /// <summary>Lays out ShownText: wrapped to the box when Multiline, otherwise on one line, which the box scrolls along.</summary>
    /// <remarks>Never hyphenated: an editable box shows only characters its text holds, so every index is one in OriginalText.</remarks>
    public override void UpdateTextLayout()
    {
        // Single-line boxes (every search box today) never wrap onto a second visual line
        // regardless of width -- matching every standard single-line text input, which
        // overflows/scrolls horizontally instead of growing taller. Multiline is the only mode
        // that word-wraps at all.
        var maximumWidth = _multiline ? TextAreaWidth : float.PositiveInfinity;
        TextLayout = TextLayoutCache.Get(ContentTextMeasurer, ShownText, maximumWidth, TextLayoutMode.WrapExact);

        if (!_multiline)
        {
            EnsureCaretVisible();
        }
    }

    public override void Draw(GameTime gameTime)
    {
        base.Draw(gameTime);

        if (IsFocused)
        {
            DrawFocusIndicator(Rectangle);
        }
    }
}
