namespace Game.Effects;

/// <summary>A composable list of IEffectEntry.</summary>
/// <remarks>
/// Owns its own application loop; there is deliberately no separate resolver class -- Apply contains
/// no per-kind knowledge at all, every entry applies itself. Entries apply in strict list order, and
/// later entries observe the live component state earlier ones left behind, so composition order is
/// meaningful. Two Effects are equal when their entries are, in order, whichever lists hold them.
/// </remarks>
public sealed record Effect(IReadOnlyList<IEffectEntry> Entries)
{
    public static readonly Effect None = new([]);

    public bool Equals(Effect? other) => other is not null && Entries.SequenceEqual(other.Entries);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var entry in Entries)
        {
            hash.Add(entry);
        }

        return hash.ToHashCode();
    }

    /// <summary>Applies every entry to context's target, in order, announcing a refusal once (EffectSequence.MutesNext).</summary>
    public EffectOutcome Apply(in EffectContext context)
    {
        var outcome = EffectOutcome.NoEffect;
        var muted = false;
        EffectContext mutedContext = default;
        var entries = Entries;
        for (var index = 0; index < entries.Count; index++)
        {
            outcome = EffectOutcomes.Combine(outcome, muted ? entries[index].Apply(in mutedContext) : entries[index].Apply(in context));
            if (!muted && EffectSequence.MutesNext(in context, outcome))
            {
                mutedContext = EffectSequence.Muted(in context);
                muted = true;
            }
        }

        return outcome;
    }
}
