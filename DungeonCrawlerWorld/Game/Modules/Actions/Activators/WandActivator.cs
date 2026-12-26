using Engine.Tags;
using Game.Tags;

namespace Game.Modules.Actions.Activators;

/// <summary>Item-triggered activator for a wand: it casts its spell for one of its charges, at the wand's own timing and a fixed power.</summary>
/// <remarks>
/// The wand's targeting is its spell's, and its item's effects are the spell's (ItemDefinition takes them from here). Its
/// timing and cooldown are its own, and the spell's activation effects are left out: a wand costs a charge. Firing one is
/// casting its spell, so the tags it implies are a wand's plus the spell's -- all but the ability scores the spell scales
/// with, since a wand is as strong in anyone's hands (ScalesWithIntelligence is false for the same reason).
/// Each physical wand carries its own remaining Charges (InventoryActions.MoveOneUnit). MaxCharges is fixed at grant time
/// from the recipient's Intelligence (WandGrantEffects) and never worked out again.
/// </remarks>
/// <param name="SpellId">The spell the wand names, as its record holds it: the Guid written back, whatever it resolves to.</param>
/// <param name="Spell">The spell SpellId resolves to this session -- itself, or the end of its replacements.</param>
/// <param name="Timing">The timing specification for the wand.</param>
/// <param name="Charges">Uses remaining on this specific wand.</param>
/// <param name="MaxCharges">The charge count this wand started with when granted.</param>
public sealed record WandActivator(Guid SpellId, ActionDefinition Spell, ActionTiming Timing, ushort Charges, ushort MaxCharges) : ISpellHoldingActivator
{
    private static readonly GameplayTagSet WandTags = [GameTags.ItemWand, GameTags.Spell, GameTags.Magic];

    public TargetingSpec Targeting { get; } = Spell.Activator.Targeting;

    public GameplayTagSet ImpliedTags { get; } = WandTags.Union(Spell.Tags.WithoutDescendantsOf(GameTags.StatsAbilityScore));

    public bool ScalesWithIntelligence => false;
}
