using Engine.Tiles;
using Game.Blueprints;
using Game.Modules.Race.Components;

namespace Game.Modules.Actions;

/// <summary>What the DefaultAttack slot can hold, and which action an entity's race puts there.</summary>
public static class DefaultAttacks
{
    /// <summary>Whether action can be a default attack: one that can be aimed at someone other than its user, and isn't a toggle or a dodge.</summary>
    public static bool CanBe(ActionDefinition action)
    {
        var targeting = action.Activator.Targeting;
        return action.Toggle is null
            && !Dodges.IsDodge(action)
            && !(targeting.IsSelfOnly && targeting.Path == TargetPath.Placed);
    }

    /// <summary>The default attack of the race the entity counts as (RaceSlotsComponent.Primary, so a hybrid's first race); false for no race, or one that names none.</summary>
    public static bool TryGetOfRace(BlueprintContext context, out Guid actionId)
    {
        if (context.ComponentManager.GetPackedPool<RaceSlotsComponent>().TryGetReadonly(context.EntityId, out var raceSlots)
            && context.Definitions.Races.TryGet(raceSlots.Primary, out var definition)
            && definition.Race?.DefaultAttack is { } defaultAttack)
        {
            actionId = defaultAttack;
            return true;
        }

        actionId = Guid.Empty;
        return false;
    }
}
