using Engine.Text;
using FontStashSharp;
using Microsoft.Xna.Framework;
using UIEngine.Fonts;
using UIEngine.Rendering;
using UIEngine.UI.Chrome;
using UIEngine.UI.ColorPalettes;
using UIEngine.UI.Trees;

namespace UIEngine.UI.Fields;

/// <summary>
/// One editable value on one row: its label, indented to its depth, the control its kind takes, and a revert button shown
/// while the value differs from what it is compared with. A value the player changes is committed whole -- on Enter or
/// leaving a text, a wheel step or a submitted number, a pick -- never per keystroke.
/// </summary>
/// <remarks>
/// The row knows nothing of where its value lives: the owner reads Committed and writes the value back. It is a dark row
/// with a white label and a light control. A label is dimmed while the value is only the default an unset field means, and
/// coloured with its problem (SetProblem); its tooltip holds the problem, the hint and what an unset value means. The
/// revert request is raised on the update after the press, never inside it, since the owner answering rebuilds rows.
/// Configure before Initialize, the usual contract.
/// </remarks>
public sealed class FieldRow(ElementServices services)
    : Element(services)
{
    /// <remarks>A row always holds its label, editor and revert button, whatever its options say, edge to edge: its padding is gone before its first layout, so a new row's editor is as tall as one reused from the pool.</remarks>
    public override void Build(Element? parent, ElementOptions options)
    {
        base.Build(parent, options);
        _canContainChildren = true;
        ContentPadding = Vector2.Zero;
        ShowsTooltipIndicator = true;
    }

    public const float RowHeight = 26f;

    /// <summary>A multi-line text row's height before its text is laid out: about four lines. The row then fits its lines (FitHeightToText).</summary>
    public const float MultilineRowHeight = 84f;

    /// <summary>The most lines a multi-line text row grows to; past them its box scrolls.</summary>
    public const int MultilineMaximumLines = 8;
    public const float LabelColumnWidth = 200f;
    private const float Gap = 4f;

    /// <summary>What a number field needs beside its text: its border, its text's padding and room for the caret.</summary>
    private const float NumberTextAllowance = 20f;
    private const float NumberMinimumWidth = 48f;

    /// <summary>The widest a colour's hex is written: # and eight digits, each as wide as the widest digit.</summary>
    private const string WidestColorText = "#DDDDDDDD";

    /// <summary>The character a text box sized in characters (FieldEditorDescription.WidthInCharacters) makes room for each of.</summary>
    private const char WidestCharacter = 'W';
    private const string RevertLabel = "<";

    /// <summary>What a dropdown or picker shows while nothing is chosen -- a required value not given yet.</summary>
    public const string NoSelectionPlaceholder = "Select...";

    /// <summary>What a field that takes several choices shows while it has none.</summary>
    private const string NoneChosenPlaceholder = "None";

    /// <summary>A checkbox's fill while on -- the rows' own, and any editor checkbox beside them.</summary>
    public static Color ToggleOnColor => WindowPalette.ToggleOnColor;

    private readonly SpriteFontBase _font = services.FontService.GetFont(FontChrome.DefaultFontSize);
    private readonly FontStashTextMeasurer _labelMeasurer = services.FontService.GetTextMeasurer(services.FontService.GetFont(FontChrome.DefaultFontSize));

    /// <summary>The label as drawn: cut with "..." to the label column, so it never runs under the control.</summary>
    private TextLayout _labelLayout = TextLayout.Blank;

    private FieldEditorDescription _description = new(string.Empty, FieldValueKind.Text);
    private FieldValue _value;

    /// <summary>Whether ShowValue gave a value the editor doesn't show yet, since it has focus and may be typed in.</summary>
    private bool _isValueHeldBack;

    /// <summary>Whether the owner is answering this row (an edit, a revert or an action), so a value it shows now replaces even what is typed.</summary>
    private bool _isOwnerAnswering;
    private string _committedText = string.Empty;
    private Color _labelColor = WindowPalette.ControlLabelTextColor;
    private Element _editor = null!;
    private Button _revertButton = null!;
    private readonly List<Button> _actionButtons = [];
    private bool _revertRequested;
    private int? _actionRequested;
    private bool _isChangeMarked;
    private FormattedText? _changeNote;

    public FieldEditorDescription Description => _description;

    /// <summary>The control that edits the value -- what a caller focuses to take the player to this field.</summary>
    public Element Editor => _editor;

    /// <summary>Raised with the new value when the player commits one.</summary>
    public event Action<FieldValue>? Committed;

    /// <summary>Raised when the player presses the revert button, shown while SetChangeMarker offers one.</summary>
    public event Action? RevertRequested;

    /// <summary>Raised with its index when the player presses one of the row's action buttons (FieldEditorDescription.Actions).</summary>
    public event Action<int>? ActionRequested;

    /// <summary>The action buttons beside the control, in FieldEditorDescription.Actions' order; empty for a row without any.</summary>
    public IReadOnlyList<Button> ActionButtons => _actionButtons;

    /// <summary>Whether the row is marked as differing from what it is compared with.</summary>
    public bool IsChangeMarked => _isChangeMarked;

    /// <summary>The revert button: hidden unless SetChangeMarker offers one.</summary>
    public Button RevertButton => _revertButton;

    /// <summary>The height a row of description's kind takes.</summary>
    public static float HeightOf(FieldEditorDescription description) => description.Kind == FieldValueKind.MultilineText ? MultilineRowHeight : RowHeight;

    private bool IsTextKind => _description.Kind is FieldValueKind.Text or FieldValueKind.MultilineText or FieldValueKind.ReadOnlyText;

    public void Configure(FieldEditorDescription description, FieldValue value)
    {
        _description = description;
        _value = value;
        _committedText = IsTextKind ? value.Text : string.Empty;
        _isValueHeldBack = false;
        _isOwnerAnswering = false;
        _revertRequested = false;
        _actionRequested = null;
        _isChangeMarked = false;
        _changeNote = null;
        _problem = null;
        FitLabel();
        _labelColor = LabelColorFor(problem: null, isWarning: false);
    }

    /// <summary>Cuts the label to the room it has, with "..." only when it doesn't fit, and puts the whole label in the tooltip when it is cut; the tooltip mark's room is kept only when the row will have a tooltip, so a label with none uses the whole column.</summary>
    private void FitLabel()
    {
        var label = _description.Label;
        _labelLayout = _labelMeasurer.LayOut(label, LabelWidth, TextLayoutMode.SingleLineEllipsis);
        if (_labelLayout.IsCut || HasTooltipBesideLabel)
        {
            _labelLayout = _labelMeasurer.LayOut(label, System.Math.Max(1f, LabelWidth - TooltipIndicatorRoom), TextLayoutMode.SingleLineEllipsis);
        }

        TooltipText = ComposeTooltip();
    }

    /// <summary>Fits the label again after what its tooltip holds changed, and moves a label-only row's revert button to the new end of the label when the drawn label changed.</summary>
    private void RefitLabel()
    {
        var drawnBefore = DrawnLabel;
        FitLabel();
        if (_description.IsLabelOnly && DrawnLabel != drawnBefore && _revertButton is not null)
        {
            LayOut();
        }
    }

    /// <summary>Whether the row has a tooltip whatever room its label has: a problem, a change note, a hint or what an unset value means.</summary>
    private bool HasTooltipBesideLabel =>
        _problem is { IsEmpty: false } || _changeNote is { IsEmpty: false } || _description.Hint is { IsEmpty: false } || _description.Tooltip is { IsEmpty: false };

    private FormattedText? _problem;

    /// <summary>Colours the label for a problem with the value (null for none), and puts it in the label's tooltip.</summary>
    public void SetProblem(FormattedText? problem, bool isWarning)
    {
        _problem = problem;
        _labelColor = LabelColorFor(problem, isWarning);
        RefitLabel();
    }

    /// <summary>Marks the row as differing (a bar at its left edge) with note in its tooltip, and shows the revert button with revertTooltip -- none for null; unmarks it for isMarked false.</summary>
    public void SetChangeMarker(bool isMarked, FormattedText? note, FormattedText? revertTooltip)
    {
        _isChangeMarked = isMarked;
        _changeNote = isMarked ? note : null;
        RefitLabel();
        var showsRevert = isMarked && revertTooltip is not null;
        _revertButton.TooltipText = revertTooltip;
        if (_revertButton.IsVisible != showsRevert)
        {
            _revertButton.IsVisible = showsRevert;
        }
    }

    /// <summary>The label as drawn: the whole label, or its start with "..." when the label column can't hold it.</summary>
    public string DrawnLabel => _labelLayout.ShownText;

    /// <summary>The right end of the drawn label, at its line's top, where DrawContent puts it.</summary>
    protected internal override Vector2? TextEndPosition
    {
        get
        {
            if (_labelLayout.Text.IsEmpty)
            {
                return null;
            }

            var lineTop = (System.Math.Min(ContentSize.Y, RowHeight) - _font.LineHeight) / 2f;
            return ContentDrawOrigin + new Vector2(LabelLeft + _labelLayout.DrawnWidth, lineTop);
        }
    }

    /// <summary>Where the label starts: the inset and one indent per level.</summary>
    private float LabelLeft => FieldSectionHeader.TextInset + _description.Depth * FieldSectionHeader.IndentWidth;

    /// <summary>How wide the label may be drawn: the label column after its indent, less the gap before the control -- or, for a label-only row, the row after its indent, less its buttons'. FitLabel keeps the tooltip mark's room inside it when the row has a tooltip, so the mark never lands on what follows.</summary>
    private float LabelWidth => System.Math.Max(1f, (_description.IsLabelOnly ? ContentSize.X - ButtonsWidth : LabelColumnWidth) - LabelLeft - Gap);

    /// <summary>What the tooltip mark takes after the label: its gap and its own width.</summary>
    private static float TooltipIndicatorRoom => WindowChrome.TooltipIndicatorGap + WindowChrome.TooltipIndicatorSize;

    /// <summary>An action button's width: its label and room either side of it.</summary>
    private float ActionButtonWidth(FormattedText label) => _font.MeasureString(label.Text).X + 2f * ActionButtonTextPadding;

    private const float ActionButtonTextPadding = 6f;

    /// <summary>The revert button's place, which is kept whether it is shown or not.</summary>
    private const float ButtonsWidth = FieldSectionHeader.ButtonWidth + Gap;

    /// <summary>The whole label when it is drawn cut, then the problem, what it is compared with, the hint and what an unset value means -- whichever there are, the last after an empty line when a hint is above it.</summary>
    private FormattedText? ComposeTooltip() =>
        FieldTooltipText.Compose(_labelLayout.IsCut ? _description.Label : default(FormattedText?), _problem, _changeNote, _description.Hint, AfterHint(_description.Hint, _description.Tooltip));

    private static FormattedText? AfterHint(FormattedText? hint, FormattedText? tooltip) =>
        hint is { IsEmpty: false } && tooltip is { IsEmpty: false } shown ? FormattedText.Join("\n", [FormattedText.Empty, shown]) : tooltip;

    /// <summary>Shows the value as set from now on -- the owner wrote the first value of a field that was only its default.</summary>
    public void MarkSet()
    {
        if (_description.IsSet)
        {
            return;
        }

        _description = _description with { IsSet = true, Tooltip = null };
        _problem = null;
        RefitLabel();
        _labelColor = LabelColorFor(problem: null, isWarning: false);
    }

    /// <summary>Puts the committed value back over anything typed and not yet committed; false when nothing was.</summary>
    public bool RevertUncommitted() => _editor switch
    {
        SearchableChoiceField searchable => searchable.RevertTypedText(),
        NumericField numeric => numeric.RevertTypedText(),
        ColorField color => color.RevertTypedText(),
        TextBox textBox when _description.Kind is FieldValueKind.Text or FieldValueKind.MultilineText && textBox.OriginalText != _committedText => RevertText(textBox),
        _ => false,
    };

    /// <summary>Commits text typed into a text, number, colour or searchable field and not yet committed, as Enter would; false when nothing was.</summary>
    public bool CommitUncommitted()
    {
        switch (_editor)
        {
            case SearchableChoiceField searchable:
                return searchable.CommitTypedText();
            case NumericField numeric when numeric.HasTypedText:
                numeric.CommitTypedText();
                return true;
            case ColorField color when color.HasTypedText:
                color.CommitTypedText();
                return true;
            case NumericField or ColorField:
                return false;
            case TextBox textBox when _description.Kind is FieldValueKind.Text or FieldValueKind.MultilineText && textBox.OriginalText != _committedText:
                CommitText(textBox);
                return true;
            default:
                return false;
        }
    }

    /// <summary>Replaces what explains the value in the label's tooltip, for a value whose meaning changes with time (a frame shown as seconds from now).</summary>
    public void SetHint(FormattedText? hint)
    {
        if (_description.Hint == hint)
        {
            return;
        }

        _description = _description with { Hint = hint };
        RefitLabel();
    }

    /// <summary>Shows a new value that came from outside (the owner's data changed), raising nothing.</summary>
    /// <remarks>An editor that is typed in and has focus keeps its text and shows the value once focus leaves, except when the owner shows it in answer to this row's own event: an edit refused is put back at once.</remarks>
    public void ShowValue(FieldValue value)
    {
        _value = value;
        if (_editor is TextBox { IsFocused: true } && !_isOwnerAnswering)
        {
            _isValueHeldBack = true;
            return;
        }

        ShowInEditor(value);
    }

    private void ShowInEditor(FieldValue value)
    {
        _isValueHeldBack = false;
        switch (_editor)
        {
            case SearchableChoiceField searchable:
                searchable.SetValue(value.ChoiceIndex, value.Text);
                break;
            case NumericField numeric:
                numeric.SetValue(value.Number);
                break;
            case ColorField color:
                color.SetValue(value.Color);
                break;
            case TextBox textBox:
                _committedText = value.Text;
                if (textBox.OriginalText != value.Text)
                {
                    textBox.SetTextShowingStart(value.Text);
                }

                break;
            case TextWindow label:
                label.UpdateText(value.Text);
                FitHeightToValue();
                break;
            case Toggle toggle:
                toggle.SetIsOn(value.Boolean);
                break;
            case DropdownField dropdown:
                dropdown.SetSelectedIndex(value.ChoiceIndex);
                break;
            case MultiChoiceField multiChoice:
                multiChoice.SetChosen(value.ChoiceIndices ?? []);
                break;
            case TreeChoiceField tree:
                tree.SetChosen(ChosenIn(value));
                break;
        }
    }

    private void Commit(FieldValue value)
    {
        _value = value;
        _isValueHeldBack = false;
        AskOwner(() => Committed?.Invoke(value));
    }

    private void AskOwner(Action raise)
    {
        _isOwnerAnswering = true;
        try
        {
            raise();
        }
        finally
        {
            _isOwnerAnswering = false;
        }
    }


    private bool RevertText(TextBox textBox)
    {
        textBox.SetTextShowingStart(_committedText);
        return true;
    }

    /// <summary>The decimal places the number field shows: none for a whole number, whatever the description says.</summary>
    private int NumberDecimalPlaces => _description.Kind == FieldValueKind.Integer ? 0 : _description.DecimalPlaces;

    private string FormatNumber(double value) => value.ToString("F" + NumberDecimalPlaces.ToString(System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture);

    private Color LabelColorFor(FormattedText? problem, bool isWarning) =>
        problem is not null ? isWarning ? WindowPalette.WarningTextColor : WindowPalette.ProblemTextColor
        : _description.IsSet ? WindowPalette.ControlLabelTextColor : WindowPalette.DimmedLabelTextColor;

    public override void Initialize()
    {
        base.Initialize();

        _editor = CreateEditor();
        AddChild(_editor);
        if (IsTextKind && _editor is TextBox textBox)
        {
            textBox.SetTextShowingStart(_value.Text);
            if (_description.Kind == FieldValueKind.MultilineText)
            {
                textBox.TextChanged += _ => FitHeightToText();
            }
        }

        _revertButton = ElementPoolService.CreateElement<Button>(this, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = new Vector2(FieldSectionHeader.ButtonWidth, FieldSectionHeader.ButtonHeight), DisplayMode = ElementDisplayMode.Fixed },
        });
        _revertButton.SetText(RevertLabel);
        _revertButton.TakesTabFocus = false;
        _revertButton.Clicked += _ => _revertRequested = true;
        AddChild(_revertButton);
        _revertButton.IsVisible = false;
        _actionButtons.Clear();
        for (var index = 0; index < _description.Actions.Count && !_description.IsLabelOnly; index++)
        {
            var action = _description.Actions[index];
            var actionIndex = index;
            var button = ElementPoolService.CreateElement<Button>(this, new ElementOptions
            {
                Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = new Vector2(ActionButtonWidth(action.Label), FieldSectionHeader.ButtonHeight), DisplayMode = ElementDisplayMode.Fixed },
            });
            button.SetText(action.Label);
            button.TooltipText = action.Tooltip;
            button.TakesTabFocus = false;
            button.Enabled = action.Enabled;
            button.Clicked += _ => _actionRequested = actionIndex;
            AddChild(button);
            _actionButtons.Add(button);
        }

        if (_description.IsLabelOnly)
        {
            _editor.IsVisible = false;
        }

        ContentResized += _ => LayOut();
        LayOut();
    }

    /// <summary>
    /// The label column, then the control, then the revert button's place, which is kept whether it is shown or not so
    /// the control never moves. A label-only row has no control: its label takes the row, and the revert button stands
    /// right after the label as drawn.
    /// </summary>
    private void LayOut()
    {
        FitLabel();
        var buttonTop = (RowHeight - FieldSectionHeader.ButtonHeight) / 2f;
        var buttonSize = new Vector2(FieldSectionHeader.ButtonWidth, FieldSectionHeader.ButtonHeight);
        if (_description.IsLabelOnly)
        {
            var labelRight = LabelLeft + _labelLayout.DrawnWidth;
            _revertButton.SetBounds(new Vector2(labelRight + Gap, buttonTop), buttonSize);
            return;
        }

        var editorX = LabelColumnWidth;
        var actionWidth = _actionButtons.Sum(static button => button.CurrentSize.X + Gap);
        var availableWidth = System.Math.Max(1f, ContentSize.X - editorX - ButtonsWidth - actionWidth);
        var editorWidth = System.Math.Min(availableWidth, PreferredEditorWidth() ?? availableWidth);
        var editorSize = new Vector2(editorWidth, ContentSize.Y);
        _editor.SetMaximumSize(editorSize);
        _editor.SetBounds(new Vector2(editorX, 0), editorSize);
        var afterEditor = editorX + editorWidth + Gap;
        foreach (var button in _actionButtons)
        {
            var actionSize = new Vector2(button.CurrentSize.X, FieldSectionHeader.ButtonHeight);
            button.SetBounds(new Vector2(afterEditor, buttonTop), actionSize);
            afterEditor += actionSize.X + Gap;
        }

        _revertButton.SetBounds(new Vector2(afterEditor, buttonTop), buttonSize);
        FitHeightToValue();
        FitHeightToText();
    }

    /// <summary>Grows or shrinks a multi-line text row to the lines its box holds at its width -- at least two, at most MultilineMaximumLines -- when it is laid out and after every change to its text, so the row is the same height whichever came first.</summary>
    private void FitHeightToText()
    {
        if (_description.Kind != FieldValueKind.MultilineText || _editor is not TextBox textBox)
        {
            return;
        }

        var height = System.Math.Max(RowHeight, textBox.HeightForLines(MultilineMaximumLines)) + (CurrentSize.Y - ContentSize.Y);
        if (System.MathF.Abs(height - CurrentSize.Y) < 0.5f)
        {
            return;
        }

        var size = new Vector2(CurrentSize.X, height);
        SetMinimumSize(size);
        SetMaximumSize(size);
        SetFixedSize(size);
    }

    /// <summary>Grows or shrinks the row to the lines a read-only value wraps to -- a multi-line value (a definition, a list) takes as many as it needs, one line takes RowHeight. Any other kind keeps the height it was given.</summary>
    private void FitHeightToValue()
    {
        if (_description.Kind != FieldValueKind.ReadOnlyText || _description.IsLabelOnly || _editor is not TextWindow label)
        {
            return;
        }

        var lineCount = System.Math.Max(1, label.TextLayout.LineCount);
        var contentHeight = System.Math.Max(RowHeight, TextWindow.SingleLineHeight(label.ContentFont) + label.ContentFont.LineHeight * (lineCount - 1));
        var height = contentHeight + (CurrentSize.Y - ContentSize.Y);
        if (System.MathF.Abs(height - CurrentSize.Y) < 0.5f)
        {
            return;
        }

        var size = new Vector2(CurrentSize.X, height);
        SetMinimumSize(size);
        SetMaximumSize(size);
        SetFixedSize(size);
    }

    /// <summary>
    /// The width the control needs, for a control narrower than the row: a checkbox its own square, a number the widest
    /// value its limits allow (the minimum's sign included), a colour its hex and swatch, text sized in characters that
    /// many; null for one that takes the row's width.
    /// </summary>
    private float? PreferredEditorWidth()
    {
        switch (_description.Kind)
        {
            case FieldValueKind.Boolean:
                return Toggle.CheckboxSize;
            case FieldValueKind.Integer or FieldValueKind.Number:
                var widest = System.Math.Max(_font.MeasureString(FormatNumber(_description.Minimum)).X, _font.MeasureString(FormatNumber(_description.Maximum)).X);
                return System.Math.Max(NumberMinimumWidth, widest + NumberTextAllowance);
            case FieldValueKind.Color:
                return _font.MeasureString(WidestColorText).X + NumberTextAllowance + RowHeight;
            case FieldValueKind.Text when _description.WidthInCharacters is { } characters:
                return _font.MeasureString(new string(WidestCharacter, characters)).X + NumberTextAllowance;
            default:
                return null;
        }
    }

    private Element CreateEditor() => _description.Kind switch
    {
        FieldValueKind.ReadOnlyText => CreateValueLabel(),
        FieldValueKind.Text or FieldValueKind.MultilineText => CreateTextBox(),
        FieldValueKind.Integer or FieldValueKind.Number => CreateNumericField(),
        FieldValueKind.Boolean => CreateToggle(),
        FieldValueKind.Choice => CreateDropdownField(),
        FieldValueKind.SearchableChoice or FieldValueKind.MultiChoice when _description.ChoiceTree is { } nodes => CreateTreeChoiceField(nodes),
        FieldValueKind.SearchableChoice => CreateSearchableChoiceField(),
        FieldValueKind.MultiChoice => CreateMultiChoiceField(),
        _ => CreateColorField(),
    };

    private ElementOptions EditorOptions(bool showBorder = true, bool isMultiline = false, bool isTransparent = false) => new()
    {
        Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
        Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = new Vector2(1, HeightOf(_description)), DisplayMode = ElementDisplayMode.Fixed, IsTransparent = isTransparent },
        Chrome = new ElementChromeOptions { ShowBorder = showBorder, ShowTitle = false, CanUserScrollVertical = isMultiline },
        Content = new ElementContentOptions { ContentColor = WindowPalette.EditableControlBackground },
        Text = new TextOptions { TextColor = WindowPalette.BodyTextColor, Multiline = isMultiline },
    };

    /// <summary>A value that can't be changed, shown as a label on the row rather than in a control -- nothing to click, focus or tab to.</summary>
    private TextWindow CreateValueLabel() => ElementPoolService.CreateElement<TextWindow>(this, new ElementOptions
    {
        Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
        Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = new Vector2(1, RowHeight), DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true },
        Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
        Text = new TextOptions { Text = _value.Text, TextColor = WindowPalette.ControlLabelTextColor },
    });

    private TextBox CreateTextBox()
    {
        var textBox = ElementPoolService.CreateElement<TextBox>(this, EditorOptions(isMultiline: _description.Kind == FieldValueKind.MultilineText));
        textBox.GhostTextColor = WindowPalette.GhostTextOnLightColor;
        textBox.TextSubmitted += _ => CommitText(textBox);
        textBox.FocusChanged += _ =>
        {
            if (!textBox.IsFocused)
            {
                CommitText(textBox);
            }
        };

        return textBox;
    }

    private void CommitText(TextBox textBox)
    {
        if (textBox.OriginalText == _committedText)
        {
            return;
        }

        _committedText = textBox.OriginalText;
        Commit(FieldValue.OfText(_committedText));
    }

    private NumericField CreateNumericField()
    {
        var field = ElementPoolService.CreateElement<NumericField>(this, EditorOptions());
        field.Configure(_value.Number, _description.Minimum, _description.Maximum, _description.Step, NumberDecimalPlaces);
        field.ValueChanged += value => Commit(FieldValue.OfNumber(value));
        return field;
    }

    private Toggle CreateToggle()
    {
        var toggle = ElementPoolService.CreateElement<Toggle>(this, EditorOptions(showBorder: false, isTransparent: true));
        toggle.Configure(_value.Boolean, ToggleOnColor, WindowPalette.EditableControlBackground, isOn => Commit(FieldValue.OfBoolean(isOn)));
        return toggle;
    }

    private DropdownField CreateDropdownField()
    {
        var field = ElementPoolService.CreateElement<DropdownField>(this, EditorOptions());
        field.SetOptions(_description.Choices, _value.ChoiceIndex);
        field.Placeholder = NoSelectionPlaceholder;
        field.SelectionChanged += index => Commit(FieldValue.OfChoice(index, _description.Choices[index].Text));
        return field;
    }

    private SearchableChoiceField CreateSearchableChoiceField()
    {
        var field = ElementPoolService.CreateElement<SearchableChoiceField>(this, EditorOptions());
        field.Configure(_description.Choices, _value.ChoiceIndex, _description.AllowsFreeText, _value.Text);
        field.GhostText = NoSelectionPlaceholder;
        field.GhostTextColor = WindowPalette.GhostTextOnLightColor;
        field.Chosen += (index, text) => Commit(FieldValue.OfChoice(index, text));
        return field;
    }

    private MultiChoiceField CreateMultiChoiceField()
    {
        var field = ElementPoolService.CreateElement<MultiChoiceField>(this, EditorOptions());
        field.Configure(_description.Choices, _value.ChoiceIndices ?? []);
        field.Placeholder = NoneChosenPlaceholder;
        field.ChoicesChanged += indices => Commit(FieldValue.OfChoices(indices));
        return field;
    }

    private TreeChoiceField CreateTreeChoiceField(IReadOnlyList<TreeChoiceNode> nodes)
    {
        var allowsSeveral = _description.Kind == FieldValueKind.MultiChoice;
        var field = ElementPoolService.CreateElement<TreeChoiceField>(this, EditorOptions());
        field.Configure(nodes, allowsSeveral, ChosenIn(_value));
        field.Placeholder = allowsSeveral ? NoneChosenPlaceholder : NoSelectionPlaceholder;
        field.ChoicesChanged += indices => Commit(allowsSeveral ? FieldValue.OfChoices(indices) : FieldValue.OfChoice(indices[0], _description.Choices[indices[0]].Text));
        return field;
    }

    /// <summary>The indices value chooses, for a kind that takes one choice or several.</summary>
    private static IReadOnlyList<int> ChosenIn(FieldValue value) => value.ChoiceIndices ?? (value.ChoiceIndex >= 0 ? [value.ChoiceIndex] : []);

    private ColorField CreateColorField()
    {
        var field = ElementPoolService.CreateElement<ColorField>(this, EditorOptions());
        field.Configure(_value.Color);
        field.ValueChanged += color => Commit(FieldValue.OfColor(color));
        return field;
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        if (_isValueHeldBack && !_editor.IsFocused && _editor is not SearchableChoiceField { HasTypedText: true })
        {
            ShowInEditor(_value);
        }

        if (_revertRequested)
        {
            _revertRequested = false;
            AskOwner(() => RevertRequested?.Invoke());
        }

        if (_actionRequested is { } requested)
        {
            _actionRequested = null;
            AskOwner(() => ActionRequested?.Invoke(requested));
        }
    }

    public override void DrawContent(GameTime gameTime)
    {
        if (_isChangeMarked)
        {
            Render.Batch.FillRectangle(new Rectangle(0, 0, WindowPalette.ChangedValueMarkerWidth, (int)ContentSize.Y), WindowPalette.ChangedValueMarkerColor);
        }

        var labelPosition = LabelRenderer.GetLeftAlignedPosition(_font, new Vector2(LabelLeft, 0), new Vector2(LabelWidth, System.Math.Min(ContentSize.Y, RowHeight)));
        DrawTextLayout(_labelMeasurer, _labelLayout, labelPosition, _labelColor);
    }
}
