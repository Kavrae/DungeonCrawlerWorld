using Engine.Tags;
using Game.Effects;


namespace Presentation.UI;

/// <summary>Everything EffectFormatting reads besides the entry: how to name things, which mode, the amounts as used, and the tags of what applies it.</summary>
/// <param name="Previews">Each entry's amounts as used (Game.Views.ActivationPreviews), shown in place of the entry's own; null, or an entry it doesn't hold, shows the entry's own amounts.</param>
/// <param name="Tags">The tags of the definition, aura or contact the entry belongs to: what decides its damage's colour (EffectKeywords.DamageColorOf).</param>
public readonly record struct EffectTextContext(
    EffectTextNames Names,
    DetailsMode Mode,
    IReadOnlyDictionary<IEffectEntry, EffectAmountPreview>? Previews = null,
    GameplayTagSet Tags = default);
