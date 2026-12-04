using Game.Effects;


namespace Presentation.UI;

/// <summary>Everything EffectFormatting reads besides the entry: how to name things, which mode, and the amounts as used.</summary>
/// <param name="Previews">Each entry's amounts as used (Game.Views.ActivationPreviews), shown in place of the entry's own; null, or an entry it doesn't hold, shows the entry's own amounts.</param>
public readonly record struct EffectTextContext(
    EffectTextNames Names,
    DetailsMode Mode,
    IReadOnlyDictionary<IEffectEntry, EffectAmountPreview>? Previews = null);
