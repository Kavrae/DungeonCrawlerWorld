using UIEngine.TileMaps;
using Engine.ECS.Components;
using Engine.ECS.Systems;
using Game.Blueprints;
using Game.Terrain;
using Game.Views;
using Presentation.MapRendering;

namespace Tests.Presentation;

/// <summary>A TileMapCamera over a real MapViewQuery of world, for tests that need a camera but no map view of their own.</summary>
internal static class TestMapCameras
{
    public static TileMapCamera Over(Game.World.World world) =>
        ThreeQuarterTestView.CameraOver(new MapViewQuery(world, BuiltInTestComponents.RegisterAll(new ComponentManager(100, 50)), new TerrainRegistry(), new BlueprintRegistry(), new Game.Modules.Inventory.ItemCatalog(), new SimulationClock(), Game.Modules.Sight.SeesEverything.Instance));
}
