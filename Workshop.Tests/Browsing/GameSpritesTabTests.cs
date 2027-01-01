using Builders.Sprites;
using Microsoft.Xna.Framework;
using Presentation.MapRendering;
using SpriteFormat;
using Workshop.Editing;
using Workshop.Sprites;

namespace Workshop.Tests.Browsing;

/// <summary>What the Sprites tab makes of the game's own sprites, and which cell a content path in it names.</summary>
[TestClass]
public sealed class GameSpritesTabTests
{
    /// <summary>Every floor the game's terrain names is recognised as one, so its preview matches the map.</summary>
    [TestMethod]
    public void EveryFloorTheGameDraws_IsTakenForOne()
    {
        var masterDirectory = TestMaster.Directory;
        var sheets = SpriteSheets.Load(Path.Combine(masterDirectory, SpriteSheets.FileName));
        var manifest = SpriteManifest.Load(Path.Combine(masterDirectory, SpriteManifest.FileName), GameMapView.PlacementRules);
        var floors = manifest.Entries.Where(static entry => entry.Name.StartsWith("Gothic Crypt Floor ", StringComparison.Ordinal)).ToList();

        Assert.IsNotEmpty(floors);
        foreach (var floor in floors)
        {
            var cell = floor.Face.Cells[0]!;
            var sheet = sheets.SheetOf(cell)!;
            Assert.IsTrue(SpritePreviewPlacement.LiesFlat(GameMapView.Projection, floor.Face, new Point(cell.SourceWidthOn(sheet), cell.SourceHeightOn(sheet))), floor.Name);
        }
    }

    /// <summary>Every entry of the shipped manifest reads and summarises, and none is one the game refuses.</summary>
    [TestMethod]
    public void ShippedManifest_ReadsWithNoErrors()
    {
        var content = Path.Combine(TestRepository.Root, "DungeonCrawlerWorld", "Content");
        var entries = SpriteManifest.ReadEntries(ShippedMaster.PathOf(SpriteManifest.FileName));
        var sheets = SpriteSheets.Load(ShippedMaster.PathOf(SpriteSheets.FileName));

        var views = entries.Select(entry => SpriteEntryView.Of(entry, sheets, sheetPath => File.Exists(Path.Combine(content, "Spritesheets", sheetPath)), GameMapView.PlacementRules)).ToList();

        Assert.HasCount(entries.Count, views);
        Assert.IsTrue(views.All(view => SpriteEntrySummary.Of(view).Length > 0));
        var errors = views.SelectMany(view => view.Problems).Where(problem => problem.Severity == WorkshopProblemSeverity.Error).Select(problem => problem.Description).ToList();
        Assert.IsEmpty(errors, string.Join(Environment.NewLine, errors));
    }

    [TestMethod]
    public void CellAt_APathInsideACell_IsThatCell_AndAnyOtherPathIsNone()
    {
        var root = ContentPath.Root;
        var faceCell = root.Key(SpriteContentCodecs.CellsKey).Element(2).Key(SpriteContentCodecs.ColumnKey);
        var topCell = root.Key(SpriteContentCodecs.TopKey).Key(SpriteContentCodecs.CellsKey).Element(5);

        Assert.AreEqual(new SpriteCellSelection(0, 2), SpritesTab.CellAt(faceCell));
        Assert.AreEqual(new SpriteCellSelection(1, 5), SpritesTab.CellAt(topCell));
        Assert.IsNull(SpritesTab.CellAt(root.Key(SpriteContentCodecs.NameKey)));
        Assert.IsNull(SpritesTab.CellAt(root.Key(SpriteContentCodecs.CellsKey)));
    }

    [TestMethod]
    public void CellAt_APathInsideASize_IsThatSize()
    {
        var path = ContentPath.Root.Key(SpriteContentCodecs.SizesKey).Element(1).Key(SpriteContentCodecs.SizeCellKey).Key(SpriteContentCodecs.ColumnKey);

        Assert.AreEqual(SpriteCellSelection.OfSize(1), SpritesTab.CellAt(path));
    }
}
