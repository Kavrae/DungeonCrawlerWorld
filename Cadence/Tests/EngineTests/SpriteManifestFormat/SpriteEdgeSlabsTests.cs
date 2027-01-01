using SpriteFormat;
using UIEngine.TileMaps;

namespace Cadence.Tests.EngineTests.SpriteManifestFormat;

[TestClass]
public sealed class SpriteEdgeSlabsTests
{
    private const int AllSides = SpriteLinks.North | SpriteLinks.East | SpriteLinks.South | SpriteLinks.West;

    private static List<SpriteEdgeSlab> SlabsOf(int joinedMask)
    {
        List<SpriteEdgeSlab> slabs = [];
        SpriteEdgeSlabs.AddTo(slabs, joinedMask, SpriteEdgeSlabs.DefaultThicknessTiles);
        return slabs;
    }

    /// <summary>Where a tool stands a piece on its own is where some wall draws it.</summary>
    [TestMethod]
    public void EveryPieceOnItsOwn_StandsWhereAWallDrawsIt()
    {
        var drawn = Enumerable.Range(0, SpriteEdgeSlabs.FullyJoined + 1).SelectMany(SlabsOf).ToHashSet();

        for (var slot = 0; slot < SpriteLinkLayout.Edges.SlotCount; slot++)
        {
            var piece = SpriteEdgeSlabs.PieceFor(slot, SpriteEdgeSlabs.DefaultThicknessTiles);
            Assert.AreEqual(slot, piece.Slot);
            Assert.Contains(piece, drawn, SpriteLinkLayout.Edges.Describe(slot));
        }
    }

    [TestMethod]
    public void AWallJoinedOnEverySide_DrawsNothing() => Assert.IsEmpty(SlabsOf(SpriteEdgeSlabs.FullyJoined));

    [TestMethod]
    [DataRow(SpriteLinks.South, SpriteLinks.EdgeSlabAlongXTall, 0, 1)]
    [DataRow(SpriteLinks.East, SpriteLinks.EdgeSlabAlongYTall, 1, 0)]
    [DataRow(SpriteLinks.North, SpriteLinks.EdgeSlabAlongXCut, 0, -1)]
    [DataRow(SpriteLinks.West, SpriteLinks.EdgeSlabAlongYCut, -1, 0)]
    public void AnOpenSide_HasOneSlabFacingIt(int openSide, int expectedSlot, int facingColumn, int facingRow)
    {
        var slabs = SlabsOf(SpriteEdgeSlabs.FullyJoined & ~openSide);

        Assert.HasCount(1, slabs);
        Assert.AreEqual((expectedSlot, facingColumn, facingRow), (slabs[0].Slot, slabs[0].FacingColumn, slabs[0].FacingRow));
    }

    [TestMethod]
    [DataRow(SpriteLinks.NorthWest, SpriteLinks.EdgePillarCut)]
    [DataRow(SpriteLinks.NorthEast, SpriteLinks.EdgePillarTall)]
    [DataRow(SpriteLinks.SouthWest, SpriteLinks.EdgePillarTall)]
    [DataRow(SpriteLinks.SouthEast, SpriteLinks.EdgePillarTall)]
    public void AnOpenDiagonalBetweenJoinedSides_IsAPillar(int openDiagonal, int expectedSlot)
    {
        var slabs = SlabsOf(SpriteEdgeSlabs.FullyJoined & ~openDiagonal);

        Assert.HasCount(1, slabs);
        Assert.AreEqual(expectedSlot, slabs[0].Slot);
    }

    [TestMethod]
    public void EveryPiece_StandsInsideItsOwnTile()
    {
        for (var mask = 0; mask <= SpriteEdgeSlabs.FullyJoined; mask++)
        {
            foreach (var slab in SlabsOf(mask))
            {
                Assert.IsTrue(slab.Left >= 0 && slab.Top >= 0 && slab.SouthColumn <= 1 && slab.SouthRow <= 1, $"{slab} of mask {mask}");
            }
        }
    }

    [TestMethod]
    public void ALoneWall_HasASlabOnEachSide_AndNoPillar() =>
        CollectionAssert.AreEquivalent(
            new[] { SpriteLinks.EdgeSlabAlongXTall, SpriteLinks.EdgeSlabAlongYTall, SpriteLinks.EdgeSlabAlongXCut, SpriteLinks.EdgeSlabAlongYCut },
            SlabsOf(0).Select(static slab => slab.Slot).ToArray());

    private static SpriteManifestEntry Entry(int emptySlot = -1, int? pixelsPerTile = 16, int? thickness = 4) =>
        new("Edges", [.. Enumerable.Range(0, 6).Select(slot => slot == emptySlot ? null : TestSpriteSheets.Cell("sheet.png", slot, 0))], PixelsPerTile: pixelsPerTile, Linking: SpriteLinking.Edges, EdgeThicknessPixels: thickness) { Id = SpriteManifestEntry.IdFor("Edges") };

    private static string? ProblemOf(SpriteManifestEntry entry) =>
        SpriteManifestValidation.FindProblem(entry, TestSpriteSheets.Of("sheet.png"), new IsometricProjection().PlacementRules);

    [TestMethod]
    public void AnEdgesSet_LoadsWithoutItsCutPiecesAndPillars_ButNotWithoutATallSlab()
    {
        for (var slot = 0; slot < 6; slot++)
        {
            Assert.AreEqual(slot is SpriteLinks.EdgeSlabAlongXTall or SpriteLinks.EdgeSlabAlongYTall, ProblemOf(Entry(emptySlot: slot)) is not null, $"slot {slot}");
        }
    }

    [TestMethod]
    [DataRow(null, null)]
    [DataRow(16, 0)]
    [DataRow(16, 9)]
    public void AnEdgesSet_WithoutPixelsPerTile_OrTooThick_IsRefused(int? pixelsPerTile, int? thickness) =>
        Assert.IsNotNull(ProblemOf(Entry(pixelsPerTile: pixelsPerTile, thickness: thickness)));

    [TestMethod]
    public void EdgeThickness_OnAnotherLinking_IsRefused() =>
        Assert.IsNotNull(ProblemOf(Entry() with { Linking = SpriteLinking.None }));

    [TestMethod]
    public void AnEmptyCutPiece_DrawsItsTallOne_AndAnEmptyTallPillarNothing()
    {
        var cells = Entry().Cells.ToArray();
        cells[SpriteLinks.EdgeSlabAlongYCut] = null;
        cells[SpriteLinks.EdgePillarTall] = null;

        Assert.AreSame(cells[SpriteLinks.EdgeSlabAlongYTall], SpriteLinkLayout.Edges.PieceFor(cells, SpriteLinks.EdgeSlabAlongYCut));
        Assert.IsNull(SpriteLinkLayout.Edges.PieceFor(cells, SpriteLinks.EdgePillarTall));
    }

    [TestMethod]
    public void AnEdgesSet_RoundTripsThroughTheTable()
    {
        var entry = Entry();

        var line = SpriteManifest.Serialize([entry]);

        StringAssert.Contains(line, "\"lk\":\"Edges\"");
        StringAssert.Contains(line, "\"et\":4");
        Assert.IsTrue(SpriteManifest.Read(line, SpriteManifest.FileName, TestSpriteSheets.Of("sheet.png"), new IsometricProjection().PlacementRules).TryGetEntry("Edges", out var parsed));
        Assert.AreEqual((SpriteLinking.Edges, 4), (parsed.Linking, parsed.EdgeThicknessPixels));
        CollectionAssert.AreEqual(entry.Cells, parsed.Cells);
    }
}
