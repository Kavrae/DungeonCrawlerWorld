using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.Events;
using Engine.Modules;
using Game.Blueprints;
using Game.Effects;
using Game.Floors;
using Game.Modules.Achievements.Components;
using Game.Modules.Achievements.Definitions;
using Game.Modules.Achievements.Systems;
using Game.Modules.Class;
using Game.Modules.Lootboxes;
using Game.Notifications;

namespace Game.Modules.Achievements;

/// <summary> Registers the built-in achievement definition into the AchievementCatalog and wires each one's trigger to the EventBus.</summary>
/// <cleanupVersion>1</cleanupVersion>
public sealed class AchievementModule : IGameModule
{
    public static readonly Guid ModuleId = new("d9f6a1c4-8b2e-4f3a-9c1d-000000000010");

    public Guid Id => ModuleId;

    public IReadOnlyList<Guid> Requires { get; } = [LootboxModule.ModuleId, ClassModule.ModuleId, .. EffectServices.RequiredModuleIds];

    private static readonly IReadOnlyList<IAchievementDefinition> Definitions = [
        new AngelInvestorAchievement(),
        new ArchivistAchievement(),
        new BigMusclesAchievement(),
        new DrinkingProblemAchievement(),
        new EarlyAdopterAchievement(),
        new EmptyPocketsAchievement(),
        new InertGasAchievement(),
        new InflictedDamageAchievement(),
        new KilledAMobAchievement(),
        new KillerQueenAchievement(),
        new LonerAchievement(),
        new MinMaxerAchievement(),
        new MostBoringLibrarianAchievement(),
        new OakFellAchievement(),
        new RevengeOfTheNerdsAchievement(),
        new ScammedAchievement(),
        new ShanghaiKidAchievement(),
        new SpellCasterAchievement(),
        new UnarmedCombatAchievement(),
        new UnbreakableAchievement(),
        new ObsessiveCollectorAchievement()
        ];

    /// <summary>Sets the achievement data dependencies and registers all built-in achievements with the achievement catalog</summary>
    public void Configure(GameModuleContext context)
    {
        foreach (var definition in Definitions)
        {
            context.Achievements.Register(definition);
        }
    }

    /// <summary>Registers the multi pools of unlocked achievements and of the loot boxes and classes they owe</summary>
    /// <remarks>
    /// Player-only today. initialCapacity
    /// tracks Definitions.Count directly instead of a guessed constant, so it never goes stale as achievements are added.
    /// </remarks>
    public void RegisterComponents(ComponentRegistration registration)
    {
        var componentManager = registration.ComponentManager;

        componentManager.RegisterMultiPool<AchievementUnlockedComponent>(initialCapacity: Definitions.Count);
        componentManager.RegisterMultiPool<UnclaimedAchievementLootboxComponent>(initialCapacity: Definitions.Count);
        componentManager.RegisterMultiPool<UnclaimedAchievementClassComponent>(initialCapacity: Definitions.Count);
    }

    /// <summary>Wires every achievement's trigger, the polling system the standing-state ones need, and the claim of what each owes.</summary>
    /// <remarks>
    /// Almost every trigger is a plain EventBus subscription. An achievement whose condition is a standing state rather
    /// than an event (see AchievementTriggerContext.SubscribePolled) needs a per-frame check instead, so the triggers
    /// register first and decide whether AchievementPollingSystem exists at all.
    /// </remarks>
    public void RegisterBehavior(BehaviorRegistration<GameModuleContext> registration)
    {
        var context = registration.Context;
        var systemManager = registration.SystemManager;
        var componentManager = registration.ComponentManager;

        List<Func<bool>> polledConditions = [];
        foreach (var definition in Definitions)
        {
            var triggerContext = new AchievementTriggerContext(context.EventBus, context.PlayerQuery, componentManager, context.Actions, context.Items, entityId => Unlock(definition, entityId, context), polledConditions);
            definition.RegisterTrigger(triggerContext);
        }

        if (polledConditions.Count > 0)
        {
            systemManager.Register(new AchievementPollingSystem(polledConditions));
        }

        // An achievement's loot box and class are granted when the player closes its notification, not when it unlocks.
        var achievementRewardClaims = new AchievementRewardClaims(componentManager, context.Lootboxes, context.ClassGrants, context.ClassAdvancement, context.EventBus);
        context.EventBus.Subscribe<AchievementNotificationDismissedEvent>(dismissed =>
            achievementRewardClaims.TryClaim(context.PlayerQuery.PlayerEntityId, dismissed.AchievementId));
        context.EventBus.Subscribe<FloorEnteredEvent>(_ => achievementRewardClaims.GrantClaimedClasses(context.PlayerQuery.PlayerEntityId));
    }

    private static void Unlock(IAchievementDefinition definition, int entityId, GameModuleContext context)
    {
        var componentManager = context.ComponentManager;
        var unlockedAchievements = componentManager.GetMultiPool<AchievementUnlockedComponent>();
        if (AchievementQueries.HasEarned(unlockedAchievements, entityId, definition.Id))
        {
            return;
        }

        unlockedAchievements.Add(entityId, new AchievementUnlockedComponent(definition.Id, DateTime.UtcNow.Ticks));
        definition.ApplyReward(componentManager, entityId);

        if (definition.Lootbox is { } lootbox)
        {
            componentManager.GetMultiPool<UnclaimedAchievementLootboxComponent>().Add(entityId, new UnclaimedAchievementLootboxComponent(definition.Id, lootbox));
        }

        string? classLabel = null;
        if (definition.Class is { } classGuid)
        {
            componentManager.GetMultiPool<UnclaimedAchievementClassComponent>().Add(entityId, new UnclaimedAchievementClassComponent(definition.Id, context.Definitions.Classes.GetId(classGuid)));
            classLabel = context.Definitions.Get(context.Definitions.Classes.GetId(classGuid)).Name;
            if (context.FloorProgress.CurrentFloor < ClassAdvancementRule.FirstClassFloor)
            {
                classLabel += $", from floor {ClassAdvancementRule.FirstClassFloor}";
            }
        }

        context.EventBus.Publish(new NotificationRequestedEvent(
            NotificationCategory.Achievement,
            definition.Description,
            ShowImmediately: false,
            Title: definition.Name,
            Achievement: new AchievementNotificationDetails(definition.Id, definition.RequirementText, definition.Lootbox is { } reward ? context.Lootboxes.DisplayName(reward.Kind) : null, definition.RewardText, classLabel)));
    }
}
