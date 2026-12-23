using System.Buffers.Binary;
using System.Text.Json;
using Microsoft.Xna.Framework;
using SpriteFormat;
using UIEngine.TileMaps;

namespace Tests.Presentation.MapRendering;

/// <summary>The art the isometric view will draw stays inside its reach box: the Stone Crypt sprites at their own size on their own footprint, and the Pixel Crawler creatures at their isometric scale.</summary>
/// <remarks>The Stone Crypt sprites are read from the pack's files: sizes from the PNGs, footprints from the pack's description, each standing its bottom edge on its footprint's south corner as the pack places them: with the pivot on the footprint's centre, a quarter of its pixels per tile below the image.</remarks>
[TestClass]
public sealed class IsometricReachOverArtTests
{
    private const int StoneCryptPixelsPerTile = 128;

    private const int PixelCrawlerCreaturePixelsPerTile = 32;

    private const float Tolerance = 0.0001f;

    private static readonly IsometricProjection Projection = new();

    private static string StoneCryptFolder => Path.Combine(TestRepository.Root, "DungeonCrawlerWorld", "Content", "Spritesheets", "StoneCrypt_LITE");

    [TestMethod]
    public void EveryStoneCryptSprite_OnItsOwnFootprint_FitsTheBoxUnshrunk()
    {
        var sprites = StoneCryptSprites();
        Assert.IsNotEmpty(sprites);

        foreach (var sprite in sprites)
        {
            var frame = Projection.PlacementFrameFor(sprite.Footprint) with { ShrinksToFit = false };
            var area = SpritePlacementTiles.DrawnTiles(frame, sprite.Width, sprite.Height, sprite.Placement);

            Console.WriteLine($"{sprite.Name}: {sprite.Width}x{sprite.Height} on {sprite.Footprint.X}x{sprite.Footprint.Y} at {sprite.Placement.PixelsPerTile} px a tile reaches {Describe(area)}");
            AssertInside(frame.Room, area, sprite.Name);
        }
    }

    [TestMethod]
    public void EveryStoneCryptSprite_FitsTheBoxAtEveryFootprintUpToHuge()
    {
        foreach (var sprite in StoneCryptSprites())
        {
            foreach (var footprint in FootprintsUpToHuge())
            {
                var frame = Projection.PlacementFrameFor(footprint);
                AssertInside(frame.Room, SpritePlacementTiles.DrawnTiles(frame, sprite.Width, sprite.Height, sprite.Placement), $"{sprite.Name} at {footprint.X}x{footprint.Y}");
            }
        }
    }

    [TestMethod]
    public void EveryPixelCrawlerCreature_AtItsIsometricScale_FitsTheBoxAtOneTile_AndAtEveryFootprintUpToHuge()
    {
        var creatures = PixelCrawlerCreatures();
        Assert.IsNotEmpty(creatures);

        foreach (var creature in creatures)
        {
            var oneTile = Projection.PlacementFrameFor(new Point(1, 1));
            var area = SpritePlacementTiles.DrawnTiles(oneTile, creature.Width, creature.Height, creature.Placement);
            Console.WriteLine($"{creature.Name}: {creature.Width}x{creature.Height} at {creature.Placement.PixelsPerTile} px a tile reaches {Describe(area)}");
            AssertInside(oneTile.Room, area, creature.Name);

            foreach (var footprint in FootprintsUpToHuge())
            {
                var frame = Projection.PlacementFrameFor(footprint);
                AssertInside(frame.Room, SpritePlacementTiles.DrawnTiles(frame, creature.Width, creature.Height, creature.Placement), $"{creature.Name} at {footprint.X}x{footprint.Y}");
            }
        }
    }

    private static IEnumerable<Point> FootprintsUpToHuge() =>
        from width in Enumerable.Range(1, 3)
        from height in Enumerable.Range(1, 3)
        select new Point(width, height);

    private static void AssertInside(SpriteTileArea room, SpriteTileArea area, string context)
    {
        Assert.IsGreaterThanOrEqualTo(room.Left - Tolerance, area.Left, $"{context}: {Describe(area)}");
        Assert.IsLessThanOrEqualTo(room.Right + Tolerance, area.Right, $"{context}: {Describe(area)}");
        Assert.IsGreaterThanOrEqualTo(room.Top - Tolerance, area.Top, $"{context}: {Describe(area)}");
        Assert.IsLessThanOrEqualTo(room.Bottom + Tolerance, area.Bottom, $"{context}: {Describe(area)}");
    }

    private static string Describe(SpriteTileArea area) =>
        $"{-area.Top:0.##} tile heights above, {-area.Left:0.##} tile widths left and {area.Right:0.##} right of its pivot";

    private static List<PlacedArt> StoneCryptSprites()
    {
        if (!Directory.Exists(StoneCryptFolder))
        {
            Assert.Inconclusive("The sprite packs aren't in this checkout: their licences keep them out of the repository.");
        }

        var footprintsByFile = new Dictionary<string, (float Width, float Height)>(StringComparer.OrdinalIgnoreCase);
        using var description = JsonDocument.Parse(File.ReadAllText(Path.Combine(StoneCryptFolder, "stone_crypt_lite.json")));
        foreach (var group in new[] { "walls", "props", "floors", "decals" })
        {
            foreach (var sprite in description.RootElement.GetProperty(group).EnumerateObject())
            {
                var file = sprite.Value.GetProperty("files").GetProperty("@128")[0].GetString()!;
                var footprint = sprite.Value.TryGetProperty("footprint", out var size) ? (size[0].GetSingle(), size[1].GetSingle()) : (1f, 1f);
                footprintsByFile[Path.GetFullPath(Path.Combine(StoneCryptFolder, file))] = footprint;
            }
        }

        var sprites = new List<PlacedArt>();
        foreach (var (file, (footprintWidth, footprintHeight)) in footprintsByFile)
        {
            var (width, height) = PngSize(file);
            var footprint = new Point((int)MathF.Ceiling(footprintWidth), (int)MathF.Ceiling(footprintHeight));
            var pixelsPerTile = StoneCryptPixelsPerTile * (footprint.X + footprint.Y) / 2;
            sprites.Add(new PlacedArt(Path.GetFileNameWithoutExtension(file), width, height, footprint, new SpritePlacement(pixelsPerTile, width / 2, height + (pixelsPerTile / 4))));
        }

        return sprites;
    }

    private static List<PlacedArt> PixelCrawlerCreatures()
    {
        var sheets = Tests.UIEngine.TestSprites.Sheets;
        var creatures = new List<PlacedArt>();
        foreach (var entry in SpriteManifest.ReadEntries(Tests.UIEngine.TestSprites.ManifestPath))
        {
            foreach (var cell in entry.Face.Cells.OfType<SpriteManifestCell>())
            {
                if (sheets.SheetOf(cell) is { } sheet && sheet.Path.Contains("/Entities/", StringComparison.Ordinal) && entry.Face.PlacementFor(cell, sheet) is { } placement)
                {
                    var width = cell.SourceWidthOn(sheet);
                    var height = cell.SourceHeightOn(sheet);
                    creatures.Add(new PlacedArt(entry.Name, width, height, new Point(1, 1), placement with { PixelsPerTile = PixelCrawlerCreaturePixelsPerTile }));
                }
            }
        }

        return creatures;
    }

    private static (int Width, int Height) PngSize(string file)
    {
        Span<byte> header = stackalloc byte[24];
        using var stream = File.OpenRead(file);
        stream.ReadExactly(header);
        return (BinaryPrimitives.ReadInt32BigEndian(header[16..20]), BinaryPrimitives.ReadInt32BigEndian(header[20..24]));
    }

    private sealed record PlacedArt(string Name, int Width, int Height, Point Footprint, SpritePlacement Placement);
}
