using Builders.MapAreas;
using Builders.Palettes;
using DungeonCrawlerWorld.Workshop;
using Game.Bootstrap;
using Game.Modules.Core.Components;
using Microsoft.Xna.Framework;
using Presentation.MapRendering;
using SpriteFormat;
using UIEngine.Rendering;
using UIEngine.TileMaps;
using UIEngine.UI;

namespace Workshop.Tests.MapAreas;

/// <summary>The Map tab's own marks lie on the ground the game's projection draws, and an area opens whole.</summary>
[TestClass]
[DoNotParallelize]
public sealed class AreaMapViewTests
{
    private static readonly Vector2 ViewSize = new(700, 500);
    private static readonly Point OneTile = new(1, 1);

    private static readonly Lazy<AreaPreviewBuild> Preview = new(() =>
    {
        var mods = ContentSession.ValidateMods(Path.Combine(AppContext.BaseDirectory, "NoMods"), WorkshopTestContent.Master, []);
        var area = ContentSession.Build(mods, WorkshopTestContent.Master, [], TextWriter.Null).Catalogs.Areas.Areas.Definitions.Single(static area => area.Name == "Starting area");
        return AreaPreviewBuild.Build(area, seed: 0, map => ContentSession.BuildPreview(mods, WorkshopTestContent.Master, map, []));
    });

    private static AreaMapView OpenView()
    {
        var pool = new ElementPoolService();
        var services = new ElementServices(TestFonts.Shared, TestTextColors.Empty, TestSpriteServices.Empty, pool, new UiRenderService());
        pool.RegisterFactory(() => new AreaMapView(services, new SpriteSheetService(null, "Spritesheets", SpriteManifestResolver.Load(Path.Combine(AppContext.BaseDirectory, "Definitions", "Master", SpriteManifest.FileName), GameMapView.PlacementRules))));
        var view = pool.CreateElement<AreaMapView>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { Size = ViewSize, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false },
        });
        view.Initialize();
        view.Show(Preview.Value);
        return view;
    }

    [TestMethod]
    public void AnArea_OpensWithItsWholeGroundInView()
    {
        var view = OpenView();
        var camera = view.Camera!;
        var instance = Preview.Value.Instance;

        var ground = camera.FootprintOnScreen(new Point(instance.OriginX, instance.OriginY), new Point(instance.Definition.Width, instance.Definition.Height));

        Assert.IsTrue(ground.TopLeft.X >= -1 && ground.TopLeft.Y >= -1 && ground.TopLeft.X + ground.Size.X <= ViewSize.X + 1 && ground.TopLeft.Y + ground.Size.Y <= ViewSize.Y + 1, $"{ground}");
    }

    [TestMethod]
    public void TheHoveredTile_IsOutlinedOnItsOwnDiamond_AndStaysUnderTheCursorThroughAZoom()
    {
        var view = OpenView();
        var camera = view.Camera!;
        var tile = new Point(9, 12);
        var ground = camera.FootprintOnScreen(tile, OneTile);
        var cursor = ground.TopLeft + ground.Size / 2f + view.ContentAbsolutePosition;
        var pointer = new Point((int)cursor.X, (int)cursor.Y);

        view.Hover(pointer);
        Assert.AreEqual(tile, view.HoveredPosition);
        var target = new RecordingDrawTarget();
        view.DrawMarks(target, camera, Preview.Value);

        var box = ground.Bounds;
        box.Inflate(2, 2);
        var edges = target.Lines.Where(line => line.Color == BuildersPalette.MapHighlight && box.Contains((int)line.Start.X, (int)line.Start.Y) && box.Contains((int)line.End.X, (int)line.End.Y)).ToList();
        Assert.HasCount(4, edges);
        Assert.IsTrue(edges.All(static edge => MathF.Abs(edge.End.X - edge.Start.X) > 2f && MathF.Abs(edge.End.Y - edge.Start.Y) > 2f), "Every edge of a diamond slopes.");

        view.StepZoom(-1);
        view.StepZoom(-1);
        view.Hover(pointer);
        Assert.AreEqual(tile, view.HoveredPosition);
    }

    [TestMethod]
    public void WithLightingOn_TheAreasOwnLightSources_LightItsTiles()
    {
        var view = OpenView();
        var instance = Preview.Value.Instance;
        var sight = new AreaLightingSight(Preview.Value.Session.Internals.LightPreview, instance.OriginX, instance.OriginY, instance.Definition.Width, instance.Definition.Height);

        sight.Refresh((int)MapLayer.Ground);

        var tiles = Enumerable.Range(0, instance.Definition.Width * instance.Definition.Height)
            .Select(index => sight.At(instance.OriginX + index % instance.Definition.Width, instance.OriginY + index / instance.Definition.Width, (int)MapLayer.Ground)).ToList();
        Assert.IsGreaterThan(tiles.Count / 10, tiles.Count(static tile => tile.State == MapTileSightState.Seen));

        var torches = Preview.Value.Instance.Definition.Entities.Where(static placement => placement.PlacementId.StartsWith("wall-torch", StringComparison.Ordinal)).ToList();
        Assert.IsNotEmpty(torches);
        foreach (var torch in torches)
        {
            Assert.AreEqual(MapTileSightState.Seen, sight.At(instance.OriginX + torch.X, instance.OriginY + torch.Y, (int)MapLayer.Ground).State, torch.PlacementId);
        }
    }

    [TestMethod]
    public void EachMarker_IsBadgedInTheMiddleOfItsDiamond()
    {
        var view = OpenView();
        var camera = view.Camera!;
        var target = new RecordingDrawTarget();

        view.DrawMarks(target, camera, Preview.Value);

        var markers = Preview.Value.Stamp.Markers.Where(static marker => marker.Position.Z == (int)MapLayer.Ground).ToList();
        Assert.IsNotEmpty(markers);
        Assert.HasCount(markers.Count, target.Diamonds);
        foreach (var marker in markers)
        {
            var ground = camera.FootprintOnScreen(new Point(marker.Position.X, marker.Position.Y), OneTile);
            var centre = ground.TopLeft + ground.Size / 2f;
            Assert.IsTrue(target.Diamonds.Any(badge => Vector2.Distance(badge.TopLeft + badge.Size / 2f, centre) < 1f), marker.Marker.MarkerId);
        }
    }

    [TestMethod]
    public void TheGrid_IsALineAlongEveryRowAndColumnOfTheArea()
    {
        var view = OpenView();
        var definition = Preview.Value.Instance.Definition;

        var shown = new RecordingDrawTarget();
        view.DrawMarks(shown, view.Camera!, Preview.Value);
        view.ShowsGrid = false;
        var hidden = new RecordingDrawTarget();
        view.DrawMarks(hidden, view.Camera!, Preview.Value);

        Assert.AreEqual(definition.Width + definition.Height + 2, shown.Lines.Count - hidden.Lines.Count);
    }
}
