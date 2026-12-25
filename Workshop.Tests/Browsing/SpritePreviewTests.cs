using Microsoft.Xna.Framework;
using Presentation.MapRendering;
using SpriteFormat;
using UIEngine.Rendering;
using UIEngine.TileMaps;
using UIEngine.UI;
using Workshop.Sprites;

namespace Workshop.Tests.Browsing;

/// <summary>The Sprites tab's placement and link previews draw a cell where the game's own projection puts it.</summary>
[TestClass]
public sealed class SpritePreviewTests
{
    private const string SheetPath = "sheet.png";

    private static ITileProjection Projection => GameMapView.Projection;

    private static SpriteManifestCell Cell(int column = 0) => TestSpriteSheets.Cell(SheetPath, column, 0);

    private static SpriteEntryView ViewOf(SpriteManifestEntry entry, SpriteSheetRecord sheet) =>
        SpriteEntryView.Of(entry, TestSpriteSheets.Of(sheet), static _ => true, GameMapView.PlacementRules);

    private static SpritePreviewPlacement PlaceOne(SpriteManifestEntry entry, SpriteSheetRecord sheet, int footprintTiles)
    {
        var part = ViewOf(entry, sheet).Parts[0];
        return SpritePreviewPlacement.Of(Projection, Projection.TransformFor(64f), Point.Zero, new Point(footprintTiles, footprintTiles), part, part.Part.Cells[0]!, 0, sheet);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void AStandingSprite_StandsOnItsFootprintsCentre_AtItsPixelsPerTile(int footprintTiles)
    {
        var sheet = TestSpriteSheets.Sheet(SheetPath, 32, 32);
        var placed = PlaceOne(new SpriteManifestEntry("Crate", [Cell()], PixelsPerTile: 32), sheet, footprintTiles);

        var ground = Projection.FootprintOnScreen(Projection.TransformFor(64f), Point.Zero, new Point(footprintTiles, footprintTiles));
        var centre = ground.TopLeft + ground.Size / 2f;
        Assert.IsLessThan(0.01f, Vector2.Distance(centre, placed.Pivot!.Value));
        Assert.AreEqual(centre.X, placed.TopLeft.X + placed.Size.X / 2f, 0.01f);
        Assert.AreEqual(centre.Y, placed.TopLeft.Y + placed.Size.Y, 0.01f);
        Assert.AreEqual(64f * footprintTiles, placed.Size.X, 0.01f);
    }

    [TestMethod]
    public void AFloorsPicture_LiesOverItsDiamond()
    {
        var placed = PlaceOne(new SpriteManifestEntry("Flagstones", [Cell()], PixelsPerTile: 128), TestSpriteSheets.Sheet(SheetPath, 128, 64), 1);

        var ground = Projection.FootprintOnScreen(Projection.TransformFor(64f), Point.Zero, new Point(1, 1));
        Assert.AreEqual(ground.TopLeft, placed.TopLeft);
        Assert.AreEqual(ground.Size, placed.Size);
        Assert.IsNull(placed.Pivot);
    }

    [TestMethod]
    public void ASpriteWithNoPlacement_StandsUpright_RatherThanLyingAcrossItsTile()
    {
        var placed = PlaceOne(new SpriteManifestEntry("Bag", [Cell()]), TestSpriteSheets.Sheet(SheetPath, 16, 16), 1);

        Assert.AreEqual(new Vector2(64, 64), placed.Size);
    }

    /// <summary>Every floor the game's terrain names is recognised as one, so its preview matches the map.</summary>
    [TestMethod]
    public void EveryFloorTheGameDraws_IsTakenForOne()
    {
        var masterDirectory = Path.Combine(AppContext.BaseDirectory, "Definitions", "Master");
        var sheets = SpriteSheets.Load(Path.Combine(masterDirectory, SpriteSheets.FileName));
        var manifest = SpriteManifest.Load(Path.Combine(masterDirectory, SpriteManifest.FileName), GameMapView.PlacementRules);
        var floors = manifest.Entries.Where(static entry => entry.Name.StartsWith("Gothic Crypt Floor ", StringComparison.Ordinal)).ToList();

        Assert.IsNotEmpty(floors);
        foreach (var floor in floors)
        {
            var cell = floor.Face.Cells[0]!;
            var sheet = sheets.SheetOf(cell)!;
            Assert.IsTrue(SpritePreviewPlacement.LiesFlat(Projection, floor.Face, new Point(cell.SourceWidthOn(sheet), cell.SourceHeightOn(sheet))), floor.Name);
        }
    }

    [TestMethod]
    [DoNotParallelize]
    public void TheRoomPreview_DrawsEveryPieceOfAnEdgesSet_InsideItsView()
    {
        var pool = new ElementPoolService();
        var services = new ElementServices(TestFonts.Shared, TestTextColors.Empty, TestSpriteServices.Empty, pool, new UiRenderService());
        var sheet = TestSpriteSheets.Sheet(SheetPath, 160, 192);
        var entry = new SpriteManifestEntry("Crypt walls", [Cell(0), Cell(1), Cell(2), Cell(3), Cell(4), Cell(5)], PixelsPerTile: 128, PivotX: 80, PivotY: 176, Linking: SpriteLinking.Edges);
        var preview = new SpriteLinkPreview(services);
        preview.Configure(new SpriteCellDrawer(new SpriteSheetService(null, "Spritesheets", SpriteManifestResolver.Load(Path.Combine(AppContext.BaseDirectory, "Definitions", "Master", SpriteManifest.FileName), GameMapView.PlacementRules)), () => TestSpriteSheets.Of(sheet), static _ => false, Projection, gameTileWidth: 64f));
        preview.Show(ViewOf(entry, sheet), null);
        var target = new RecordingDrawTarget();

        preview.DrawPreview(target, new Vector2(400, 230));

        Assert.HasCount(9, target.Diamonds, "Three by three tiles of floor.");
        var drawnBySlot = preview.DrawnPieces.ToLookup(static piece => piece.Cell.CellIndex);
        Assert.HasCount(3, drawnBySlot[SpriteLinks.EdgeSlabAlongXTall]);
        Assert.HasCount(3, drawnBySlot[SpriteLinks.EdgeSlabAlongYTall]);
        Assert.HasCount(3, drawnBySlot[SpriteLinks.EdgeSlabAlongXCut]);
        Assert.HasCount(3, drawnBySlot[SpriteLinks.EdgeSlabAlongYCut]);
        Assert.HasCount(3, drawnBySlot[SpriteLinks.EdgePillarTall]);
        Assert.HasCount(1, drawnBySlot[SpriteLinks.EdgePillarCut]);
        var view = new Rectangle(0, 0, 400, 230);
        foreach (var (drawn, _) in preview.DrawnPieces)
        {
            Assert.IsTrue(drawn.Left >= view.Left - 1 && drawn.Right <= view.Right + 1 && drawn.Top >= view.Top - 1, $"{drawn}");
        }
    }

    [TestMethod]
    [DoNotParallelize]
    [DataRow(1)]
    [DataRow(3)]
    public void ThePlacementPreview_ShadesTheFootprintsDiamonds_AndKeepsTheReachBoxInView(int footprintTiles)
    {
        var services = new ElementServices(TestFonts.Shared, TestTextColors.Empty, TestSpriteServices.Empty, new ElementPoolService(), new UiRenderService());
        var sheet = TestSpriteSheets.Sheet(SheetPath, 32, 48);
        var preview = new SpritePlacementPreview(services) { FootprintTiles = footprintTiles };
        preview.Configure(new SpriteCellDrawer(new SpriteSheetService(null, "Spritesheets", SpriteManifestResolver.Load(Path.Combine(AppContext.BaseDirectory, "Definitions", "Master", SpriteManifest.FileName), GameMapView.PlacementRules)), () => TestSpriteSheets.Of(sheet), static _ => false, Projection, gameTileWidth: 64f));
        preview.Show(ViewOf(new SpriteManifestEntry("Crate", [Cell()], PixelsPerTile: 32), sheet), null);
        var target = new RecordingDrawTarget();

        preview.DrawPreview(target, new Vector2(400, 230));

        Assert.HasCount(footprintTiles * footprintTiles, target.Diamonds);
        var transform = preview.TransformFor(new Vector2(400, 230));
        Assert.IsTrue(target.Diamonds.Any(diamond => Vector2.Distance(diamond.TopLeft + new Vector2(diamond.Size.X / 2f, 0f), transform.ToScreen(Point.Zero)) < 0.01f), "A diamond's top is tile (0, 0)'s corner.");
        Assert.IsTrue(target.Boxes.All(static box => box.Box.Left >= -1 && box.Box.Top >= -1 && box.Box.Right <= 401 && box.Box.Bottom <= 231), "The reach box and the piece are in view.");
    }
}
