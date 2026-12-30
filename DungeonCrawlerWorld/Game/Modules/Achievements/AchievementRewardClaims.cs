using Engine.ECS.Components;
using Engine.Events;
using Game.Modules.Achievements.Components;
using Game.Modules.Class;
using Game.Modules.Class.Components;
using Game.Modules.Lootboxes;

namespace Game.Modules.Achievements;

/// <summary>Grants the loot box and the class an unlocked achievement owes, once the player closes its notification.</summary>
/// <remarks>
/// Unlocking records each as owed (UnclaimedAchievementLootboxComponent, UnclaimedAchievementClassComponent) instead of
/// granting it, so what is owed lives in game state rather than in a notification window. Claiming removes the record, so a
/// second claim for the same achievement does nothing. A class claimed before a crawler can have one stays recorded, as
/// claimed, until GrantClaimedClasses.
/// </remarks>
/// <cleanupVersion>1</cleanupVersion>
public sealed class AchievementRewardClaims(ComponentManager componentManager, LootboxCatalog lootboxCatalog, ClassGrants classGrants, ClassAdvancement classAdvancement, EventBus eventBus)
{
    /// <summary>Grants entityId what achievementId owes it, or marks a class it can't have yet as claimed; false when it owes nothing unclaimed.</summary>
    /// <remarks>Between frames only.</remarks>
    public bool TryClaim(int entityId, Guid achievementId)
    {
        var hasClaimedLootbox = TryClaimLootbox(entityId, achievementId);
        return TryClaimClass(entityId, achievementId) || hasClaimedLootbox;
    }

    /// <summary>Grants entityId every class it claimed too early to have, as far as it can have one now.</summary>
    /// <remarks>Between frames only.</remarks>
    public void GrantClaimedClasses(int entityId)
    {
        var owedClasses = new List<UnclaimedAchievementClassComponent>();
        componentManager.GetMultiPool<UnclaimedAchievementClassComponent>().CopyAll(entityId, owedClasses);
        foreach (var owed in owedClasses)
        {
            if (owed.IsClaimed)
            {
                GrantUnlessTooEarly(entityId, owed);
            }
        }
    }

    private bool TryClaimLootbox(int entityId, Guid achievementId)
    {
        var unclaimedLootboxes = componentManager.GetMultiPool<UnclaimedAchievementLootboxComponent>();
        if (!unclaimedLootboxes.TryGetFirst(entityId, new LootboxMatcher(achievementId), out var unclaimedLootbox))
        {
            return false;
        }

        unclaimedLootboxes.RemoveFirst(entityId, new LootboxMatcher(achievementId));
        LootboxActions.Grant(componentManager, lootboxCatalog, eventBus, entityId, unclaimedLootbox.Reward);
        return true;
    }

    private bool TryClaimClass(int entityId, Guid achievementId)
    {
        var unclaimedClasses = componentManager.GetMultiPool<UnclaimedAchievementClassComponent>();
        if (!unclaimedClasses.TryGetFirst(entityId, new ClassMatcher(achievementId), out var unclaimedClass) || unclaimedClass.IsClaimed)
        {
            return false;
        }

        using (var write = unclaimedClasses.TryWriteFirst(entityId, new ClassMatcher(achievementId)))
        {
            write.Value = unclaimedClass with { IsClaimed = true };
        }

        GrantUnlessTooEarly(entityId, unclaimedClass);
        return true;
    }

    /// <summary>Grants the class for good, with any class that makes automatic, and forgets it is owed, also when entityId holds it for good already; leaves it owed when no crawler can have a class yet.</summary>
    private void GrantUnlessTooEarly(int entityId, UnclaimedAchievementClassComponent owed)
    {
        if (classGrants.RefusalOf(entityId, owed.ClassId) == ClassGrantRefusal.BeforeFirstClassFloor)
        {
            return;
        }

        componentManager.GetMultiPool<UnclaimedAchievementClassComponent>().RemoveFirst(entityId, new ClassMatcher(owed.AchievementId));
        classGrants.Grant(entityId, owed.ClassId, ClassGrantKind.Achievement);
        classAdvancement.GrantAutomatic();
    }

    private readonly struct LootboxMatcher(Guid achievementId) : IComponentMatcher<UnclaimedAchievementLootboxComponent>
    {
        public bool Matches(in UnclaimedAchievementLootboxComponent unclaimed) => unclaimed.AchievementId == achievementId;
    }

    private readonly struct ClassMatcher(Guid achievementId) : IComponentMatcher<UnclaimedAchievementClassComponent>
    {
        public bool Matches(in UnclaimedAchievementClassComponent unclaimed) => unclaimed.AchievementId == achievementId;
    }
}
