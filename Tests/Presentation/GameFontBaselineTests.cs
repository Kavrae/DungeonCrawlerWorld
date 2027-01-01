using Engine.Text;
using Microsoft.Xna.Framework;

namespace Tests.Presentation;

/// <summary>A character only one of the game's fallback fonts has stands on the baseline its text is placed by.</summary>
[TestClass]
[DoNotParallelize]
public sealed class GameFontBaselineTests
{
    [TestMethod]
    [DataRow("★")]
    [DataRow("日")]
    [DataRow("\U0001F525")]
    public void AFacesBaseline_IsWhereTheFallbackFontPutsTheText(string firstCharacter)
    {
        foreach (var fontSize in new[] { 12, 14, 18 })
        {
            foreach (var emphasis in new[] { TextEmphasis.None, TextEmphasis.Bold })
            {
                var face = TestFonts.Shared.GetTextMeasurer(TestFonts.Shared.GetFont(fontSize)).GetFace(emphasis);

                var glyphs = face.Font.GetGlyphs(firstCharacter + "xH", Vector2.Zero);

                Assert.IsGreaterThan(0, glyphs[0].Bounds.Width, "The game's fonts draw it.");
                Assert.AreEqual(glyphs[^1].Bounds.Bottom, face.BaselineYOf(firstCharacter + "x"), 0.001f, $"{emphasis} at {fontSize} pixels.");
            }
        }
    }
}
