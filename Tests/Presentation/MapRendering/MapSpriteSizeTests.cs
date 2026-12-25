using Game.Content;
using SpriteFormat;
using Tests.UIEngine;
using UIEngine.Rendering;
using UIEngine.TileMaps;

namespace Tests.Presentation.MapRendering;

/// <summary>Where and how large the checked-in sprites stand on the isometric map, in tile widths across and tile heights down from their footprint's south corner.</summary>
[TestClass]
public sealed class MapSpriteSizeTests
{
    private const float Tolerance = 0.001f;

    /// <summary>How high the Gothic Crypt walls the game draws rise above the ground they stand on, cut and tall, in tile widths at 128 pixels a tile.</summary>
    private const float CutWallHeight = 46f / 128f;
    private const float TallWallHeight = 131f / 128f;

    private static readonly SpriteManifestResolver Sprites = SpriteManifestResolver.Load(TestSprites.ManifestPath, new IsometricProjection().PlacementRules);

    private static SpriteTileArea Drawn(Guid spriteId, int columns, int rows)
    {
        Assert.IsTrue(Sprites.TryGetFirst(spriteId, out var sprite));
        Assert.IsNotNull(sprite.Placement, "Sized by its record, not by default.");
        var frame = SpritePlacementFrame.Isometric(columns, rows, IsometricProjection.ViewReachBox);
        return SpritePlacementTiles.DrawnTiles(frame, sprite.SourceRectangle.Width, sprite.SourceRectangle.Height, sprite.Placement);
    }

    private static IEnumerable<object[]> Creatures => [[BuiltInSpriteIds.Player], [BuiltInSpriteIds.Goblin]];

    /// <summary>The isometric packs paint a prop with its bottom-centre on the south corner of its footprint.</summary>
    [TestMethod]
    [DataRow("Stone Crypt Chest Closed", 1, 1)]
    [DataRow("Stone Crypt Chest Open", 1, 1)]
    [DataRow("Stone Crypt Wall Torch", 1, 1)]
    [DataRow("Stone Crypt Wall Torch Mirrored", 1, 1)]
    [DataRow("Stone Crypt Barrel", 1, 1)]
    [DataRow("Stone Crypt Crates", 1, 1)]
    [DataRow("Stone Crypt Stalagmites", 1, 1)]
    [DataRow("Stone Crypt Brazier", 1, 1)]
    [DataRow("Stone Crypt Bone Pile", 1, 1)]
    [DataRow("Stone Crypt Table", 1, 1)]
    [DataRow("Stone Crypt Rubble", 1, 1)]
    [DataRow("Stone Crypt Sarcophagus Closed", 2, 1)]
    [DataRow("Gothic Crypt Chest Closed", 1, 1)]
    [DataRow("Gothic Crypt Chest Open", 1, 1)]
    [DataRow("Gothic Crypt Altar On", 2, 2)]
    public void AnIsometricPacksProp_StandsItsBottomCentreOnItsFootprintsSouthCorner(string name, int columns, int rows)
    {
        var drawn = Drawn(Sprites.Entries.Single(entry => entry.Name == name).Id, columns, rows);

        Assert.AreEqual(0f, drawn.Bottom, Tolerance);
        Assert.AreEqual(0f, (drawn.Left + drawn.Right) / 2f, 0.01f);
    }

    /// <summary>A mixed pile's bag lies around the middle of its tile, about half as tall as whoever stands beside it.</summary>
    [TestMethod]
    [DynamicData(nameof(Creatures))]
    public void AnItemPilesBag_IsMuchSmallerThanACreature_AndLiesOverItsTilesCentre(Guid creatureSpriteId)
    {
        var bag = Drawn(BuiltInSpriteIds.LootBag, 1, 1);

        Assert.IsLessThan(0.6f, bag.Width);
        Assert.IsLessThan(0.6f, bag.Height / Drawn(creatureSpriteId, 1, 1).Height);
        Assert.AreEqual(0f, (bag.Left + bag.Right) / 2f, 0.01f);
        Assert.IsLessThan(-0.5f, bag.Top);
        Assert.IsGreaterThan(-0.5f, bag.Bottom);
        Assert.IsLessThan(0f, bag.Bottom);
    }

    [TestMethod]
    [DynamicData(nameof(Creatures))]
    public void AOneTileCreature_StandsTallerThanACutWall_AndShorterThanATallOne(Guid spriteId)
    {
        var drawn = Drawn(spriteId, 1, 1);

        var heightInTileWidths = drawn.Height / 2f;
        Assert.IsGreaterThan(CutWallHeight, heightInTileWidths);
        Assert.IsLessThan(TallWallHeight, heightInTileWidths);
    }

    [TestMethod]
    [DynamicData(nameof(Creatures))]
    public void ALargerCreature_IsTheSamePictureBigger_AsManyTimesAsItsFootprint(Guid spriteId)
    {
        var one = Drawn(spriteId, 1, 1);
        var two = Drawn(spriteId, 2, 2);
        var three = Drawn(spriteId, 3, 3);

        Assert.AreEqual(2f, two.Height / one.Height, Tolerance);
        Assert.AreEqual(3f, three.Height / one.Height, Tolerance);
        Assert.AreEqual(3f, three.Width / one.Width, Tolerance);
    }

    /// <summary>How much wider than its art a gothic prop's cell is, in tiles: the clear margin and soft shadow around it.</summary>
    private const float ClearMargin = 0.3f;

    [TestMethod]
    public void ShrinesAndTheShopStand_AreNoWiderThanTheirFootprints_ButForTheClearMarginAroundThem()
    {
        foreach (var shrine in new[] { BuiltInSpriteIds.Shrine, BuiltInSpriteIds.AntiMagicShrine, BuiltInSpriteIds.AntiLiteracyShrine })
        {
            Assert.IsLessThan(1f + ClearMargin, Drawn(shrine, 1, 1).Width);
        }

        Assert.IsLessThan(2f, Drawn(BuiltInSpriteIds.ShopStand, 2, 2).Width);
    }
}
