using Engine.Content;
using Game.Content;
using Microsoft.Xna.Framework;
using Presentation.MapRendering;
using Presentation.Rendering;
using SpriteFormat;
using UIEngine.Rendering;
using UIEngine.TileMaps;

namespace Tests.Presentation.Rendering;

/// <summary>What must be true of every sprite and sheet the game ships, and of its test master's, in the game's own projection.</summary>
[TestClass]
public sealed class ShippedSpriteManifestTests
{
    private const float Tolerance = 0.0001f;

    private static string CheckedInManifestPath => TestSprites.ShippedManifestPath;

    private static string CheckedInSheetsPath => Path.Combine(Path.GetDirectoryName(CheckedInManifestPath)!, SpriteSheets.FileName);

    /// <summary>The table is canonical: reading the checked-in table and writing it back unchanged doesn't change a byte.</summary>
    [TestMethod]
    public void Serialize_TheCheckedInTable_WritesItBackUnchanged()
    {
        var text = File.ReadAllText(CheckedInManifestPath);

        var rewritten = SpriteManifest.Serialize(SpriteManifest.ReadEntries(CheckedInManifestPath));

        Assert.AreEqual(text, rewritten);
    }

    [TestMethod]
    public void Load_TheCheckedInTable_KeepsFileOrder_WhichIsGuidOrder()
    {
        var entries = SpriteManifest.ReadEntries(CheckedInManifestPath);

        var manifest = SpriteManifest.Load(CheckedInManifestPath, GameMapView.PlacementRules);

        CollectionAssert.AreEqual(entries.Select(entry => entry.Id).ToList(), manifest.Entries.Select(entry => entry.Id).ToList());
        CollectionAssert.AreEqual(entries.Select(entry => entry.Id).Order(ContentGuid.FileOrder).ToList(), entries.Select(entry => entry.Id).ToList());
    }

    /// <summary>In 3/4 only art made for the isometric view may be left out: much of it reaches below its pivot, where 3/4 draws nothing. Every sprite on the 3/4 pack's sheets loads in both.</summary>
    [TestMethod]
    public void Load_InThreeQuarter_KeepsEverySpriteOfTheThreeQuarterPack()
    {
        var threeQuarter = SpriteManifest.Load(TestSprites.ManifestPath, new ThreeQuarterProjection().PlacementRules);
        var threeQuarterPack = SpriteManifest.ReadEntries(TestSprites.ManifestPath)
            .Where(static entry => entry.Cells.Any(static cell => cell is not null && TestSprites.Sheets.SheetOf(cell)!.Path.StartsWith("Pixel Crawler", StringComparison.Ordinal)))
            .ToList();

        Assert.IsNotEmpty(threeQuarterPack);
        foreach (var entry in threeQuarterPack)
        {
            Assert.IsTrue(threeQuarter.TryGetEntry(entry.Id, out _), entry.Name);
        }

        Assert.IsEmpty(SpriteManifest.Load(TestSprites.ManifestPath, new IsometricProjection().PlacementRules).Problems);
    }

    [TestMethod]
    public void Load_TheCheckedInTable_ReportsNoProblems_InTheGamesProjection()
    {
        var problems = SpriteManifest.Load(CheckedInManifestPath, GameMapView.PlacementRules).Problems;
        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    [TestMethod]
    public void Load_TheCheckedInSheets_AreCanonicalInGuidOrder_WithNoProblems()
    {
        var text = File.ReadAllText(CheckedInSheetsPath);

        var sheets = SpriteSheets.Load(CheckedInSheetsPath);
        var ids = sheets.All.Select(static sheet => sheet.Id).ToList();

        Assert.IsEmpty(sheets.Problems);
        CollectionAssert.AreEqual(ids.Order(ContentGuid.FileOrder).ToList(), ids);
        Assert.AreEqual(text, ContentTable.Write(SpriteSheets.TableName, sheets.All, SpriteManifest.Types));
    }

    [TestMethod]
    public void Load_EveryCheckedInCell_IsOnACheckedInSheet()
    {
        var manifest = SpriteManifest.Load(CheckedInManifestPath, GameMapView.PlacementRules);

        foreach (var entry in manifest.Entries)
        {
            foreach (var cell in entry.Cells.Concat(entry.Top?.Cells ?? []).OfType<SpriteManifestCell>())
            {
                Assert.IsNotNull(manifest.Sheets.SheetOf(cell), $"{entry.Name} has a cell on no sheet.");
            }
        }
    }

    /// <summary>Game only names sprites: what a name draws as is Presentation's, so Game never sees the manifest.</summary>
    [TestMethod]
    public void Game_DoesNotReferenceSpriteFormat()
    {
        var references = typeof(global::Game.World.World).Assembly.GetReferencedAssemblies().Select(reference => reference.Name).ToList();

        CollectionAssert.DoesNotContain(references, typeof(SpriteManifest).Assembly.GetName().Name);
    }

    /// <summary>The footprint cap is Game's rule and the reach box the game's chosen projection's; a Huge footprint must stay inside the box, or the walks would miss part of it.</summary>
    [TestMethod]
    public void MaximumFootprintTiles_StaysInsideTheReachBox()
    {
        var huge = new Point(global::Game.Blueprints.ResolvedBlueprint.MaximumFootprintTiles, global::Game.Blueprints.ResolvedBlueprint.MaximumFootprintTiles);

        Assert.IsTrue(GameMapView.Projection.PlacementFrameFor(huge).HoldsItsFootprint);
    }

    /// <summary>Catches a builder that wrote a shape the game can't read, or an entry outside the reach box.</summary>
    [TestMethod]
    public void Parse_CheckedInManifest_LoadsWithEveryEntryInsideTheReachBox()
    {
        var json = File.ReadAllText(TestSprites.ShippedManifestPath);

        var entries = SpriteManifest.Read(json, SpriteManifest.FileName, TestSprites.ShippedSheets, GameMapView.PlacementRules);

        Assert.IsNotEmpty(entries.Entries);
        Assert.IsEmpty(entries.Problems);
    }

    /// <summary>Every sprite code names (BuiltInSpriteIds, PresentationSpriteIds); one missing would quietly draw its fallback glyph.</summary>
    [TestMethod]
    public void TryGetFirst_EverySpriteCodeNames_IsInTheShippedManifest()
    {
        var shipped = SpriteManifestResolver.Load(TestSprites.ShippedManifestPath, new IsometricProjection().PlacementRules);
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
        var manifest = SpriteManifest.Load(TestSprites.ShippedManifestPath, new IsometricProjection().PlacementRules);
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

    /// <summary>The row walk overscans by the reach box, so nothing in the checked-in manifest may draw outside it at any footprint up to Huge.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DrawnTiles_EveryCheckedInPlacedCell_StaysInsideTheReachBoxAtEveryFootprintUpToHuge(bool isIsometric)
    {
        ITileProjection projection = isIsometric ? new IsometricProjection() : new ThreeQuarterProjection();
        var entries = SpriteManifest.Load(TestSprites.ShippedManifestPath, projection.PlacementRules).Entries;
        var parts = entries.Select(entry => (entry.Name, Part: entry.Face)).Concat(entries.Where(entry => entry.Top is not null).Select(entry => (entry.Name, Part: entry.Top!)));

        foreach (var (name, part) in parts)
        {
            foreach (var cell in part.Cells.OfType<SpriteManifestCell>())
            {
                for (byte width = 1; width <= 3; width++)
                {
                    for (byte height = 1; height <= 3; height++)
                    {
                        var sheet = TestSprites.ShippedSheets.SheetOf(cell)!;
                        var frame = projection.PlacementFrameFor(new Point(width, height));
                        var area = SpritePlacementTiles.DrawnTiles(frame, cell.SourceWidthOn(sheet), cell.SourceHeightOn(sheet), part.PlacementFor(cell, sheet));

                        var context = $"{name} at {width}x{height}: {area}";
                        Assert.IsGreaterThanOrEqualTo(frame.Room.Left - Tolerance, area.Left, context);
                        Assert.IsLessThanOrEqualTo(frame.Room.Right + Tolerance, area.Right, context);
                        Assert.IsGreaterThanOrEqualTo(frame.Room.Top - Tolerance, area.Top, context);
                        Assert.IsLessThanOrEqualTo(frame.Room.Bottom + Tolerance, area.Bottom, context);
                    }
                }
            }
        }
    }
}
