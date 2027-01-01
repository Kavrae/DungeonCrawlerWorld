using UIEngine.Fonts;

namespace TestSupport;

/// <summary>The one FontService of a test run, over the fonts its test project chose.</summary>
/// <remarks>
/// It owns native FreeType handles and a glyph atlas it fills as glyphs are measured. Two things must both hold: one
/// instance per process, because several finalizing at once crashed the test host in FT_Done_Face at shutdown, and no two
/// threads using it at once, because that corrupted glyph measurements. CAD0004 fails the build for a test that reaches
/// it without [DoNotParallelize].
/// </remarks>
[SerialTestResource("Fonts")]
public static class TestFonts
{
    private static FontService? _shared;

    public static FontService Shared => _shared ?? throw new InvalidOperationException("No fonts chosen: call TestFonts.Use when the test assembly starts.");

    /// <summary>Chooses the fonts every test measures with, once, when the test assembly starts.</summary>
    /// <param name="directory">The folder in the test output holding files.</param>
    public static void Use(string directory, FontFamilyFiles files)
    {
        if (_shared is not null)
        {
            throw new InvalidOperationException("The fonts are already chosen, and a second FontService can crash the test host.");
        }

        _shared = new FontService(directory, files);
    }
}
