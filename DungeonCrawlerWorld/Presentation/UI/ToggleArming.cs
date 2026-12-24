using Game.Effects;
using Game.Modules.Actions;

namespace Presentation.UI;

/// <summary>Whether using a toggle arms it first: turning one on in Ground mode does, since that puts something on the player's tile (an item is put down, an action's aura anchored there), so it never happens on a single careless press.</summary>
/// <remarks>A toggle action that puts nothing on a tile (PlacesOnTile: a sense) has nothing to aim, and never arms. Turning one on in Target mode, and turning any off, happens at once. One rule for the hotbar, the inventory and their menus' words (ActivationMenuLabels).</remarks>
public static class ToggleArming
{
    public static bool ArmsFirst(bool isToggledOn, TargetingMode mode) => !isToggledOn && mode == TargetingMode.Ground;

    /// <summary>ArmsFirst for a toggle action, which is only armed when it places something.</summary>
    public static bool ArmsFirst(ActionDefinition action, bool isToggledOn, TargetingMode mode) => ArmsFirst(isToggledOn, mode) && PlacesOnTile(action);

    /// <summary>Whether action holds an effect that lands on a tile rather than on its holder (an aura).</summary>
    public static bool PlacesOnTile(ActionDefinition action)
    {
        foreach (var effect in action.Effects)
        {
            foreach (var entry in effect.Entries)
            {
                if (entry.Placement != EffectPlacement.OnEachTarget)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
