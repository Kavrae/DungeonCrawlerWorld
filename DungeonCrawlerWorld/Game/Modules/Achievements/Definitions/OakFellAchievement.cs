using Game.Blueprints.Classes;
using Game.Modules.Lootboxes;
using Game.World;

namespace Game.Modules.Achievements.Definitions;

/// <summary>Grants the Oak Fell class, in addition to whatever classes the player chooses.</summary>
/// <remarks>TEMPORARY trigger: binding an action to a hotkey, which is quick to do on floor 1, until the real one is designed.</remarks>
public sealed class OakFellAchievement : IAchievementDefinition
{
    public Guid Id { get; } = new("3a1f8c2e-9d4b-47a6-8e2f-000000000024");

    public string Name => "Oak Fell";

    public string RequirementText => "Bound an action to a hotkey.";

    public string Description => "One key, one action, no thinking. The forest will remember this. So will your thumbs.";

    public LootboxReward? Lootbox => null;

    public Guid? Class => OakFell.Id;

    public string RewardText => "";

    public void RegisterTrigger(AchievementTriggerContext context) =>
        context.SubscribeUntilUnlocked<ActionHotkeyBoundEvent>(bound => bound.EntityId == context.PlayerQuery.PlayerEntityId);
}
