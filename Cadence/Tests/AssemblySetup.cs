using Engine.Utilities;
using UIEngine.Fonts;

namespace Cadence.Tests;

[TestClass]
public static class AssemblySetup
{
    /// <summary>The update rate these tests run at, as a game sets its own at startup.</summary>
    public const ushort FramesPerSecond = 60;

    [AssemblyInitialize]
    public static void SetUp(TestContext context)
    {
        GameTiming.SetFramesPerSecond(FramesPerSecond);
        TestFonts.Use(Path.Combine("Fixtures", "Fonts"), new FontFamilyFiles("DroidSans.ttf", []) { Bold = "droid-sans.bold.ttf" });
    }
}
