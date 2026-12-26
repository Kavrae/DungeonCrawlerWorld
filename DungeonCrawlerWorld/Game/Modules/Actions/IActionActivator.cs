using Engine.Tags;
using Game.Tags;

namespace Game.Modules.Actions;

/// <summary>
/// Pure trigger mechanism for an ActivatableDefinition (an ActionDefinition or an
/// Game.Modules.Inventory.ItemDefinition) -- when/how it activates, never what it does (see
/// ActivatableDefinition.Effects for that). SpellActivator, DirectAction, and
/// Game.Modules.Actions.Activators.PotionActivator are today's three concrete kinds; a future
/// ScrollActivator/WandActivator slots in the same way, with zero ActivatableDefinition changes.
/// </summary>
public interface IActionActivator
{
    TargetingSpec Targeting { get; }

    ActionTiming Timing { get; }

    /// <summary>Tags every definition using this kind of activator carries, whether or not it declares them.</summary>
    /// <remarks>What makes a classification such as Spell impossible to forget: it follows from the activator rather than being listed by hand.</remarks>
    GameplayTagSet ImpliedTags => GameplayTagSet.Empty;

    /// <summary>Whether a use scales with its user's Intelligence, as a spell does (SpellScalingEffects); false for a wand, which casts at a fixed power.</summary>
    bool ScalesWithIntelligence => ImpliedTags.Has(GameTags.Spell);
}
