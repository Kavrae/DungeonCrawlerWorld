using Engine.Text;
using FontStashSharp;
using Microsoft.Xna.Framework;
using UIEngine.Fonts;
using UIEngine.UI.Chrome;
using UIEngine.UI.ColorPalettes;
using TextStyle = Engine.Text.TextStyle;

namespace UIEngine.UI;

public class TextWindow(ElementServices services) : Window(services)
{
    /// <summary>The text shown, with its formatting; laid out at the next measure, or at once through UpdateText.</summary>
    public FormattedText FormattedText { get; set; }

    /// <summary>FormattedText's characters alone; setting it shows a string as written.</summary>
    public string OriginalText
    {
        get => FormattedText.Text;
        set => FormattedText = value;
    }

    /// <summary>The text as laid out at the last measure; Blank, with no lines, when it is only whitespace.</summary>
    public TextLayout TextLayout { get; protected set; } = TextLayout.Blank;

    /// <summary>Keeps TextLayout, so a measure that changes none of what it is made from lays out nothing.</summary>
    protected TextLayoutCache TextLayoutCache { get; } = new();

    public SpriteFontBase ContentFont { get; set; } = services.FontService.GetFont(FontChrome.DefaultFontSize);
    public Color TextColor { get; set; }

    /// <summary>Whether all the text is bold, whatever its own formatting; set it before the next measure, which lays the text out.</summary>
    public bool Bold { get; set; }

    /// <summary>Whether the text is kept to one line, cut short with "..." where the content width can't hold it, rather than wrapped; set it before the next measure.</summary>
    public bool SingleLine { get; set; }

    protected static int LinePadding => WindowChrome.ControlTextInset;

    public override void Build(Element? parent, ElementOptions options)
    {
        base.Build(parent, options);

        FormattedText = options.Text?.Text ?? FormattedText.Empty;
        TextColor = options.Text?.TextColor ?? WindowPalette.BodyTextColor;
        Bold = options.Text?.Bold ?? false;
        SingleLine = options.Text?.SingleLine ?? false;
        // ElementOptions/TextOptions carries no font-size field -- every consumer that wants a
        // non-default size sets ContentFont imperatively after CreateElement returns. Reset to the default here, on
        // every Build (pooled reuse included, not just first construction), so a size set by a
        // previous consumer doesn't leak into a differently-sized pooled reuse.
        ContentFont = FontService.GetFont(FontChrome.DefaultFontSize);
        _canContainChildren = false;
        TextLayout = TextLayout.Blank;
    }

    public override void DrawContent(GameTime gameTime)
    {
        DrawTextLayout(FontService.GetTextMeasurer(ContentFont), TextLayout, new Vector2(LinePadding, LinePadding), TextColor);
    }

    /// <summary>The right end of the last wrapped line, at its top, where DrawContent puts it.</summary>
    protected internal override Vector2? TextEndPosition
    {
        get
        {
            if (string.IsNullOrWhiteSpace(TextLayout.Text.Text))
            {
                return null;
            }

            var lastLine = TextLayout.Lines[^1];
            var lastLineTop = LinePadding + TextLayout.LineHeight * (TextLayout.LineCount - 1);
            return ContentDrawOrigin + new Vector2(LinePadding + lastLine.Width + lastLine.Overhang, lastLineTop);
        }
    }

    protected override void RecalculateFixedSize()
    {
        base.RecalculateFixedSize();

        UpdateTextLayout();
        UpdateScrollBounds();
    }

    protected override void RecalculateFillSize()
    {
        base.RecalculateFillSize();

        UpdateTextLayout();
        UpdateScrollBounds();
    }

    protected override void RecalculateWrapContentSize()
    {
        // A child's available size already excludes its RelativePosition (ComputeChildAvailableSize).
        // Clamped to 0, not left possibly negative: a tiled sibling positioned far enough down
        // a tall column (e.g. by earlier siblings' own long text) can be offered no height at all.
        // An unclamped negative maximumContentHeight fed into
        // the Math.Min below would make this window's own Size.Y negative -- which then makes
        // RetileChildrenFrom's next-sibling chain (previousChildWindow.RelativePosition.Y +
        // previousChildWindow.CurrentSize.Y) step backward instead of forward, landing the next
        // sibling on top of this one instead of below it.
        var scrollbarGutterSize = ScrollbarGutterSize;
        var effectiveMaximumSize = EffectiveMaximumSize;
        var maximumContentWidth = System.Math.Max(0, effectiveMaximumSize.X - BorderInsetDoubled.X - scrollbarGutterSize.X);
        var maximumContentHeight = System.Math.Max(0, effectiveMaximumSize.Y - BorderInsetDoubled.Y - HeaderInsetHeight - scrollbarGutterSize.Y);

        // Wrap against the maximum first (this is the width word-wrap decisions need), then
        // shrink the window itself to the widest line that wrapping actually produced: most
        // short notifications need far less than the full maximum and shouldn't claim it.
        _contentState.Size.X = maximumContentWidth;
        UpdateTextLayout();
        _contentState.Size.X = System.Math.Min(TextLayout.DrawnWidth + ContentPadding.X * 2, maximumContentWidth);

        if (_headerState.ShowHeader)
        {
            _contentState.Size.X = System.Math.Min(System.Math.Max(_contentState.Size.X, MinimumHeaderWidth()), maximumContentWidth);
        }

        var wrappedTextHeight = TextContentHeight();

        // Clamped to maximumContentHeight, unlike width, which always has room to shrink into
        // (the window just gets narrower). Text with more lines than fit has no analogous
        // shrink-to-fit fallback, so without this clamp the window would grow past its own
        // MaximumSize instead of respecting it -- CanUserScrollVertical is what makes the clamped-off remainder still reachable, via
        // UpdateScrollBounds below.
        _contentState.Size.Y = System.Math.Min(wrappedTextHeight, maximumContentHeight);

        // TextWindow always forces _canContainChildren false (see Build), so there's no separate
        // padded-vs-full distinction here -- BackgroundSize must still be set explicitly, though,
        // since this fully replaces the base RecalculateWrapContentSize (never calls it) and
        // nothing else sets it for this element. Without this, every WrapContent TextWindow/
        // TextBox/Tooltip (every hover popup and notification in the game) draws its own
        // background at a stale, zero-initialized size -- fully invisible.
        _contentState.BackgroundSize = _contentState.Size + scrollbarGutterSize;

        _geometry.CurrentSize = _contentState.BackgroundSize;
        if (_headerState.ShowHeader)
        {
            // Resize horizontally to fit the new content size, but keep the vertical size --
            // OriginalSize.Y as-is, not shrunk by BorderInset.Y (a stray subtraction that used to
            // sit here undersized every WrapContent TextWindow/Tooltip's own title bar relative to
            // what Window.Build actually measured it at, most visible once WindowTitleFontSize grew).
            _headerState.Size = new Vector2(_contentState.BackgroundSize.X, _headerState.OriginalSize.Y);
            _geometry.CurrentSize.Y += _headerState.Size.Y;
        }
        _geometry.CurrentSize += BorderInsetDoubled;

        UpdateScrollBounds();
    }


    private void UpdateScrollBounds()
    {
        var maxScrollY = System.Math.Max(0, TextContentHeight() - _contentState.Size.Y);

        // Wrapping keeps what a line draws within the content width, but a single character can
        // be wider than it -- so this isn't always zero. The spaces that end a paragraph can run
        // past it too, but draw nothing to scroll to.
        var maxScrollX = System.Math.Max(0, TextLayout.DrawnWidthWithoutTrailingSpaces + ContentPadding.X * 2 - _contentState.Size.X);

        SetMaxScrollOffset(new Vector2(maxScrollX, maxScrollY));
    }

    /// <summary>Protected, not private -- TextBox uses this same formula (with an enforced minimum line count) to auto-size its own height to content. See TextBox.AutoSizeToContent.</summary>
    protected float TextContentHeight() => TextLayout.Height + LinePadding * 2;

    /// <summary>The height a TextWindow needs to show one line in font, its padding included -- what a fixed-size one-line TextWindow is given.</summary>
    public static float SingleLineHeight(SpriteFontBase font) => font.LineHeight + LinePadding * 2;

    /// <summary>The size a borderless TextWindow with the default padding needs to show text, wrapped within maximumSize and never larger than it.</summary>
    public static Vector2 SizeFitting(FontStashTextMeasurer fontMeasurer, FormattedText text, Vector2 maximumSize)
    {
        var layout = fontMeasurer.LayOut(text, maximumSize.X - WindowChrome.Padding * 2, TextLayoutMode.WrapHyphenated, TextStyle.Plain);
        var fittedSize = new Vector2(System.MathF.Ceiling(layout.DrawnWidth) + WindowChrome.Padding * 2, layout.Height + LinePadding * 2);
        return Vector2.Min(fittedSize, maximumSize);
    }

    /// <summary>Lays out FormattedText at the content width, hyphenating words too long for a line (or on one line cut with "...", SingleLine); TextBox lays out what it edits its own way.</summary>
    public virtual void UpdateTextLayout()
    {
        if (string.IsNullOrWhiteSpace(OriginalText))
        {
            TextLayout = TextLayout.Blank;
            return;
        }

        var baseStyle = Bold ? new TextStyle(TextEmphasis.Bold) : TextStyle.Plain;
        TextLayout = TextLayoutCache.Get(FontService.GetTextMeasurer(ContentFont), FormattedText, _contentState.Size.X - ContentPadding.X * 2, SingleLine ? TextLayoutMode.SingleLineEllipsis : TextLayoutMode.WrapHyphenated, baseStyle);
    }

    /// <summary>Shows newText, re-wrapping and re-laying-out the window -- a no-op when it's the text already shown, so a caller can push the same text every refresh without paying for the layout.</summary>
    public void UpdateText(FormattedText newText)
    {
        if (newText == FormattedText)
        {
            return;
        }

        FormattedText = newText;
        RelayoutText();
    }

    /// <summary>Re-wraps OriginalText and re-lays-out the window at its current display mode -- for a subclass whose other content changed the size its text needs (Tooltip's rows).</summary>
    /// <remarks>A full MeasureAndArrange, so a size the text changed reaches the parent like any other resize: Resized fires, a WrapContent parent re-fits and a tiling parent moves the siblings after this window.</remarks>
    protected void RelayoutText() => MeasureAndArrange();
}