using Engine.Text;
using Microsoft.Xna.Framework;
using UIEngine.UI.ColorPalettes;

namespace UIEngine.UI;

/// <summary>
/// One extra line drawn below a Tooltip's wrapped body text -- LeftText flush left, RightText
/// flush right, both in Color. RightText empty
/// draws as a plain single-column line (a refusal, say). MiddleText, when non-empty,
/// draws left-aligned in a third column between the two -- a range column in a table, say -- at a shared column start computed across every
/// row in the block that uses one, so the ranges line up regardless of each row's own LeftText
/// length. IsDivider true draws a thin horizontal rule in Color instead of any text (LeftText/
/// MiddleText/RightText ignored) -- see Divider below. GlowColor, when set, draws an inner-fade
/// glow (GlowRenderer.InteriorFade) around this row's own bounds in that color -- marking the
/// current row of a table without colouring its text. A TooltipRowsElement draws it at GlowAnimation's
/// strength, its pulse restarting whenever its rows change; a Tooltip draws it steady.
/// </summary>
/// <remarks>Color is the colour of text with none of its own.</remarks>
public readonly record struct TooltipRow(FormattedText LeftText, FormattedText RightText, Color Color, bool IsDivider = false, Color? GlowColor = null, FormattedText MiddleText = default, GlowAnimation GlowAnimation = default)
{
    public static TooltipRow Divider(Color color) => new(string.Empty, string.Empty, color, IsDivider: true);
}

/// <summary>
/// A single persistent, pooled-style TextWindow shown/hidden via IsVisible (rather than
/// created/closed per popup) and positioned relative to whatever triggered it -- one of the 8
/// PopupAnchor compass directions plus a pixel gap, resolved by PopupPositioning. Always a
/// top-level element (parent null), deliberately -- a child is measured within the space its
/// parent offers it (parent.ContentSize - RelativePosition, see ComputeChildAvailableSize), which is
/// fine for content meant to stay inside its parent but structurally incompatible with a popup that's
/// meant to float outside it (East of a header/row near the parent's right edge would shrink to
/// nothing). Being top-level sidesteps that entirely -- RelativePosition is already the absolute
/// screen position, and a root is offered exactly its MaximumSize, the position-independent cap
/// TooltipController.Show sets.
///
/// Added to UiLayer.Tooltip, the topmost tier, so this always draws over whatever window or menu
/// it's describing without needing to reorder itself against that tier. It is only to be read: the
/// pointer passes through it, and it has no controls, context menu or tooltip of its own (see
/// TooltipContentRule).
/// </summary>
public sealed class Tooltip(ElementServices services)
    : TextWindow(services)
{
    /// <summary>TextWindow's own default (WindowPalette.BodyTextColor, Black) reads fine against a light content background -- every Tooltip popup instead sits on WindowPalette.PanelBackgroundColor's dark fill, where black text is illegible. No caller currently opts out with its own explicit TextOptions.TextColor, but this still only overrides the fallback, not an explicit choice.</summary>
    public override void Build(Element? parent, ElementOptions options)
    {
        base.Build(parent, options);

        TextColor = options.Text?.TextColor ?? WindowPalette.TitleTextColor;
        SetContentColor(options.Content?.ContentColor ?? WindowPalette.PanelBackgroundColor);
        SetGlow(true, WindowPalette.TooltipGlow, GlowMode.ExteriorFade, GlowAnimation.Static);

        // Forces RequiresContentViewport for every Tooltip, whatever chrome the caller passed: the
        // body text and rows are then clipped to the viewport, the path multi-line TextWindows
        // render cleanly through. MaximumSize is generous enough that content never needs to
        // scroll, so the scrollbar stays hidden.
        CanUserScrollVertical = true;
        ScrollbarVisibility = ScrollbarVisibility.Hidden;
    }

    /// <summary>
    /// Repositions and shows this popup next to target -- a titleText bar only if titleText is
    /// supplied (toggled per call, since one shared instance shows popups with and without one).
    /// Call every frame the same thing should stay hovered -- cheap no-op churn. rows is the same
    /// "only if supplied" shape as titleText; omitting it clears any rows this pooled instance still
    /// carries from an earlier call.
    /// </summary>
    /// <param name="screenBounds">The screen to keep the popup inside; the graphics device's viewport when null.</param>
    /// <remarks>
    /// Re-wraps and re-lays-out only when what it shows or how it is sized changed since the last layout, and moves only
    /// when the position changed -- both relayout the whole popup, and callers repeat the same call every frame (with
    /// freshly built strings and rows, so the comparison is by value).
    /// </remarks>
    public void ShowNear(Rectangle target, PopupAnchor anchor, Vector2 gap, FormattedText bodyText, FormattedText? titleText = null, IReadOnlyList<TooltipRow>? rows = null, Rectangle? screenBounds = null)
    {
        PlaceNear(target, anchor, gap, bodyText, titleText, rows, screenBounds);
        IsVisible = true;
    }

    /// <summary>Lays out and places the popup as ShowNear does, leaving whether it is visible as it was.</summary>
    internal void PlaceNear(Rectangle target, PopupAnchor anchor, Vector2 gap, FormattedText bodyText, FormattedText? titleText, IReadOnlyList<TooltipRow>? rows, Rectangle? screenBounds)
    {
        if (!IsLaidOutFor(bodyText, titleText, rows))
        {
            _headerState.ShowHeader = titleText is not null;
            TitleText = titleText ?? FormattedText.Empty;
            _rowBlock.Set(FontService.GetTextMeasurer(ContentFont), rows);
            FormattedText = bodyText;

            // Not UpdateText: the body may be unchanged while the title, rows or sizing changed, and this is the one
            // layout for all of them.
            RelayoutText();
        }

        var position = PopupPositioning.GetPositionWithinBounds(target, CurrentSize, anchor, gap, screenBounds ?? Render.GraphicsDevice.Viewport.Bounds);
        if (position != RelativePosition)
        {
            SetRelativePosition(position);
        }
    }

    public void Hide() => IsVisible = false;

    /// <summary>Whether the last layout already shows exactly this text, title and rows at the current maximum size and width mode.</summary>
    private bool IsLaidOutFor(FormattedText bodyText, FormattedText? titleText, IReadOnlyList<TooltipRow>? rows) =>
        _hasLaidOut &&
        _laidOutMaximumSize == EffectiveMaximumSize &&
        _laidOutUseFixedWidth == UseFixedWidth &&
        _headerState.ShowHeader == (titleText is not null) &&
        TitleText == (titleText ?? FormattedText.Empty) &&
        FormattedText == bodyText &&
        _rowBlock.Shows(rows);

    private bool _hasLaidOut;
    private Vector2 _laidOutMaximumSize;
    private bool _laidOutUseFixedWidth;

    /// <summary>The rows shown below the body text, with what was measured from them.</summary>
    private readonly TooltipRowBlock _rowBlock = new();

    /// <summary>The rows shown under the body, in order.</summary>
    internal IReadOnlyList<TooltipRow> Rows => _rowBlock.Rows;

    /// <summary>
    /// Extra lines drawn below the wrapped body text, one per TooltipRow, each in its own color -- a table
    /// under a description, say. A row of LeftText alone widens the popup and wraps at its maximum width. Drawn by the row block in DrawContent below, not with the body
    /// text, since a row has columns. null (or empty) clears them. Normally set via ShowNear,
    /// not called directly -- exposed separately so RecalculateWrapContentSize/DrawContent below
    /// have one clear source of truth to read. Re-lays-out the popup when the rows differ from
    /// those shown, since they change its size.
    /// </summary>
    public void SetRows(IReadOnlyList<TooltipRow>? rows)
    {
        if (_rowBlock.Shows(rows))
        {
            return;
        }

        _rowBlock.Set(FontService.GetTextMeasurer(ContentFont), rows);
        RelayoutText();
    }


    /// <summary>
    /// True pins width to MaximumSize.X, only height auto-grows -- for a summary popup
    /// pinned to a fixed width. False
    /// (the default) lets width shrink to content like a normal WrapContent TextWindow, bounded
    /// by MaximumSize. A settable property, not a subclass override:
    /// every Tooltip is a plain instance driven by whatever owns its hover state.
    /// </summary>
    public bool UseFixedWidth { get; set; }

    /// <summary>Margin around the whole row block on all 4 sides (independent of LinePadding, which is TextWindow's own body-text margin) -- the row block needs room from the tooltip's edges, not just from the body text above it.</summary>
    private const float RowPadding = 2f;

    /// <summary>What a row's width leaves of the content's, both sides together.</summary>
    private static float RowInsetDoubled => (LinePadding + RowPadding) * 2;

    /// <summary>
    /// Flat extra box width whenever rows are present -- RowPadding's own left+right inset
    /// (4px) alone leaves a right-hand column too tight. Not applied when rows are absent (a
    /// plain description-only tooltip doesn't need it).
    /// </summary>
    private const float ExtraWidthForRows = 8f;

    protected override void RecalculateWrapContentSize()
    {
        base.RecalculateWrapContentSize();

        _hasLaidOut = true;
        _laidOutMaximumSize = EffectiveMaximumSize;
        _laidOutUseFixedWidth = UseFixedWidth;

        // Extends the sizing by the rows' own height, a LinePadding gap above the whole
        // block (see DrawContent's matching offset), and RowPadding on top and bottom of the block
        // -- has to run before the UseFixedWidth block below since that block only ever touches X,
        // never Y. RowPadding's own top+bottom contribution here is exactly the "4px taller"
        // this needed -- ExtraWidthForRows carries the analogous width-side growth instead of
        // adding a second flat height constant here.
        if (_rowBlock.Count > 0)
        {
            var fontMeasurer = FontService.GetTextMeasurer(ContentFont);
            var maximumContentWidth = EffectiveMaximumSize.X - BorderInsetDoubled.X;
            var widthForSingleColumnRows = System.Math.Min(MathF.Ceiling(_rowBlock.WidestSingleColumnRow(fontMeasurer)) + RowInsetDoubled, maximumContentWidth);
            var addedWidth = System.Math.Max(ExtraWidthForRows, widthForSingleColumnRows - _contentState.Size.X);
            _contentState.Size.X += addedWidth;
            _contentState.BackgroundSize.X += addedWidth;
            _geometry.CurrentSize.X += addedWidth;
            if (_headerState.ShowHeader)
            {
                _headerState.Size = new Vector2(_contentState.Size.X, _headerState.Size.Y);
            }

            _rowBlock.WrapTo(fontMeasurer, (UseFixedWidth ? maximumContentWidth : _contentState.Size.X) - RowInsetDoubled);
            var rowsHeight = LinePadding + RowPadding * 2 + _rowBlock.HeightIn(ContentFont);
            _contentState.Size.Y += rowsHeight;
            _contentState.BackgroundSize.Y += rowsHeight;
            _geometry.CurrentSize.Y += rowsHeight;
        }

        if (!UseFixedWidth)
        {
            return;
        }

        // Re-pins width to MaximumSize.X after the base class's shrink-to-widest-line pass above.
        var fixedWidth = EffectiveMaximumSize.X;
        var fixedContentWidth = fixedWidth - BorderInsetDoubled.X;
        _contentState.Size.X = fixedContentWidth;
        _contentState.BackgroundSize.X = fixedContentWidth;
        _geometry.CurrentSize.X = fixedWidth;

        if (_headerState.ShowHeader)
        {
            _headerState.Size = new Vector2(fixedContentWidth, _headerState.Size.Y);
        }
    }

    /// <summary>
    /// Draws the inherited body text unchanged, then -- only if SetRows gave it something -- one
    /// more line per row directly beneath it, each RowPadding-inset from the block's own left/right
    /// edges: LeftText/RightText flush to either inset edge for a plain row (RightText empty draws
    /// as a single-column line), a thin horizontal rule for IsDivider, and an inner-fade glow around
    /// the row's own bounds when GlowColor is set.
    /// </summary>
    public override void DrawContent(GameTime gameTime)
    {
        base.DrawContent(gameTime);

        var blockTopLeft = new Vector2(LinePadding + RowPadding, TextLayout.Height + LinePadding + RowPadding);
        var rowWidth = System.Math.Max(0f, _contentState.Size.X - RowInsetDoubled);
        _rowBlock.Draw(Render.Batch, FontService.GetTextMeasurer(ContentFont), Services.TextColors, Services.SpriteSheetService, blockTopLeft, rowWidth, elapsedSinceRowGlowPulseStart: null);
    }
}
