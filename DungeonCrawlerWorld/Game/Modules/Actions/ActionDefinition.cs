using Engine.Tags;
using Game.Effects;
using Microsoft.Xna.Framework;

namespace Game.Modules.Actions;

/// <summary>
/// Catalog-level data for one action
/// </summary>
/// <remarks>
/// Looked up by Id from ActionCatalog. Same abstraction level as Game.Modules.Inventory.
/// ItemDefinition (both derive from ActivatableDefinition) except for stacking/equipment concerns,
/// which don't apply to an action. Activator is required (unlike ItemDefinition's nullable one) --
/// an Action's whole point is to be activated. Per-entity state (granted damage override,
/// remaining cooldown) lives on ActionInstanceComponent instead.
/// </remarks>
public sealed record ActionDefinition(
    Guid Id,
    string Name,
    string? SpriteName,
    string Glyph,
    Color GlyphColor,
    GameplayTagSet Tags,
    IReadOnlyList<Effect> Effects,
    IActionActivator Activator,
    string Description = "",
    string Summary = "",
    ToggleSpec? Toggle = null)
    : ActivatableDefinition(Id, Name, SpriteName, Glyph, GlyphColor, Tags.Union(Activator.ImpliedTags).Union(EffectEntries.ImpliedTagsOf(Effects)), Effects, Description, Summary, Toggle)
{
    public override GameplayTagSet DeclaredTags { get; } = Tags;

    /// <summary>Whether every crawler can use this action, whatever its race and class (EntityActions resolves it last, after every grant).</summary>
    public bool Core { get; init; }

    public override IActionActivator? ActivatorOrNone => Activator;
}
