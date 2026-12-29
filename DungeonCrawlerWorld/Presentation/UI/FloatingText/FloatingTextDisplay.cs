using Game.World;
using Presentation.UI.Chrome;

namespace Presentation.UI.FloatingText;

/// <summary>Which floating texts the player wants to see, how large and for how long: the Floating Text settings in effect.</summary>
public sealed class FloatingTextDisplay
{
    /// <summary>Off, no kind shows.</summary>
    public bool IsOn { get; set; } = true;

    public bool ShowsDamageTaken { get; set; } = true;

    public bool ShowsHealing { get; set; } = true;

    public bool ShowsRegeneration { get; set; } = true;

    public bool ShowsStatusEffects { get; set; } = true;

    public bool ShowsDodgeAndImmune { get; set; } = true;

    /// <summary>A multiple of the usual size.</summary>
    public float TextScale { get; set; } = 1f;

    /// <summary>How long a text lives, longer than FloatingTextChrome.RiseFrames.</summary>
    public int LifetimeFrames { get; set; } = FloatingTextChrome.LifetimeFrames;

    public bool Shows(FloatingTextKind kind) => IsOn && kind switch
    {
        FloatingTextKind.DamageTaken or FloatingTextKind.StatusEffectDamageTaken => ShowsDamageTaken,
        FloatingTextKind.Healed => ShowsHealing,
        FloatingTextKind.Regenerated => ShowsRegeneration,
        FloatingTextKind.StatusEffectStacksAdded => ShowsStatusEffects,
        FloatingTextKind.Dodged or FloatingTextKind.Immune or FloatingTextKind.DamageImmune => ShowsDodgeAndImmune,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "No setting covers this kind."),
    };
}
