using Microsoft.Xna.Framework;
using Presentation.UI.Inventory;
using UIEngine.Rendering;
using UIEngine.UI;

namespace Presentation.UI.Details;

/// <summary>One column of a ComparisonWindow: what it shows, or the line it shows instead, under an optional title.</summary>
/// <param name="Content">What the column shows; null shows Message instead.</param>
/// <param name="Title">The column's heading, above its first section; no heading row unless some column has one.</param>
/// <param name="Message">The line a column with no content shows where its header would be.</param>
public readonly record struct ComparisonColumn(IDetailsContent? Content, string? Title = null, string? Message = null);

/// <summary>Items or actions side by side: the baseline on the left, plain, and each compared one to its right, its lines numbered against the baseline and marked better or worse in a narrow column before it.</summary>
/// <remarks>
/// <para>
/// A top row holds Stop Comparison and the mode button (ShowsTopRow); then a row of column titles, when any column has one;
/// below, one row per section in DetailsSections' order, each holding every column's part, so every section starts at
/// the same height in every column. A section no column has takes no row. A column with no content shows its message in
/// the header's place: with nothing compared yet, the game's right side says how to choose (EmptyComparedText).
/// </para>
/// <para>
/// Every column shows the chosen mode, in its own text colours. A compared column's suffix is its difference from the
/// baseline, never a line's advanced-mode change, and the narrow column before it holds a green plus or a red minus
/// level with each of its lines that is better or worse than the baseline's (ComparisonLineStyles; nothing for an equal
/// or uncomparable line, and nothing at all while the baseline has no content); the baseline has neither. Tooltips are
/// each column's own, breakdowns included. Like the details windows, the host is WrapContent and tiles its rows
/// vertically, every line built to the column width Configure is given. The game compares one column at a time; the
/// Workshop's Compare Previews compare two (Draft and Unsaved, against Master).
/// </para>
/// </remarks>
public sealed class ComparisonWindow(ElementServices services, EffectTextNames names) : Window(services)
{
    /// <summary>The narrow column before each compared one, where its lines are marked better or worse.</summary>
    public const float MarkColumnWidth = 16f;

    /// <summary>How long each bar of a mark is.</summary>
    private const float MarkSize = 8f;

    private const float MarkThickness = 2f;

    public const string StopComparisonLabel = "Stop Comparison";

    public const string TopRowText = "Comparison";

    private readonly ActivatableDetailsSections _sections = new(services.ElementPoolService, services.FontService, names);
    private readonly List<ComparisonLineStyles> _comparedStyles = [];
    private readonly List<(Element Line, ComparisonMark Mark, float CenterX)> _marks = [];

    private ComparisonColumn _baseline;
    private bool _configured;
    private List<ComparisonColumn> _compared = [];
    private float _columnWidth;
    private bool _childrenReady;
    private DetailsMode _displayedMode;

    /// <summary>Settable late-bound: the mode the player chose; unset, every column is Advanced.</summary>
    public Func<DetailsMode>? ChosenMode { get; set; }

    /// <summary>Settable late-bound: the mode button's action -- no button when unset.</summary>
    public Action? OnModeToggleRequested { get; set; }

    /// <summary>Settable late-bound: Stop Comparison's action -- no button when unset.</summary>
    public Action? OnStopComparisonRequested { get; set; }

    /// <summary>Whether the top row (TopRowText and the buttons) is shown; a window with a title of its own leaves it out.</summary>
    public bool ShowsTopRow { get; set; } = true;

    /// <summary>What the right side says while nothing is compared (Configure with a content and ShowCompared).</summary>
    public string EmptyComparedText { get; set; } = "Hover to preview, click to choose.";

    /// <summary>The mode every column shows.</summary>
    public DetailsMode ShownMode => ChosenMode?.Invoke() ?? DetailsMode.Advanced;

    /// <summary>The baseline's content, or null before Configure or for a baseline showing a message.</summary>
    public IDetailsContent? Baseline => _baseline.Content;

    /// <summary>The first compared column's content, or null while it shows a message.</summary>
    public IDetailsContent? Compared => _compared.Count > 0 ? _compared[0].Content : null;

    /// <summary>The compared columns' marked lines, each with its mark and the centre of the narrow column it is drawn in, in content coordinates.</summary>
    public IReadOnlyList<(Element Line, ComparisonMark Mark, float CenterX)> Marks => _marks;

    /// <summary>The width of the window's content: the baseline and comparedCount compared columns, each with its mark column.</summary>
    public static float ContentWidthFor(float columnWidth, int comparedCount = 1) => columnWidth * (1 + comparedCount) + MarkColumnWidth * comparedCount;

    /// <summary>Shows baseline on the left and compared (or EmptyComparedText) on the right, every line built to columnWidth -- safe before the first Initialize (the build waits for it) and after (rebuilds at once).</summary>
    public void Configure(IDetailsContent baseline, IDetailsContent? compared, float columnWidth) =>
        Configure(new ComparisonColumn(baseline), [ComparedColumnOf(compared)], columnWidth);

    /// <summary>Shows baseline at the left and each of compared to its right, every line built to columnWidth -- safe before the first Initialize (the build waits for it) and after (rebuilds at once).</summary>
    public void Configure(ComparisonColumn baseline, IReadOnlyList<ComparisonColumn> compared, float columnWidth)
    {
        _baseline = baseline;
        _compared = [.. compared];
        _columnWidth = columnWidth;
        _configured = true;
        RebuildIfReady();
    }

    /// <summary>Shows compared in the first compared column (null: EmptyComparedText), the baseline unchanged.</summary>
    public void ShowCompared(IDetailsContent? compared)
    {
        if (_compared.Count == 0)
        {
            _compared.Add(default);
        }

        _compared[0] = ComparedColumnOf(compared);
        RebuildIfReady();
    }

    private ComparisonColumn ComparedColumnOf(IDetailsContent? compared) => new(compared, Message: compared is null ? EmptyComparedText : null);

    /// <summary>Rebuilds when any column's state or values as used change, or the mode is switched.</summary>
    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        if (_childrenReady && _configured && (AnyContentChanged() || ShownMode != _displayedMode))
        {
            Rebuild();
        }
    }

    private bool AnyContentChanged()
    {
        if (_baseline.Content?.HasChanged() == true)
        {
            return true;
        }

        foreach (var column in _compared)
        {
            if (column.Content?.HasChanged() == true)
            {
                return true;
            }
        }

        return false;
    }

    protected override void OnChildrenInitialized()
    {
        base.OnChildrenInitialized();
        _childrenReady = true;

        Rebuild();
    }

    private void RebuildIfReady()
    {
        if (_childrenReady)
        {
            Rebuild();
        }
    }

    private void Rebuild()
    {
        _marks.Clear();
        ElementPoolService.CloseAllChildren(this);

        if (!_configured)
        {
            return;
        }

        _displayedMode = ShownMode;
        _baseline.Content?.Refresh();
        while (_comparedStyles.Count < _compared.Count)
        {
            _comparedStyles.Add(new ComparisonLineStyles(names));
        }

        var columns = new DetailsColumn[_compared.Count + 1];
        columns[0] = new DetailsColumn(_displayedMode, ComparisonLineStyles.Plain, []);
        for (var index = 0; index < _compared.Count; index++)
        {
            _compared[index].Content?.Refresh();
            var styles = _comparedStyles[index];
            styles.Clear();
            if (_baseline.Content is { } baseline)
            {
                styles.SetBaseline(baseline.Definition, baseline.Preview, _displayedMode);
            }

            columns[index + 1] = new DetailsColumn(_displayedMode, _baseline.Content is null ? ComparisonLineStyles.Plain : styles.Resolve, []);
        }

        if (ShowsTopRow)
        {
            _sections.BuildButtonRow(this, ContentWidthFor(_columnWidth, _compared.Count), TopRowText, TopRowButtons());
        }

        BuildTitleRow();
        foreach (var section in DetailsSections.InOrder)
        {
            BuildSectionRow(section, columns);
        }
    }

    /// <summary>Stop Comparison, then the mode button.</summary>
    private List<(string Label, Action OnClicked)> TopRowButtons()
    {
        var buttons = new List<(string Label, Action OnClicked)>(2);
        if (OnStopComparisonRequested is { } stopComparison)
        {
            buttons.Add((StopComparisonLabel, stopComparison));
        }

        if (OnModeToggleRequested is { } toggleMode)
        {
            buttons.Add((ItemDetailsWindow.ModeButtonLabel(_displayedMode), toggleMode));
        }

        return buttons;
    }

    /// <summary>The columns' titles, each above its column -- no row when no column has one.</summary>
    private void BuildTitleRow()
    {
        if (_baseline.Title is null && !_compared.Exists(static column => column.Title is not null))
        {
            return;
        }

        var row = CreateRow();
        for (var index = 0; index <= _compared.Count; index++)
        {
            var column = index == 0 ? _baseline : _compared[index - 1];
            var host = CreateColumn(row, ColumnLeft(index));
            if (column.Title is { } title)
            {
                _sections.BuildFixedTextLine(host, _columnWidth, title, ActivatableDetailsSections.BodyTextColor);
            }
        }

        AddChild(row);
    }

    /// <summary>section's row: each column's part at its place -- left out when no column has the section.</summary>
    private void BuildSectionRow(DetailsSection section, DetailsColumn[] columns)
    {
        var row = CreateRow();
        var hosts = new Window[_compared.Count + 1];
        var anyFilled = false;
        for (var index = 0; index <= _compared.Count; index++)
        {
            var column = index == 0 ? _baseline : _compared[index - 1];
            var host = CreateColumn(row, ColumnLeft(index));
            hosts[index] = host;
            if (column.Content is { } content)
            {
                content.Build(section, host, _columnWidth, columns[index]);
            }
            else if (section == DetailsSection.Header && column.Message is { } message)
            {
                _sections.BuildWrappingTextLine(host, _columnWidth, message);
            }

            anyFilled |= host.ChildElements.Count > 0;
        }

        if (!anyFilled)
        {
            ElementPoolService.CloseElement(row);
            return;
        }

        AddChild(row);
        for (var index = 1; index < hosts.Length; index++)
        {
            CollectMarks(hosts[index], ColumnLeft(index) - MarkColumnWidth / 2f);
        }
    }

    /// <summary>Where column index starts: the baseline at 0, each compared one a column and a mark column after the one before.</summary>
    private float ColumnLeft(int index) => index * (_columnWidth + MarkColumnWidth);

    /// <summary>Each marked line in element, with its mark, drawn level with it at centerX.</summary>
    private void CollectMarks(Element element, float centerX)
    {
        foreach (var child in element.ChildElements)
        {
            if (child.Tag is ComparisonMark mark)
            {
                _marks.Add((child, mark, centerX));
            }

            CollectMarks(child, centerX);
        }
    }

    /// <summary>A green plus or a red minus in the mark column, level with each marked line.</summary>
    public override void DrawContent(GameTime gameTime)
    {
        base.DrawContent(gameTime);

        var batch = Render.Batch;
        foreach (var (line, mark, centerX) in _marks)
        {
            var lineRectangle = ToContentLocal(line.Rectangle);
            var center = new Vector2(centerX, lineRectangle.Center.Y);
            var color = mark == ComparisonMark.Better ? ActivatableDetailsSections.BuffColor : ActivatableDetailsSections.DebuffColor;
            batch.FillRectangle(BarAt(center, new Vector2(MarkSize, MarkThickness)), color);
            if (mark == ComparisonMark.Better)
            {
                batch.FillRectangle(BarAt(center, new Vector2(MarkThickness, MarkSize)), color);
            }
        }
    }

    private static Rectangle BarAt(Vector2 center, Vector2 size) =>
        new((int)MathF.Round(center.X - size.X / 2f), (int)MathF.Round(center.Y - size.Y / 2f), (int)size.X, (int)size.Y);

    private Window CreateRow()
    {
        var row = ElementPoolService.CreateElement<Window>(this, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { MaximumSize = new Vector2(ContentWidthFor(_columnWidth, _compared.Count), ActivatableDetailsSections.MaximumTextRowHeight), DisplayMode = ElementDisplayMode.WrapContent },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
        });
        row.ContentPadding = Vector2.Zero;
        return row;
    }

    private Window CreateColumn(Window row, float x)
    {
        var column = ElementPoolService.CreateElement<Window>(row, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(x, 0f), MaximumSize = new Vector2(_columnWidth, ActivatableDetailsSections.MaximumTextRowHeight), DisplayMode = ElementDisplayMode.WrapContent },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
        });
        column.ContentPadding = Vector2.Zero;
        row.AddChild(column);
        return column;
    }
}
