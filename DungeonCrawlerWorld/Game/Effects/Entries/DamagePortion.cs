using Engine.Tags;

namespace Game.Effects.Entries;

/// <summary>One damage type's share of a hit (DirectDamage): a roll of MinFlatDamage..MaxFlatDamage plus PercentageDamage of the target's modified maximum health.</summary>
/// <remarks>
/// Either end may be left out. One number alone is a single amount, never a range: a minimum with no maximum, a maximum
/// with no minimum, or two equal ends. A range is a minimum of 0 or more with a higher maximum (DamagePortions).
/// </remarks>
/// <param name="Type">A Damage type tag (GameTagDomains.DamageType), never Damage itself.</param>
/// <param name="Minimum">The lowest flat damage as declared; null for none.</param>
/// <param name="Maximum">The highest flat damage as declared; null for none.</param>
public sealed record DamagePortion(GameplayTag Type, short? Minimum, short? Maximum, float PercentageDamage = 0f)
{
    /// <summary>The lowest flat damage a hit rolls: Minimum, or Maximum when there is no minimum, or 0 when neither is declared.</summary>
    public short MinFlatDamage => Minimum ?? Maximum ?? (short)0;

    /// <summary>The highest flat damage a hit rolls: Maximum, or Minimum when there is no maximum, or 0 when neither is declared.</summary>
    public short MaxFlatDamage => Maximum ?? Minimum ?? (short)0;

    /// <summary>Whether the flat damage is one amount rather than a range.</summary>
    public bool IsSingleAmount => MinFlatDamage == MaxFlatDamage;
}

/// <summary>The rules every hit's list of portions keeps: at least one, each with a type, no type named twice, and amounts that can be rolled (none below 0, the minimum no higher than the maximum).</summary>
public static class DamagePortions
{
    /// <summary>Why portions can't make a hit, as a sentence; null when they can.</summary>
    public static string? ProblemWith(IReadOnlyList<DamagePortion> portions)
    {
        if (portions.Count == 0)
        {
            return "A hit needs at least one damage portion.";
        }

        for (var index = 0; index < portions.Count; index++)
        {
            var type = portions[index].Type;
            if (type.IsNone)
            {
                return "Each damage portion needs a damage type.";
            }

            for (var earlier = 0; earlier < index; earlier++)
            {
                if (portions[earlier].Type == type)
                {
                    return $"A hit names the damage type '{type}' twice; give it one portion.";
                }
            }

            if (AmountProblemWith(portions[index]) is { } amountProblem)
            {
                return $"The '{type}' portion: {amountProblem}";
            }
        }

        return null;
    }

    /// <summary>Why one portion's amounts can't be rolled, as a sentence; null when they can: no end or percentage below 0, and a declared minimum no higher than a declared maximum.</summary>
    private static string? AmountProblemWith(DamagePortion portion)
    {
        if (portion.Minimum is < 0)
        {
            return $"the minimum flat damage is {portion.Minimum}; it can't be below 0.";
        }

        if (portion.Maximum is < 0)
        {
            return $"the maximum flat damage is {portion.Maximum}; it can't be below 0.";
        }

        if (portion.Minimum is { } minimum && portion.Maximum is { } maximum && minimum > maximum)
        {
            return $"the minimum flat damage {minimum} is above the maximum {maximum}.";
        }

        if (portion.PercentageDamage < 0f || !float.IsFinite(portion.PercentageDamage))
        {
            return $"the percentage damage is {portion.PercentageDamage}; it must be a number of 0 or more.";
        }

        return null;
    }

    /// <exception cref="ArgumentException">portions break a rule (ProblemWith).</exception>
    public static IReadOnlyList<DamagePortion> Checked(IReadOnlyList<DamagePortion> portions) =>
        ProblemWith(portions) is { } problem ? throw new ArgumentException(problem, nameof(portions)) : portions;
}
