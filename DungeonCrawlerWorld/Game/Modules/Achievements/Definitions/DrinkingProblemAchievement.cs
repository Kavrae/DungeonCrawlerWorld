using Game.Modules.Inventory;
using Game.Modules.Lootboxes;
using Game.Modules.Rarity;
using Game.World;

namespace Game.Modules.Achievements.Definitions;

/// <summary>Achievement for drinking a potion while the cooldown is still active.</summary>
/// <cleanupVersion>1</cleanupVersion>
public sealed class DrinkingProblemAchievement : IAchievementDefinition
{
    private static readonly LootboxReward Reward = new(LootboxTypes.Alchemist.Id, ItemRarity.Bronze,
        new SetItemContents([new ItemContentsEntry(BuiltInItemIds.HealthPotion, 2), new ItemContentsEntry(BuiltInItemIds.CurePoisonPotion, 2)]));

    public Guid Id { get; } = new("3a1f8c2e-9d4b-47a6-8e2f-000000000008");

    public string Name => "Drinking Problem";

    public string RequirementText => "Drank a potion while your potion cooldown was still active.";

    public string Description =>
        "All you had to do was wait a few more seconds. But nooooo you just had to have one. More. Drink. And now you have to suffer for it.";

    public LootboxReward? Lootbox => Reward;

    public string RewardText => "If you want to drink so badly, here, have some more.";

    public void RegisterTrigger(AchievementTriggerContext context) =>
        context.SubscribeUntilUnlocked<PotionCooldownAbusedEvent>(potionCooldownAbusedEvent => potionCooldownAbusedEvent.EntityId == context.PlayerQuery!.PlayerEntityId);
}
