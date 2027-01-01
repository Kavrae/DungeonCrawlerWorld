using SpriteFormat;
using Workshop.Sprites;

namespace Cadence.Tests.WorkshopTests.Editing;

/// <summary>Every gesture of the Sprites tab as a function from a sprite to the sprite it makes, or a refusal.</summary>
[TestClass]
public sealed class SpritePartEditsTests
{
    private static readonly SpriteSheetRecord Sheet = new("sheet.png", 16, 16) { Id = new Guid("5c4a1e2f-0000-4000-8000-000000000001") };

    private static SpriteManifestCell Cell(int column, int row, int columnSpan = 1, int rowSpan = 1) => new(Sheet.Id, column, row, columnSpan, rowSpan);

    private static bool Square(SpriteManifestCell cell) => cell.CanQuarterTurnOn(Sheet);

    private static SpriteManifestEntry Options(params SpriteManifestCell[] cells) => new("Grass", [.. cells]);

    private static SpriteManifestEntry Linked(params SpriteManifestCell?[] cells) => new("Edge", [.. cells], Linking: SpriteLinking.Cardinal);

    [TestMethod]
    public void AClick_PlacesASpanSizedCell_RefusedOffTheSheet_AndADragPlacesWhatItCovers()
    {
        Assert.AreEqual(Cell(2, 3, 2, 1), SpritePartEdits.CellBetween(Sheet, (64, 64), (2, 3), (2, 3), (2, 1)));
        Assert.IsNull(SpritePartEdits.CellBetween(Sheet, (64, 64), (3, 3), (3, 3), (2, 1)), "Two columns from the last column run off a four-column sheet.");
        Assert.AreEqual(Cell(1, 0, 3, 2), SpritePartEdits.CellBetween(Sheet, (64, 64), (3, 1), (1, 0), (1, 1)), "A drag covers its corners in either order, whatever the span.");
    }

    [TestMethod]
    public void AnOption_IsAdded_AndSelected_TheSamePictureTwiceIsRefused_AndRemovingTakesItOut()
    {
        var added = SpritePartEdits.Place(Options(Cell(0, 0)), 0, null, Cell(1, 0));

        CollectionAssert.AreEqual(new SpriteManifestCell?[] { Cell(0, 0), Cell(1, 0) }, added.Entry!.Cells);
        Assert.AreEqual(new SpriteCellSelection(0, 1), added.Selects);
        Assert.IsTrue(SpritePartEdits.Place(added.Entry, 0, null, Cell(0, 0)).IsRefused, "An option drawing the same picture would double its odds.");

        var removed = SpritePartEdits.Remove(added.Entry, 0, 0);
        CollectionAssert.AreEqual(new SpriteManifestCell?[] { Cell(1, 0) }, removed.Entry!.Cells);
    }

    [TestMethod]
    public void ALinkedSlot_IsFilledInItsSetsTint_PaddingTheSet_AndRemovingEmptiesIt()
    {
        var tinted = Linked(Cell(0, 0) with { Tint = "#FF0000" });

        var filled = SpritePartEdits.Place(tinted, 0, new SpriteCellSelection(0, 5), Cell(5, 0));

        Assert.HasCount(SpriteLinkLayout.Cardinal.SlotCount, filled.Entry!.Cells);
        Assert.AreEqual("#FF0000", filled.Entry.Cells[5]!.Tint);
        Assert.IsNull(SpritePartEdits.Remove(filled.Entry, 0, 5).Entry!.Cells[5]);
        Assert.HasCount(SpriteLinkLayout.Cardinal.SlotCount, SpritePartEdits.Remove(filled.Entry, 0, 5).Entry!.Cells, "A slot is emptied in place, never taken out.");
    }

    [TestMethod]
    public void CopyingWithAQuarterTurn_IsRefusedForAPieceThatIsntSquare_AndAMirrorIsNot()
    {
        var cells = new SpriteManifestCell?[SpriteLinkLayout.Cardinal.SlotCount];
        cells[3] = Cell(0, 0, 2, 1);
        var wide = Linked(cells);

        Assert.IsTrue(SpritePartEdits.CopyTo(wide, 0, 3, [5], SpriteCellTurn.TurnClockwise, Square).IsRefused);
        Assert.IsTrue(SpritePartEdits.CopyTo(wide, 0, 3, [5], SpriteCellTurn.MirrorLeftRight, Square).Entry!.Cells[5]!.FlipHorizontal);
    }

    [TestMethod]
    public void RemovingAnOption_TakesItOut_AndRemovingASlot_EmptiesIt()
    {
        CollectionAssert.AreEqual(new SpriteManifestCell?[] { Cell(1, 0) }, SpritePartEdits.Remove(Options(Cell(0, 0), Cell(1, 0)), 0, 0).Entry!.Cells);
        Assert.IsNull(SpritePartEdits.Remove(Linked(Cell(0, 0), Cell(1, 0)), 0, 0).Entry!.Cells[0]);
    }

    [TestMethod]
    public void TintingASet_TintsEveryPieceInIt_AndNoOther()
    {
        var cells = new SpriteManifestCell?[SpriteLinkLayout.Cardinal.SlotCount * 2];
        cells[0] = Cell(0, 0);
        cells[SpriteLinkLayout.Cardinal.SlotCount] = Cell(1, 0);

        var tinted = SpritePartEdits.TintSet(Linked(cells), 0, 1, "#00FF00").Entry!;

        Assert.IsNull(tinted.Cells[0]!.Tint);
        Assert.AreEqual("#00FF00", tinted.Cells[SpriteLinkLayout.Cardinal.SlotCount]!.Tint);
    }

    [TestMethod]
    public void FillEmpty_MirrorsAFacesLeftEndIntoItsRightEnd_AndRefusesWhenNothingCanBeFilled()
    {
        var layout = SpriteLinkLayout.Horizontal;
        var face = new SpriteManifestCell?[layout.SlotCount];
        var leftEnd = Enumerable.Range(0, layout.SlotCount).First(mask => layout.MirrorLeftRight(mask) != mask);
        face[leftEnd] = Cell(0, 0);
        var wall = new SpriteManifestEntry("Wall", [.. face], Linking: SpriteLinking.Horizontal, Top: new SpriteManifestPart([], Linking: SpriteLinking.Cardinal));

        var filled = SpritePartEdits.FillEmpty(wall, 0, mirrorLeftRight: true, mirrorTopBottom: false, turns: false, Square);

        Assert.IsTrue(filled.Entry!.Cells[layout.MirrorLeftRight(leftEnd)]!.FlipHorizontal);
        Assert.IsTrue(SpritePartEdits.FillEmpty(wall, 0, mirrorLeftRight: false, mirrorTopBottom: false, turns: false, Square).IsRefused);
    }

    [TestMethod]
    public void CopyTo_PutsThePieceTurnedIntoTheChosenSlotsOfItsOwnSet()
    {
        var cells = new SpriteManifestCell?[SpriteLinkLayout.Cardinal.SlotCount * 2];
        var source = SpriteLinkLayout.Cardinal.SlotCount + 3;
        cells[source] = Cell(2, 2);

        var copied = SpritePartEdits.CopyTo(Linked(cells), 0, source, [5, 6], SpriteCellTurn.Turn180, Square).Entry!;

        Assert.AreEqual(180, copied.Cells[SpriteLinkLayout.Cardinal.SlotCount + 5]!.Rotation);
        Assert.AreEqual(180, copied.Cells[SpriteLinkLayout.Cardinal.SlotCount + 6]!.Rotation);
        Assert.IsNull(copied.Cells[5], "The copy stays in the source's own set.");
    }

    [TestMethod]
    public void ChangingKind_ReshapesTheCells_OptionsToOneSetEach_AndBack()
    {
        var options = Options(Cell(0, 0), Cell(1, 0));

        var linked = SpritePartEdits.ChangeKind(options, SpriteEntryKind.LinkedSet).Entry!;
        Assert.AreEqual(SpriteLinking.Cardinal, linked.Linking);
        Assert.HasCount(SpriteLinkLayout.Cardinal.SlotCount * 2, linked.Cells);

        var back = SpritePartEdits.ChangeKind(linked, SpriteEntryKind.Options).Entry!;
        CollectionAssert.AreEqual(new SpriteManifestCell?[] { Cell(0, 0), Cell(1, 0) }, back.Cells);

        var wall = SpritePartEdits.ChangeKind(linked, SpriteEntryKind.Wall).Entry!;
        Assert.AreEqual(SpriteLinking.Cardinal, wall.Top!.Linking, "A Cardinal linked set becomes a wall's top.");
        Assert.AreEqual(SpriteLinking.Horizontal, wall.Linking);
        Assert.IsTrue(SpritePartEdits.ChangeKind(options, SpriteEntryKind.Options).IsRefused);
    }

    [TestMethod]
    public void ACellAddedAfterAnother_GoesRightOfIt_ThenToTheNextRow_NeverOffTheSheet()
    {
        Assert.AreEqual((2, 1), SpritePartEdits.NextCellAfter(Cell(0, 1, 2, 1), Sheet, (64, 64)));
        Assert.AreEqual((0, 2), SpritePartEdits.NextCellAfter(Cell(2, 1, 2, 1), Sheet, (64, 64)), "Past the last column it starts the row below.");
        Assert.AreEqual((3, 3), SpritePartEdits.NextCellAfter(Cell(3, 3), Sheet, (64, 64)), "On the last cell of the sheet it stays where it is.");
        Assert.AreEqual((4, 3), SpritePartEdits.NextCellAfter(Cell(3, 3), Sheet, null), "With no size known, just right of it.");
    }

    [TestMethod]
    public void AWallMadeOptions_KeepsItsTopsPiecesAsOptionsToo()
    {
        var face = new SpriteManifestCell?[SpriteLinkLayout.Horizontal.SlotCount];
        face[0] = Cell(0, 0);
        var top = new SpriteManifestCell?[SpriteLinkLayout.Cardinal.SlotCount];
        top[0] = Cell(1, 0);
        top[1] = Cell(0, 0);
        var wall = new SpriteManifestEntry("Wall", [.. face], Linking: SpriteLinking.Horizontal, Top: new SpriteManifestPart([.. top], Linking: SpriteLinking.Cardinal));

        var options = SpritePartEdits.ChangeKind(wall, SpriteEntryKind.Options).Entry!;

        CollectionAssert.AreEqual(new SpriteManifestCell?[] { Cell(0, 0), Cell(1, 0) }, options.Cells, "Each distinct piece of the face and the top, once.");
        Assert.IsNull(options.Top);
    }

    [TestMethod]
    public void APivot_NeedsPixelsPerTile()
    {
        Assert.IsTrue(SpritePartEdits.SetPivot(Options(Cell(0, 0)), 0, 8, 12).IsRefused);

        var placed = SpritePartEdits.SetPivot(Options(Cell(0, 0)) with { PixelsPerTile = 16 }, 0, 8, 12).Entry!;
        Assert.AreEqual((8, 12), (placed.PivotX, placed.PivotY));
    }

    [TestMethod]
    public void ASheetsOffset_MovesItsGrid_AndLeavesOutTheColumnsItPushesOffTheSheet()
    {
        var offset = Sheet with { MarginX = 8, MarginY = 4 };

        Assert.AreEqual(new SpriteSourceRectangle(24, 20, 16, 16), new SpriteManifestCell(offset.Id, 1, 1).SourceRectangleOn(offset));
        Assert.AreEqual(3, offset.ColumnsAcross(64));
        Assert.AreEqual(3, offset.RowsDown(64));
        Assert.IsNotNull(SpritePartEdits.CellBetween(offset, (64, 64), (2, 2), (2, 2), (1, 1)));
        Assert.IsNull(SpritePartEdits.CellBetween(offset, (64, 64), (3, 0), (3, 0), (1, 1)), "Eight pixels in, a fourth column would run off a 64-pixel sheet.");
    }

    [TestMethod]
    public void AWallWithAnEmptyTop_MadeALinkedSet_KeepsItsFace()
    {
        var wall = Options(Cell(0, 0)) with { Top = new SpriteManifestPart([.. new SpriteManifestCell?[SpriteLinkLayout.Cardinal.SlotCount]], Linking: SpriteLinking.Cardinal) };

        var linked = SpritePartEdits.ChangeKind(wall, SpriteEntryKind.LinkedSet);

        Assert.Contains(Cell(0, 0), linked.Entry!.Cells);
        Assert.IsNull(linked.Entry.Top);
    }

    [TestMethod]
    public void ChangingKind_DropsTheEdgeThicknessOnlyTheOldKindHas()
    {
        var edges = Linked(new SpriteManifestCell?[] { Cell(0, 0) }) with { EdgeThicknessPixels = 3 };

        Assert.IsNull(SpritePartEdits.ChangeKind(edges, SpriteEntryKind.Options).Entry!.EdgeThicknessPixels);
    }
}
