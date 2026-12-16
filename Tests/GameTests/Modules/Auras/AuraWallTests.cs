using Engine.ECS.Components;
using Engine.ECS.Systems;
using Engine.Math;
using Engine.Tiles;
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

/// <summary>PLAN-field-of-view-and-darkness.md, Decision 4: walls stop every aura, its effects and its glow, by the sight rule.</summary>
[TestClass]
public sealed class AuraWallTests
{
    private const int GroundLayer = (int)MapLayer.Ground;
    private const ushort HealingPower = 16;
    private const byte HealingSize = 4;

    private static readonly Vector3Int SourcePosition = new(10, 10, GroundLayer);

    private static Vector3Int Tile(int x, int y) => new(x, y, GroundLayer);

    private sealed record Session(GameBuildPassResult Build)
    {
        public ComponentManager Components => Build.EcsContext.ComponentManager;

        public AuraField Field => Build.Context.AuraField;

        public AuraView AuraView { get; } = new(Build.Context.AuraField, Build.Context.AuraPulses, Build.Context.Auras);

        public byte HealingAuraId => Build.Context.Auras.GetId(BuiltInAuraIds.HealingShrine);

        public int Spawn(Guid blueprintId, Vector3Int position, Vector2Byte? size = null) =>
            Build.Factory.Spawn(SpawnRequest.At(Build.Context.Definitions.GetId(blueprintId), position) with { Seed = 1, Size = size });

        /// <summary>A chest: it can't move, so a source on it is in the field.</summary>
        public int Chest(Vector3Int position, float health, Vector2Byte? size = null)
        {
            var chest = Spawn(TreasureChest.Id, position, size);
            var pool = Components.GetPackedPool<SimpleHealthComponent>();
            pool.TrySet(chest, pool.GetReadonly(chest) with { CurrentHealth = health });
            return chest;
        }

        /// <summary>A goblin that can move but decides nothing, so a source on it pulses from where it was put.</summary>
        public int StandingGoblin(Vector3Int position)
        {
            var goblin = Spawn(Goblin.Id, position);
            Components.GetPackedPool<NpcDecisionComponent>().Remove(goblin);
            return goblin;
        }

        public void GiveHealingSource(int entityId) =>
            Components.GetMultiPool<AuraSourceComponent>().Add(entityId, new AuraSourceComponent(HealingAuraId, HealingPower, HealingSize));

        public float HealthOf(int entityId) => Components.GetPackedPool<SimpleHealthComponent>().GetReadonly(entityId).CurrentHealth;

        public void Wall(int x, int y) => Build.World.SetStructure(Tile(x, y), new TerrainCell(Build.World.Terrain.GetId(BuiltInTerrainIds.StoneWall)));

        public void OpenWall(int x, int y) => Build.World.SetStructure(Tile(x, y), new TerrainCell(TerrainRegistry.None));

        public void RunSeconds(int seconds)
        {
            var frameDuration = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / AuraEffects.TickIntervalFrames);
            var start = Build.EcsContext.SystemManager.Clock.CurrentFrame + 1;
            for (var frame = start; frame < start + seconds * AuraEffects.TickIntervalFrames; frame++)
            {
                Build.EcsContext.SystemManager.Update(new EngineTime(frameDuration * frame, frameDuration, false, frame));
            }
        }
    }

    private static Session BuildSession()
    {
        var build = BuiltInTestModules.Build(new Map(new Vector3Int(40, 40, 3)), sessionSeed: 1, initialEntityCapacity: 200, initialComponentCapacity: 100);
        build.Context.ProcessingTierResolver.SetReferencePosition(SourcePosition);
        return new Session(build);
    }

    [TestMethod]
    public void AFieldSource_BehindAWall_NeitherHealsNorGlows_AndOpeningTheWallLetsItThrough()
    {
        var session = BuildSession();
        for (var y = 8; y <= 12; y++)
        {
            session.Wall(12, y);
        }

        var shrine = session.Chest(SourcePosition, health: 10);
        var behindTheWall = session.Chest(Tile(13, 10), health: 1);
        var inTheOpen = session.Chest(Tile(10, 13), health: 1);
        session.GiveHealingSource(shrine);
        session.RunSeconds(2);

        Assert.AreEqual(1f, session.HealthOf(behindTheWall));
        Assert.IsGreaterThan(1f, session.HealthOf(inTheOpen));
        Assert.AreEqual(0, session.AuraView.PowerAt(13, 10, GroundLayer, session.HealingAuraId), "no glow behind the wall");
        Assert.IsGreaterThan(0, session.AuraView.PowerAt(12, 10, GroundLayer, session.HealingAuraId), "the wall's own face is seen, and lit");

        session.OpenWall(12, 10);
        session.RunSeconds(2);

        Assert.IsGreaterThan(1f, session.HealthOf(behindTheWall), "an opened wall lets the aura through by the next tick");
        Assert.IsGreaterThan(0, session.AuraView.PowerAt(13, 10, GroundLayer, session.HealingAuraId));
    }

    [TestMethod]
    public void AWallBuiltBetweenAFieldSourceAndItsTarget_StopsItAtTheNextTick()
    {
        var session = BuildSession();
        var shrine = session.Chest(SourcePosition, health: 10);
        var target = session.Chest(Tile(13, 10), health: 1);
        session.GiveHealingSource(shrine);
        session.RunSeconds(2);
        Assert.IsGreaterThan(1f, session.HealthOf(target));

        session.Wall(12, 10);
        session.RunSeconds(1);
        var healthOnceWalledOff = session.HealthOf(target);
        session.RunSeconds(3);

        Assert.AreEqual(healthOnceWalledOff, session.HealthOf(target));
        Assert.AreEqual(0, session.AuraView.PowerAt(13, 10, GroundLayer, session.HealingAuraId));
    }

    [TestMethod]
    public void ACarriedSource_StopsAtAWall_InItsEffectsAndItsGlow()
    {
        var session = BuildSession();
        for (var y = 8; y <= 12; y++)
        {
            session.Wall(11, y);
        }

        var carrier = session.StandingGoblin(SourcePosition);
        var behindTheWall = session.Chest(Tile(12, 10), health: 1);
        var inTheOpen = session.Chest(Tile(10, 12), health: 1);
        session.GiveHealingSource(carrier);
        session.RunSeconds(3);

        Assert.AreEqual(1f, session.HealthOf(behindTheWall));
        Assert.IsGreaterThan(1f, session.HealthOf(inTheOpen));
        Assert.AreEqual(0, session.AuraView.PowerAt(12, 10, GroundLayer, session.HealingAuraId), "inspection agrees");

        var pulseSources = new List<PulseSourceReach>();
        session.AuraView.CopyPulseSourcesReaching(0, 0, 40, 40, GroundLayer, pulseSources);
        var reach = Assert.ContainsSingle(pulseSources);
        var sight = new TileVisibility();
        session.AuraView.FillPulseSourceSight(reach, sight);
        Assert.IsFalse(sight.IsVisible(12, 10, GroundLayer), "the glow is laid out over what the source sees");
        Assert.IsTrue(sight.IsVisible(10, 12, GroundLayer));
    }

    [TestMethod]
    public void ALargeTarget_IsReachedOnTheFootprintTileTheCarrierSees()
    {
        var session = BuildSession();
        session.Wall(12, 10);
        var carrier = session.StandingGoblin(SourcePosition);
        var target = session.Chest(Tile(13, 10), health: 1, size: new Vector2Byte(2, 2));
        session.GiveHealingSource(carrier);
        session.RunSeconds(3);

        Assert.IsGreaterThan(1f, session.HealthOf(target), "(13, 10) is hidden, but (13, 11), four tiles away, is seen past the wall");

        var second = BuildSession();
        second.Wall(12, 10);
        second.Wall(12, 11);
        var secondCarrier = second.StandingGoblin(SourcePosition);
        var hiddenTarget = second.Chest(Tile(13, 10), health: 1, size: new Vector2Byte(2, 2));
        second.GiveHealingSource(secondCarrier);
        second.RunSeconds(3);

        Assert.AreEqual(1f, second.HealthOf(hiddenTarget), "every footprint tile within reach is hidden");
    }

    [TestMethod]
    public void AFieldSourceRemoved_AfterAWallChangedItsReach_LeavesNothingBehind()
    {
        var session = BuildSession();
        var source = new AuraSourceComponent(session.HealingAuraId, HealingPower, HealingSize);
        session.Field.AddEntitySource(entityId: 5, SourcePosition, source, ActionSource.FromAura(session.HealingAuraId));

        session.Wall(12, 10);
        session.Wall(10, 12);
        session.OpenWall(12, 10);
        session.Field.RemoveEntitySource(entityId: 5, SourcePosition, source);

        for (var y = SourcePosition.Y - HealingSize - 1; y <= SourcePosition.Y + HealingSize + 1; y++)
        {
            for (var x = SourcePosition.X - HealingSize - 1; x <= SourcePosition.X + HealingSize + 1; x++)
            {
                Assert.IsFalse(session.Field.AnyAuraReaches(Tile(x, y)), $"({x}, {y})");
            }
        }
    }
}
