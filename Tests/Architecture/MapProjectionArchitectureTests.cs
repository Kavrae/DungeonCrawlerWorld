using System.Text.RegularExpressions;
using UIEngine.TileMaps;

namespace Tests.Architecture;

/// <summary>
/// The game chooses its projection once (IMPLEMENTATION-NOTES "Map projection"): only GameMapView names a concrete projection,
/// and every other class is handed one, so switching the game's view is one line. Read from the source of the engine and
/// the game, so a local, a `new` or a type test is caught as surely as a field; the tests may name any projection.
/// </summary>
[TestClass]
public sealed class MapProjectionArchitectureTests
{
    /// <summary>The source folders checked, relative to the repository root.</summary>
    private static readonly string[] SourceFolders = ["Cadence", "DungeonCrawlerWorld"];

    /// <summary>The file holding the game's choice, which alone may name a concrete projection besides each projection's own file.</summary>
    private static readonly string GameChoiceFile = Path.Combine("DungeonCrawlerWorld", "Presentation", "MapRendering", "GameMapView.cs");

    /// <summary>Every concrete projection the engine offers.</summary>
    private static readonly string[] ProjectionNames = typeof(ITileProjection).Assembly.GetTypes()
        .Where(static type => type is { IsAbstract: false, IsInterface: false } && typeof(ITileProjection).IsAssignableFrom(type))
        .Select(static type => type.Name)
        .ToArray();

    private static readonly Regex ProjectionNameRegex = new($@"\b({string.Join("|", ProjectionNames)})\b");

    [TestMethod]
    public void TheEngine_OffersTheThreeQuarterProjection() =>
        CollectionAssert.Contains(ProjectionNames, nameof(ThreeQuarterProjection));

    [TestMethod]
    public void OnlyGameMapView_NamesAConcreteProjection()
    {
        var repositoryRoot = TestRepository.Root;
        var violations = new List<string>();
        foreach (var folder in SourceFolders)
        {
            foreach (var sourceFile in Directory.EnumerateFiles(Path.Combine(repositoryRoot, folder), "*.cs", SearchOption.AllDirectories).Where(static path => !IsBuildOutputOrTests(path)))
            {
                var relativePath = Path.GetRelativePath(repositoryRoot, sourceFile);
                if (string.Equals(relativePath, GameChoiceFile, StringComparison.OrdinalIgnoreCase) || ProjectionNames.Any(name => string.Equals(Path.GetFileNameWithoutExtension(sourceFile), name, StringComparison.Ordinal)))
                {
                    continue;
                }

                var lines = File.ReadAllLines(sourceFile);
                for (var lineIndex = 0; lineIndex < lines.Length; lineIndex++)
                {
                    if (NamesAConcreteProjection(lines[lineIndex]))
                    {
                        violations.Add($"{relativePath}({lineIndex + 1}): {lines[lineIndex].Trim()}");
                    }
                }
            }
        }

        Assert.IsEmpty(violations, $"Take the projection as an argument (GameMapView.Projection is the game's choice), never a concrete one:{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
    }

    /// <summary>The line check must catch code and pass comments, or the test above proves nothing.</summary>
    [TestMethod]
    public void LineCheck_CatchesCodeNamingAProjection_AndPassesComments()
    {
        Assert.IsTrue(NamesAConcreteProjection("        var projection = new ThreeQuarterProjection();"));
        Assert.IsFalse(NamesAConcreteProjection("    /// <summary>As ThreeQuarterProjection draws it.</summary>"));
        Assert.IsFalse(NamesAConcreteProjection("    private readonly ITileProjection _projection;"));
        Assert.IsFalse(NamesAConcreteProjection("    public Point SetProjection(ITileProjection projection)"));
    }

    /// <summary>Whether a line of code (not a comment line) names one of the engine's concrete projections.</summary>
    private static bool NamesAConcreteProjection(string line) =>
        !line.TrimStart().StartsWith("//", StringComparison.Ordinal) && ProjectionNameRegex.IsMatch(line);

    private static bool IsBuildOutputOrTests(string path) =>
        path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(static segment => segment is "bin" or "obj" or "Tests" or "Tests.Support");
}
