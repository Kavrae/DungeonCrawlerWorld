using Engine.ECS.Components;
using Engine.Math;
using Game.Blueprints;
using Game.Blueprints.Races;
using Game.Bootstrap;
using Game.Modules;
using Game.Modules.Achievements;
using Game.Modules.Achievements.Components;
using Game.Modules.Class;
using Game.Modules.Class.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.Lootboxes;
using Game.Modules.Rarity;
using Game.Notifications;
using Game.Spawning;
using Game.World;

namespace Tests.GameTests.Modules.Achievements;

/// <summary>Granting the loot box and the class an achievement owes when its notification is closed (AchievementRewardClaims).</summary>
[TestClass]
public sealed class AchievementRewardClaimsTests
{
    private static readonly Guid AchievementId = Guid.NewGuid();

    private static readonly LootboxReward Box = new(LootboxTypes.Investor.Id, ItemRarity.Bronze);

    /// <summary>A whole build whose player is a crawler, with a class for an achievement to grant and one to choose first.</summary>
    private sealed class Scene
    {
        private readonly GameBuildPassResult _build = BuiltInTestModules.Build(new Map(new Vector3Int(20, 20, 3)), crawlerNumbers: new UniqueNumberAllocator(1, 1, 24));

        public Scene()
        {
            GrantedClass = Context.Definitions.Register(new BlueprintDefinition(Guid.NewGuid(), "Granted") { Class = new ClassFacet() });
            var subclass = new BlueprintDefinition(Guid.NewGuid(), "Subclass") { Class = new ClassFacet() };
            Context.Definitions.Register(subclass);
            FirstClass = Context.Definitions.Register(new BlueprintDefinition(Guid.NewGuid(), "First") { Class = new ClassFacet { IsStartingClass = true, Subclasses = [subclass.Id] } });
            Player = Context.EntityFactory.Spawn(SpawnRequest.At(Context.Definitions.GetId(Goblin.Id), new Vector3Int(5, 5, (int)Game.Modules.Core.Components.MapLayer.Ground)) with { Crawler = true });
            _build.World.PlayerEntityId = Player;
            Claims = new AchievementRewardClaims(Components, Context.Lootboxes, Context.ClassGrants, Context.ClassAdvancement, Context.EventBus);
        }

        public int Player { get; }

        public ushort GrantedClass { get; }

        public ushort FirstClass { get; }

        public AchievementRewardClaims Claims { get; }

        public GameModuleContext Context => _build.Context;

        public ComponentManager Components => Context.ComponentManager;

        public void OweBox() => Components.GetMultiPool<UnclaimedAchievementLootboxComponent>().Add(Player, new UnclaimedAchievementLootboxComponent(AchievementId, Box));

        public void OweClass() => Components.GetMultiPool<UnclaimedAchievementClassComponent>().Add(Player, new UnclaimedAchievementClassComponent(AchievementId, GrantedClass));

        public int OwedClassCount => Components.GetMultiPool<UnclaimedAchievementClassComponent>().CountForEntity(Player);

        public string? Classes() => EntityHeritage.ClassNamesOf(Components, Player, Context.Definitions);

        public int BoxCount()
        {
            var stacks = new List<InventoryItemStackComponent>();
            InventoryQueries.CopyStacksForEntity(Components.GetMultiPool<InventoryItemStackComponent>(), Player, stacks);
            return stacks.Where(static stack => stack.ItemDefinitionId == LootboxCatalog.ItemIdFor(Box.Kind)).Sum(static stack => stack.Quantity);
        }
    }

    [TestMethod]
    public void TryClaim_OwedBox_GrantsItOnce()
    {
        var scene = new Scene();
        scene.OweBox();

        Assert.IsTrue(scene.Claims.TryClaim(scene.Player, AchievementId));
        Assert.IsFalse(scene.Claims.TryClaim(scene.Player, AchievementId));

        Assert.AreEqual(1, scene.BoxCount());
        Assert.AreEqual(0, scene.Components.GetMultiPool<UnclaimedAchievementLootboxComponent>().CountForEntity(scene.Player));
    }

    [TestMethod]
    public void TryClaim_AnotherAchievement_LeavesBothRewardsOwed()
    {
        var scene = new Scene();
        scene.Context.FloorProgress.Enter(2);
        scene.OweBox();
        scene.OweClass();

        Assert.IsFalse(scene.Claims.TryClaim(scene.Player, Guid.NewGuid()));

        Assert.AreEqual(0, scene.BoxCount());
        Assert.IsNull(scene.Classes());
        Assert.AreEqual(1, scene.Components.GetMultiPool<UnclaimedAchievementLootboxComponent>().CountForEntity(scene.Player));
        Assert.AreEqual(1, scene.OwedClassCount);
    }

    [TestMethod]
    public void TryClaim_OwedBoxAndClass_GrantsBothAtOnceFromFloorTwo()
    {
        var scene = new Scene();
        scene.Context.FloorProgress.Enter(2);
        scene.OweBox();
        scene.OweClass();

        Assert.IsTrue(scene.Claims.TryClaim(scene.Player, AchievementId));

        Assert.AreEqual(1, scene.BoxCount());
        Assert.AreEqual("Granted", scene.Classes());
        Assert.AreEqual(0, scene.OwedClassCount);
    }

    [TestMethod]
    public void AClassClaimedOnFloorOne_ArrivesOnFloorTwo()
    {
        var scene = new Scene();
        scene.Context.FloorProgress.Enter(1);
        scene.OweClass();

        Assert.IsTrue(scene.Claims.TryClaim(scene.Player, AchievementId));
        Assert.IsFalse(scene.Claims.TryClaim(scene.Player, AchievementId), "It is claimed already.");
        Assert.IsNull(scene.Classes());

        scene.Context.FloorProgress.Complete();

        Assert.AreEqual("Granted", scene.Classes());
        Assert.AreEqual(0, scene.OwedClassCount);
    }

    [TestMethod]
    public void AClassWhoseNotificationIsStillOpen_DoesNotArriveWithTheFloor()
    {
        var scene = new Scene();
        scene.Context.FloorProgress.Enter(1);
        scene.OweClass();

        scene.Context.FloorProgress.Complete();
        Assert.IsNull(scene.Classes());

        scene.Context.EventBus.Publish(new AchievementNotificationDismissedEvent(AchievementId));
        Assert.AreEqual("Granted", scene.Classes());
    }

    [TestMethod]
    public void AnAchievementsClass_GainedFirst_LeavesTheFirstChoiceAndItsSubclassAlone()
    {
        var scene = new Scene();
        scene.Context.FloorProgress.Enter(1);
        scene.OweClass();
        scene.Claims.TryClaim(scene.Player, AchievementId);
        scene.Context.FloorProgress.Complete();

        Assert.IsTrue(scene.Context.ClassAdvancement.Take(ClassAdvancementRule.FirstClassFloor, scene.FirstClass));
        while (scene.Context.FloorProgress.CurrentFloor < ClassAdvancementRule.SubclassFloor)
        {
            scene.Context.FloorProgress.Complete();
        }

        Assert.AreEqual("Granted, First", scene.Classes());
        var offer = Assert.ContainsSingle(scene.Context.ClassAdvancement.Offers());
        Assert.AreEqual("Subclass", scene.Context.Definitions.Get(Assert.ContainsSingle(offer.ClassIds)).Name);
    }

    [TestMethod]
    public void AClassHeldForGoodAlready_IsNoLongerOwed()
    {
        var scene = new Scene();
        scene.Context.FloorProgress.Enter(2);
        scene.Context.ClassGrants.Grant(scene.Player, scene.GrantedClass, ClassGrantKind.Direct);
        scene.OweClass();

        Assert.IsTrue(scene.Claims.TryClaim(scene.Player, AchievementId));

        Assert.AreEqual("Granted", scene.Classes());
        Assert.AreEqual(0, scene.OwedClassCount);
    }
}
