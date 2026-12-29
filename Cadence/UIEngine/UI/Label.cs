using Engine.Text;
using FontStashSharp;
using Microsoft.Xna.Framework;
using UIEngine.Fonts;
using UIEngine.UI.Chrome;
using UIEngine.UI.ColorPalettes;
using TextStyle = Engine.Text.TextStyle;

namespace UIEngine.UI;

/// <summary>One line of text in a font and colour, cut short with "..." when its width can't hold it.</summary>
/// <remarks>
/// Not a Window: no header, scrolling or wrapping, so a row of labels stays cheap; TextWindow is for text over several
/// lines. Transparent and WrapContent unless built otherwise: as wide as its text within what its parent offers, one line tall. The
/// text's width is measured once each time the text or font changes, and the cut made once each time they or the
/// label's width change, never per frame or per layout pass. In a taller content area the line is centred vertically.
/// </remarks>
public sealed class Label(ElementServices services) : Element(services)
{
    private FormattedText _text;
    private FontStashTextMeasurer _fontMeasurer = services.FontService.GetTextMeasurer(services.FontService.GetFont(FontChrome.DefaultFontSize));
    private bool _isBold;
    private bool _showsFullTextWhenCut;

    /// <summary>The whole text on one line, for the width it needs.</summary>
    private readonly TextLayoutCache _wholeLayout = new();

    private readonly TextLayoutCache _shownLayout = new();

    /// <summary>The centre of the shown text's ink, kept until the layout or the font changes.</summary>
    private readonly KeyedCache<(TextLayout ShownLayout, FontStashTextMeasurer FontMeasurer), Vector2> _inkCenter = new();

    /// <summary>The text's characters alone.</summary>
    public string Text => _text.Text;

    /// <summary>The text with its formatting.</summary>
    public FormattedText FormattedText => _text;

    public SpriteFontBase Font => _fontMeasurer.Font;

    public Color TextColor { get; set; }

    /// <summary>The colour the text is drawn in while the control holding the label, or the one it names (NamedControl), is disabled; grey unless set.</summary>
    public Color DisabledTextColor { get; set; }

    /// <summary>The control beside the label that it names, whose being disabled greys the label too; null for none.</summary>
    public Element? NamedControl { get; set; }

    /// <summary>Whether the text is drawn as a disabled control's.</summary>
    internal bool IsShownDisabled => PressableElement.HolderOf(this) is { Enabled: false } || NamedControl is { Enabled: false };

    /// <summary>Whether the text's ink is centred across the label and its line down it (a button's label filling its space), rather than its line drawn from the left.</summary>
    public bool IsCentered { get; set; }

    /// <summary>How a centred label places its text down its height; FontInkBand unless set.</summary>
    public LabelVerticalCentering VerticalCentering { get; set; }

    /// <summary>Whether the text is outlined to read over any background (a key label over an icon); faded rather than recoloured while its control is disabled.</summary>
    public bool IsOutlined { get; set; }

    /// <summary>Whether all the text is bold, whatever its own formatting (a dialog's default button); changing it re-lays out the label.</summary>
    public bool IsBold
    {
        get => _isBold;
        set
        {
            if (value != _isBold)
            {
                _isBold = value;
                MeasureAndArrange();
            }
        }
    }

    /// <summary>Whether the label shows its whole text as its own tooltip while it cuts it short, and no tooltip otherwise (a browser row's name).</summary>
    /// <remarks>Takes effect at once, and again at every layout; turned off, it leaves the label with no tooltip.</remarks>
    public bool ShowsFullTextWhenCut
    {
        get => _showsFullTextWhenCut;
        set
        {
            if (value == _showsFullTextWhenCut)
            {
                return;
            }

            _showsFullTextWhenCut = value;
            TooltipText = value && IsCut ? _text : default(FormattedText?);
        }
    }

    /// <summary>The text as drawn at the label's current width: Text itself, or its longest start that fits followed by "...".</summary>
    public string ShownText => ShownLayout.ShownText;

    /// <summary>Whether the label cuts its text short at its current width.</summary>
    public bool IsCut => ShownLayout.IsCut;

    private TextStyle BaseStyle => _isBold ? new TextStyle(TextEmphasis.Bold) : TextStyle.Plain;

    private TextLayout ShownLayout => _shownLayout.Get(_fontMeasurer, _text, ContentSize.X, TextLayoutMode.SingleLineEllipsis, BaseStyle);

    public override void Build(Element? parent, ElementOptions options)
    {
        base.Build(parent, options);

        CanUserFocus = false;

        if (options.Layout?.DisplayMode is null)
        {
            _geometry.DisplayMode = ElementDisplayMode.WrapContent;
        }

        _canContainChildren = false;
        _isTransparent = options.Layout?.IsTransparent ?? true;
        _text = options.Text?.Text ?? FormattedText.Empty;
        TextColor = options.Text?.TextColor ?? WindowPalette.BodyTextColor;
        DisabledTextColor = WindowPalette.DisabledContentColor;
        NamedControl = null;
        IsCentered = false;
        VerticalCentering = LabelVerticalCentering.FontInkBand;
        IsOutlined = false;
        _isBold = false;
        _showsFullTextWhenCut = false;
        _fontMeasurer = FontService.GetTextMeasurer(FontService.GetFont(FontChrome.DefaultFontSize));
    }

    /// <summary>Shows text, re-laying out the label; the text already shown does nothing, so a caller may push the same text every refresh.</summary>
    public void SetText(FormattedText text)
    {
        if (text == _text)
        {
            return;
        }

        _text = text;
        MeasureAndArrange();
    }

    /// <summary>Draws the text in font, re-laying out the label; the font already used does nothing.</summary>
    public void SetFont(SpriteFontBase font)
    {
        if (ReferenceEquals(font, Font))
        {
            return;
        }

        _fontMeasurer = FontService.GetTextMeasurer(font);
        MeasureAndArrange();
    }

    protected override void RecalculateWrapContentSize()
    {
        var textWidth = _wholeLayout.Get(_fontMeasurer, _text, float.PositiveInfinity, TextLayoutMode.SingleLine, BaseStyle).DrawnWidth;

        var naturalSize = new Vector2(MathF.Ceiling(textWidth), MathF.Ceiling(Font.LineHeight)) + BorderInsetDoubled;
        _geometry.CurrentSize = Vector2.Max(Vector2.Zero, Vector2.Min(Vector2.Max(naturalSize, _geometry.MinimumSize), EffectiveMaximumSize));
        _contentState.BackgroundSize = Vector2.Max(Vector2.Zero, _geometry.CurrentSize - BorderInsetDoubled);
        _contentState.Size = _contentState.BackgroundSize;
        ShowFullTextWhenCut();
    }

    protected override void RecalculateFixedSize()
    {
        base.RecalculateFixedSize();
        ShowFullTextWhenCut();
    }

    protected override void RecalculateFillSize()
    {
        base.RecalculateFillSize();
        ShowFullTextWhenCut();
    }

    /// <summary>Sets the tooltip to the whole text while it is cut at the size just measured, when ShowsFullTextWhenCut asks for it.</summary>
    private void ShowFullTextWhenCut()
    {
        if (_showsFullTextWhenCut)
        {
            TooltipText = IsCut ? _text : default(FormattedText?);
        }
    }

    public override void DrawContent(GameTime gameTime)
    {
        var shownLayout = ShownLayout;
        if (shownLayout.Text.IsEmpty)
        {
            return;
        }

        var holder = PressableElement.HolderOf(this);
        var isDisabled = IsShownDisabled;
        var color = isDisabled && !IsOutlined ? DisabledTextColor : holder is { IsHighlightingItsText: true } ? HoverHighlight.TextColorOver(TextColor) : TextColor;
        var alphaMultiplier = isDisabled && IsOutlined ? DisabledOutlineOpacity : 1f;
        DrawTextLayout(_fontMeasurer, shownLayout, GetTextPosition(shownLayout), color, IsOutlined, alphaMultiplier, usesTextColors: !isDisabled || IsOutlined);
    }

    /// <summary>The right end of the shown text, at its line's top, where DrawContent puts it.</summary>
    protected internal override Vector2? TextEndPosition
    {
        get
        {
            var shownLayout = ShownLayout;
            if (shownLayout.Text.IsEmpty)
            {
                return null;
            }

            return ContentDrawOrigin + GetTextPosition(shownLayout) + new Vector2(shownLayout.DrawnWidth, 0);
        }
    }

    /// <summary>Where shownLayout is drawn: from the left with its line centred down the label, or, centred, with its ink centred across it and down it as VerticalCentering says.</summary>
    private Vector2 GetTextPosition(TextLayout shownLayout)
    {
        if (IsCentered)
        {
            var inkCenter = _inkCenter.Get((shownLayout, _fontMeasurer), static key => key.FontMeasurer.MeasureInkCenter(key.ShownLayout));
            var inkCenterY = VerticalCentering == LabelVerticalCentering.TextInk ? inkCenter.Y : _fontMeasurer.LineInkCenterYAtOrigin;
            return ContentSize / 2f - new Vector2(inkCenter.X, inkCenterY);
        }

        return new Vector2(0, System.Math.Max(0f, MathF.Floor((ContentSize.Y - Font.LineHeight) / 2f)));
    }

    /// <summary>How opaque an outlined label is while its control is disabled.</summary>
    private const float DisabledOutlineOpacity = 0.5f;
}
