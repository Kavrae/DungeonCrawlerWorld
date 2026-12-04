using Engine.Tags;
using Game.Modules.StatusEffects;

namespace Game.Modules.Immunity;

/// <summary>One named immunity: the damage types and the status effects it stops.</summary>
/// <remarks>
/// <para>
/// Defined, never inferred: "Fire" stops fire damage and Burning because its record lists both. An immunity that should
/// stop only a status, or only a damage type, is a definition of its own. Every immunity is content, a record of the
/// Immunities table (ImmunityContentCodecs), read whole by every build into the session's ImmunityCatalog.
/// </para>
/// <para>
/// DamageTypes is matched parent-aware: an immunity listing Damage.Physical stops a Damage.Physical.Slashing portion. A
/// portion it stops deals nothing, before the target's IncomingDamage modifiers (HealthDamage); a status it stops lands no
/// stacks (Immunities.IsImmuneToStatus), and one already on the entity deals no damage of a type it stops.
/// </para>
/// </remarks>
/// <param name="Id">Stable, mod-safe identity: a later content layer's record with it replaces this one when a session loads.</param>
/// <param name="DamageTypes">The damage types it stops, in the DamageType domain; empty for an immunity to statuses alone.</param>
/// <param name="StatusEffects">The status effects it stops; empty for an immunity to damage alone.</param>
/// <param name="Description">What it does, written for the player; empty for none.</param>
public sealed record ImmunityDefinition(
    Guid Id,
    string Name,
    GameplayTagSet DamageTypes,
    IReadOnlyList<StatusEffectType> StatusEffects,
    string Description = "")
{
    /// <summary>A bit per status effect it stops (1 shifted by the StatusEffectType), copied onto each ImmunityComponent it grants.</summary>
    public uint StatusEffectBits { get; } = BitsOf(StatusEffects);

    /// <summary>Whether it stops damage of damageType or of any type above it.</summary>
    public bool StopsDamage(GameplayTag damageType)
    {
        foreach (var stopped in DamageTypes)
        {
            if (damageType.IsSelfOrDescendantOf(stopped))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether it stops effectType.</summary>
    public bool StopsStatus(StatusEffectType effectType) => (StatusEffectBits & BitOf(effectType)) != 0;

    /// <summary>The bit standing for effectType in StatusEffectBits.</summary>
    public static uint BitOf(StatusEffectType effectType) => 1u << (int)effectType;

    /// <summary>Equal when every field is, and the status effects are, in order, whichever lists hold them.</summary>
    public bool Equals(ImmunityDefinition? other) =>
        other is not null &&
        Id == other.Id &&
        Name == other.Name &&
        Description == other.Description &&
        DamageTypes == other.DamageTypes &&
        StatusEffects.SequenceEqual(other.StatusEffects);

    public override int GetHashCode() => HashCode.Combine(Id, Name, Description, DamageTypes, StatusEffectBits);

    private static uint BitsOf(IReadOnlyList<StatusEffectType> statusEffects)
    {
        var bits = 0u;
        foreach (var effectType in statusEffects)
        {
            bits |= BitOf(effectType);
        }

        return bits;
    }
}
