using UIEngine.Fonts;

namespace Presentation.UI.Chrome;

/// <summary>The fonts the game and its Workshop draw text in.</summary>
public static class GameFontFamily
{
    /// <remarks>Droid Sans has no italic, so italic and bold italic are synthesized. Its bold has only Latin letters as far as Latin-1 (no Greek, Cyrillic, or Polish or Czech letters); the rest are drawn at regular weight.</remarks>
    public static FontFamilyFiles Files { get; } = new("DroidSans.ttf", ["DroidSansJapanese.ttf", "Symbola-Emoji.ttf"])
    {
        Bold = "droid-sans.bold.ttf",
    };
}
