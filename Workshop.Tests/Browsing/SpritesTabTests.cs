using SpriteFormat;
using Workshop.Sprites;
using UIEngine.TileMaps;

namespace Workshop.Tests.Browsing;

[TestClass]
public sealed class SpritesTabTests
{
    private static readonly SpriteSheets Sheets = TestSpriteSheets.Of("sheet.png", "a.png", "b.png", "gone.png");

    private static SpriteManifestCell Cell(int column = 0, int columnSpan = 0, string sheet = "sheet.png", string? tint = null) =>
        TestSpriteSheets.Cell(sheet, column, 0, columnSpan, Tint: tint);

    private static SpriteEntryView View(SpriteManifestEntry entry, Func<string, bool>? sheetExists = null) =>
        SpriteEntryView.Of(entry, Sheets, sheetExists ?? (_ => true), new ThreeQuarterProjection().PlacementRules);

    private static List<SpriteManifestCell?> CardinalSet(SpriteManifestCell? fallback) =>
        [.. Enumerable.Range(0, SpriteLinks.CellsPerSet(SpriteLinking.Cardinal)).Select(mask => mask == SpriteLinks.FallbackMask(SpriteLinking.Cardinal) ? fallback : null)];

    [TestMethod]
    public void Options_AreOnePart()
    {
        var view = View(new SpriteManifestEntry("Goblin", [Cell(), Cell(1)]));

        Assert.AreEqual(SpriteEntryKind.Options, view.Kind);
        Assert.HasCount(1, view.Parts);
        Assert.IsNull(view.Parts[0].Layout);
        Assert.AreEqual(Cell(), view.Parts[0].PreviewCell);
    }

    [TestMethod]
    public void LinkedSet_PreviewsItsFallbackPiece()
    {
        var fallback = Cell(5);
        var view = View(new SpriteManifestEntry("Rug", CardinalSet(fallback), Linking: SpriteLinking.Cardinal));

        Assert.AreEqual(SpriteEntryKind.LinkedSet, view.Kind);
        Assert.AreSame(SpriteLinkLayout.Cardinal, view.Parts[0].Layout);
        Assert.AreEqual(fallback, view.Parts[0].PreviewCell);
    }

    /// <summary>A wall is its face then its top, the top sitting on the rows the face covers.</summary>
    [TestMethod]
    public void Wall_IsAFaceAndATop_TheTopRaisedByTheFacesHeight()
    {
        var face = new SpriteManifestEntry("Wall", [Cell()], PixelsPerTile: 16, Top: new SpriteManifestPart(CardinalSet(Cell(3)), Linking: SpriteLinking.Cardinal));

        var view = View(face);

        Assert.AreEqual(SpriteEntryKind.Wall, view.Kind);
        CollectionAssert.AreEqual(new[] { "Face", "Top" }, view.Parts.Select(part => part.Label).ToArray());
        Assert.AreEqual(face.Face.HeightRows(Sheets), view.Parts[1].RaisedRows);
        Assert.AreEqual(0, view.Parts[0].RaisedRows);
    }

    [TestMethod]
    public void SheetPaths_AreEachSheetOnce()
    {
        var view = View(new SpriteManifestEntry("Mixed", [Cell(sheet: "a.png"), Cell(1, sheet: "b.png"), Cell(2, sheet: "a.png")]));

        CollectionAssert.AreEqual(new[] { "a.png", "b.png" }, view.SheetPaths.ToArray());
    }

    [TestMethod]
    public void WhatTheGameRefuses_IsAnError()
    {
        var view = View(new SpriteManifestEntry("Bad", [Cell()], PixelsPerTile: 0));

        var problem = view.Problems.Single();
        Assert.AreEqual(WorkshopProblemSeverity.Error, problem.Severity);
        StringAssert.Contains(problem.Description, "PixelsPerTile");
        StringAssert.Contains(problem.Description, "draws its glyph");
    }

    [TestMethod]
    public void CellsThatDontFitTheSpan_AreAWarning()
    {
        var view = View(new SpriteManifestEntry("Uneven", [Cell(), Cell(1, columnSpan: 2)], ColumnSpan: 1, RowSpan: 1));

        var problem = view.Problems.Single();
        Assert.AreEqual(WorkshopProblemSeverity.Warning, problem.Severity);
        StringAssert.Contains(problem.Description, "1 cell(s)");
    }

    [TestMethod]
    public void AMissingSheet_IsAWarning_NamingIt()
    {
        var view = View(new SpriteManifestEntry("Lost", [Cell(sheet: "gone.png")]), sheetExists: path => path != "gone.png");

        var problem = view.Problems.Single();
        Assert.AreEqual(WorkshopProblemSeverity.Warning, problem.Severity);
        StringAssert.Contains(problem.Description, "gone.png");
    }

    [TestMethod]
    public void ACellOnASheetNoRecordHolds_IsAnError_NamingTheSheet()
    {
        var view = View(new SpriteManifestEntry("Orphan", [Cell(sheet: "unlisted.png")]));

        var problem = view.Problems.Single();
        Assert.AreEqual(WorkshopProblemSeverity.Error, problem.Severity);
        StringAssert.Contains(problem.Description, Engine.Content.ContentGuid.Format(SpriteSheetRecord.IdFor("unlisted.png")));
        Assert.IsEmpty(view.Sheets);
    }

    [TestMethod]
    public void CellSelection_CountsOnlyCellsThatHoldOne_PartByPart_AndStepsAroundTheEnds()
    {
        var wall = View(new SpriteManifestEntry("Wall", [Cell(), Cell(1)], PixelsPerTile: 16, Top: new SpriteManifestPart(CardinalSet(Cell(3)), Linking: SpriteLinking.Cardinal)));
        var fallback = SpriteLinks.FallbackMask(SpriteLinking.Cardinal);

        CollectionAssert.AreEqual(new[] { new SpriteCellSelection(0, 0), new SpriteCellSelection(0, 1), new SpriteCellSelection(1, fallback) }, SpriteCellSelection.AllOf(wall).ToArray());
        Assert.AreEqual(new SpriteCellSelection(1, fallback), SpriteCellSelection.Step(wall, new SpriteCellSelection(0, 0), -1));
        Assert.AreEqual(new SpriteCellSelection(0, 0), SpriteCellSelection.Step(wall, new SpriteCellSelection(1, fallback), 1));
        Assert.AreEqual(new SpriteCellSelection(1, 0), SpriteCellSelection.Resolve(wall, new SpriteCellSelection(1, 0)), "An empty slot stays selected, to be filled from the sheet.");
        Assert.AreEqual(new SpriteCellSelection(0, 0), SpriteCellSelection.Resolve(wall, new SpriteCellSelection(0, 5)), "Past the cells of an options part names nothing.");
        Assert.AreEqual($"Top: cell 3 of 3: slot {SpriteLinkLayout.Cardinal.Describe(fallback)}, set 1", new SpriteCellSelection(1, fallback).Describe(wall));
        Assert.AreEqual("Cell 2 of 2", new SpriteCellSelection(0, 1).Describe(View(new SpriteManifestEntry("Two", [Cell(), Cell(1)]))));
    }

    [TestMethod]
    public void CellAt_APathInsideACell_IsThatCell_AndAnyOtherPathIsNone()
    {
        var root = Workshop.Editing.ContentPath.Root;
        var faceCell = root.Key(SpriteContentCodecs.CellsKey).Element(2).Key(SpriteContentCodecs.ColumnKey);
        var topCell = root.Key(SpriteContentCodecs.TopKey).Key(SpriteContentCodecs.CellsKey).Element(5);

        Assert.AreEqual(new SpriteCellSelection(0, 2), Builders.Sprites.SpritesTab.CellAt(faceCell));
        Assert.AreEqual(new SpriteCellSelection(1, 5), Builders.Sprites.SpritesTab.CellAt(topCell));
        Assert.IsNull(Builders.Sprites.SpritesTab.CellAt(root.Key(SpriteContentCodecs.NameKey)));
        Assert.IsNull(Builders.Sprites.SpritesTab.CellAt(root.Key(SpriteContentCodecs.CellsKey)));
    }

    [TestMethod]
    public void Summary_NamesTheKind_EachPart_ItsPlacement_TintsAndProblems()
    {
        var view = View(new SpriteManifestEntry("Chest", [Cell(tint: "#FF8800"), Cell(1, columnSpan: 2)], PixelsPerTile: 16, ColumnSpan: 1, RowSpan: 1));

        var summary = SpriteEntrySummary.Of(view);

        StringAssert.Contains(summary, "Options");
        StringAssert.Contains(summary, "2 option(s), 1x1 grid cells each");
        StringAssert.Contains(summary, "16 px per tile, pivot at each cell's bottom-centre");
        StringAssert.Contains(summary, "Tinted #FF8800");
        StringAssert.Contains(summary, "Warning:");
    }

    /// <summary>Every entry of the shipped manifest reads and summarises, and none is one the game refuses.</summary>
    [TestMethod]
    public void ShippedManifest_ReadsWithNoErrors()
    {
        var content = Path.Combine(TestRepository.Root, "DungeonCrawlerWorld", "Content");
        var entries = SpriteManifest.ReadEntries(ShippedMaster.PathOf(SpriteManifest.FileName));
        var sheets = SpriteSheets.Load(ShippedMaster.PathOf(SpriteSheets.FileName));

        var views = entries.Select(entry => SpriteEntryView.Of(entry, sheets, sheetPath => File.Exists(Path.Combine(content, "Spritesheets", sheetPath)), global::Presentation.MapRendering.GameMapView.PlacementRules)).ToList();

        Assert.HasCount(entries.Count, views);
        Assert.IsTrue(views.All(view => SpriteEntrySummary.Of(view).Length > 0));
        var errors = views.SelectMany(view => view.Problems).Where(problem => problem.Severity == WorkshopProblemSeverity.Error).Select(problem => problem.Description).ToList();
        Assert.IsEmpty(errors, string.Join(Environment.NewLine, errors));
    }

    [TestMethod]
    public void AnEmptySlot_PastTheCellsListedSoFar_StaysSelected_UpToTheEndOfItsSet()
    {
        var view = View(new SpriteManifestEntry("Rug", [Cell()], Linking: SpriteLinking.Cardinal));
        var lastSlot = new SpriteCellSelection(0, SpriteLinkLayout.Cardinal.SlotCount - 1);

        Assert.AreEqual(lastSlot, SpriteCellSelection.Resolve(view, lastSlot));
        Assert.AreNotEqual(new SpriteCellSelection(0, SpriteLinkLayout.Cardinal.SlotCount), SpriteCellSelection.Resolve(view, new SpriteCellSelection(0, SpriteLinkLayout.Cardinal.SlotCount)));
    }
}
