using Engine.Text;
using Microsoft.Xna.Framework;
using UIEngine.UI;
using UIEngine.UI.Chrome;
using UIEngine.UI.ColorPalettes;
using UIEngine.UI.Content;
using UIEngine.UI.Fields;
using UIEngine.UI.Filtering;

namespace Workshop;

/// <summary>The gallery's formatted example of every control that shows words.</summary>
public sealed partial class ControlGalleryTab
{
    private const int LongListRowCount = 5000;

    private static readonly FormattedText[] StyledChoices =
    [
        Styled("un[b]believ[/b]able"), Styled("[i]Italic[/i] choice"), Styled("[color=#C03000]Red[/color] choice"), Styled("[u]Under[/u][s]struck[/s]"), "Plain choice",
    ];

    private static readonly TooltipRow[] StyledRows =
    [
        new(Styled("[b]Bold[/b] left"), Styled("[color=#FFB040]orange[/color] right"), Color.White, MiddleText: Styled("[i]italic[/i] middle")),
        new(Styled("[u]Longer left text[/u]"), Styled("[s]12[/s] [b]24[/b]"), Color.LightSkyBlue, MiddleText: Styled("[b]bold[/b] middle")),
        TooltipRow.Divider(Color.Gray),
        new("Plain left", "Plain right", Color.White),
    ];

    private static readonly FormattedText StyledTooltip = Styled("A tooltip in [b]bold[/b], [i]italic[/i] and [color=#FFB040]orange[/color],\nwith [u]an underlined second line[/u].");
    private static readonly FormattedText StyledTooltipTitle = Styled("A [i]titled[/i] [color=#FFB040]tooltip[/color]");
    private static readonly FormattedText StyledCursorMessage = Styled("A [b]bold[/b] [color=#FFB040]message[/color]");
    private static readonly FormattedText StyledCursorLabel = Styled("A [i]formatted[/i] [color=#60C0FF]label[/color]");
    private static readonly FormattedText StyledMenuHeading = Styled("A [i]formatted[/i] heading");
    private static readonly FormattedText StyledMenuOption = Styled("Use [b]Fireball[/b]");
    private static readonly FormattedText StyledDisabledOption = Styled("[b]Grey[/b], even [color=#C03000]this[/color]");
    private static readonly FormattedText StyledSubmenuOption = Styled("[color=#C03000]More[/color] options");
    private static readonly FormattedText StyledDialogTitle = Styled("Disable [color=#FFB040]Fireball[/color]?");
    private static readonly FormattedText StyledDialogMessage = Styled("[b]Fireball[/b] is used by the [i]Scroll of Fireball[/i] and the [color=#C03000]Wand of Fireball[/color].");
    private static readonly FormattedText StyledDialogDefault = Styled("Replace [i]both[/i]");
    private static readonly FormattedText StyledDialogCancel = Styled("[color=#C03000]Cancel[/color]");

    private static readonly FormattedText StyledEditedText = Styled("Type inside [b]bold[/b], [i]italic[/i] and [color=#C03000]red[/color] words");
    private static readonly FormattedText StyledEditedLines = Styled(
        "Select from [b]this bold text, across the lines it wraps onto, to[/b] [i]incomprehensibilities[/i]" +
        "\nand [color=#C03000]the red line below it[/color], then copy it into Notepad.");

    /// <summary>Emoji of one, two, three and five code points, then a letter with an accent of its own.</summary>
    private const string EmojiText = "\U0001F600 ❤️ \U0001F44D\U0001F3FD \U0001F1FA\U0001F1F8 \U0001F468‍\U0001F469‍\U0001F467 é";

    private Tooltip _titledTooltip = null!;
    private Window _cursorTextWindow = null!;
    private CursorTextContent _cursorText = null!;
    private bool _holdsCursorText;

    /// <exception cref="ArgumentException">markup has a mistake.</exception>
    private static FormattedText Styled(string markup) =>
        FormattedText.TryParse(markup, out var text, out _) ? text : throw new ArgumentException($"The gallery's text has a markup mistake: {markup}", nameof(markup));

    private void AddFormattedControlsGroup(ref float y)
    {
        AddGroupHeading(ref y, Styled("[i]Formatted[/i] [color=#FFB040]controls[/color]"));
        OpenFormattedPopups();

        AddFormattedTextBoxes(ref y);
        AddFormattedButtonsAndToggles(ref y);
        AddFormattedFields(ref y);
        AddFormattedLists(ref y);
        AddFormattedLayout(ref y);
        AddFormattedPopups(ref y);
        AddFormattedFiltering(ref y);
    }

    private void AddFormattedTextBoxes(ref float y)
    {
        Add<TextBox>(ref y, "Styled text box", new Vector2(WideControlWidth, RowHeight), EditableLook, box => box.SetTextShowingStart(StyledEditedText));
        Add<TextBox>(ref y, "Styled, too long", new Vector2(FieldWidth / 2, RowHeight), EditableLook, box => box.SetTextShowingStart(StyledEditedText));
        Add<TextBox>(ref y, "Styled multiline", new Vector2(FieldWidth, RowHeight * 5), EditableLook, box => box.SetTextShowingStart(StyledEditedLines), multiline: true);
        Add<TextBox>(ref y, "Styled read-only", new Vector2(WideControlWidth, RowHeight), EditableLook, box =>
        {
            box.SetTextShowingStart(StyledEditedText);
            box.IsReadOnly = true;
        });
        Add<TextBox>(ref y, "Styled but masked", new Vector2(FieldWidth, RowHeight), EditableLook, box =>
        {
            box.SetTextShowingStart(Styled("s[b]ecr[/b]et"));
            box.MaskCharacter = PasswordMaskCharacter;
        });
        Add<TextBox>(ref y, "Emoji", new Vector2(FieldWidth, RowHeight), EditableLook, box => box.SetTextShowingStart(EmojiText));
    }

    private void AddFormattedButtonsAndToggles(ref float y)
    {
        Add<Button>(ref y, "Styled button", new Vector2(FieldWidth, RowHeight), EditableLook, control => control.SetText(Styled("[b]Bold[/b] [i]italic[/i] [color=#C03000]red[/color]")));

        var labelFont = _context.UiEngine.FontService.GetFont(FontChrome.DefaultFontSize);
        Add<Toggle>(ref y, "Styled toggle", new Vector2(FieldWidth, RowHeight), BareLook, toggle =>
        {
            toggle.Configure(true, FieldRow.ToggleOnColor, WindowPalette.EditableControlBackground, _ => { });
            toggle.SetLabel(Styled("Show [b]hidden[/b] [color=#FFB040]records[/color]"), labelFont, WindowPalette.ControlLabelTextColor);
        });

        ToggleListItem[] items = [new(Styled("[color=#FF7040]Fire[/color]"), true), new(Styled("[i]Frost[/i]"), false)];
        Add<ToggleList>(ref y, "Styled toggle list", new Vector2(FieldWidth, ToggleList.HeightFor(items.Length, hasAll: true, RowHeight)), BareLook, list =>
            list.Configure(items, Styled("[b]All[/b]"), WindowPalette.ControlLabelTextColor, FieldRow.ToggleOnColor, WindowPalette.EditableControlBackground, RowHeight));
    }

    private void AddFormattedFields(ref float y)
    {
        var dropdown = Add<DropdownField>(ref y, "Styled dropdown", new Vector2(FieldWidth, RowHeight), EditableLook);
        dropdown.Placeholder = Styled("Choose [b]one[/b]");
        dropdown.SetOptions(StyledChoices, -1);

        Add<SearchableChoiceField>(ref y, "Styled searchable choice", new Vector2(FieldWidth, RowHeight), EditableLook, field =>
        {
            field.Configure(StyledChoices, -1, allowsFreeText: false);
            field.GhostText = Styled("Type [b]believable[/b]");
            field.GhostTextColor = WindowPalette.GhostTextOnLightColor;
        });

        Add<MultiChoiceField>(ref y, "Styled multi-choice", new Vector2(FieldWidth, RowHeight), EditableLook, field => field.Configure(StyledChoices, [0, 2]));

        var row = AddFieldRow(ref y, new FieldEditorDescription(Styled("Field [b]row[/b] [color=#60C0FF]label[/color]"), FieldValueKind.Choice) { Choices = StyledChoices, Hint = Styled("A hint in [i]italic[/i]") }, FieldValue.OfChoice(0));
        row.SetChangeMarker(isMarked: true, Styled("Master: [s]12[/s]"), Styled("Back to [b]Master[/b]"));
        var problemRow = AddFieldRow(ref y, new FieldEditorDescription(Styled("Problem, [color=#60C0FF]with a label too long for its column[/color]"), FieldValueKind.Text), FieldValue.OfText("Value"));
        problemRow.SetProblem(Styled("A [b]problem[/b] with this [color=#FFB040]value[/color]"), isWarning: false);
    }

    private void AddFormattedLists(ref float y)
    {
        var listView = Add<ListView>(ref y, "Styled list, 5,000 rows", new Vector2(WideControlWidth, RowHeight * 8), FramedLook);
        listView.SetColumns([new ListViewColumn(Styled("[b]Bold[/b] name"), 160), new ListViewColumn(Styled("[i]Number[/i]"), 80), new ListViewColumn(Styled("Cut [u]short when it is too long[/u]"), 100)], showIconColumn: false);
        listView.SetRows([.. Enumerable.Range(1, LongListRowCount).Select(StyledListRow)]);

        Add<ListEditor>(ref y, "Styled add button", new Vector2(FieldWidth, RowHeight * 2), FramedLook, editor => editor.Configure(RowHeight, Styled("[b]A[/b][i]dd[/i]")));
    }

    /// <summary>A row whose name and number are formatted in every other row, so a sort that reads the formatting shows.</summary>
    private static ListViewRow StyledListRow(int index)
    {
        var number = index * 7919 % LongListRowCount;
        var isStyled = index % 2 == 0;
        FormattedText name = isStyled ? FormattedText.Format($"[b]Row[/b] [color=#C03000]{index:0000}[/color]") : $"Row {index:0000}";
        FormattedText shownNumber = isStyled ? FormattedText.Format($"[b]{number}[/b]") : number.ToString();
        return new ListViewRow([name, shownNumber, FormattedText.Format($"[i]A note[/i] about [u]row {index}[/u]")]);
    }

    private void AddFormattedLayout(ref float y)
    {
        Add<TextDivider>(ref y, "Styled divider", new Vector2(WideControlWidth, RowHeight), BareLook, divider =>
            divider.Configure(Styled("[b]Bold[/b], [i]italic[/i] and [color=#FFB040]orange[/color]"), WindowPalette.ScrollbarThumbHoverColor, widthFraction: 1f, textPosition: 0.25f));

        var header = Add<FieldSectionHeader>(ref y, "Styled section header", new Vector2(WideControlWidth, RowHeight), FramedLook, control =>
            control.Configure(Styled("[i]Effects[/i] [color=#FFB040](2)[/color]"), depth: 1, isCollapsible: true, isExpanded: false, [Styled("[b]Add[/b]"), "X"], hint: Styled("A [b]hint[/b]")));
        header.SetChangeMarker(isMarked: true, Styled("[i]Differs[/i] from Master"), hiddenChangeCount: 2, Styled("Back to [b]Master[/b]"));

        AddFormattedTabs(ref y);
    }

    /// <summary>A window with a formatted title, holding tabs with formatted labels.</summary>
    private void AddFormattedTabs(ref float y)
    {
        var size = new Vector2(WideControlWidth, RowHeight * 4);
        AddCaption(y, "Styled title and tabs");
        var window = _context.UiEngine.ElementPoolService.CreateElement<Window>(_window, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(CaptionWidth, y), Size = size, MaximumSize = size, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = true, TitleText = Styled("A [i]formatted[/i] [color=#FFB040]title[/color]") },
            Content = new ElementContentOptions { ContentColor = WindowPalette.PanelContentColor },
        });
        window.SetContent(new TabbedContent(
            [
                new TabbedContent.TabDefinition(Styled("[b]All[/b]"), new WrappedTextContent(this)),
                new TabbedContent.TabDefinition(Styled("[i]Sp[/i][color=#FFB040]ells[/color]"), new WrappedTextContent(this)),
                new TabbedContent.TabDefinition("Plain", new WrappedTextContent(this)),
            ],
            _context.UiEngine.ElementPoolService,
            _context.UiEngine.FontService));
        _window.AddChild(window);
        y += size.Y + RowGap;
    }

    /// <summary>A tab's content: the gallery's wrapped text.</summary>
    private sealed class WrappedTextContent(ControlGalleryTab gallery) : IElementContent
    {
        private Window _hostWindow = null!;

        public void Initialize(Window hostWindow)
        {
            _hostWindow = hostWindow;
            gallery.AddWrappedFormattedText(hostWindow, WrappedText, ElementDisplayMode.Fixed, hostWindow.ContentSize);
        }

        public void Update(GameTime gameTime)
        {
        }

        public void DrawContent(GameTime gameTime)
        {
        }

        public void Deactivate() => gallery._context.UiEngine.ElementPoolService.CloseAllChildren(_hostWindow);
    }

    private void AddFormattedPopups(ref float y)
    {
        Add<TooltipRowsElement>(ref y, "Styled rows", new Vector2(WideControlWidth, TooltipRowsElement.HeightFor(_context.UiEngine.FontService, StyledRows)), BareLook, rows => rows.Configure(StyledRows));

        Add<Button>(ref y, "Styled tooltip", new Vector2(FieldWidth / 2, RowHeight), EditableLook, control =>
        {
            control.SetText("Hover me");
            control.TooltipText = StyledTooltip;
        });

        var titledTooltipButton = Add<Button>(ref y, "Styled title and rows", new Vector2(FieldWidth / 2, RowHeight), EditableLook, control => control.SetText("Show or hide"));
        titledTooltipButton.Clicked += _ => ShowOrHideTitledTooltip(titledTooltipButton);

        var messageButton = Add<Button>(ref y, "Styled cursor message", new Vector2(FieldWidth / 2, RowHeight), EditableLook, control => control.SetText("Show"));
        messageButton.Clicked += _ => _cursorText.Show(StyledCursorMessage);

        var heldCursorTextButton = Add<Button>(ref y, "Styled cursor label", new Vector2(FieldWidth / 2, RowHeight), EditableLook, control => control.SetText("Show or hide"));
        heldCursorTextButton.Clicked += _ => ShowOrHideCursorText();

        var menuTarget = Add<Button>(ref y, "Styled context menu", new Vector2(FieldWidth / 2, RowHeight), EditableLook, control => control.SetText("Right-click me"));
        menuTarget.OnRightClicked = position => _context.ContextMenuController.Open(new Vector2(position.X, position.Y), StyledContextMenuOptions());

        var dialogButton = Add<Button>(ref y, "Styled dialog", new Vector2(FieldWidth / 2, RowHeight), EditableLook, control => control.SetText("Open dialog"));
        dialogButton.Clicked += _ => OpenStyledDialog();
    }

    /// <summary>Opens what the group's popups need: a tooltip of the gallery's own, which can have a title and rows, and the cursor's text.</summary>
    private void OpenFormattedPopups()
    {
        var elementPool = _context.UiEngine.ElementPoolService;
        _titledTooltip = elementPool.CreateElement<Tooltip>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, MaximumSize = PopupChrome.HoverPopupMaximumSize, DisplayMode = ElementDisplayMode.WrapContent, IsVisible = false },
            Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = true, CanUserFocus = false, CanUserClose = false },
        });
        _titledTooltip.Initialize();
        _context.Layers.Add(UiLayer.Tooltip, _titledTooltip);

        _cursorText = new CursorTextContent(_context.PointerState, _context.UiEngine.FontService);
        _holdsCursorText = false;
        _cursorTextWindow = elementPool.CreateElement<Window>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = Vector2.Zero, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
        });
        _cursorTextWindow.SetContent(_cursorText);
        _cursorTextWindow.Initialize();
        _context.Layers.Add(UiLayer.User, _cursorTextWindow);
    }

    private void CloseFormattedPopups()
    {
        _context.Layers.Remove(UiLayer.Tooltip, _titledTooltip);
        _titledTooltip.Close();
        _context.Layers.Remove(UiLayer.User, _cursorTextWindow);
        _cursorTextWindow.Close();
    }

    private void ShowOrHideTitledTooltip(Element beside)
    {
        if (_titledTooltip.IsVisible)
        {
            _titledTooltip.Hide();
            return;
        }

        _titledTooltip.ShowNear(beside.Rectangle, PopupAnchor.East, PopupChrome.ElementTooltipGap, StyledTooltip, StyledTooltipTitle, StyledRows, _tabArea);
    }

    private void ShowOrHideCursorText()
    {
        _holdsCursorText = !_holdsCursorText;
        if (!_holdsCursorText)
        {
            _cursorText.HideLabel(this);
            _cursorText.HidePersistent(this);
            return;
        }

        _cursorText.ShowLabel(this, StyledCursorLabel);
        _cursorText.ShowPersistent(this, StyledCursorMessage);
    }

    private static IReadOnlyList<DropdownOption> StyledContextMenuOptions() =>
    [
        DropdownOption.Header(StyledMenuHeading),
        new DropdownOption(StyledMenuOption, "F", Enabled: true, () => { }) { TooltipText = StyledTooltip },
        new DropdownOption(StyledDisabledOption, null, Enabled: false, () => { }),
        DropdownOption.Opening(StyledSubmenuOption, [new DropdownOption(StyledMenuOption, null, Enabled: true, () => { })]),
    ];

    private void OpenStyledDialog() =>
        ModalDialog.Show(_context.UiEngine.ElementPoolService, _context.Layers, _tabArea, new ModalDialogRequest(
            StyledDialogTitle,
            [new DialogButton(StyledDialogDefault, () => { }), new DialogButton(StyledDialogCancel, () => { })],
            CancelButtonIndex: 1)
        {
            DefaultButtonIndex = 0,
            Message = StyledDialogMessage,
        });

    private void AddFormattedFiltering(ref float y)
    {
        var filter = new ListFilter<GalleryFruit>(
        [
            new ListFilterGroup<GalleryFruit>("show", Styled("[i]Show only[/i]"), ListFilterGroupMatch.AllOf,
            [
                new ListFilterChoice<GalleryFruit>("show:ripe", Styled("[color=#C03000]Ripe[/color]"), static fruit => fruit.IsRipe) { TooltipText = Styled("[b]Ready[/b] to eat") },
                new ListFilterChoice<GalleryFruit>("show:bruised", Styled("[b]Br[/b]uised"), static fruit => fruit.IsBruised),
            ]),
        ]);
        filter.Selection.SetCheckedIds(["show:ripe", "show:bruised"]);
        var menuSource = new ListFilterMenuSource<GalleryFruit>(filter, static () => GalleryBasket);

        Add<ListFilterButton>(ref y, "Styled filter button", new Vector2(FieldWidth / 2, RowHeight), EditableLook, control => control.Configure(menuSource, Styled("[b]Fil[/b][i]ter[/i]")));
        AddFilterChips(ref y, "Styled filter chips", menuSource);

        Add<GridControl>(ref y, "Styled grid control", new Vector2(WideControlWidth, RowHeight), FramedLook, control => control.Configure(
            [Styled("[b]Name[/b]"), Styled("[i]Newest[/i]")],
            [(Styled("[color=#FFB040]Ripe[/color]"), false, _ => { })],
            Styled("[i]Search[/i]")));
    }
}
