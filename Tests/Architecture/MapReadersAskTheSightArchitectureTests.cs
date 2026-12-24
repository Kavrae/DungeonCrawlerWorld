using System.Text.RegularExpressions;

namespace Tests.Architecture;

/// <summary>
/// What the player can't see can't be read (PLAN-field-of-view-and-darkness.md, Decision 10): every Presentation file that
/// reads what stands on the map, or hears of something happening there, is named here, either asking the player's sight
/// (MapViewState.Sight, an IMapSight) or reading only what a reader that asks has already filtered. Read from the source,
/// so a new reader fails until it is named and decided.
/// </summary>
[TestClass]
public sealed class MapReadersAskTheSightArchitectureTests
{
    private static readonly string PresentationFolder = Path.Combine("DungeonCrawlerWorld", "Presentation");

    /// <summary>A call that names what stands on a tile, or a subscription to text shown where something happened.</summary>
    private static readonly Regex MapReadRegex = new(@"\.(GetOccupants|GetBlockingEntityId|GetNonBlockingEntityIdsAt|GetOccupantEntityIdsAt|GetOccupantEntityIdSpanAt|GetEntityIdAt|FindDropReceiverAt)\(|Subscribe<FloatingTextEvent>");

    /// <summary>A line that asks the player's sight.</summary>
    private static readonly Regex AsksTheSightRegex = new(@"\bSight\.(CanSee|At|SeesAnyOf)\(|\b_sight\.(CanSee|At|SeesAnyOf)\(");

    /// <summary>Every reader, by its path under Presentation, and null when it asks the sight itself, else why it need not.</summary>
    private static readonly Dictionary<string, string?> Readers = new(StringComparer.OrdinalIgnoreCase)
    {
        [Path.Combine("UI", "MapWindow.cs")] = null,
        [Path.Combine("UI", "ArmedDropHover.cs")] = "shows the receiver Game decides (IMapViewQuery.FindDropReceiverAt), which is chosen among what the player sees",
        [Path.Combine("UI", "ActionTargetingController.cs")] = "only asks whether the player stands on a tile; what Target mode marks is Game's decision (TargetResolution asks the player's sight)",
        [Path.Combine("UI", "Content", "InspectionWindowContent.cs")] = null,
        [Path.Combine("UI", "FloatingText", "FloatingTextController.cs")] = null,
        [Path.Combine("MapRendering", "MapGameOverlay.cs")] = null,
        [Path.Combine("MapRendering", "MapItemLabels.cs")] = null,
        [Path.Combine("MapRendering", "MapEntityPicker.cs")] = null,
        [Path.Combine("Input", "DragDrop", "MapDropHandler.cs")] = "shows and drops into the receiver Game decides (IMapViewQuery.FindDropReceiverAt), which is chosen among what the player sees",
        [Path.Combine("MapRendering", "MapDrawOrder.cs")] = "plans the row walk, whose occupants MapRenderer draws only when its IMapSight sees them",
        [Path.Combine("MapRendering", "SensedCreatures.cs")] = "its caller says what counts, by the sight's FeelsBelow, FeelsAbove or MakesOutBelow (ChurnedGround, Tremors, BirdsEyeView)",
        [Path.Combine("MapRendering", "FlyingShadows.cs")] = "a flyer shares the ground's sight, so its shadow lies on a seen tile only when the flyer is seen; MapRenderer lights it and the inspector asks only of a seen tile",
    };

    [TestMethod]
    public void EveryMapReader_IsNamed()
    {
        var unnamed = MapReadersInSource().Where(static reader => !Readers.ContainsKey(reader.RelativePath)).Select(static reader => $"{reader.RelativePath}: {reader.Line}").ToList();

        Assert.IsEmpty(unnamed, $"Ask MapViewState.Sight before naming what stands on the map, then name the reader here:{Environment.NewLine}{string.Join(Environment.NewLine, unnamed)}");
    }

    [TestMethod]
    public void EveryNamedReader_StillReadsTheMap()
    {
        var readerPaths = MapReadersInSource().Select(static reader => reader.RelativePath).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var stale = Readers.Keys.Where(path => !readerPaths.Contains(path)).ToList();

        Assert.IsEmpty(stale, $"No longer reads the map; take it off the list:{Environment.NewLine}{string.Join(Environment.NewLine, stale)}");
    }

    [TestMethod]
    public void EveryReaderNamedAsAsking_AsksTheSight()
    {
        var silent = Readers.Where(static reader => reader.Value is null)
            .Where(static reader => !File.ReadAllLines(Path.Combine(TestRepository.Root, PresentationFolder, reader.Key)).Any(static line => !IsComment(line) && AsksTheSightRegex.IsMatch(line)))
            .Select(static reader => reader.Key)
            .ToList();

        Assert.IsEmpty(silent, $"Named as asking the sight, but never does:{Environment.NewLine}{string.Join(Environment.NewLine, silent)}");
    }

    /// <summary>The line checks must catch code and pass comments, or the tests above prove nothing.</summary>
    [TestMethod]
    public void LineChecks_CatchCode_AndPassComments()
    {
        Assert.IsTrue(IsMapRead("        foreach (var entityId in _mapView.GetOccupants(tile))"));
        Assert.IsTrue(IsMapRead("        eventBus.Subscribe<FloatingTextEvent>(Enqueue);"));
        Assert.IsFalse(IsMapRead("    /// <summary>Reads IMapViewQuery.GetOccupants(tile).</summary>"));
        Assert.IsTrue(AsksTheSightRegex.IsMatch("            if (_mapViewState.Sight.CanSee(entityId))"));
        Assert.IsTrue(AsksTheSightRegex.IsMatch("        if (!_sight.SeesAnyOf(text.Position, text.Size))"));
        Assert.IsFalse(AsksTheSightRegex.IsMatch("        var sightState = SightStateAt(tile);"));
    }

    private static IEnumerable<(string RelativePath, string Line)> MapReadersInSource()
    {
        var presentationRoot = Path.Combine(TestRepository.Root, PresentationFolder);
        foreach (var sourceFile in Directory.EnumerateFiles(presentationRoot, "*.cs", SearchOption.AllDirectories).Where(static path => !IsBuildOutput(path)))
        {
            var mapRead = File.ReadLines(sourceFile).FirstOrDefault(IsMapRead);
            if (mapRead is not null)
            {
                yield return (Path.GetRelativePath(presentationRoot, sourceFile), mapRead.Trim());
            }
        }
    }

    private static bool IsMapRead(string line) => !IsComment(line) && MapReadRegex.IsMatch(line);

    private static bool IsComment(string line) => line.TrimStart().StartsWith("//", StringComparison.Ordinal);

    private static bool IsBuildOutput(string path) =>
        path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(static segment => segment is "bin" or "obj");
}
