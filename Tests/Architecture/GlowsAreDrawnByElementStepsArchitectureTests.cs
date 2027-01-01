namespace Tests.Architecture;

/// <summary>An element shows its state through the highlights and glows Element.Draw draws, never with a glow of its own, so what is drawn over what is decided in one place.</summary>
[TestClass]
public sealed class GlowsAreDrawnByElementStepsArchitectureTests
{
    private static readonly string[] SourceFolders = ["Cadence", "DungeonCrawlerWorld"];

    /// <summary>Element's own glows and highlights, a tooltip's rows, which aren't elements, and the marker drawn on an icon.</summary>
    private static readonly string[] AllowedFiles =
    [
        "ElementGlow.cs",
        "ElementHighlight.cs",
        "GlowRenderer.cs",
        "ToggleActiveMarker.cs",
        "TooltipRowDrawing.cs",
    ];

    [TestMethod]
    public void OnlyTheDrawStepsAndMarks_CallGlowRenderer()
    {
        var callers = SourceFolders
            .SelectMany(static folder => Directory.EnumerateFiles(Path.Combine(TestRepository.Root, folder), "*.cs", SearchOption.AllDirectories))
            .Where(static path => !IsBuildOutputOrTests(path) && File.ReadAllText(path).Contains("GlowRenderer.Draw(", StringComparison.Ordinal))
            .Select(static path => Path.GetFileName(path))
            .Except(AllowedFiles)
            .ToArray();

        Assert.IsEmpty(callers, $"Give the glow as an ElementHighlight or through SetGlow or SetOverlayGlow instead: {string.Join(", ", callers)}");
    }

    private static bool IsBuildOutputOrTests(string path) =>
        path.Split(Path.DirectorySeparatorChar) is var segments && (segments.Contains("bin") || segments.Contains("obj") || segments.Contains("Tests") || segments.Contains("Tests.Support"));
}
