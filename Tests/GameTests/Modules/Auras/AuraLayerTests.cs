using Engine.ECS.Systems;
using Engine.Math;
using Game.Blueprints.Objects;
using Game.Blueprints.Races;
using Game.Bootstrap;
using Game.Modules.Auras;
using Game.Modules.Auras.Components;
using Game.Modules.Core.Components;
using Game.Modules.Health.Components;
using Game.Modules.NpcBehavior.Components;
using Game.Spawning;
using Game.Terrain;
using Game.Views;
using Game.World;

namespace Tests.GameTests.Modules.Auras;

/// <summary>An aura reaches only its source's own map layer, whether the source is in the field, pulses or is terrain.</summary>
[TestClass]
public sealed class AuraLayerTests
{
    private const int SourceX = 10;
    private const int SourceY = 10;
    private const float InjuredHealth = 5f;

    private static GameBuildPassResult BuildSession()
    {
        var build = BuiltInTestModules.Build(new Map(new Vector3Int(40, 40, 3)), sessionSeed: 1, initialEntityCapacity: 200, initialComponentCapacity: 100);
        build.Context.ProcessingTierResolver.SetReferencePosition(new Vector3Int(SourceX, SourceY, (int)MapLayer.Ground));
        return build;
    }

    private static int Spawn(GameBuildPassResult build, Guid blueprintId, int x, MapLayer layer) =>
        build.Factory.Spawn(SpawnRequest.At(build.Context.Definitions.GetId(blueprintId), new Vector3Int(x, SourceY, (int)layer)) with { Seed = 1 });

    private static int SpawnInjuredChest(GameBuildPassResult build, MapLayer layer)
    {
        var chest = Spawn(build, TreasureChest.Id, SourceX + 1, layer);
        var health = build.EcsContext.ComponentManager.GetPackedPool<SimpleHealthComponent>();
        health.TrySet(chest, health.GetReadonly(chest) with { CurrentHealth = InjuredHealth });
        return chest;
    }

    private static void RunTwoAuraTicks(GameBuildPassResult build)
    {
        var frameDuration = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / AuraEffects.TickIntervalFrames);
        for (var frame = 1; frame <= 2 * AuraEffects.TickIntervalFrames; frame++)
        {
            build.EcsContext.SystemManager.Update(new EngineTime(frameDuration * frame, frameDuration, false, frame));
        }
    }

    /// <param name="sourceMoves">A creature that can move carries the source, so it pulses; otherwise it is a shrine's, in the field.</param>
    [TestMethod]
    [DataRow(MapLayer.UnderGround, false)]
    [DataRow(MapLayer.UnderGround, true)]
    [DataRow(MapLayer.Ground, false)]
    [DataRow(MapLayer.Ground, true)]
    [DataRow(MapLayer.Flying, false)]
    [DataRow(MapLayer.Flying, true)]
    public void AHealingAura_HealsOnlyOnItsOwnLayer(MapLayer sourceLayer, bool sourceMoves)
    {
        var build = BuildSession();
        var components = build.EcsContext.ComponentManager;
        var healingAuraId = build.Context.Auras.GetId(BuiltInAuraIds.HealingShrine);
        if (sourceMoves)
        {
            var carrier = Spawn(build, Goblin.Id, SourceX, sourceLayer);
            components.GetPackedPool<NpcDecisionComponent>().Remove(carrier);
            components.GetMultiPool<AuraSourceComponent>().Add(carrier, new AuraSourceComponent(healingAuraId, 16, 4));
        }
        else
        {
            Spawn(build, HealingShrine.Id, SourceX, sourceLayer);
        }

        var chests = Enum.GetValues<MapLayer>().ToDictionary(static layer => layer, layer => SpawnInjuredChest(build, layer));

        RunTwoAuraTicks(build);

        var auraView = new AuraView(build.Context.AuraField, build.Context.AuraPulses, build.Context.Auras);
        foreach (var (layer, chest) in chests)
        {
            var isSourceLayer = layer == sourceLayer;
            var health = components.GetPackedPool<SimpleHealthComponent>().GetReadonly(chest).CurrentHealth;
            Assert.AreEqual(isSourceLayer, health > InjuredHealth, $"Healed on {layer} from a source on {sourceLayer}.");
            Assert.AreEqual(isSourceLayer, auraView.PowerAt(SourceX, SourceY, (int)layer, healingAuraId) > 0, $"Power on {layer} from a source on {sourceLayer}.");
        }
    }

    [TestMethod]
    [DataRow(TerrainLayer.UnderGround, MapLayer.UnderGround)]
    [DataRow(TerrainLayer.Ground, MapLayer.Ground)]
    public void ATerrainsAura_ReachesOnlyItsOwnLayer(TerrainLayer terrainLayer, MapLayer expectedLayer)
    {
        var build = BuildSession();
        build.World.PopulateTerrain(SourceX, SourceY, terrainLayer, new TerrainCell(build.Context.Terrain.GetId(BuiltInTerrainIds.Lava)));

        RunTwoAuraTicks(build);

        var lavaAuraId = build.Context.Auras.GetId(BuiltInAuraIds.Lava);
        foreach (var layer in Enum.GetValues<MapLayer>())
        {
            var power = build.Context.AuraField.GetTotalPowerAt(new Vector3Int(SourceX, SourceY, (int)layer), lavaAuraId);
            Assert.AreEqual(layer == expectedLayer, power > 0, $"Lava on {terrainLayer} read on {layer}.");
        }
    }
}
