using System.Globalization;
using Engine.Text;
using FontStashSharp;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.Fonts;
using UIEngine.Rendering;
using UIEngine.UI.ColorPalettes;

namespace UIEngine.UI.Trees;

/// <summary>One node's row in a TreeView: its branch marker, its checkbox where several can be chosen, its label and its end text.</summary>
/// <remarks>The view holds everything a row shows.</remarks>
public sealed class TreeRow(ElementServices services)
    : MarkedChoiceElement(services)
{
    internal const float MarkerWidth = 14f;

    private const float LeftInset = 4f;
    private const float RightInset = 10f;
    private const float EndTextGap = 6f;
    private const string OpenMarker = "-";
    private const string ClosedMarker = "+";

    private TreeView? _view;
    private FontStashTextMeasurer _markerMeasurer = null!;
    private Color _textColor;
    private Label? _label;
    private Label? _countLabel;

    /// <summary>The node's place in the tree's list of nodes.</summary>
    public int NodeIndex { get; private set; }

    public bool HasCheckbox { get; private set; }

    /// <summary>Whether choosing it would leave nothing, so it can't be chosen (TreeView.Configure's countOf); its branch still opens and closes.</summary>
    public bool IsDimmed { get; private set; }

    public override bool IsTabStop => _view is { } view && view.TabStopIndex == NodeIndex;

    public override bool IsTabStart => true;

    internal override bool SharesTabStopWith(Element other) => other is TreeRow row && row != this && row._view == _view;

    public override bool TakesTypedText => true;

    protected override float MarkSide => FlatCheckboxRenderer.Side;

    protected override float LeadingTileInset => HasCheckbox ? FlatCheckboxRenderer.Reserve : 0f;

    /// <summary>Keeps the end text, or a cut label, clear of the scrollbar.</summary>
    protected override float TrailingTileInset => RightInset;

    protected override bool HighlightsItsText => !HasCheckbox;

    /// <summary>Around the checkbox, or the whole row where there is none.</summary>
    protected internal override Rectangle? FocusBorderRectangle => HasCheckbox ? base.FocusBorderRectangle : Rectangle;

    /// <summary>The branch marker's space, in content coordinates.</summary>
    internal Rectangle MarkerRectangle => new((int)(ContentIndent - MarkerWidth), 0, (int)MarkerWidth, (int)ContentSize.Y);

    internal static float IndentOf(int depth) => LeftInset + (depth + 1) * MarkerWidth;

    public override void Build(Element? parent, ElementOptions options)
    {
        base.Build(parent, options);

        _view = null;
        HasCheckbox = false;
        IsDimmed = false;
        _label = null;
        _countLabel = null;
    }

    internal void Configure(TreeView view, int nodeIndex, TreeChoiceNode node, bool hasCheckbox, SpriteFontBase font, Color textColor, bool hasCount = false)
    {
        _view = view;
        NodeIndex = nodeIndex;
        HasCheckbox = hasCheckbox;
        _markerMeasurer = FontService.GetTextMeasurer(font);
        _textColor = textColor;
        TooltipText = node.Tooltip;
        var label = AddLabel(node.Label, font, new ElementLayoutOptions { FillsRemaining = true, SpacingAfter = EndTextGap });
        label.ShowsFullTextWhenCut = node.Tooltip is null;
        _label = label;
        if (node.EndText is { } endText)
        {
            AddLabel(endText, font, new ElementLayoutOptions());
        }
        else if (hasCount)
        {
            _countLabel = AddLabel(FormattedText.Empty, font, new ElementLayoutOptions());
        }
    }

    /// <summary>Shows count at the row's end, dimming the row at 0; null for none.</summary>
    internal void ShowCount(int? count)
    {
        IsDimmed = count == 0;
        ShowsHoverHighlight = !IsDimmed;
        var color = IsDimmed ? WindowPalette.DisabledContentColor : _textColor;
        if (_label is { } label)
        {
            label.TextColor = color;
        }

        if (_countLabel is { } countLabel)
        {
            countLabel.TextColor = color;
            countLabel.SetText(count is { } shown ? shown.ToString(CultureInfo.InvariantCulture) : FormattedText.Empty);
        }
    }

    protected override bool OnContentClickAction(Point mousePosition)
    {
        if (_view is not { } view)
        {
            return false;
        }

        view.SetCurrent(NodeIndex);
        var position = ToContentLocal(new Vector2(mousePosition.X, mousePosition.Y));
        if (MarkerRectangle.Contains((int)position.X, (int)position.Y) && view.Choices.HasChildren(NodeIndex))
        {
            view.ToggleOpen(NodeIndex);
            return true;
        }

        view.Activate(NodeIndex);
        return true;
    }

    protected override bool OnKeyPressAction(Keys key) =>
        _view is { } view && view.TryKey(this, key) || base.OnKeyPressAction(key);

    protected override void OnTextInputAction(string text) => _view?.TypeAhead(this, text);

    protected override void OnActivated() => _view?.Activate(NodeIndex);

    /// <summary>The fill marking the chosen row where rows have no checkbox, under the hover shade.</summary>
    protected internal override void AddHighlightsUnderContent(List<ElementHighlight> highlights)
    {
        if (!HasCheckbox && _view is { } view && view.Choices.IsChosen(NodeIndex))
        {
            highlights.Add(ElementHighlight.Fill(WindowPalette.HighlightColor));
        }

        base.AddHighlightsUnderContent(highlights);
    }

    public override void DrawContent(GameTime gameTime)
    {
        if (_view is not { } view)
        {
            return;
        }

        var batch = Render.Batch;
        if (view.Choices.HasChildren(NodeIndex))
        {
            var marker = MarkerRectangle;
            LabelRenderer.DrawCentered(batch, _markerMeasurer, view.Choices.IsOpen(NodeIndex) ? OpenMarker : ClosedMarker, new Vector2(marker.X, marker.Y), new Vector2(marker.Width, marker.Height), _textColor);
        }

        if (!HasCheckbox)
        {
            return;
        }

        var box = MarkRectangle();
        FlatCheckboxRenderer.DrawBox(batch, box, isEnabled: !IsDimmed);
        DrawHoverHighlight(box);
        if (view.Choices.IsChosen(NodeIndex))
        {
            FlatCheckboxRenderer.DrawMark(batch, box, isEnabled: !IsDimmed);
        }
    }

    private Label AddLabel(FormattedText text, SpriteFontBase font, ElementLayoutOptions layout)
    {
        var label = ElementPoolService.CreateElement<Label>(this, new ElementOptions
        {
            Layout = layout,
            Text = new TextOptions { Text = text, TextColor = _textColor },
        });
        label.SetFont(font);
        AddChild(label);
        return label;
    }
}
