using Game.Modules.AbilityScores;
using Game.Modules.AbilityScores.Components;
using Engine.ECS.Components;
using Engine.ECS.Systems;
using Engine.Math;
using Game.Blueprints.Races;
using Game.Blueprints.Composites;
using Game.Bootstrap;
using Game.Modules.Actions;
using Game.Modules.Actions.Components;
using Game.Modules.Core.Components;
using Game.Modules.Mana.Components;
using Game.Modules.Movement.Components;
using Game.Spawning;
using Game.World;

namespace Tests.GameTests.Modules.NpcBehavior;

/// <summary>TEMPORARY content: Fairies wind up Magic Missile at the player (RangedAttack), in Target or Ground mode at random.</summary>
[TestClass]
public sealed class FairyMagicMissileTests
{
    private const int FramesPerSecond = 60;

    private static readonly Vector3Int FairyPosition = new(10, 10, (int)MapLayer.Flying);

    private sealed record Session(GameBuildPassResult Build, int FairyId, int PlayerId)
    {
        public ComponentManager Components => Build.EcsContext.ComponentManager;

        /// <summary>The targeting mode of every Magic Missile windup the Fairy started over frameCount frames, in order.</summary>
        public List<TargetingMode> RunCollectingCasts(int frameCount)
        {
            var windups = Components.GetPackedPool<PendingWindupComponent>();
            var casts = new List<TargetingMode>();
            uint? lastReadyAtFrame = null;
            var frameDuration = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / FramesPerSecond);
            var start = Build.EcsContext.SystemManager.Clock.CurrentFrame + 1;
            for (var frame = start; frame < start + frameCount; frame++)
            {
                Build.EcsContext.SystemManager.Update(new EngineTime(frameDuration * frame, frameDuration, false, frame));
                if (windups.TryGetReadonly(FairyId, out var windup) && windup.Activatable == ActivatableReference.Action(BuiltInActionIds.MagicMissile) && windup.ReadyAtFrame != lastReadyAtFrame)
                {
                    casts.Add(windup.Selection.Mode);
                    lastReadyAtFrame = windup.ReadyAtFrame;
                }
            }

            return casts;
        }
    }

    /// <summary>A Fairy that can't move, so it never closes to melee, and a player that can't either.</summary>
    /// <param name="playerOffset">Where the player stands from the Fairy.</param>
    /// <param name="playerLayer">The layer the player is on.</param>
    private static Session BuildSession(Vector3Int playerOffset, float? fairyMana = null, MapLayer playerLayer = MapLayer.Flying)
    {
        var build = BuiltInTestModules.Build(new Map(new Vector3Int(40, 40, 3)), sessionSeed: 1, initialEntityCapacity: 200, initialComponentCapacity: 100);
        build.Context.ProcessingTierResolver.SetReferencePosition(FairyPosition);
        var definitions = build.Context.Definitions;

        var playerPosition = new Vector3Int(FairyPosition.X + playerOffset.X, FairyPosition.Y + playerOffset.Y, (int)playerLayer);
        var playerId = build.Factory.Spawn(SpawnRequest.At(definitions.GetId(Player.Id), playerPosition) with { Seed = 1 });
        build.EcsContext.ComponentManager.GetPackedPool<MovementComponent>().Remove(playerId);
        build.World.PlayerEntityId = playerId;

        var fairyId = build.Factory.Spawn(SpawnRequest.At(definitions.GetId(Fairy.Id), FairyPosition) with { Seed = 1 });
        var components = build.EcsContext.ComponentManager;
        components.GetPackedPool<MovementComponent>().Remove(fairyId);
        if (fairyMana is { } mana)
        {
            components.GetPackedPool<ManaComponent>().TrySet(fairyId, components.GetPackedPool<ManaComponent>().GetReadonly(fairyId) with { CurrentMana = mana });
        }

        return new Session(build, fairyId, playerId);
    }

    [TestMethod]
    public void Fairy_HasSeventeenManaAndADelayedRangeEightMagicMissile()
    {
        var session = BuildSession(new Vector3Int(4, 0, 0));

        Assert.AreEqual(17f, session.Components.GetPackedPool<ManaComponent>().GetReadonly(session.FairyId).BaseMaximumMana);
        Assert.IsTrue(EntityActions.For(session.Components, session.Build.Context.Actions, session.Build.Context.Definitions).TryGetEffectiveAction(session.FairyId, BuiltInActionIds.MagicMissile, out var magicMissile));
        Assert.AreEqual(ActionTimingCategory.Delayed, magicMissile.Activator.Timing.Category);
        Assert.AreEqual(8, magicMissile.Activator.Targeting.MaximumRange);
    }

    [TestMethod]
    public void PlayerInRangeAndNotAdjacent_FairyWindsUpMagicMissileAtThem()
    {
        var session = BuildSession(new Vector3Int(4, 0, 0));

        Assert.IsNotEmpty(session.RunCollectingCasts(3 * FramesPerSecond));
    }

    [TestMethod]
    [DataRow(1, DisplayName = "PlayerAdjacent_FairyDoesNotCast")]
    [DataRow(9, DisplayName = "PlayerOutOfRange_FairyDoesNotCast")]
    public void PlayerOutsideTheCastingBand_FairyDoesNotCast(int playerX)
    {
        var session = BuildSession(new Vector3Int(playerX, 0, 0));

        Assert.IsEmpty(session.RunCollectingCasts(3 * FramesPerSecond));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(4)]
    public void PlayerInRangeOnGround_FairyShootsDown_StraightDownToo(int playerX)
    {
        var session = BuildSession(new Vector3Int(playerX, 0, 0), playerLayer: MapLayer.Ground);

        Assert.IsNotEmpty(session.RunCollectingCasts(3 * FramesPerSecond));
    }

    /// <summary>Two tiles from the player's own tile, but beside the nearest tile the player covers.</summary>
    [TestMethod]
    public void ALargePlayer_WhoseFootprintIsBesideTheFairy_IsAdjacent()
    {
        var session = BuildSession(new Vector3Int(-2, 0, 0));
        var transforms = session.Components.GetDirectPool<TransformComponent>();
        transforms.TrySet(session.PlayerId, transforms.GetReadonly(session.PlayerId) with { Size = new Vector2Byte(2, 2) });

        Assert.IsEmpty(session.RunCollectingCasts(3 * FramesPerSecond));
    }

    [TestMethod]
    public void AnIntelligentFairy_CastsAsFarAsItsSpellReaches()
    {
        var session = BuildSession(new Vector3Int(9, 0, 0));
        session.Components.GetPackedPool<AbilityScoresComponent>().Merge(session.FairyId, AbilityScoreTestPools.Score(AbilityScoreType.Intelligence, baseValue: 200, total: 200));

        Assert.IsNotEmpty(session.RunCollectingCasts(3 * FramesPerSecond));
    }

    [TestMethod]
    public void PlayerUnderground_FairyDoesNotCast()
    {
        var session = BuildSession(new Vector3Int(4, 0, 0), playerLayer: MapLayer.UnderGround);

        Assert.IsEmpty(session.RunCollectingCasts(3 * FramesPerSecond));
    }

    [TestMethod]
    public void PlayerGoneUnderground_BeforeTheShotLands_IsNotHit()
    {
        var session = BuildSession(new Vector3Int(4, 0, 0), playerLayer: MapLayer.Ground);
        var windups = session.Components.GetPackedPool<PendingWindupComponent>();
        for (var second = 0; second < 5 && !windups.Has(session.FairyId); second++)
        {
            for (var tenth = 0; tenth < 10 && !windups.Has(session.FairyId); tenth++)
            {
                session.RunCollectingCasts(FramesPerSecond / 10);
            }
        }

        Assert.IsTrue(windups.TryGetReadonly(session.FairyId, out var windup));
        var transforms = session.Components.GetDirectPool<TransformComponent>();
        var underground = transforms.GetReadonly(session.PlayerId).Position with { Z = (int)MapLayer.UnderGround };
        session.Build.World.MoveEntity(session.PlayerId, underground, transforms.GetReadonly(session.PlayerId));
        transforms.TrySet(session.PlayerId, transforms.GetReadonly(session.PlayerId) with { Position = underground });

        var tiles = new List<Vector3Int>();
        var resolved = session.Build.Context.TargetResolution.Resolve(session.FairyId, windup.Definition.ActivatorOrNone!.Targeting, windup.Selection, tiles);

        Assert.IsNull(resolved.MarkedEntityId);
        Assert.IsEmpty(resolved.PathHitEntityIds);
    }

    [TestMethod]
    public void WithoutTheManaForIt_FairyNeverCasts()
    {
        var session = BuildSession(new Vector3Int(4, 0, 0), fairyMana: 0);

        Assert.IsEmpty(session.RunCollectingCasts(3 * FramesPerSecond));
    }

    [TestMethod]
    public void OutOfMana_FairyStopsCasting()
    {
        var session = BuildSession(new Vector3Int(4, 0, 0));

        var casts = session.RunCollectingCasts(20 * FramesPerSecond);

        Assert.HasCount(3, casts, "17 mana is three Magic Missiles and two over (a Heal, when hurt); regeneration doesn't buy a fourth missile in twenty seconds.");
    }

    [TestMethod]
    public void TheSameSeed_CastsInTheSameModes()
    {
        var first = BuildSession(new Vector3Int(4, 0, 0)).RunCollectingCasts(10 * FramesPerSecond);
        var second = BuildSession(new Vector3Int(4, 0, 0)).RunCollectingCasts(10 * FramesPerSecond);

        Assert.IsNotEmpty(first);
        CollectionAssert.AreEqual(first, second);
    }
}
