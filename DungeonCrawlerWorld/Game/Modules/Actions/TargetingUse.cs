using Engine.Tags;
using Game.Modules.Actions.Activators;
using Game.Modules.Inventory;
using Game.Tags;

namespace Game.Modules.Actions;

/// <summary>What the targeting rules need to know of the action or item a TargetingSpec belongs to.</summary>
/// <param name="IsMelee">Tagged Delivery.Melee.</param>
/// <param name="IsTaggedSelf">Tagged Targeting.Self.</param>
public readonly record struct TargetingUse(bool IsPotion, bool IsToggleAction, bool IsMelee, bool IsTaggedSelf)
{
    public static TargetingUse Of(ActionDefinition action) => Tagged(action.Tags) with { IsToggleAction = action.Toggle is not null };

    public static TargetingUse Of(ItemDefinition item) => Tagged(item.Tags) with { IsPotion = item.Activator is PotionActivator };

    public static TargetingUse Tagged(GameplayTagSet tags) => new(IsPotion: false, IsToggleAction: false, tags.Has(GameTags.DeliveryMelee), tags.Has(GameTags.TargetingSelf));
}
