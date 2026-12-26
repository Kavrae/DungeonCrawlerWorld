using Engine.ECS.Components;
using Engine.Math;
using Engine.Tiles;
using Game.Blueprints.Composites;
using Game.Blueprints.Races;
using Game.Bootstrap;
using Game.Modules.AbilityScores;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Core.Components;
using Game.Modules.Sight;
using Game.Modules.Sight.Components;
using Game.Modules.Death.Components;
using Game.Modules.Movement.Components;
using Game.Spawning;
using Game.World;

namespace Tests.GameTests.Modules.Actions;

[TestClass]
public sealed class TargetResolutionTests
{
    private const int Ground = (int)MapLayer.Ground;
    private const long Now = 7;

    private static readonly Vector3Int CasterPosition = new(5, 5, Ground);
    private static readonly Vector3Int TargetPosition = new(8, 5, Ground);

    private static readonly IActionActivator SingleTargetRangeEight = Immediate(new TargetingSpec(TargetShape.SingleTarget, MaximumRange: 8));
    private static readonly IActionActivator BurstRangeEightAreaOne = Immediate(new TargetingSpec(TargetShape.Circle, MaximumRange: 8, AreaSize: 1));
    private static readonly IActionActivator PotionLike = Immediate(new TargetingSpec(TargetShape.Circle, MaximumRange: 3, AreaSize: 1, TargetModeAffects: TargetModeAffects.MarkedOnly));

    private static IActionActivator Immediate(TargetingSpec spec) => new SpellActivator(spec, new ActionTiming(ActionTimingCategory.Immediate));

    private sealed record Session(GameBuildPassResult Build, int CasterId)
    {
        public TargetResolution Resolution => Build.Context.TargetResolution;

        public ComponentManager Components => Build.EcsContext.ComponentManager;

        public int Spawn(Guid blueprintId, Vector3Int position, Vector2Byte? size = null)
        {
            var entityId = Build.Factory.Spawn(SpawnRequest.At(Build.Context.Definitions.GetId(blueprintId), position) with { Seed = 1, Size = size });
            Components.GetPackedPool<MovementComponent>().Remove(entityId);
            return entityId;
        }

        /// <summary>A resolution over this session where the caster sees only seenEntityIds and anyone else everything, as the player's sight is asked.</summary>
        public TargetResolution ResolutionSeeing(params int[] seenEntityIds) => ResolutionSeeing(pathsMeetOnlyWhatIsSeen: false, seenEntityIds);

        public TargetResolution ResolutionSeeing(bool pathsMeetOnlyWhatIsSeen, params int[] seenEntityIds) =>
            new(Build.World, Build.World, Components.GetDirectPool<TransformComponent>(), Build.Context.EntityKeys, Components.GetPackedPool<DeadComponent>(),
                Components.GetMultiPool<NonBlockingComponent>(), Components.GetPackedPool<Game.Modules.AbilityScores.Components.AbilityScoresComponent>(), Build.Context.SimulationScope,
                new CasterSeeing(CasterId, seenEntityIds), Build.Context.LayerSenses, pathsMeetOnlyWhatIsSeen);

        public void GiveSense(LayerSense sense) => LayerSenses.Grant(Components.GetMultiPool<LayerSenseComponent>(), CasterId, sense, LayerSenseComponent.NoHeldGrantKey);

        public void Wall(Vector3Int tile) =>
            Build.World.SetStructure(tile, new Game.Terrain.TerrainCell(Build.World.Terrain.GetId(Game.Terrain.BuiltInTerrainIds.StoneWall)));

        public void MoveTo(int entityId, Vector3Int position)
        {
            var transforms = Components.GetDirectPool<TransformComponent>();
            Build.World.MoveEntity(entityId, position, transforms.GetReadonly(entityId));
            transforms.TrySet(entityId, transforms.GetReadonly(entityId) with { Position = position });
        }

        public (List<Vector3Int> Tiles, ResolvedTargets Resolved) Resolve(IActionActivator activator, TargetSelection selection)
        {
            var tiles = new List<Vector3Int>();
            var resolved = Resolution.Resolve(CasterId, activator.Targeting, selection, tiles);
            return (tiles, resolved);
        }
    }

    private static Session BuildSession()
    {
        var build = BuiltInTestModules.Build(new Map(new Vector3Int(40, 40, 3)), sessionSeed: 1, initialEntityCapacity: 200, initialComponentCapacity: 100);
        build.Context.ProcessingTierResolver.SetReferencePosition(CasterPosition);
        var session = new Session(build, CasterId: -1);
        return session with { CasterId = session.Spawn(Goblin.Id, CasterPosition) };
    }

    [TestMethod]
    [DataRow(Ground, true)]
    [DataRow((int)MapLayer.UnderGround, false)]
    [DataRow((int)MapLayer.Flying, false)]
    public void IsAimable_OnlyOnTheCastersOwnLayer(int layer, bool expected)
    {
        var session = BuildSession();

        Assert.AreEqual(expected, session.Resolution.IsAimable(session.CasterId, SingleTargetRangeEight.Targeting, TargetPosition with { Z = layer }));
    }

    private static readonly IActionActivator GroundAndFlying = Immediate(new TargetingSpec(TargetShape.None, MaximumRange: 8, Path: TargetPath.Projectile, ProjectileHitCount: 1, AimLineOfSight: LineOfSightRule.Required, CrossLayers: MapLayers.Ground | MapLayers.Flying));

    private static readonly IActionActivator GroundAndUnderground = Immediate(GroundAndFlying.Targeting with { CrossLayers = MapLayers.UnderGround | MapLayers.Ground });

    [TestMethod]
    [DataRow(false, null, (int)MapLayer.Flying, LayerAimRefusal.NotSensed)]
    [DataRow(false, LayerSense.Earth, (int)MapLayer.Flying, LayerAimRefusal.NotSensed)]
    [DataRow(false, LayerSense.Sky, (int)MapLayer.Flying, LayerAimRefusal.None)]
    [DataRow(false, LayerSense.Earth, (int)MapLayer.UnderGround, LayerAimRefusal.OutOfReach)]
    [DataRow(true, LayerSense.Earth, (int)MapLayer.UnderGround, LayerAimRefusal.None)]
    [DataRow(true, null, (int)MapLayer.UnderGround, LayerAimRefusal.NotSensed)]
    [DataRow(true, LayerSense.Sky, (int)MapLayer.Flying, LayerAimRefusal.OutOfReach)]
    [DataRow(true, null, Ground, LayerAimRefusal.None)]
    public void AnotherLayer_TakesAnActionThatReachesIt_AndACasterThatSensesIt(bool reachesUnderground, LayerSense? sense, int layer, LayerAimRefusal expected)
    {
        var session = BuildSession();
        if (sense is { } held)
        {
            session.GiveSense(held);
        }

        var spec = (reachesUnderground ? GroundAndUnderground : GroundAndFlying).Targeting;

        Assert.AreEqual(expected, session.Resolution.LayerAimRefusalOf(session.CasterId, spec, layer));
        Assert.AreEqual(expected == LayerAimRefusal.None, session.Resolution.IsAimable(session.CasterId, spec, TargetPosition with { Z = layer }));
    }

    [TestMethod]
    [DataRow(TargetingMode.Target)]
    [DataRow(TargetingMode.Ground)]
    public void AShotAtAnotherLayer_HitsWhoIsThere_NeverWhoItPassesOnItsCastersOwn(TargetingMode mode)
    {
        var session = BuildSession();
        session.GiveSense(LayerSense.Sky);
        session.Spawn(Goblin.Id, new Vector3Int((CasterPosition.X + TargetPosition.X) / 2, CasterPosition.Y, Ground));
        var flyer = session.Spawn(Goblin.Id, TargetPosition with { Z = (int)MapLayer.Flying });

        var selection = session.Resolution.Select(session.CasterId, GroundAndFlying, mode, TargetPosition with { Z = (int)MapLayer.Flying }, Now);
        var (tiles, resolved) = session.Resolve(GroundAndFlying, selection);

        Assert.AreEqual(mode == TargetingMode.Target, selection.HasMarkedEntity);
        CollectionAssert.AreEqual(new[] { flyer }, resolved.PathHitEntityIds.ToArray());
        Assert.IsTrue(tiles.TrueForAll(static tile => tile.Z == (int)MapLayer.Flying));
    }

    [TestMethod]
    public void AShotStraightUp_HitsWhoIsOverhead()
    {
        var session = BuildSession();
        session.GiveSense(LayerSense.Sky);
        var overhead = CasterPosition with { Z = (int)MapLayer.Flying };
        var flyer = session.Spawn(Goblin.Id, overhead);

        var selection = session.Resolution.Select(session.CasterId, GroundAndFlying, TargetingMode.Target, overhead, Now);
        var (_, resolved) = session.Resolve(GroundAndFlying, selection);

        Assert.IsTrue(session.Resolution.IsAimable(session.CasterId, GroundAndFlying.Targeting, overhead));
        Assert.AreEqual(flyer, resolved.MarkedEntityId);
        CollectionAssert.AreEqual(new[] { flyer }, resolved.PathHitEntityIds.ToArray());
    }

    [TestMethod]
    [DataRow(Ground)]
    [DataRow((int)MapLayer.Flying)]
    public void AWallOnEitherLayer_StopsAShotBetweenThem(int wallLayer)
    {
        var session = BuildSession();
        session.GiveSense(LayerSense.Sky);
        var aimedTile = TargetPosition with { Z = (int)MapLayer.Flying };
        session.Wall(new Vector3Int(CasterPosition.X + 1, CasterPosition.Y, wallLayer));

        Assert.IsFalse(session.Resolution.IsAimable(session.CasterId, GroundAndFlying.Targeting, aimedTile));
        Assert.IsFalse(session.Resolution.IsTargetableTile(session.CasterId, new Vector3Int(CasterPosition.X + 1, CasterPosition.Y, (int)MapLayer.Flying)));

        List<Vector3Int> aimable = [], reached = [];
        session.Resolution.ResolveReachable(GroundAndFlying.Targeting, CasterPosition, new Vector2Byte(1, 1), (int)MapLayer.Flying, aimable, reached);
        Assert.IsNotEmpty(aimable);
        Assert.DoesNotContain(aimedTile, aimable);
    }

    [TestMethod]
    public void NobodyIsMarkedOnALayerTheCasterCantSense()
    {
        var session = BuildSession();
        var aimedTile = TargetPosition with { Z = (int)MapLayer.Flying };
        var flyer = session.Spawn(Goblin.Id, aimedTile);
        Assert.IsNull(session.Resolution.PickMarked(session.CasterId, aimedTile, Now));

        session.GiveSense(LayerSense.Sky);

        Assert.AreEqual(flyer, session.Resolution.PickMarked(session.CasterId, aimedTile, Now));
    }

    [TestMethod]
    public void AMarkedEntity_GoneToALayerOutOfReach_IsLost_AndTheAimedTileIsHit()
    {
        var session = BuildSession();
        var splash = Immediate(GroundAndFlying.Targeting with { Shape = TargetShape.SingleTarget, Path = TargetPath.Placed, ProjectileHitCount = 1 });
        var target = session.Spawn(Goblin.Id, TargetPosition);
        var selection = session.Resolution.Select(session.CasterId, splash, TargetingMode.Target, TargetPosition, Now);

        session.MoveTo(target, TargetPosition with { Z = (int)MapLayer.Flying });
        Assert.AreEqual(target, session.Resolve(splash, selection).Resolved.MarkedEntityId, "Followed up: it reaches there.");

        session.MoveTo(target, TargetPosition with { Z = (int)MapLayer.UnderGround });
        var (tiles, resolved) = session.Resolve(splash, selection);

        Assert.IsNull(resolved.MarkedEntityId);
        CollectionAssert.AreEqual(new[] { TargetPosition }, tiles);
    }

    [TestMethod]
    public void PickMarked_PrefersABlockingEntity_ThenTiny_ThenPhasing()
    {
        var session = BuildSession();
        var phasingId = session.Spawn(PhasingFairy.Id, TargetPosition);
        var tinyId = session.Spawn(TinyGoblin.Id, TargetPosition);
        var blockingId = session.Spawn(Goblin.Id, TargetPosition);

        Assert.AreEqual(blockingId, session.Resolution.PickMarked(session.CasterId, TargetPosition, Now));

        session.Build.EcsContext.EntityManager.DestroyEntity(blockingId);
        Assert.AreEqual(tinyId, session.Resolution.PickMarked(session.CasterId, TargetPosition, Now));

        session.Build.EcsContext.EntityManager.DestroyEntity(tinyId);
        Assert.AreEqual(phasingId, session.Resolution.PickMarked(session.CasterId, TargetPosition, Now));
    }

    [TestMethod]
    public void PickMarked_AmongSeveralTiny_PicksTheSameOneForTheSameTileAndFrame()
    {
        var session = BuildSession();
        int[] tinyIds = [session.Spawn(TinyGoblin.Id, TargetPosition), session.Spawn(TinyGoblin.Id, TargetPosition), session.Spawn(TinyGoblin.Id, TargetPosition)];

        var first = session.Resolution.PickMarked(session.CasterId, TargetPosition, Now);

        CollectionAssert.Contains(tinyIds, first);
        Assert.AreEqual(first, session.Resolution.PickMarked(session.CasterId, TargetPosition, Now));
    }

    [TestMethod]
    public void TargetMode_MarksTheEntityPointedAt_BeforeWhatTheTileAloneWould_UnlessItMayNotBeMarked()
    {
        var session = BuildSession();
        var tinyId = session.Spawn(TinyGoblin.Id, TargetPosition);
        var blockingId = session.Spawn(Goblin.Id, TargetPosition);
        var keys = session.Build.EcsContext.EntityManager.Keys;

        TargetSelection PointingAt(int entityId) => session.Resolution.Select(session.CasterId, SingleTargetRangeEight, TargetingMode.Target, TargetPosition, Now, entityId);

        Assert.AreEqual(keys.GetKey(tinyId), PointingAt(tinyId).MarkedEntity);
        Assert.AreEqual(keys.GetKey(blockingId), PointingAt(session.CasterId).MarkedEntity, "Not on that tile.");

        session.Components.Merge(tinyId, new DeadComponent(ActionSource.Admin, 0));
        Assert.AreEqual(keys.GetKey(blockingId), PointingAt(tinyId).MarkedEntity, "The dead are never marked.");
    }

    private static readonly IActionActivator NeverMarksItsUser = Immediate(new TargetingSpec(TargetShape.SingleTarget, MaximumRange: 8, NeverMarksUser: true));

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(1, 0)]
    [DataRow(0, 1)]
    [DataRow(1, 1)]
    public void NeverMarksUser_AimedAtAnyTileOfItsUser_MarksNobody_ByTileOrPointedAt(int offsetX, int offsetY)
    {
        var session = BuildSession();
        var userId = session.Spawn(Goblin.Id, new Vector3Int(10, 10, Ground), new Vector2Byte(2, 2));
        var aimedTile = new Vector3Int(10 + offsetX, 10 + offsetY, Ground);

        Assert.IsFalse(session.Resolution.Select(userId, NeverMarksItsUser, TargetingMode.Target, aimedTile, Now).HasMarkedEntity);
        Assert.IsFalse(session.Resolution.Select(userId, NeverMarksItsUser, TargetingMode.Target, aimedTile, Now, userId).HasMarkedEntity);
        Assert.IsNull(session.Resolution.MarkingPriorityAt(userId, aimedTile, excludesViewer: true));

        Assert.IsTrue(session.Resolution.Select(userId, SingleTargetRangeEight, TargetingMode.Target, aimedTile, Now).HasMarkedEntity, "Without the setting the user is marked.");
        Assert.AreEqual(MarkingPriority.Blocking, session.Resolution.MarkingPriorityAt(userId, aimedTile));
    }

    [TestMethod]
    public void NeverMarksUser_StillMarksEveryoneElse_ATinyCreatureOnItsUsersTileIncluded()
    {
        var session = BuildSession();
        var keys = session.Build.EcsContext.EntityManager.Keys;
        var otherId = session.Spawn(Goblin.Id, TargetPosition);
        var tinyId = session.Spawn(TinyGoblin.Id, CasterPosition);

        Assert.AreEqual(keys.GetKey(otherId), session.Resolution.Select(session.CasterId, NeverMarksItsUser, TargetingMode.Target, TargetPosition, Now).MarkedEntity);
        Assert.AreEqual(keys.GetKey(tinyId), session.Resolution.Select(session.CasterId, NeverMarksItsUser, TargetingMode.Target, CasterPosition, Now).MarkedEntity);
        Assert.AreEqual(MarkingPriority.Tiny, session.Resolution.MarkingPriorityAt(session.CasterId, CasterPosition, excludesViewer: true));
    }

    [TestMethod]
    public void NeverMarksUser_SelectEntity_OnItsUserIsGround_AndOnAnyoneElseMarksThem()
    {
        var session = BuildSession();
        var otherId = session.Spawn(Goblin.Id, TargetPosition);

        var onUser = session.Resolution.SelectEntity(session.CasterId, NeverMarksItsUser, session.CasterId);

        Assert.AreEqual(TargetingMode.Ground, onUser.Mode);
        Assert.AreEqual(CasterPosition, onUser.AimedTile);
        Assert.IsTrue(session.Resolution.SelectEntity(session.CasterId, NeverMarksItsUser, otherId).HasMarkedEntity);
        Assert.IsTrue(session.Resolution.SelectEntity(session.CasterId, SingleTargetRangeEight, session.CasterId).HasMarkedEntity);
    }

    [TestMethod]
    public void NeverMarksUser_InGroundMode_StillLandsOnItsUsersTile()
    {
        var session = BuildSession();

        var selection = session.Resolution.Select(session.CasterId, NeverMarksItsUser, TargetingMode.Ground, CasterPosition, Now);

        CollectionAssert.AreEqual(new[] { CasterPosition }, session.Resolve(NeverMarksItsUser, selection).Tiles);
        Assert.IsTrue(session.Resolution.IsAimable(session.CasterId, NeverMarksItsUser.Targeting, CasterPosition));
    }

    [TestMethod]
    public void PickMarked_NeverADeadEntity()
    {
        var session = BuildSession();
        var corpseId = session.Spawn(Goblin.Id, TargetPosition);
        session.Components.Merge(corpseId, new DeadComponent(ActionSource.Admin, 0));

        Assert.IsNull(session.Resolution.PickMarked(session.CasterId, TargetPosition, Now));
    }

    [TestMethod]
    public void MarkingPriorityAt_NamesTheKindPickMarkedWouldMark()
    {
        var session = BuildSession();
        Assert.IsNull(session.Resolution.MarkingPriorityAt(session.CasterId, TargetPosition));

        var phasingId = session.Spawn(PhasingFairy.Id, TargetPosition);
        Assert.AreEqual(MarkingPriority.Phasing, session.Resolution.MarkingPriorityAt(session.CasterId, TargetPosition));

        var tinyId = session.Spawn(TinyGoblin.Id, TargetPosition);
        Assert.AreEqual(MarkingPriority.Tiny, session.Resolution.MarkingPriorityAt(session.CasterId, TargetPosition));

        var blockingId = session.Spawn(Goblin.Id, TargetPosition);
        Assert.AreEqual(MarkingPriority.Blocking, session.Resolution.MarkingPriorityAt(session.CasterId, TargetPosition));

        session.Components.Merge(blockingId, new DeadComponent(ActionSource.Admin, 0));
        session.Components.Merge(tinyId, new DeadComponent(ActionSource.Admin, 0));
        Assert.AreEqual(MarkingPriority.Phasing, session.Resolution.MarkingPriorityAt(session.CasterId, TargetPosition), "The dead are never marked.");

        session.Components.Merge(phasingId, new DeadComponent(ActionSource.Admin, 0));
        Assert.IsNull(session.Resolution.MarkingPriorityAt(session.CasterId, TargetPosition));
    }

    /// <summary>The caster sees only seenEntityIds and anyone else everything, as PlayerSight answers for the player.</summary>
    private sealed class CasterSeeing(int casterEntityId, int[] seenEntityIds) : IEntitySight
    {
        public bool Sees(int viewerEntityId, int entityId) => viewerEntityId != casterEntityId || seenEntityIds.Contains(entityId);
    }

    [TestMethod]
    public void PickMarked_MarksOnlyWhatTheViewerSees_ThenTheNextKindItDoes()
    {
        var session = BuildSession();
        var tinyId = session.Spawn(TinyGoblin.Id, TargetPosition);
        var blockingId = session.Spawn(Goblin.Id, TargetPosition);

        Assert.AreEqual(blockingId, session.ResolutionSeeing(blockingId, tinyId).PickMarked(session.CasterId, TargetPosition, Now));
        Assert.AreEqual(tinyId, session.ResolutionSeeing(tinyId).PickMarked(session.CasterId, TargetPosition, Now));
        Assert.AreEqual(MarkingPriority.Tiny, session.ResolutionSeeing(tinyId).MarkingPriorityAt(session.CasterId, TargetPosition));
        Assert.IsNull(session.ResolutionSeeing().PickMarked(session.CasterId, TargetPosition, Now));
        Assert.IsNull(session.ResolutionSeeing().MarkingPriorityAt(session.CasterId, TargetPosition));
        Assert.AreEqual(blockingId, session.ResolutionSeeing().PickMarked(tinyId, TargetPosition, Now), "Another viewer's aim isn't limited by the caster's sight: an NPC's aim.");
    }

    [TestMethod]
    public void TargetModeAtAnUnseenEntity_MarksNothing_AndLandsOnTheTile()
    {
        var session = BuildSession();
        var hiddenId = session.Spawn(Goblin.Id, TargetPosition);

        var selection = session.ResolutionSeeing().Select(session.CasterId, SingleTargetRangeEight, TargetingMode.Target, TargetPosition, Now);
        var (tiles, resolved) = session.Resolve(SingleTargetRangeEight, selection);

        Assert.IsFalse(selection.HasMarkedEntity);
        CollectionAssert.AreEqual(new[] { TargetPosition }, tiles);
        Assert.IsNull(resolved.MarkedEntityId);
        Assert.IsTrue(session.ResolutionSeeing(hiddenId).Select(session.CasterId, SingleTargetRangeEight, TargetingMode.Target, TargetPosition, Now).HasMarkedEntity);
    }

    [TestMethod]
    public void TargetModeOnAnEmptyTile_MarksNothing_AndLandsOnTheTile()
    {
        var session = BuildSession();

        var selection = session.Resolution.Select(session.CasterId, SingleTargetRangeEight, TargetingMode.Target, TargetPosition, Now);
        var (tiles, resolved) = session.Resolve(SingleTargetRangeEight, selection);

        Assert.IsFalse(selection.HasMarkedEntity);
        CollectionAssert.AreEqual(new[] { TargetPosition }, tiles);
        Assert.IsNull(resolved.MarkedEntityId);
    }

    [TestMethod]
    public void TargetMode_FollowsTheMarkedEntityWhereverItMoves()
    {
        var session = BuildSession();
        var targetId = session.Spawn(Goblin.Id, TargetPosition);
        var selection = session.Resolution.Select(session.CasterId, BurstRangeEightAreaOne, TargetingMode.Target, TargetPosition, Now);
        var moved = new Vector3Int(9, 7, Ground);

        session.MoveTo(targetId, moved);
        var (tiles, resolved) = session.Resolve(BurstRangeEightAreaOne, selection);

        Assert.AreEqual(moved, resolved.Centre);
        Assert.AreEqual(targetId, resolved.MarkedEntityId);
        Assert.HasCount(9, tiles, "The Burst's area, centred on where the target is now.");
        CollectionAssert.DoesNotContain(tiles, TargetPosition);
    }

    [TestMethod]
    public void GroundMode_LandsOnTheAimedTile_WhoeverHasMovedSince()
    {
        var session = BuildSession();
        var targetId = session.Spawn(Goblin.Id, TargetPosition);
        var selection = session.Resolution.Select(session.CasterId, SingleTargetRangeEight, TargetingMode.Ground, TargetPosition, Now);

        session.MoveTo(targetId, new Vector3Int(9, 7, Ground));
        var (tiles, resolved) = session.Resolve(SingleTargetRangeEight, selection);

        CollectionAssert.AreEqual(new[] { TargetPosition }, tiles);
        Assert.IsNull(resolved.MarkedEntityId);
    }

    [TestMethod]
    public void TargetMode_TargetMovedOutOfRange_LandsOnTheFarthestTileInRangeTowardIt()
    {
        var session = BuildSession();
        var targetId = session.Spawn(Goblin.Id, TargetPosition);
        var selection = session.Resolution.Select(session.CasterId, SingleTargetRangeEight, TargetingMode.Target, TargetPosition, Now);

        session.MoveTo(targetId, new Vector3Int(25, 5, Ground));
        var (tiles, _) = session.Resolve(SingleTargetRangeEight, selection);

        CollectionAssert.AreEqual(new[] { new Vector3Int(CasterPosition.X + 8, 5, Ground) }, tiles);
    }

    [TestMethod]
    public void AimLineOfSight_AWallOnTheMapBetweenCasterAndAim_ResolvesNothing_AndIsNotAimable()
    {
        var session = BuildSession();
        var sighted = Immediate(new TargetingSpec(TargetShape.SingleTarget, MaximumRange: 8, AimLineOfSight: LineOfSightRule.Required));
        var selection = session.Resolution.Select(session.CasterId, sighted, TargetingMode.Ground, TargetPosition, Now);
        Assert.IsTrue(session.Resolution.IsAimable(session.CasterId, sighted.Targeting, TargetPosition));

        var world = session.Build.World;
        world.SetStructure(new Vector3Int(CasterPosition.X + 2, 5, Ground), new Game.Terrain.TerrainCell(world.Terrain.GetId(Game.Terrain.BuiltInTerrainIds.StoneWall)));
        var (tiles, _) = session.Resolve(sighted, selection);

        Assert.IsEmpty(tiles);
        Assert.IsFalse(session.Resolution.IsAimable(session.CasterId, sighted.Targeting, TargetPosition));
        Assert.IsTrue(session.Resolution.IsAimable(session.CasterId, sighted.Targeting, new Vector3Int(CasterPosition.X, 8, Ground)));
    }

    [TestMethod]
    public void NoLineOfSightRule_AWallTile_IsNotTargetable_AndResolvesNothing()
    {
        var session = BuildSession();
        var wallTile = new Vector3Int(CasterPosition.X + 2, 5, Ground);
        var behindWall = new Vector3Int(CasterPosition.X + 3, 5, Ground);
        var world = session.Build.World;
        world.SetStructure(wallTile, new Game.Terrain.TerrainCell(world.Terrain.GetId(Game.Terrain.BuiltInTerrainIds.StoneWall)));
        var selection = session.Resolution.Select(session.CasterId, SingleTargetRangeEight, TargetingMode.Ground, wallTile, Now);

        var (tiles, _) = session.Resolve(SingleTargetRangeEight, selection);

        Assert.IsEmpty(tiles);
        Assert.IsFalse(session.Resolution.IsTargetableTile(session.CasterId, wallTile));
        Assert.IsFalse(session.Resolution.IsAimable(session.CasterId, SingleTargetRangeEight.Targeting, wallTile));
        Assert.IsTrue(session.Resolution.IsTargetableTile(session.CasterId, behindWall));
        Assert.IsTrue(session.Resolution.IsAimable(session.CasterId, SingleTargetRangeEight.Targeting, behindWall), "With no sight rule, the tile behind the wall is still aimable.");
    }

    /// <summary>Nothing is explored in this session, so every wall in it is one the player hasn't seen.</summary>
    [TestMethod]
    public void AWallThePlayerHasntSeen_StaysInTheirAim_AndSoDoesTheFloorBehindIt_WhileWhatLandsReadsIt()
    {
        var session = BuildSession();
        var activator = Immediate(new TargetingSpec(TargetShape.Circle, MaximumRange: 8, AreaSize: 2, AimLineOfSight: LineOfSightRule.Required, ShapeLineOfSight: LineOfSightRule.Required));
        var spec = activator.Targeting;
        var floorBehind = TargetPosition with { X = TargetPosition.X + 1 };
        var openFloor = TargetPosition with { X = TargetPosition.X - 1 };
        session.Wall(TargetPosition);
        var view = new Game.Views.TargetingView(session.Resolution, session.Build.Context.PlayerAimResolution);
        List<Vector3Int> aimable = [], reached = [], previewed = [];

        view.ResolveReachable(spec, CasterPosition, new Vector2Byte(1, 1), Ground, aimable, reached);
        view.Resolve(session.CasterId, activator, TargetSelection.Ground(openFloor, spec), previewed);

        CollectionAssert.Contains(aimable, TargetPosition);
        CollectionAssert.Contains(aimable, floorBehind);
        CollectionAssert.Contains(previewed, floorBehind);
        Assert.IsTrue(view.IsTargetableTile(session.CasterId, TargetPosition));
        Assert.IsTrue(view.IsStoppedByUnseenWall(session.CasterId, spec, TargetPosition));
        Assert.IsTrue(view.IsStoppedByUnseenWall(session.CasterId, spec, floorBehind));
        Assert.IsFalse(view.IsStoppedByUnseenWall(session.CasterId, spec, openFloor), "Its area is cut short by the wall, but it lands.");
        Assert.IsFalse(session.Resolution.IsAimable(session.CasterId, spec, TargetPosition), "An NPC's aim.");
        Assert.IsFalse(session.Resolution.IsAimable(session.CasterId, spec, floorBehind));
        CollectionAssert.DoesNotContain(session.Resolve(activator, TargetSelection.Ground(openFloor, spec)).Tiles, floorBehind);

        session.Build.Context.PlayerSight.SetSeesEverything(true);
        view.ResolveReachable(spec, CasterPosition, new Vector2Byte(1, 1), Ground, aimable, reached);

        CollectionAssert.DoesNotContain(aimable, TargetPosition);
        CollectionAssert.DoesNotContain(aimable, floorBehind);
        Assert.IsFalse(view.IsStoppedByUnseenWall(session.CasterId, spec, floorBehind), "Nothing is unseen, so it is out of reach like any other tile.");
    }

    [TestMethod]
    public void APreviewedPath_PassesThroughACreatureTheCasterDoesntSee_AndStopsOnOneItDoes_WhileWhatLandsHitsEither()
    {
        var session = BuildSession();
        var bolt = Immediate(new TargetingSpec(TargetShape.None, MaximumRange: 8, Path: TargetPath.Projectile, ProjectileHitCount: 1));
        var creatureId = session.Spawn(Goblin.Id, TargetPosition);
        var floorBehind = TargetPosition with { X = TargetPosition.X + 1 };
        var selection = TargetSelection.Ground(TargetPosition with { X = TargetPosition.X + 3 }, bolt.Targeting);
        List<Vector3Int> landed = [], previewedUnseen = [], previewedSeen = [];

        new Game.Views.TargetingView(session.Resolution, session.ResolutionSeeing(pathsMeetOnlyWhatIsSeen: true)).Resolve(session.CasterId, bolt, selection, previewedUnseen);
        new Game.Views.TargetingView(session.Resolution, session.ResolutionSeeing(pathsMeetOnlyWhatIsSeen: true, creatureId)).Resolve(session.CasterId, bolt, selection, previewedSeen);
        var resolved = session.ResolutionSeeing().Resolve(session.CasterId, bolt.Targeting, selection, landed);

        CollectionAssert.Contains(previewedUnseen, floorBehind);
        CollectionAssert.Contains(previewedSeen, TargetPosition);
        CollectionAssert.DoesNotContain(previewedSeen, floorBehind);
        CollectionAssert.AreEqual(new[] { creatureId }, resolved.PathHitEntityIds.ToArray());
    }

    [TestMethod]
    public void ThePlayersPreviewedPath_PassesThroughACreatureInTheDark_UntilAdminModeSeesIt()
    {
        var session = BuildSession();
        session.Build.World.PlayerEntityId = session.CasterId;
        var bolt = Immediate(new TargetingSpec(TargetShape.None, MaximumRange: 8, Path: TargetPath.Projectile, ProjectileHitCount: 1));
        var creatureId = session.Spawn(Goblin.Id, TargetPosition);
        var floorBehind = TargetPosition with { X = TargetPosition.X + 1 };
        var selection = TargetSelection.Ground(TargetPosition with { X = TargetPosition.X + 3 }, bolt.Targeting);
        var view = new Game.Views.TargetingView(session.Resolution, session.Build.Context.PlayerAimResolution);
        List<Vector3Int> previewed = [];

        view.Resolve(session.CasterId, bolt, selection, previewed);

        CollectionAssert.Contains(previewed, floorBehind);
        CollectionAssert.AreEqual(new[] { creatureId }, session.Resolve(bolt, selection).Resolved.PathHitEntityIds.ToArray(), "What lands still hits it.");

        session.Build.Context.PlayerSight.SetSeesEverything(true);
        view.Resolve(session.CasterId, bolt, selection, previewed);

        CollectionAssert.Contains(previewed, TargetPosition);
        CollectionAssert.DoesNotContain(previewed, floorBehind);
    }

    [TestMethod]
    public void NearestTargetableTile_BesideAWall_IsTheOneNearestTheCaster()
    {
        var session = BuildSession();
        var wallTile = new Vector3Int(20, 5, Ground);
        session.Wall(wallTile);

        Assert.AreEqual(new Vector3Int(19, 5, Ground), session.Resolution.NearestTargetableTile(session.CasterId, wallTile, 2), "Four tiles are one from the wall; the caster is to the west.");
    }

    [TestMethod]
    public void NearestTargetableTile_InThickRock_IsOnTheCastersSide_OrNone()
    {
        var session = BuildSession();
        for (var x = 20; x < 24; x++)
        {
            for (var y = 0; y < 40; y++)
            {
                session.Wall(new Vector3Int(x, y, Ground));
            }
        }

        Assert.AreEqual(new Vector3Int(19, 5, Ground), session.Resolution.NearestTargetableTile(session.CasterId, new Vector3Int(21, 5, Ground), 2));
        Assert.IsNull(session.Resolution.NearestTargetableTile(session.CasterId, new Vector3Int(22, 5, Ground), 2), "The floor two tiles on, at 24, is out of sight behind the rock.");
    }

    [TestMethod]
    public void NearestTargetableTile_AtTheMapsEdge_NeverLeavesTheMap()
    {
        var session = BuildSession();
        var cornerWall = new Vector3Int(0, 0, Ground);
        foreach (var (x, y) in new[] { (0, 0), (1, 0), (0, 1), (2, 0), (0, 2) })
        {
            session.Wall(new Vector3Int(x, y, Ground));
        }

        Assert.AreEqual(new Vector3Int(1, 1, Ground), session.Resolution.NearestTargetableTile(session.CasterId, cornerWall, 2));
    }

    [TestMethod]
    public void NearestTargetableTile_IsSeenFromAnyTileOfALargeFootprint()
    {
        var session = BuildSession();
        var largeId = session.Spawn(Goblin.Id, new Vector3Int(5, 20, Ground), new Vector2Byte(2, 2));
        for (var x = 0; x < 40; x++)
        {
            if (x != 6)
            {
                session.Wall(new Vector3Int(x, 22, Ground));
            }
        }

        var wallTile = new Vector3Int(6, 30, Ground);
        session.Wall(wallTile);

        Assert.AreEqual(new Vector3Int(6, 29, Ground), session.Resolution.NearestTargetableTile(largeId, wallTile, 2), "Seen through the gap from the footprint's east column.");
    }

    [TestMethod]
    public void NearestTargetableTile_OnAnotherLayer_MeetsTheWallsOfBoth()
    {
        var session = BuildSession();
        const int Flying = (int)MapLayer.Flying;
        session.Wall(new Vector3Int(20, 5, Flying));
        session.Wall(new Vector3Int(19, 5, Ground));

        Assert.AreEqual(new Vector3Int(18, 5, Flying), session.Resolution.NearestTargetableTile(session.CasterId, new Vector3Int(19, 5, Flying), 2));
    }

    [TestMethod]
    public void Projectile_HitCountOne_HitsTheFirstEntity_AndCentresItsShapeThere()
    {
        var session = BuildSession();
        var fireballLike = Immediate(new TargetingSpec(TargetShape.Circle, MaximumRange: 8, AreaSize: 1, Path: TargetPath.Projectile, ProjectileHitCount: 1));
        var nearId = session.Spawn(Goblin.Id, new Vector3Int(CasterPosition.X + 2, 5, Ground));
        session.Spawn(Goblin.Id, new Vector3Int(CasterPosition.X + 5, 5, Ground));
        var selection = session.Resolution.Select(session.CasterId, fireballLike, TargetingMode.Ground, new Vector3Int(CasterPosition.X + 6, 5, Ground), Now);

        var (tiles, resolved) = session.Resolve(fireballLike, selection);

        Assert.AreEqual(new Vector3Int(CasterPosition.X + 2, 5, Ground), resolved.Centre);
        CollectionAssert.AreEqual(new[] { nearId }, resolved.PathHitEntityIds.ToArray());
        Assert.HasCount(9, tiles);
        CollectionAssert.Contains(resolved.PathTiles.ToList(), new Vector3Int(CasterPosition.X + 1, 5, Ground));
    }

    [TestMethod]
    public void Projectile_StoppedBeforeTheMarkedEntity_DoesNotReachIt()
    {
        var session = BuildSession();
        var bolt = Immediate(new TargetingSpec(TargetShape.None, MaximumRange: 8, Path: TargetPath.Projectile, ProjectileHitCount: 1));
        session.Spawn(Goblin.Id, new Vector3Int(CasterPosition.X + 1, 5, Ground));
        session.Spawn(Goblin.Id, TargetPosition);
        var selection = session.Resolution.Select(session.CasterId, bolt, TargetingMode.Target, TargetPosition, Now);
        Assert.IsTrue(selection.HasMarkedEntity);

        var (_, resolved) = session.Resolve(bolt, selection);

        Assert.IsNull(resolved.MarkedEntityId);
        Assert.HasCount(1, resolved.PathHitEntityIds);
    }

    [TestMethod]
    public void Projectile_AimOutOfSight_FiresNothing()
    {
        var session = BuildSession();
        var bolt = Immediate(new TargetingSpec(TargetShape.None, MaximumRange: 8, Path: TargetPath.Projectile, ProjectileHitCount: 1, AimLineOfSight: LineOfSightRule.Required));
        session.Spawn(Goblin.Id, TargetPosition);
        var world = session.Build.World;
        world.SetStructure(new Vector3Int(CasterPosition.X + 2, 5, Ground), new Game.Terrain.TerrainCell(world.Terrain.GetId(Game.Terrain.BuiltInTerrainIds.StoneWall)));
        var selection = session.Resolution.Select(session.CasterId, bolt, TargetingMode.Ground, TargetPosition, Now);

        var (_, resolved) = session.Resolve(bolt, selection);

        Assert.IsEmpty(resolved.PathHitEntityIds);
        Assert.IsEmpty(resolved.PathTiles);
    }

    [TestMethod]
    public void MagicMissile_DamagesOnlyTheFirstGoblinInLine()
    {
        var session = BuildSession();
        var action = session.Build.Context.Actions.Get(BuiltInActionIds.MagicMissile);
        var nearId = session.Spawn(Goblin.Id, new Vector3Int(CasterPosition.X + 2, 5, Ground));
        var farId = session.Spawn(Goblin.Id, new Vector3Int(CasterPosition.X + 4, 5, Ground));
        var selection = session.Resolution.Select(session.CasterId, action.Activator, TargetingMode.Ground, new Vector3Int(CasterPosition.X + 6, 5, Ground), Now);
        var tiles = new List<Vector3Int>();
        var resolved = session.Resolution.Resolve(session.CasterId, action.Activator.Targeting, selection, tiles);

        ActivationEffectResolver.Apply(action, session.CasterId, tiles, resolved, session.Build.Context.EffectServices, session.Build.World, Now,
            session.Components.GetPackedPool<Game.Modules.Actions.Components.DodgingComponent>(),
            new Game.Modules.ProcessingTier.ProcessingTierQuery(session.Components.GetDirectPool<Game.Modules.ProcessingTier.Components.ProcessingTierComponent>()));

        var damageTaken = session.Components.GetMultiPool<Game.Modules.Health.Components.DamageContributionComponent>();
        Assert.IsTrue(damageTaken.Has(nearId));
        Assert.IsFalse(damageTaken.Has(farId));
        Assert.AreEqual(1, damageTaken.CountForEntity(nearId));
    }

    [TestMethod]
    public void TargetMode_TargetMovedNearerThanMinimumRange_LandsOnTheFirstTileFarEnoughPastIt()
    {
        var session = BuildSession();
        var mortar = Immediate(new TargetingSpec(TargetShape.SingleTarget, MaximumRange: 8, MinimumRange: 3));
        var targetId = session.Spawn(Goblin.Id, TargetPosition);
        var selection = session.Resolution.Select(session.CasterId, mortar, TargetingMode.Target, TargetPosition, Now);

        session.MoveTo(targetId, new Vector3Int(CasterPosition.X + 1, 5, Ground));
        var (tiles, resolved) = session.Resolve(mortar, selection);

        CollectionAssert.AreEqual(new[] { new Vector3Int(CasterPosition.X + 3, 5, Ground) }, tiles);
        Assert.AreEqual(new Vector3Int(CasterPosition.X + 3, 5, Ground), resolved.Centre);
    }

    [TestMethod]
    public void TargetMode_MarkedEntityDestroyed_LandsOnTheTileItWasMarkedOn()
    {
        var session = BuildSession();
        var targetId = session.Spawn(Goblin.Id, TargetPosition);
        var selection = session.Resolution.Select(session.CasterId, SingleTargetRangeEight, TargetingMode.Target, TargetPosition, Now);
        session.MoveTo(targetId, new Vector3Int(9, 7, Ground));

        session.Build.EcsContext.EntityManager.DestroyEntity(targetId);
        var (tiles, resolved) = session.Resolve(SingleTargetRangeEight, selection);

        CollectionAssert.AreEqual(new[] { TargetPosition }, tiles);
        Assert.IsNull(resolved.MarkedEntityId);
    }

    [TestMethod]
    public void TargetMode_MarkedEntityDied_LandsOnItsCorpse()
    {
        var session = BuildSession();
        var targetId = session.Spawn(Goblin.Id, TargetPosition);
        var selection = session.Resolution.Select(session.CasterId, SingleTargetRangeEight, TargetingMode.Target, TargetPosition, Now);
        var corpseTile = new Vector3Int(9, 7, Ground);
        session.MoveTo(targetId, corpseTile);

        session.Components.Merge(targetId, new DeadComponent(ActionSource.Admin, 0));
        var (tiles, resolved) = session.Resolve(SingleTargetRangeEight, selection);

        CollectionAssert.AreEqual(new[] { corpseTile }, tiles);
        Assert.AreEqual(targetId, resolved.MarkedEntityId);
    }

    [TestMethod]
    public void TargetMode_LargeEntity_KeepsTheFootprintTileThatWasAimedAt()
    {
        var session = BuildSession();
        var largeId = session.Spawn(Goblin.Id, new Vector3Int(6, 7, Ground), new Vector2Byte(2, 2));
        var aimed = new Vector3Int(7, 8, Ground);
        var selection = session.Resolution.Select(session.CasterId, SingleTargetRangeEight, TargetingMode.Target, aimed, Now);

        session.MoveTo(largeId, new Vector3Int(9, 7, Ground));
        var (tiles, _) = session.Resolve(SingleTargetRangeEight, selection);

        CollectionAssert.AreEqual(new[] { new Vector3Int(10, 8, Ground) }, tiles, "Its lower-right tile, where it was aimed, not its top-left.");
    }

    [TestMethod]
    public void GroundOnlySpec_IgnoresTheModeAndNeverMarks()
    {
        var session = BuildSession();
        session.Spawn(Goblin.Id, TargetPosition);
        var groundOnly = Immediate(new TargetingSpec(TargetShape.SingleTarget, MaximumRange: 8, Modes: TargetingModes.GroundOnly));

        var selection = session.Resolution.Select(session.CasterId, groundOnly, TargetingMode.Target, TargetPosition, Now);

        Assert.AreEqual(TargetingMode.Ground, selection.Mode);
        Assert.IsFalse(selection.HasMarkedEntity);
    }

    [TestMethod]
    public void MarkedOnly_TargetModeReachesOnlyTheMarkedEntity_GroundSplashes()
    {
        var session = BuildSession();
        var targetId = session.Spawn(Goblin.Id, TargetPosition);

        var (_, targeted) = session.Resolve(PotionLike, session.Resolution.Select(session.CasterId, PotionLike, TargetingMode.Target, TargetPosition, Now));
        var (groundTiles, grounded) = session.Resolve(PotionLike, session.Resolution.Select(session.CasterId, PotionLike, TargetingMode.Ground, TargetPosition, Now));

        Assert.IsTrue(targeted.MarkedOnly);
        Assert.AreEqual(targetId, targeted.MarkedEntityId);
        Assert.IsFalse(grounded.MarkedOnly);
        Assert.HasCount(9, groundTiles);
    }

    [TestMethod]
    public void SelectEntity_OnTheCaster_MarksTheCaster()
    {
        var session = BuildSession();

        var selection = session.Resolution.SelectEntity(session.CasterId, PotionLike, session.CasterId);
        var (_, resolved) = session.Resolve(PotionLike, selection);

        Assert.AreEqual(session.CasterId, resolved.MarkedEntityId);
        Assert.IsTrue(resolved.MarkedOnly);
    }

    [TestMethod]
    [DataRow(TargetShape.Circle, 1)]
    [DataRow(TargetShape.SingleTarget, 0)]
    public void ALobbedPotion_AimedAtItsUsersOwnTile_LandsOnItsUserInBothModes(TargetShape shape, int areaSize)
    {
        var session = BuildSession();
        var lobbedPotion = Immediate(new TargetingSpec(shape, MaximumRange: 3, AreaSize: areaSize, TargetModeAffects: TargetModeAffects.MarkedOnly, Path: TargetPath.Lobbed));

        var (_, targeted) = session.Resolve(lobbedPotion, session.Resolution.Select(session.CasterId, lobbedPotion, TargetingMode.Target, CasterPosition, Now));
        var (_, drunk) = session.Resolve(lobbedPotion, session.Resolution.SelectEntity(session.CasterId, lobbedPotion, session.CasterId));
        var (groundTiles, grounded) = session.Resolve(lobbedPotion, session.Resolution.Select(session.CasterId, lobbedPotion, TargetingMode.Ground, CasterPosition, Now));

        Assert.AreEqual(session.CasterId, targeted.MarkedEntityId);
        Assert.AreEqual(session.CasterId, drunk.MarkedEntityId);
        Assert.AreEqual(CasterPosition, grounded.Centre);
        CollectionAssert.Contains(groundTiles, CasterPosition);
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(1, 0)]
    [DataRow(0, 1)]
    [DataRow(1, 1)]
    public void ALobbedPotion_AimedInTargetModeAtAnyTileOfALargeUsersFootprint_LandsOnThatTile(int offsetX, int offsetY)
    {
        var smallSession = BuildSession();
        var largeCasterPosition = new Vector3Int(15, 15, Ground);
        var session = smallSession with { CasterId = smallSession.Spawn(Goblin.Id, largeCasterPosition, new Vector2Byte(2, 2)) };
        var lobbedPotion = Immediate(new TargetingSpec(TargetShape.Circle, MaximumRange: 3, AreaSize: 1, TargetModeAffects: TargetModeAffects.MarkedOnly, Path: TargetPath.Lobbed));
        var aimedTile = new Vector3Int(largeCasterPosition.X + offsetX, largeCasterPosition.Y + offsetY, Ground);

        var (tiles, targeted) = session.Resolve(lobbedPotion, session.Resolution.Select(session.CasterId, lobbedPotion, TargetingMode.Target, aimedTile, Now));

        Assert.AreEqual(session.CasterId, targeted.MarkedEntityId);
        Assert.AreEqual(aimedTile, targeted.Centre);
        CollectionAssert.AreEqual(new[] { aimedTile }, tiles);
    }

    [TestMethod]
    public void ImmediateActivation_LandsTheSameInBothModes_ForAnAreaSpec()
    {
        var session = BuildSession();
        session.Spawn(Goblin.Id, TargetPosition);

        var (targetTiles, _) = session.Resolve(BurstRangeEightAreaOne, session.Resolution.Select(session.CasterId, BurstRangeEightAreaOne, TargetingMode.Target, TargetPosition, Now));
        var (groundTiles, _) = session.Resolve(BurstRangeEightAreaOne, session.Resolution.Select(session.CasterId, BurstRangeEightAreaOne, TargetingMode.Ground, TargetPosition, Now));

        CollectionAssert.AreEquivalent(groundTiles, targetTiles);
    }

    [TestMethod]
    public void SpellSelection_CarriesItsRangeAndAreaScaledByTheCastersIntelligence_CastOrFromAScroll()
    {
        var session = BuildSession();
        AbilityScoreEffects.Grant(session.Components, session.CasterId, AbilityScoreType.Intelligence, baseValue: 150);
        var spell = TestActivatables.Spell(new TargetingSpec(TargetShape.Circle, MaximumRange: 5, AreaSize: 3));
        var expected = SpellScalingEffects.ScaleTargeting(spell.Activator.Targeting, SpellScalingEffects.ComputeScaleMultiplier(150));

        var cast = session.Resolution.Select(session.CasterId, spell.Activator, TargetingMode.Ground, TargetPosition, Now);
        var read = session.Resolution.Select(session.CasterId, TestActivatables.Scroll(spell), TargetingMode.Ground, TargetPosition, Now);

        Assert.IsGreaterThan(5, expected.MaximumRange, "Precondition: Intelligence 150 scales the spell.");
        Assert.AreEqual(expected.MaximumRange, cast.MaximumRange);
        Assert.AreEqual(expected.AreaSize, cast.AreaSize);
        Assert.AreEqual(expected.MaximumRange, read.MaximumRange);
        Assert.AreEqual(expected.AreaSize, read.AreaSize);
    }

    [TestMethod]
    public void AbilitySelection_IsNotScaledByTheCastersIntelligence()
    {
        var session = BuildSession();
        AbilityScoreEffects.Grant(session.Components, session.CasterId, AbilityScoreType.Intelligence, baseValue: 300);
        var ability = new DirectAction(new TargetingSpec(TargetShape.Circle, MaximumRange: 5, AreaSize: 3), new ActionTiming(ActionTimingCategory.Immediate));

        var selection = session.Resolution.Select(session.CasterId, ability, TargetingMode.Ground, TargetPosition, Now);

        Assert.AreEqual(5, selection.MaximumRange);
        Assert.AreEqual(3, selection.AreaSize);
    }
}
