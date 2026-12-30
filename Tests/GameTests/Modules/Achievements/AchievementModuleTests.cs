using Engine.ECS.Context;
using Engine.Events;
using Engine.Math;
using Game.Modules.Achievements;
using Game.Modules.Achievements.Components;
using Game.Modules.Achievements.Definitions;
using Game.Modules.Crawler.Components;
using Game.Modules.Lootboxes;
using Game.Modules.Rarity;
using Game.Notifications;
using Game.World;

namespace Tests.GameTests.Modules.Achievements;

/// <summary>
/// Exercises the built-in achievements end-to-end through the real AchievementModule (Configure
/// then RegisterBehavior, mirroring GameBootstrapper.Build's own ordering -- see
/// GameModuleIntegrationTests for the same pattern with other real modules) rather than
/// against AchievementModule's internals directly. The Loner/UnarmedCombat tests below assign
/// World.PlayerEntityId *before* publishing EnteredDungeonEvent, matching GameLoop's real ordering
/// (EnteredDungeonEvent is published only after _playerSpawned flips true, which happens after
/// World.PlayerEntityId is assigned).
/// </summary>
[TestClass]
public sealed class AchievementModuleTests
{
    private static (EcsContext EcsContext, EventBus EventBus, Game.World.World World) Build()
    {
        var build = BuiltInTestModules.Build(new Map(new Vector3Int(5, 5, 1)));

        return (build.EcsContext, build.Context.EventBus, build.World);
    }

    private static readonly Guid EarlyAdopterAchievementId = new EarlyAdopterAchievement().Id;

    private static readonly Guid EmptyPocketsAchievementId = new EmptyPocketsAchievement().Id;

    private static readonly Guid LonerAchievementId = new LonerAchievement().Id;

    private static readonly Guid InflictedDamageAchievementId = new InflictedDamageAchievement().Id;

    private static readonly Guid UnarmedCombatAchievementId = new UnarmedCombatAchievement().Id;

    private static readonly Guid AngelInvestorAchievementId = new AngelInvestorAchievement().Id;
    private static readonly Guid ScammedAchievementId = new ScammedAchievement().Id;

    [TestMethod]
    public void EnteredDungeon_UnlocksLonerAndPublishesMinimizedNotification()
    {
        var (ecsContext, eventBus, world) = Build();
        var playerEntityId = ecsContext.EntityManager.CreateEntity();
        world.PlayerEntityId = playerEntityId;
        NotificationRequestedEvent? published = null;
        eventBus.Subscribe<NotificationRequestedEvent>(requested =>
        {
            if (requested.Title == "Loner")
            {
                published = requested;
            }
        });

        eventBus.Publish(new EnteredDungeonEvent());
        eventBus.DispatchBuffered<NotificationRequestedEvent>(); // NotificationRequestedEvent is buffered -- see NotificationCenter.Update's own doc comment.

        Assert.IsTrue(AchievementQueries.HasEarned(
            ecsContext.ComponentManager.GetMultiPool<AchievementUnlockedComponent>(),
            playerEntityId,
            LonerAchievementId));

        Assert.IsNotNull(published);
        Assert.AreEqual(NotificationCategory.Achievement, published!.Category);
        Assert.AreEqual("Loner", published.Title);
        Assert.IsFalse(published.ShowImmediately);
        Assert.IsNotNull(published.Achievement);
        Assert.IsNull(published.Achievement!.LootboxLabel);
    }

    [TestMethod]
    public void EnteredDungeon_PublishedTwice_OnlyUnlocksAndNotifiesOnce()
    {
        var (ecsContext, eventBus, world) = Build();
        var playerEntityId = ecsContext.EntityManager.CreateEntity();
        world.PlayerEntityId = playerEntityId;
        var lonerNotificationCount = 0;
        eventBus.Subscribe<NotificationRequestedEvent>(requested =>
        {
            if (requested.Title == "Loner")
            {
                lonerNotificationCount++;
            }
        });

        eventBus.Publish(new EnteredDungeonEvent());
        eventBus.Publish(new EnteredDungeonEvent());
        eventBus.DispatchBuffered<NotificationRequestedEvent>();

        Assert.AreEqual(1, lonerNotificationCount);

        var unlockedAchievements = ecsContext.ComponentManager.GetMultiPool<AchievementUnlockedComponent>();
        var earnedCount = 0;
        for (var denseIndex = unlockedAchievements.GetFirstDenseIndex(playerEntityId); denseIndex != -1; denseIndex = unlockedAchievements.GetNextDenseIndex(denseIndex))
        {
            earnedCount++;
        }

        Assert.AreEqual(3, earnedCount, "Loner, Unarmed Combat, and Empty Pockets all unlock unconditionally on EnteredDungeonEvent (Early Adopter needs a CrawlerComponent this test's player doesn't have).");
    }

    [TestMethod]
    public void EntityMoved_DoesNotUnlockLoner()
    {
        var (ecsContext, eventBus, world) = Build();
        var playerEntityId = ecsContext.EntityManager.CreateEntity();
        world.PlayerEntityId = playerEntityId;

        eventBus.Publish(new EntityMovedEvent(playerEntityId, new Vector3Int(1, 1, 0), new Vector3Int(1, 1, 0), new Vector2Byte(1, 1)));

        Assert.IsFalse(AchievementQueries.HasEarned(
            ecsContext.ComponentManager.GetMultiPool<AchievementUnlockedComponent>(),
            playerEntityId,
            LonerAchievementId));
    }

    [TestMethod]
    public void EnteredDungeon_UnlocksUnarmedCombatAndPublishesLootboxNotification()
    {
        var (ecsContext, eventBus, world) = Build();
        var playerEntityId = ecsContext.EntityManager.CreateEntity();
        world.PlayerEntityId = playerEntityId;
        NotificationRequestedEvent? published = null;
        eventBus.Subscribe<NotificationRequestedEvent>(requested =>
        {
            if (requested.Title == "Unarmed Combat")
            {
                published = requested;
            }
        });

        eventBus.Publish(new EnteredDungeonEvent());
        eventBus.DispatchBuffered<NotificationRequestedEvent>(); // NotificationRequestedEvent is buffered -- see NotificationCenter.Update's own doc comment.

        Assert.IsTrue(AchievementQueries.HasEarned(
            ecsContext.ComponentManager.GetMultiPool<AchievementUnlockedComponent>(),
            playerEntityId,
            UnarmedCombatAchievementId));

        Assert.IsNotNull(published);
        Assert.AreEqual(NotificationCategory.Achievement, published!.Category);
        Assert.IsNotNull(published.Achievement);
        Assert.AreEqual("Bronze Weapon Box", published.Achievement!.LootboxLabel);
    }

    [TestMethod]
    public void EntityMoved_DoesNotUnlockUnarmedCombat()
    {
        var (ecsContext, eventBus, world) = Build();
        var playerEntityId = ecsContext.EntityManager.CreateEntity();
        world.PlayerEntityId = playerEntityId;

        eventBus.Publish(new EntityMovedEvent(playerEntityId, new Vector3Int(1, 1, 0), new Vector3Int(1, 1, 0), new Vector2Byte(1, 1)));

        Assert.IsFalse(AchievementQueries.HasEarned(
            ecsContext.ComponentManager.GetMultiPool<AchievementUnlockedComponent>(),
            playerEntityId,
            UnarmedCombatAchievementId));
    }

    [TestMethod]
    public void EnteredDungeon_UnlocksEmptyPocketsAndPublishesLootboxNotification()
    {
        var (ecsContext, eventBus, world) = Build();
        var playerEntityId = ecsContext.EntityManager.CreateEntity();
        world.PlayerEntityId = playerEntityId;
        NotificationRequestedEvent? published = null;
        eventBus.Subscribe<NotificationRequestedEvent>(requested =>
        {
            if (requested.Title == "Empty Pockets")
            {
                published = requested;
            }
        });

        eventBus.Publish(new EnteredDungeonEvent());
        eventBus.DispatchBuffered<NotificationRequestedEvent>(); // NotificationRequestedEvent is buffered -- see NotificationCenter.Update's own doc comment.

        Assert.IsTrue(AchievementQueries.HasEarned(
            ecsContext.ComponentManager.GetMultiPool<AchievementUnlockedComponent>(),
            playerEntityId,
            EmptyPocketsAchievementId));

        Assert.IsNotNull(published);
        Assert.AreEqual(NotificationCategory.Achievement, published!.Category);
        Assert.IsNotNull(published.Achievement);
        Assert.AreEqual("Bronze Adventurer Box", published.Achievement!.LootboxLabel);
    }

    [TestMethod]
    public void EntityMoved_DoesNotUnlockEmptyPockets()
    {
        var (ecsContext, eventBus, world) = Build();
        var playerEntityId = ecsContext.EntityManager.CreateEntity();
        world.PlayerEntityId = playerEntityId;

        eventBus.Publish(new EntityMovedEvent(playerEntityId, new Vector3Int(1, 1, 0), new Vector3Int(1, 1, 0), new Vector2Byte(1, 1)));

        Assert.IsFalse(AchievementQueries.HasEarned(
            ecsContext.ComponentManager.GetMultiPool<AchievementUnlockedComponent>(),
            playerEntityId,
            EmptyPocketsAchievementId));
    }

    [TestMethod]
    public void EnteredDungeon_WithQualifyingCrawlerNumber_UnlocksEarlyAdopterAndPublishesLootboxNotification()
    {
        var (ecsContext, eventBus, world) = Build();
        var playerEntityId = ecsContext.EntityManager.CreateEntity();
        world.PlayerEntityId = playerEntityId;
        ecsContext.ComponentManager.GetPackedPool<CrawlerComponent>().Add(playerEntityId, new CrawlerComponent(5000));
        NotificationRequestedEvent? published = null;
        eventBus.Subscribe<NotificationRequestedEvent>(requested =>
        {
            if (requested.Title == "Early Adopter")
            {
                published = requested;
            }
        });

        eventBus.Publish(new EnteredDungeonEvent());
        eventBus.DispatchBuffered<NotificationRequestedEvent>();

        Assert.IsTrue(AchievementQueries.HasEarned(
            ecsContext.ComponentManager.GetMultiPool<AchievementUnlockedComponent>(),
            playerEntityId,
            EarlyAdopterAchievementId));

        Assert.IsNotNull(published);
        Assert.AreEqual(NotificationCategory.Achievement, published!.Category);
        Assert.IsNotNull(published.Achievement);
        Assert.AreEqual("Silver Adventurer Box", published.Achievement!.LootboxLabel);
    }

    [TestMethod]
    public void EnteredDungeon_WithNonQualifyingCrawlerNumber_DoesNotUnlockEarlyAdopter()
    {
        var (ecsContext, eventBus, world) = Build();
        var playerEntityId = ecsContext.EntityManager.CreateEntity();
        world.PlayerEntityId = playerEntityId;
        ecsContext.ComponentManager.GetPackedPool<CrawlerComponent>().Add(playerEntityId, new CrawlerComponent(5001));

        eventBus.Publish(new EnteredDungeonEvent());

        Assert.IsFalse(AchievementQueries.HasEarned(
            ecsContext.ComponentManager.GetMultiPool<AchievementUnlockedComponent>(),
            playerEntityId,
            EarlyAdopterAchievementId));
    }

    [TestMethod]
    public void GaveGoldToShop_UnlocksAngelInvestorAndPublishesNotification()
    {
        var (ecsContext, eventBus, world) = Build();
        var playerEntityId = ecsContext.EntityManager.CreateEntity();
        var shopEntityId = ecsContext.EntityManager.CreateEntity();
        world.PlayerEntityId = playerEntityId;
        NotificationRequestedEvent? published = null;
        eventBus.Subscribe<NotificationRequestedEvent>(requested => published = requested);

        eventBus.Publish(new Game.Modules.Shops.ShopDealCompletedEvent(playerEntityId, shopEntityId, PlayerOfferValue: 50, ShopOfferValue: 0, PlayerOfferGold: 50, ShopOfferIsEmpty: true));
        eventBus.DispatchBuffered<NotificationRequestedEvent>();

        Assert.IsTrue(AchievementQueries.HasEarned(
            ecsContext.ComponentManager.GetMultiPool<AchievementUnlockedComponent>(),
            playerEntityId,
            AngelInvestorAchievementId));

        Assert.IsNotNull(published);
        Assert.AreEqual(NotificationCategory.Achievement, published!.Category);
        Assert.AreEqual("Angel Investor", published.Title);
        Assert.IsFalse(AchievementQueries.HasEarned(
            ecsContext.ComponentManager.GetMultiPool<AchievementUnlockedComponent>(),
            playerEntityId,
            ScammedAchievementId));
    }

    [TestMethod]
    public void DealGivingBackLessThanThePlayerGave_UnlocksScammedButNotAngelInvestor()
    {
        var (ecsContext, eventBus, world) = Build();
        var playerEntityId = ecsContext.EntityManager.CreateEntity();
        world.PlayerEntityId = playerEntityId;
        var unlockedAchievements = ecsContext.ComponentManager.GetMultiPool<AchievementUnlockedComponent>();

        eventBus.Publish(new Game.Modules.Shops.ShopDealCompletedEvent(playerEntityId, ecsContext.EntityManager.CreateEntity(), PlayerOfferValue: 50, ShopOfferValue: 20, PlayerOfferGold: 50, ShopOfferIsEmpty: false));

        Assert.IsTrue(AchievementQueries.HasEarned(unlockedAchievements, playerEntityId, ScammedAchievementId));
        Assert.IsFalse(AchievementQueries.HasEarned(unlockedAchievements, playerEntityId, AngelInvestorAchievementId));
    }

    [TestMethod]
    public void FairDealsFirst_StillUnlockScammedAndAngelInvestorLater()
    {
        var (ecsContext, eventBus, world) = Build();
        var playerEntityId = ecsContext.EntityManager.CreateEntity();
        var shopEntityId = ecsContext.EntityManager.CreateEntity();
        world.PlayerEntityId = playerEntityId;
        var unlockedAchievements = ecsContext.ComponentManager.GetMultiPool<AchievementUnlockedComponent>();

        eventBus.Publish(new Game.Modules.Shops.ShopDealCompletedEvent(playerEntityId, shopEntityId, PlayerOfferValue: 20, ShopOfferValue: 20, PlayerOfferGold: 20, ShopOfferIsEmpty: false));
        eventBus.Publish(new Game.Modules.Shops.ShopDealCompletedEvent(playerEntityId, shopEntityId, PlayerOfferValue: 30, ShopOfferValue: 0, PlayerOfferGold: 0, ShopOfferIsEmpty: true));

        Assert.IsFalse(AchievementQueries.HasEarned(unlockedAchievements, playerEntityId, ScammedAchievementId));
        Assert.IsFalse(AchievementQueries.HasEarned(unlockedAchievements, playerEntityId, AngelInvestorAchievementId), "Items given for nothing are no Gold.");

        eventBus.Publish(new Game.Modules.Shops.ShopDealCompletedEvent(playerEntityId, shopEntityId, PlayerOfferValue: 30, ShopOfferValue: 10, PlayerOfferGold: 0, ShopOfferIsEmpty: false));
        eventBus.Publish(new Game.Modules.Shops.ShopDealCompletedEvent(playerEntityId, shopEntityId, PlayerOfferValue: 5, ShopOfferValue: 0, PlayerOfferGold: 5, ShopOfferIsEmpty: true));

        Assert.IsTrue(AchievementQueries.HasEarned(unlockedAchievements, playerEntityId, ScammedAchievementId));
        Assert.IsTrue(AchievementQueries.HasEarned(unlockedAchievements, playerEntityId, AngelInvestorAchievementId));
    }

    [TestMethod]
    public void EnteredDungeon_WithoutCrawlerComponent_DoesNotUnlockEarlyAdopter()
    {
        var (ecsContext, eventBus, world) = Build();
        var playerEntityId = ecsContext.EntityManager.CreateEntity();
        world.PlayerEntityId = playerEntityId;

        eventBus.Publish(new EnteredDungeonEvent());

        Assert.IsFalse(AchievementQueries.HasEarned(
            ecsContext.ComponentManager.GetMultiPool<AchievementUnlockedComponent>(),
            playerEntityId,
            EarlyAdopterAchievementId));
    }

    [TestMethod]
    public void PlayerDamagesNpc_UnlocksInflictedDamageAndPublishesNotification()
    {
        var (ecsContext, eventBus, world) = Build();
        var playerEntityId = ecsContext.EntityManager.CreateEntity();
        var npcEntityId = ecsContext.EntityManager.CreateEntity();
        world.PlayerEntityId = playerEntityId;
        NotificationRequestedEvent? published = null;
        eventBus.Subscribe<NotificationRequestedEvent>(requested => published = requested);

        eventBus.Publish(new EntityDamagedEvent(npcEntityId, 5, TestSources.Entity(playerEntityId), 15, 20, "Default Attack"));
        eventBus.DispatchBuffered<NotificationRequestedEvent>();

        Assert.IsTrue(AchievementQueries.HasEarned(
            ecsContext.ComponentManager.GetMultiPool<AchievementUnlockedComponent>(),
            playerEntityId,
            InflictedDamageAchievementId));

        Assert.IsNotNull(published);
        Assert.AreEqual(NotificationCategory.Achievement, published!.Category);
        Assert.AreEqual("You've Inflicted Damage on a Mob", published.Title);
    }

    [TestMethod]
    public void NpcDamagesPlayer_DoesNotUnlockInflictedDamage()
    {
        var (ecsContext, eventBus, world) = Build();
        var playerEntityId = ecsContext.EntityManager.CreateEntity();
        var npcEntityId = ecsContext.EntityManager.CreateEntity();
        world.PlayerEntityId = playerEntityId;

        eventBus.Publish(new EntityDamagedEvent(playerEntityId, 5, TestSources.Entity(npcEntityId), 15, 20, "Contact"));

        Assert.IsFalse(AchievementQueries.HasEarned(
            ecsContext.ComponentManager.GetMultiPool<AchievementUnlockedComponent>(),
            playerEntityId,
            InflictedDamageAchievementId));
    }

    [TestMethod]
    public void EnteredDungeon_OwesTheBoxOfEveryUnlockedAchievementThatHasOne()
    {
        var (ecsContext, eventBus, world) = Build();
        var playerEntityId = ecsContext.EntityManager.CreateEntity();
        world.PlayerEntityId = playerEntityId;

        eventBus.Publish(new EnteredDungeonEvent());

        var unclaimedLootboxes = new List<UnclaimedAchievementLootboxComponent>();
        var pool = ecsContext.ComponentManager.GetMultiPool<UnclaimedAchievementLootboxComponent>();
        for (var denseIndex = pool.GetFirstDenseIndex(playerEntityId); denseIndex != -1; denseIndex = pool.GetNextDenseIndex(denseIndex))
        {
            unclaimedLootboxes.Add(pool.GetReadonlyByDenseIndex(denseIndex));
        }

        Assert.HasCount(2, unclaimedLootboxes);
        Assert.AreEqual(new LootboxReward(LootboxTypes.Weapon.Id, ItemRarity.Bronze), unclaimedLootboxes.Single(owed => owed.AchievementId == UnarmedCombatAchievementId).Reward);
        Assert.AreEqual(new LootboxReward(LootboxTypes.Adventurer.Id, ItemRarity.Bronze), unclaimedLootboxes.Single(owed => owed.AchievementId == EmptyPocketsAchievementId).Reward);
    }

    [TestMethod]
    public void UnlockNotification_CarriesTheAchievementId()
    {
        var (ecsContext, eventBus, world) = Build();
        world.PlayerEntityId = ecsContext.EntityManager.CreateEntity();
        NotificationRequestedEvent? published = null;
        eventBus.Subscribe<NotificationRequestedEvent>(requested => published = requested);

        eventBus.Publish(new Game.Modules.Shops.ShopDealCompletedEvent(world.PlayerEntityId, ecsContext.EntityManager.CreateEntity(), PlayerOfferValue: 50, ShopOfferValue: 0, PlayerOfferGold: 50, ShopOfferIsEmpty: true));
        eventBus.DispatchBuffered<NotificationRequestedEvent>();

        Assert.AreEqual(AngelInvestorAchievementId, published!.Achievement!.AchievementId);
        Assert.AreEqual("Bronze Investor Box", published.Achievement.LootboxLabel);
    }

    [TestMethod]
    [DataRow(1, true)]
    [DataRow(2, false)]
    public void AnAchievementWithAClass_OwesIt_AndNamesItInTheNotification(int floor, bool isTooEarly)
    {
        var build = BuiltInTestModules.Build(new Map(new Vector3Int(5, 5, 1)));
        var playerEntityId = build.EcsContext.EntityManager.CreateEntity();
        build.World.PlayerEntityId = playerEntityId;
        build.Context.FloorProgress.Enter(floor);
        NotificationRequestedEvent? published = null;
        build.Context.EventBus.Subscribe<NotificationRequestedEvent>(requested => published = requested);
        var achievement = new OakFellAchievement();
        var classId = build.Context.Definitions.Classes.GetId(((IAchievementDefinition)achievement).Class!.Value);

        build.Context.EventBus.Publish(new ActionHotkeyBoundEvent(playerEntityId, Game.Modules.Actions.HotkeySlot.Slot1, Guid.NewGuid()));
        build.Context.EventBus.DispatchBuffered<NotificationRequestedEvent>();

        var owed = new List<UnclaimedAchievementClassComponent>();
        build.EcsContext.ComponentManager.GetMultiPool<UnclaimedAchievementClassComponent>().CopyAll(playerEntityId, owed);
        Assert.AreEqual(new UnclaimedAchievementClassComponent(achievement.Id, classId), Assert.ContainsSingle(owed));
        var className = build.Context.Definitions.Get(classId).Name;
        Assert.AreEqual(isTooEarly ? $"{className}, from floor 2" : className, published!.Achievement!.ClassLabel);
    }

    [TestMethod]
    public void EveryAchievementsClass_IsARegisteredClass()
    {
        var context = BuiltInTestModules.Build(new Map(new Vector3Int(5, 5, 1))).Context;

        foreach (var definition in context.Achievements.Definitions)
        {
            Assert.IsTrue(definition.Class is not { } classId || context.Definitions.Classes.TryGetId(classId, out _), definition.Name);
        }
    }

    private static int PlayerLootboxCount(EcsContext ecsContext, int playerEntityId) =>
        ecsContext.ComponentManager.GetMultiPool<Game.Modules.Inventory.Components.InventoryItemStackComponent>().CountForEntity(playerEntityId);

    private static (EcsContext EcsContext, EventBus EventBus, int PlayerEntityId) BuildWithAngelInvestorOwed()
    {
        var build = BuiltInTestModules.Build(new Map(new Vector3Int(5, 5, 1)));
        var playerEntityId = build.EcsContext.EntityManager.CreateEntity();
        build.World.PlayerEntityId = playerEntityId;
        build.Context.EventBus.Publish(new Game.Modules.Shops.ShopDealCompletedEvent(playerEntityId, build.EcsContext.EntityManager.CreateEntity(), PlayerOfferValue: 50, ShopOfferValue: 0, PlayerOfferGold: 50, ShopOfferIsEmpty: true));

        return (build.EcsContext, build.Context.EventBus, playerEntityId);
    }

    [TestMethod]
    public void AchievementNotificationDismissed_GrantsTheOwedBoxToThePlayer()
    {
        var (ecsContext, eventBus, playerEntityId) = BuildWithAngelInvestorOwed();
        Assert.AreEqual(0, PlayerLootboxCount(ecsContext, playerEntityId));

        eventBus.Publish(new AchievementNotificationDismissedEvent(AngelInvestorAchievementId));

        Assert.AreEqual(1, PlayerLootboxCount(ecsContext, playerEntityId));
        Assert.AreEqual(0, ecsContext.ComponentManager.GetMultiPool<UnclaimedAchievementLootboxComponent>().CountForEntity(playerEntityId));
    }

    [TestMethod]
    public void AchievementNotificationDismissed_Twice_GrantsTheBoxOnce()
    {
        var (ecsContext, eventBus, playerEntityId) = BuildWithAngelInvestorOwed();

        eventBus.Publish(new AchievementNotificationDismissedEvent(AngelInvestorAchievementId));
        eventBus.Publish(new AchievementNotificationDismissedEvent(AngelInvestorAchievementId));

        Assert.AreEqual(1, PlayerLootboxCount(ecsContext, playerEntityId));
    }
}
