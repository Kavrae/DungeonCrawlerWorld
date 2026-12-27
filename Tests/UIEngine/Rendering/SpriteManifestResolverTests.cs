using Game.Content;
using Presentation.Rendering;
using SpriteFormat;
using UIEngine.Rendering;
using UIEngine.TileMaps;

namespace Tests.UIEngine.Rendering;

[TestClass]
public sealed class SpriteManifestResolverTests
{
    private static SpriteManifestResolver ResolverOf(params SpriteManifestEntry[] entries) =>
        new(SpriteManifest.FromEntries(entries.Select(entry => entry with { Id = IdOf(entry.Name) }), TestSpriteSheets.Of("sheet.png", "shared-sheet.png"), new ThreeQuarterProjection().PlacementRules));

    private static Guid IdOf(string name) => SpriteManifestEntry.IdFor(name);

    /// <summary>Every sprite code names (BuiltInSpriteIds, PresentationSpriteIds); one missing would quietly draw its fallback glyph.</summary>
    [TestMethod]
    public void TryGetFirst_EverySpriteCodeNames_IsInTheShippedManifest()
    {
        var shipped = SpriteManifestResolver.Load(TestSprites.ShippedManifestPath, global::Presentation.MapRendering.GameMapView.PlacementRules);
        var named = typeof(BuiltInSpriteIds).GetFields().Concat(typeof(PresentationSpriteIds).GetFields()).Where(field => field.FieldType == typeof(Guid));
        foreach (var field in named)
        {
            Assert.IsTrue(shipped.TryGetFirst((Guid)field.GetValue(null)!, out _), $"{field.DeclaringType!.Name}.{field.Name} is not in master's Sprites table.");
        }

        foreach (var (rarity, frame) in PresentationSpriteIds.RarityFrames)
        {
            Assert.IsTrue(shipped.TryGetFirst(frame, out _), $"{rarity}'s frame is not in master's Sprites table.");
        }
    }

    /// <summary>Every shipped entry's icon is its first cell, placed, turned and tinted as the entry says.</summary>
    [TestMethod]
    public void TryGetFirst_EveryShippedEntry_IsItsFirstCell()
    {
        var manifest = SpriteManifest.Load(Tests.UIEngine.TestSprites.ShippedManifestPath, global::Presentation.MapRendering.GameMapView.PlacementRules);
        var resolver = new SpriteManifestResolver(manifest);

        foreach (var entry in manifest.Entries)
        {
            var found = resolver.TryGetFirst(entry.Id, out var sprite);

            Assert.AreEqual(entry.Cells[0] is not null, found, $"'{entry.Name}'");
            if (entry.Cells[0] is { } first)
            {
                var sheet = manifest.Sheets.SheetOf(first)!;
                Assert.AreEqual(SpriteManifestResolver.ToSpriteView(first, sheet, entry.PlacementFor(first, sheet)), sprite with { Sizes = null }, $"'{entry.Name}'");
            }
        }
    }

    /// <summary>The entity variant hash moved from Game unchanged, salt included, so no entity changed its look: pinned against the formula it had.</summary>
    [TestMethod]
    [DataRow(0u)]
    [DataRow(1u)]
    [DataRow(12345u)]
    [DataRow(0xDEADBEEFu)]
    public void TryGetForEntity_PicksTheCellTheOriginalHashPicked(uint seed)
    {
        var cells = Enumerable.Range(0, 5).Select(index => TestSpriteSheets.Cell("sheet.png", index, 0)).ToList();
        var resolver = ResolverOf(new SpriteManifestEntry("Five", [.. cells]));

        var mixed = (seed ^ 0x85EBCA6Bu) * 0x9E3779B97F4A7C15UL;
        mixed ^= mixed >> 31;
        var expectedIndex = (int)(mixed % 5u);

        Assert.IsTrue(resolver.TryGetForEntity(IdOf("Five"), seed, out var sprite));
        Assert.AreEqual(expectedIndex * 16, sprite.SourceRectangle.X);
    }

    /// <summary>A sheet holds its texture once loaded: two entries naming one sheet must share one SpriteSheet, so the texture is loaded once and read from it.</summary>
    [TestMethod]
    public void TerrainAndEntitySprites_OfOneSheet_ShareOneSpriteSheet()
    {
        var resolver = ResolverOf(new SpriteManifestEntry("Floor", [TestSpriteSheets.Cell("shared-sheet.png", 0, 0)]));

        Assert.IsTrue(resolver.TryGetFirst(IdOf("Floor"), out var icon));
        Assert.IsTrue(resolver.TryGetTerrainSprites(IdOf("Floor"), out var terrain));
        Assert.IsTrue(terrain.TryGetFace(seed: 0, mask: null, out var face));
        Assert.IsTrue(ReferenceEquals(icon.Sheet, face.Sheet));
    }

    [TestMethod]
    public void TwoEntriesNamingOneSheet_ShareOneSpriteSheet()
    {
        var resolver = ResolverOf(
            new SpriteManifestEntry("First", [TestSpriteSheets.Cell("shared-sheet.png", 0, 0)]),
            new SpriteManifestEntry("Second", [TestSpriteSheets.Cell("shared-sheet.png", 1, 0)]));

        Assert.IsTrue(resolver.TryGetFirst(IdOf("First"), out var first));
        Assert.IsTrue(resolver.TryGetFirst(IdOf("Second"), out var second));
        Assert.IsTrue(ReferenceEquals(first.Sheet, second.Sheet));
    }

    [TestMethod]
    public void TryGetFirst_AnAbsentGuid_IsAMiss()
    {
        Assert.IsFalse(TestSprites.Resolver.TryGetFirst(IdOf("No such sprite"), out _));
        Assert.IsNull(TestSprites.Resolver.FirstOrNull(null));
    }

    [TestMethod]
    public void TryGetFirst_AnUnfinishedSetWhoseFirstSlotIsEmpty_IsAMiss()
    {
        var cells = Enumerable.Range(0, 16).Select(index => (SpriteManifestCell?)TestSpriteSheets.Cell("sheet.png", index, 0)).ToList();
        cells[0] = null;

        var resolver = ResolverOf(new SpriteManifestEntry("Unfinished", cells, Linking: SpriteLinking.Cardinal));

        Assert.IsFalse(resolver.TryGetFirst(IdOf("Unfinished"), out _));
    }

    [TestMethod]
    public void TryGetFirst_APlacedTurnedTintedCell_CarriesAllThree()
    {
        var cell = TestSpriteSheets.Cell("sheet.png", 1, 2, Rotation: 90, FlipHorizontal: true, Tint: "#80C0FF");

        var resolver = ResolverOf(new SpriteManifestEntry("Mossy", [cell], PixelsPerTile: 8));

        Assert.IsTrue(resolver.TryGetFirst(IdOf("Mossy"), out var sprite));
        Assert.AreEqual(new Microsoft.Xna.Framework.Rectangle(16, 32, 16, 16), sprite.SourceRectangle);
        Assert.AreEqual(new SpritePlacement(8, 8, 16), sprite.Placement);
        Assert.AreEqual(new SpriteCellTransform(90, true, false), sprite.Transform);
        Assert.AreEqual(new Microsoft.Xna.Framework.Color(128, 192, 255), sprite.Tint);
    }

    [TestMethod]
    public void ADisabledSprite_DrawsItsReplacement_AndOneWithNoneDrawsNothing()
    {
        var kept = new SpriteManifestEntry("Kept", [TestSpriteSheets.Cell("sheet.png", 3, 1)]) { Id = IdOf("Kept") };
        var retired = IdOf("Retired");
        var dropped = IdOf("Dropped");
        var table = string.Join('\n',
            Engine.Content.ContentTable.Header(SpriteManifest.TableName),
            Engine.Content.ContentTable.WriteLine(kept, SpriteManifest.Types),
            Engine.Content.ContentTable.WriteDisabled(new SpriteManifestEntry("Retired", [TestSpriteSheets.Cell("sheet.png", 0, 0)]) { Id = retired }, kept.Id, SpriteManifest.Types),
            Engine.Content.ContentTable.WriteDisabled(new SpriteManifestEntry("Dropped", [TestSpriteSheets.Cell("sheet.png", 0, 0)]) { Id = dropped }, null, SpriteManifest.Types),
            string.Empty);

        var resolver = new SpriteManifestResolver(SpriteManifest.Read(table, SpriteManifest.FileName, TestSpriteSheets.Of("sheet.png"), new ThreeQuarterProjection().PlacementRules));

        Assert.IsTrue(resolver.TryGetFirst(kept.Id, out var expected));
        Assert.IsTrue(resolver.TryGetFirst(retired, out var drawn));
        Assert.AreEqual(expected, drawn);
        Assert.IsTrue(resolver.TryGetTerrainSprites(retired, out _));
        Assert.IsFalse(resolver.Contains(dropped));
        CollectionAssert.AreEqual(new[] { new SpriteEntryName(kept.Id, "Kept") }, resolver.Entries.ToArray());
    }
}
