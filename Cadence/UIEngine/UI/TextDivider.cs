using Engine.Text;
using FontStashSharp;
using Microsoft.Xna.Framework;
using UIEngine.Fonts;
using UIEngine.Rendering;
using UIEngine.UI.Chrome;

namespace UIEngine.UI;

/// <summary>
/// A horizontal divider, optionally with a caller-positioned label interrupting the line
/// (ConfigureAsLine for none). The whole control spans widthFraction of its own
/// content width, centered; textPosition
/// (0..1, a fraction of the *full* content width, not of that centered span) places the text's
/// left edge, with the divider line filling whatever's left on either side of it within the span.
/// textPosition 0 collapses the left segment away entirely (text starts right at the span's own
/// left edge). No default widthFraction/textPosition -- every caller states both explicitly via
/// Configure, since different call sites want different values (section headers at 90%/25%, say).
/// </summary>
public sealed class TextDivider(ElementServices services)
    : Element(services)
{
    private const float LineHeight = 1f;

    private TextLayout _textLayout = TextLayout.Blank;
    private Color _color;
    private float _widthFraction;
    private float _textPosition;
    private FontStashTextMeasurer _fontMeasurer = null!;

    /// <summary>The label Configure was last given; empty for a plain line.</summary>
    public FormattedText Text { get; private set; } = string.Empty;

    // fontSize's default can't reference FontChrome.DefaultFontSize directly -- a default
    // parameter value must be a compile-time constant, and FontChrome's fields are plain mutable
    // statics (see its own doc comment) -- so it resolves inside the method body instead.
    /// <param name="color">The colour of the line, and of text with none of its own.</param>
    public void Configure(FormattedText text, Color color, float widthFraction, float textPosition, int? fontSize = null)
    {
        Text = text;
        _color = color;
        _widthFraction = widthFraction;
        _textPosition = textPosition;
        _fontMeasurer = FontService.GetTextMeasurer(FontService.GetFont(fontSize ?? FontChrome.DefaultFontSize));
        _textLayout = _fontMeasurer.LayOut(text, float.PositiveInfinity, TextLayoutMode.SingleLine);
    }

    /// <summary>Shows an unbroken line with no label, spanning widthFraction of the content width, centred -- between groups of rows, say.</summary>
    public void ConfigureAsLine(Color color, float widthFraction) => Configure(string.Empty, color, widthFraction, textPosition: 0f);

    public override void DrawContent(GameTime gameTime)
    {
        var margin = (1f - _widthFraction) / 2f * ContentSize.X;
        var textStart = margin + _textPosition * ContentSize.X;
        var textEnd = textStart + _textLayout.DrawnWidth;
        var rightEdge = ContentSize.X - margin;
        var lineY = (ContentSize.Y - LineHeight) / 2f;

        if (_textLayout.Text.IsEmpty)
        {
            DrawLine(margin, rightEdge - margin, lineY);
            return;
        }

        // The text's width runs right up against the last glyph's own ink -- without
        // this gap the right-side line rendered as if it were touching/overlapping the text.
        var rightLineStart = textEnd + WindowChrome.Gap;

        if (textStart > margin)
        {
            DrawLine(margin, textStart - margin, lineY);
        }

        if (rightEdge > rightLineStart)
        {
            DrawLine(rightLineStart, rightEdge - rightLineStart, lineY);
        }

        // The font's line height keeps every label's baseline in one place, whichever glyphs it has, and
        // leaves room for a descender inside this row, short of a scrollable parent's clip boundary.
        var textY = (ContentSize.Y - _fontMeasurer.Font.LineHeight) / 2f;
        DrawTextLayout(_fontMeasurer, _textLayout, new Vector2(textStart, textY), _color);
    }

    private void DrawLine(float startX, float width, float y)
    {
        Render.Batch.FillRectangle(new Rectangle((int)startX, (int)y, (int)width, (int)LineHeight), _color);
    }
}
