using Engine.Text;
using UIEngine.Fonts;

namespace UIEngine;

/// <summary>The layout of one text, made again only when the text, the font, the width, the mode or the style around it changes.</summary>
/// <remarks>One per thing shown, like KeyedCache. A caller may ask every frame, and the same string instance each time compares by reference. Colours are found as text is drawn, so a change of palette needs no new layout.</remarks>
public sealed class TextLayoutCache
{
    private readonly KeyedCache<(FormattedText Text, FontStashTextMeasurer FontMeasurer, float MaximumWidth, TextLayoutMode Mode, TextStyle BaseStyle), TextLayout> _textLayout = new();

    /// <param name="fontMeasurer">The font to lay the text out in, from FontService.GetTextMeasurer.</param>
    /// <param name="baseStyle">The style of what shows the text, which its own styles are inside.</param>
    public TextLayout Get(FontStashTextMeasurer fontMeasurer, FormattedText text, float maximumWidth, TextLayoutMode mode, TextStyle baseStyle = default) =>
        _textLayout.Get((text, fontMeasurer, maximumWidth, mode, baseStyle), static key => key.FontMeasurer.LayOut(key.Text, key.MaximumWidth, key.Mode, key.BaseStyle));
}
