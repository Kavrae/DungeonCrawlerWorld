using SpriteFormat;
using UIEngine.Rendering;
using UIEngine.TileMaps;

namespace Cadence.Tests.UIEngine.Rendering;

[TestClass]
public sealed class TerrainSpriteSetTests
{
    private const string FloorName = "Floor";
    private const string WallName = "Wall";
    private const string SheetPath = "sheet.png";

    private static readonly SpriteSheets Sheets = TestSpriteSheets.Of(SheetPath);

    private static readonly SpriteManifest Manifest = SpriteManifest.FromEntries([Floor(), Wall()], Sheets, new ThreeQuarterProjection().PlacementRules);

    private static readonly SpriteManifestResolver Resolver = new(Manifest);

    private static SpriteManifestCell Cell(int column, int row, int rowSpan = 0) => TestSpriteSheets.Cell(SheetPath, column, row) with { RowSpan = rowSpan };

    private static SpriteManifestEntry Floor() => new(FloorName, [Cell(0, 0), Cell(1, 0), Cell(2, 0)]) { Id = SpriteManifestEntry.IdFor(FloorName) };

    /// <summary>A two-row face of two variant sets, the second with only its standalone piece, under a top holding only its fully joined one.</summary>
    private static SpriteManifestEntry Wall()
    {
        var topCells = new List<SpriteManifestCell?>(new SpriteManifestCell?[SpriteLinks.CellsPerSet(SpriteLinking.Cardinal)]);
        topCells[SpriteLinks.FallbackMask(SpriteLinking.Cardinal)] = Cell(0, 6);
        topCells[0] = Cell(1, 6);
        return new SpriteManifestEntry(WallName, [Cell(0, 1, 2), Cell(1, 1, 2), Cell(2, 1, 2), Cell(3, 1, 2), Cell(4, 1, 2), null, null, null], PixelsPerTile: 16, Linking: SpriteLinking.Horizontal)
        {
            Id = SpriteManifestEntry.IdFor(WallName),
            Top = new SpriteManifestPart(topCells, PixelsPerTile: 16, Linking: SpriteLinking.Cardinal),
        };
    }

    private static SpriteManifestEntry EntryOf(string name)
    {
        Assert.IsTrue(Manifest.TryGetEntry(name, out var entry), string.Join(Environment.NewLine, Manifest.Problems));
        return entry;
    }

    private static TerrainSpriteSet SetOf(string name)
    {
        Assert.IsTrue(Resolver.TryGetTerrainSprites(SpriteManifestEntry.IdFor(name), out var sprites));
        return sprites;
    }

    private static SpriteView Expected(SpriteManifestPart part, int index)
    {
        var cell = part.Cells[index]!;
        var sheet = Sheets.SheetOf(cell)!;
        return SpriteManifestResolver.ToSpriteView(cell, sheet, part.PlacementFor(cell, sheet));
    }

    [TestMethod]
    public void AFloorWithNoTop_HasNone()
    {
        var sprites = SetOf(FloorName);

        Assert.IsFalse(sprites.HasTop);
        Assert.IsFalse(sprites.TryGetTop(0, mask: null, out _));
    }

    [TestMethod]
    public void AWallsTop_FollowsTheSeedsVariant_FallsBackToItsFullyJoinedPiece_RaisedByItsFacesHeight()
    {
        var entry = EntryOf(WallName);
        var top = entry.Top!;
        var sprites = SetOf(WallName);

        for (var variant = 0; variant < sprites.VariantCount; variant++)
        {
            var expectedIndex = SpriteLinks.CellIndexFor(top, variant, SpriteLinks.FallbackMask(top.Linking));

            Assert.IsTrue(sprites.TryGetTop((uint)variant, mask: null, out var sprite));
            Assert.AreEqual(Expected(top, expectedIndex), sprite);
        }

        Assert.AreEqual(entry.Face.HeightRows(Sheets), sprites.TopRaisedRows);
    }

    [TestMethod]
    public void AWallFace_IsItsPieceForTheMask_InTheSeedsSet()
    {
        var entry = EntryOf(WallName);
        var sprites = SetOf(WallName);

        for (var variant = 0; variant < sprites.VariantCount; variant++)
        {
            foreach (var mask in new[] { SpriteLinks.Standalone, SpriteLinks.HorizontalEast, SpriteLinks.HorizontalWest, SpriteLinks.HorizontalEast | SpriteLinks.HorizontalWest })
            {
                var expectedIndex = SpriteLinks.CellIndexFor(entry.Face, variant, mask);

                Assert.IsTrue(sprites.TryGetFace((uint)variant, mask, out var sprite));
                Assert.AreEqual(Expected(entry.Face, expectedIndex), sprite);
            }
        }
    }

    [TestMethod]
    public void VariantCount_IsAPercentileWithChances_OtherwiseTheLargerSetCount()
    {
        var entry = EntryOf(WallName);

        var expectedCount = entry.VariantWeights is not null || entry.Top?.VariantWeights is not null
            ? SpriteLinks.PercentileRange
            : System.Math.Max(entry.Cells.Count / SpriteLinks.CellsPerSet(entry.Linking), entry.Top!.Cells.Count / SpriteLinks.CellsPerSet(entry.Top.Linking));

        Assert.AreEqual(expectedCount, SetOf(WallName).VariantCount);
    }

    [TestMethod]
    public void AFloorsOption_IsTheOneTheSeedPicks_AndASeedPastTheCountWraps()
    {
        var entry = EntryOf(FloorName);
        var sprites = SetOf(FloorName);
        Assert.IsGreaterThan(1, sprites.VariantCount);

        Assert.IsTrue(sprites.TryGetFace(1, mask: null, out var picked));
        Assert.IsTrue(sprites.TryGetFace((uint)(1 + 7 * sprites.VariantCount), mask: null, out var wrapped));

        Assert.AreEqual(Expected(entry.Face, 1), picked);
        Assert.AreEqual(picked, wrapped);
    }
}
