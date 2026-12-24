using Engine.Math;
using Game.Blueprints;
using Game.Blueprints.Races;
using Game.Modules.Actions;
using Game.Modules.Core;
using Game.Modules.Core.Components;
using Game.Modules.Core.Systems;
using Game.Modules.Mana.Components;
using Game.Spawning;
using Game.World;

namespace Tests.GameTests.Modules.Actions;

/// <summary>Grow and Shrink, cast by the player in a real session.</summary>
[TestClass]
public sealed class SizeChangeSpellTests
{
    private const int Ground = (int)MapLayer.Ground;

    /// <summary>Longer than the lock a use sets.</summary>
    private const int FramesPerUse = 40;

    private static readonly Vector3Int PlayerTile = new(8, 12, Ground);
    private static readonly Vector3Int TargetTile = new(14, 12, Ground);
    private static readonly Vector2Byte One = new(1, 1);
    private static readonly Vector2Byte Two = new(2, 2);
    private static readonly Vector2Byte Three = new(3, 3);

    private static PlayerSessionScene Scene(byte playerSide = 1) => new(PlayerTile, playerSide, isLit: true);

    private static void Cast(PlayerSessionScene scene, Guid actionId, Vector3Int target, TargetingMode mode = TargetingMode.Target)
    {
        var views = scene.Session.Views;
        Assert.IsTrue(views.ActionStateView.TryGetEffectiveAction(scene.PlayerEntityId, actionId, out var action));
        scene.Commands.QueueAction(actionId, views.TargetingView.Select(scene.PlayerEntityId, action.Activator, mode, target, scene.Session.SimulationClock.CurrentFrame));
        scene.RunFrames(FramesPerUse);
    }

    private static TransformComponent TransformOf(PlayerSessionScene scene, int entityId) =>
        scene.Session.EcsContext.ComponentManager.GetDirectPool<TransformComponent>().GetReadonly(entityId);

    private static Vector2Byte SizeOf(PlayerSessionScene scene, int entityId) => TransformOf(scene, entityId).Size;

    private static SizeChangeComponent? ChangeOf(PlayerSessionScene scene, int entityId) =>
        scene.Session.EcsContext.ComponentManager.GetPackedPool<SizeChangeComponent>().TryGetReadonly(entityId, out var change) ? change : null;

    /// <summary>A creature that stands still, so a test decides where everything is.</summary>
    private static int Creature(PlayerSessionScene scene, Vector2Byte size, NonBlockingKind kind = NonBlockingKind.None)
    {
        var definitions = scene.Session.Catalogs.Definitions;
        var blueprintId = definitions.Register(new BlueprintDefinition(Guid.NewGuid(), "Still creature")
        {
            Race = new RaceFacet { SimpleMaximumHealth = 10 },
            Size = size,
            NonBlocking = kind == NonBlockingKind.None ? null : kind,
            Appearance = new AppearanceFacet { Name = "Still", Description = "A test race.", Glyph = "s", GlyphColor = Microsoft.Xna.Framework.Color.White, SpriteId = AppearanceFacet.NoSprite },
        });
        return scene.Session.Internals.Factory.Spawn(SpawnRequest.At(blueprintId, TargetTile) with { Layer = MapLayer.Ground });
    }

    private static void RunPastTheEnd(PlayerSessionScene scene, int entityId)
    {
        var endsAt = ChangeOf(scene, entityId)!.Value.ExpiresAtFrame;
        scene.RunFrames((int)(endsAt - scene.Frame) - 1);
        Assert.IsNotNull(ChangeOf(scene, entityId), "It ended early.");
        scene.RunFrames(2);
    }

    [TestMethod]
    public void Grow_OnTheCaster_LastsTenSeconds_AndCostsOneMana()
    {
        var scene = Scene();
        var mana = scene.Session.EcsContext.ComponentManager.GetPackedPool<ManaComponent>();
        var action = TestContent.Action(BuiltInActionIds.Grow);
        Assert.AreEqual(1f, ((Game.Effects.Entries.ManaDrain)action.ActivationEffects[0].Entries[0]).Amount);
        Assert.AreEqual(ActionTimingCategory.Immediate, action.Activator.Timing.Category);
        var manaBefore = mana.GetReadonly(scene.PlayerEntityId).CurrentMana;
        var castAt = scene.Frame;

        Cast(scene, BuiltInActionIds.Grow, PlayerTile);

        Assert.AreEqual(Two, SizeOf(scene, scene.PlayerEntityId));
        Assert.IsLessThan(manaBefore, mana.GetReadonly(scene.PlayerEntityId).CurrentMana);
        var lastsFrames = ChangeOf(scene, scene.PlayerEntityId)!.Value.ExpiresAtFrame - castAt;
        Assert.IsTrue(lastsFrames is >= 600 and < 660, $"Lasts {lastsFrames} frames.");

        RunPastTheEnd(scene, scene.PlayerEntityId);

        Assert.AreEqual(One, SizeOf(scene, scene.PlayerEntityId));
        Assert.IsNull(ChangeOf(scene, scene.PlayerEntityId));
    }

    [TestMethod]
    [DataRow(true, 1, 2)]
    [DataRow(true, 2, 3)]
    [DataRow(true, 3, 3)]
    [DataRow(false, 3, 2)]
    [DataRow(false, 2, 1)]
    public void AnotherCreature_ChangesOneSize_WithinOneToThreeTiles_AndIsPutBack(bool grows, int side, int changedSide)
    {
        var scene = Scene();
        var own = new Vector2Byte((byte)side, (byte)side);
        var creature = Creature(scene, own);

        Cast(scene, grows ? BuiltInActionIds.Grow : BuiltInActionIds.Shrink, TargetTile);

        Assert.AreEqual(new Vector2Byte((byte)changedSide, (byte)changedSide), SizeOf(scene, creature));
        Assert.AreEqual(One, SizeOf(scene, scene.PlayerEntityId));
        Assert.AreEqual(side != changedSide, ChangeOf(scene, creature) is not null);
        if (side != changedSide)
        {
            RunPastTheEnd(scene, creature);
            Assert.AreEqual(own, SizeOf(scene, creature));
        }
    }

    private static NonBlockingKind KindOf(PlayerSessionScene scene, int entityId) =>
        NonBlockingQueries.CombinedKind(scene.World.NonBlockingComponents, entityId);

    [TestMethod]
    public void ASingleTileCreature_ShrinksToTiny_SharingItsTile_AndBlocksAgainAfterwards()
    {
        var scene = Scene();
        var creature = Creature(scene, One);

        Cast(scene, BuiltInActionIds.Shrink, TargetTile);

        Assert.AreEqual(One, SizeOf(scene, creature));
        Assert.AreEqual(NonBlockingKind.Tiny, KindOf(scene, creature));
        Assert.AreEqual(-1, scene.World.GetEntityIdAt(TargetTile));
        Assert.IsTrue(scene.World.GetOccupantEntityIdsAt(TargetTile).Contains(creature));

        RunPastTheEnd(scene, creature);

        Assert.AreEqual(NonBlockingKind.None, KindOf(scene, creature));
        Assert.AreEqual(creature, scene.World.GetEntityIdAt(TargetTile));
        Assert.IsNull(ChangeOf(scene, creature));
    }

    [TestMethod]
    public void ATinyCreature_OnATileSomethingElseBlocks_IsPutOnTheNearestOpenOne()
    {
        var scene = Scene();
        var creature = Creature(scene, One);
        Cast(scene, BuiltInActionIds.Shrink, TargetTile);
        var chest = scene.Chest(TargetTile.X, TargetTile.Y);

        RunPastTheEnd(scene, creature);

        var position = TransformOf(scene, creature).Position;
        Assert.AreEqual(1, System.Math.Abs(position.X - TargetTile.X) + System.Math.Abs(position.Y - TargetTile.Y));
        Assert.AreEqual(creature, scene.World.GetEntityIdAt(position));
        Assert.AreEqual(chest, scene.World.GetEntityIdAt(TargetTile));
        Assert.IsFalse(scene.World.GetOccupantEntityIdsAt(TargetTile).Contains(creature));
    }

    [TestMethod]
    public void Grow_EndsATinyCreaturesShrinking()
    {
        var scene = Scene();
        var creature = Creature(scene, One);
        Cast(scene, BuiltInActionIds.Shrink, TargetTile);

        Cast(scene, BuiltInActionIds.Grow, TargetTile);

        Assert.AreEqual(One, SizeOf(scene, creature));
        Assert.AreEqual(NonBlockingKind.None, KindOf(scene, creature));
        Assert.IsNull(ChangeOf(scene, creature));
    }

    [TestMethod]
    [DataRow(1, 2, true, 2, 3)]
    [DataRow(1, 2, false, 1, 1)]
    [DataRow(2, 3, true, 3, 3)]
    [DataRow(2, 3, false, 1, 2)]
    public void AnOblongCreature_ChangesEachWayAlone_AndIsPutBack(int width, int height, bool grows, int changedWidth, int changedHeight)
    {
        var scene = Scene();
        var own = new Vector2Byte((byte)width, (byte)height);
        var creature = Creature(scene, own);

        Cast(scene, grows ? BuiltInActionIds.Grow : BuiltInActionIds.Shrink, TargetTile);

        Assert.AreEqual(new Vector2Byte((byte)changedWidth, (byte)changedHeight), SizeOf(scene, creature));
        Assert.AreEqual(NonBlockingKind.None, KindOf(scene, creature));

        RunPastTheEnd(scene, creature);

        Assert.AreEqual(own, SizeOf(scene, creature));
    }

    [TestMethod]
    [DataRow(NonBlockingKind.Tiny, NonBlockingKind.None)]
    [DataRow(NonBlockingKind.Tiny | NonBlockingKind.Phasing, NonBlockingKind.Phasing)]
    public void ATinyCreature_GrowsToASingleTile_AndIsTinyAgainAfterwards(NonBlockingKind kind, NonBlockingKind grownKind)
    {
        var scene = Scene();
        var creature = Creature(scene, One, kind);

        Cast(scene, BuiltInActionIds.Grow, TargetTile);

        Assert.AreEqual(One, SizeOf(scene, creature));
        Assert.AreEqual(grownKind, KindOf(scene, creature));
        Assert.AreEqual(grownKind == NonBlockingKind.None ? creature : -1, scene.World.GetEntityIdAt(TargetTile));

        RunPastTheEnd(scene, creature);

        Assert.AreEqual(One, SizeOf(scene, creature));
        Assert.AreEqual(kind, KindOf(scene, creature));
        Assert.AreEqual(-1, scene.World.GetEntityIdAt(TargetTile));
        Assert.IsTrue(scene.World.GetOccupantEntityIdsAt(TargetTile).Contains(creature));
    }

    [TestMethod]
    public void Shrink_EndsATinyCreaturesGrowth()
    {
        var scene = Scene();
        var creature = Creature(scene, One, NonBlockingKind.Tiny);
        Cast(scene, BuiltInActionIds.Grow, TargetTile);

        Cast(scene, BuiltInActionIds.Shrink, TargetTile);

        Assert.AreEqual(NonBlockingKind.Tiny, KindOf(scene, creature));
        Assert.IsNull(ChangeOf(scene, creature));
    }

    [TestMethod]
    [DataRow(TargetingMode.Target)]
    [DataRow(TargetingMode.Ground)]
    public void ACorpse_GrowsAndShrinks_AndIsPutBack_NeverBlocking(TargetingMode mode)
    {
        var scene = Scene();
        var creature = Creature(scene, One);
        scene.Session.EcsContext.EventBus.Publish(new EntityDiedEvent(creature, ActionSource.Admin));
        scene.RunFrames(2);

        Cast(scene, BuiltInActionIds.Grow, TargetTile, mode);
        Assert.AreEqual(Two, SizeOf(scene, creature));
        Assert.IsFalse(scene.World.IsBlocking(creature));

        RunPastTheEnd(scene, creature);
        Assert.AreEqual(One, SizeOf(scene, creature));

        Cast(scene, BuiltInActionIds.Shrink, TransformOf(scene, creature).Position, mode);
        Assert.AreEqual(NonBlockingKind.Tiny, KindOf(scene, creature));

        RunPastTheEnd(scene, creature);
        Assert.AreEqual(NonBlockingKind.None, KindOf(scene, creature));
        Assert.IsFalse(scene.World.IsBlocking(creature));
    }

    [TestMethod]
    public void ACreatureTinyByNature_DoesNotShrink()
    {
        var scene = Scene();
        var creature = Creature(scene, One, NonBlockingKind.Tiny);

        Cast(scene, BuiltInActionIds.Shrink, TargetTile);

        Assert.AreEqual(NonBlockingKind.Tiny, KindOf(scene, creature));
        Assert.IsNull(ChangeOf(scene, creature));
    }

    [TestMethod]
    public void ACreatureKilledWhileTiny_LeavesACorpseThatNeverBlocks()
    {
        var scene = Scene();
        var creature = Creature(scene, One);
        Cast(scene, BuiltInActionIds.Shrink, TargetTile);

        scene.Session.EcsContext.EventBus.Publish(new EntityDiedEvent(creature, ActionSource.Admin));
        scene.RunFrames(2);
        RunPastTheEnd(scene, creature);

        Assert.IsFalse(scene.World.IsBlocking(creature));
        Assert.AreEqual(-1, scene.World.GetEntityIdAt(TargetTile));
        Assert.AreEqual(NonBlockingKind.None, KindOf(scene, creature));
    }

    [TestMethod]
    public void ALargerRaceGainedWhileTiny_IsShrunkToASingleTileInstead()
    {
        var scene = Scene();
        var creature = Creature(scene, One);
        Cast(scene, BuiltInActionIds.Shrink, TargetTile);
        var changes = scene.Session.Internals.Factory.SizeChanges;

        Assert.IsTrue(changes.TrySetOwnSize(creature, Two));

        Assert.AreEqual(One, SizeOf(scene, creature));
        Assert.AreEqual(NonBlockingKind.None, KindOf(scene, creature));

        RunPastTheEnd(scene, creature);

        Assert.AreEqual(Two, SizeOf(scene, creature));
    }

    [TestMethod]
    public void TheSameSpellAgain_OnlyLastsLonger_AndTheOppositeOneEndsIt()
    {
        var scene = Scene();
        var creature = Creature(scene, One);
        Cast(scene, BuiltInActionIds.Grow, TargetTile);
        var firstEnd = ChangeOf(scene, creature)!.Value.ExpiresAtFrame;

        Cast(scene, BuiltInActionIds.Grow, TargetTile);

        Assert.AreEqual(Two, SizeOf(scene, creature));
        Assert.IsGreaterThan(firstEnd, ChangeOf(scene, creature)!.Value.ExpiresAtFrame);

        Cast(scene, BuiltInActionIds.Shrink, TargetTile);

        Assert.AreEqual(One, SizeOf(scene, creature));
        Assert.IsNull(ChangeOf(scene, creature));
    }

    [TestMethod]
    public void AShrunkCreature_WithNoRoomToGrowBack_WaitsUntilThereIs()
    {
        var scene = Scene();
        var creature = Creature(scene, Two);
        Cast(scene, BuiltInActionIds.Shrink, TargetTile);
        var tile = TransformOf(scene, creature).Position;
        var walls = new List<Vector3Int>();
        for (var y = tile.Y - 5; y <= tile.Y + 5; y++)
        {
            for (var x = tile.X - 5; x <= tile.X + 5; x++)
            {
                if ((x, y) != (tile.X, tile.Y))
                {
                    scene.Wall(x, y);
                    walls.Add(new Vector3Int(x, y, Ground));
                }
            }
        }

        RunPastTheEnd(scene, creature);
        Assert.AreEqual(One, SizeOf(scene, creature));
        Assert.IsNotNull(ChangeOf(scene, creature));

        foreach (var wall in walls)
        {
            scene.World.SetStructure(wall, new Game.Terrain.TerrainCell(Game.Terrain.TerrainRegistry.None));
        }

        scene.RunFrames(SizeChangeExpirySystem.RetryFrames + 1);

        Assert.AreEqual(Two, SizeOf(scene, creature));
        Assert.IsNull(ChangeOf(scene, creature));
    }

    [TestMethod]
    public void AChest_DoesNotGrow()
    {
        var scene = Scene();
        var chest = scene.Chest(TargetTile.X, TargetTile.Y);

        Cast(scene, BuiltInActionIds.Grow, TargetTile);

        Assert.AreEqual(One, SizeOf(scene, chest));
        Assert.IsNull(ChangeOf(scene, chest));
    }

    [TestMethod]
    public void AChestThatGainedARace_Grows()
    {
        var scene = Scene();
        var chest = scene.Chest(TargetTile.X, TargetTile.Y);
        scene.Session.Internals.Factory.Apply(chest, scene.Session.Catalogs.Definitions.GetId(Goblin.Id));
        scene.Session.EcsContext.ComponentManager.GetPackedPool<Game.Modules.Movement.Components.MovementComponent>().Remove(chest);

        Cast(scene, BuiltInActionIds.Grow, TargetTile);

        Assert.AreEqual(Two, SizeOf(scene, chest));
    }

    [TestMethod]
    public void ATinyCreature_OnATileSomethingElseBlocks_StaysTiny_WhenTheOnlyOpenTileIsBehindAWall()
    {
        var scene = Scene();
        var creature = Creature(scene, One);
        Cast(scene, BuiltInActionIds.Shrink, TargetTile);
        scene.Chest(TargetTile.X, TargetTile.Y);
        for (var y = TargetTile.Y - 4; y <= TargetTile.Y + 4; y++)
        {
            for (var x = TargetTile.X - 4; x <= TargetTile.X + 4; x++)
            {
                if ((x, y) != (TargetTile.X, TargetTile.Y) && (x, y) != (TargetTile.X + 2, TargetTile.Y))
                {
                    scene.Wall(x, y);
                }
            }
        }

        RunPastTheEnd(scene, creature);

        Assert.AreEqual(TargetTile, TransformOf(scene, creature).Position);
        Assert.AreEqual(NonBlockingKind.Tiny, KindOf(scene, creature));
    }

    [TestMethod]
    public void ARaceGainedWhileShrunk_AveragesTheCreaturesOwnSize_AndTheShrinkingStaysOnTop()
    {
        var scene = Scene();
        var creature = Creature(scene, Three);
        Cast(scene, BuiltInActionIds.Shrink, TargetTile);
        Assert.AreEqual(Two, SizeOf(scene, creature));

        scene.Session.Internals.Factory.Apply(creature, scene.Session.Catalogs.Definitions.GetId(Goblin.Id));

        Assert.AreEqual(One, SizeOf(scene, creature));

        RunPastTheEnd(scene, creature);

        Assert.AreEqual(Two, SizeOf(scene, creature));
    }
}
