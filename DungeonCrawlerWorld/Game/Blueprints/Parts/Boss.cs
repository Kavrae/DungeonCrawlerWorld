using Engine.ECS.Systems;
using Game.Modules.Health;
using Game.Modules.Lootboxes;
using Game.Modules.Rarity;
using Game.Modules.NpcBehavior;
using Game.Modules.StatModifiers;

namespace Game.Blueprints.Parts;

/// <summary>Makes whatever it is built onto a boss: double its maximum health, "Boss" after its name, twice as aggressive and a quarter as cautious, and a Bronze Boss loot box for the player who kills it.</summary>
/// <remarks>A trait with no race or class of its own, included after the blueprint it strengthens (see GoblinForeman), so the health it doubles is already there.</remarks>
public static class Boss
{
    public static readonly Guid Id = new("d9f6a1c4-8b2e-4f3a-9c1d-000000000115");

    public const string Name = "Boss";

    private const float MaximumHealthBonusMultiplier = 1f;

    public static readonly BlueprintDefinition Definition = new(Id, Name)
    {
        Build = Build,
        Appearance = new() { NameSuffix = Name },
        Lootbox = new LootboxReward(LootboxTypes.Boss.Id, ItemRarity.Bronze),
        BehaviorModifiers = [new(WeightMultiplier: 2f, Tag: NpcDrives.Aggression), new(WeightMultiplier: 0.25f, Tag: NpcDrives.Caution)],
    };

    private static void Build(BlueprintContext context)
    {
        var source = context.PartSource();

        MaximumHealthShift.ApplyModifier(context.ComponentManager, context.Definitions, context.EntityId, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff,
            canModify: true, magnitude: MaximumHealthBonusMultiplier, expiresAtFrame: FrameDeadline.Never, source);
    }
}
