using FontStashSharp;
using Microsoft.Xna.Framework;
using Presentation.UI.Chrome;
using UIEngine.Fonts;
using UIEngine.Rendering;

namespace Presentation.UI.Content;

/// <summary>A hotbar slot's key, drawn over the top-left of an icon: on the slot itself, and on every Actions or Inventory cell showing what a slot is bound to.</summary>
/// <remarks>One size wherever it is drawn, but for a name too wide for the icon ("^⬆PgUp"), which is drawn as much smaller as it takes to fit, and cut short when it doesn't fit at the smallest size ("^VolumeUp").</remarks>
public sealed class HotkeyKeyLabel(FontService fontService)
{
    /// <summary>How far in from the top-left corner of the slot's or cell's area inside its border the key sits.</summary>
    public static readonly Vector2 Padding = new(2f, 0f);

    internal const int SmallestFontSize = 7;

    private static int OrdinaryFontSize => (int)(HotbarContent.SlotSize.Y * GameFontChrome.HotbarOverlayFontFraction);

    private readonly Dictionary<(string KeyLabel, int Width), (string Text, SpriteFontBase Font)> _fittedLabels = [];

    /// <summary>The font of a key that fits: the chrome's fraction of a hotbar slot's height.</summary>
    public static SpriteFontBase FontFrom(FontService fontService) => fontService.GetFont(OrdinaryFontSize);

    /// <summary>What is drawn of keyLabel on an icon width pixels wide, and in which font: the largest it fits in, up to the ordinary one.</summary>
    internal (string Text, SpriteFontBase Font) FitTo(string keyLabel, int width)
    {
        if (_fittedLabels.TryGetValue((keyLabel, width), out var fitted))
        {
            return fitted;
        }

        var fontSize = OrdinaryFontSize;
        var font = fontService.GetFont(fontSize);
        while (fontSize > SmallestFontSize && !Fits(keyLabel))
        {
            font = fontService.GetFont(--fontSize);
        }

        var text = keyLabel;
        while (text.Length > 1 && !Fits(text))
        {
            text = text[..^1];
        }

        fitted = (text, font);
        _fittedLabels.Add((keyLabel, width), fitted);
        return fitted;

        bool Fits(string candidate) => font.MeasureString(candidate).X <= width - Padding.X;
    }

    public void Draw(SpriteEffectBatch spriteBatch, string keyLabel, Rectangle bounds, float alpha = 1f)
    {
        var (text, font) = FitTo(keyLabel, bounds.Width);
        ContrastTextRenderer.Draw(spriteBatch, font, text, new Vector2(bounds.X + Padding.X, bounds.Y + Padding.Y), alpha);
    }
}
