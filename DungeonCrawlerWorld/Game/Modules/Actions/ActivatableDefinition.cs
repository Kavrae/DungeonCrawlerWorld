using Engine.ECS.Properties;
using Engine.Tags;
using Game.Effects;
using Microsoft.Xna.Framework;

namespace Game.Modules.Actions;

/// <summary>
/// Shared, catalog-level content shape for anything with a name/glyph/tags that produces
/// Effects -- ItemDefinition (Game.Modules.Inventory) and ActionDefinition both derive from
/// this instead of duplicating the same six presentation/effect fields. SpriteName/GlyphColor
/// follow the sprite-first, glyph-as-fallback convention (see GlyphComponent's own doc comment).
/// Summary is a short, concrete statement of exact effect meant to be read at a glance in a small
/// window (see HotbarContent.TryGetSlotSummary); Description is longer flavor/detail text for
/// future, larger text boxes elsewhere -- deliberately separate fields, not one reused for both.
/// Both are markup: what shows one calls FormattedText.Parse, and code that puts a name in one
/// escapes it (FormattedText.EscapeMarkup). Name is plain text.
/// Effects lives here (not on IActionActivator) so a future passive, on-equip, or condition-
/// triggered effect can reuse the same list/vocabulary without needing to fake a Targeting/Timing
/// it doesn't have just to qualify as an activator.
/// </summary>
/// <remarks>
/// Tags holds the tags a definition declares plus whatever its activator implies (see IActionActivator.ImpliedTags)
/// and its effects imply (IEffectEntry.ImpliedTags: a hit's damage types): ActionDefinition and ItemDefinition add
/// those at construction. A with-expression that swaps the activator or the effects therefore keeps the old implied tags.
/// Toggle makes the definition a toggle, whatever its activator: the activator still says how it is
/// triggered, and Effects become what is held while it is on (see ToggleSpec).
/// </remarks>
[DescribedDefinition]
public abstract record ActivatableDefinition(
    Guid Id,
    string Name,
    string? SpriteName,
    string Glyph,
    Color GlyphColor,
    GameplayTagSet Tags,
    IReadOnlyList<Effect> Effects,
    string Description = "",
    string Summary = "",
    ToggleSpec? Toggle = null)
{
    /// <summary>What using it does to its targets; what a toggle holds while on.</summary>
    public virtual IReadOnlyList<Effect> Effects { get; init; } = Effects;

    /// <summary>What using this does to whoever uses it, applied before anything else it does: a cost (ManaDrain), or anything else an effect can do to the user.</summary>
    /// <remarks>
    /// Asked first and all or nothing (ActivationEffectsApplier): a use whose activation effects can't all be
    /// applied is blocked, with the first refusal's reason as the blocker. Applied with source and target both
    /// the user when the use goes ahead -- a Delayed one's when its windup starts, and never given back if it is
    /// cancelled. Turning a toggle off is not a use: it takes nothing.
    /// </remarks>
    public IReadOnlyList<Effect> ActivationEffects { get; init; } = [];

    /// <summary>The tags the definition itself declares, without the ones its activator and effects imply -- what a content file holds, so implied tags never outlive a change of activator or effects.</summary>
    public abstract GameplayTagSet DeclaredTags { get; }

    /// <summary>How it is activated: an action always has an activator, an item may have none.</summary>
    public abstract IActionActivator? ActivatorOrNone { get; }
}
