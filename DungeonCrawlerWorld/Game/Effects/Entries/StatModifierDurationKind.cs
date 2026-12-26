namespace Game.Effects.Entries;

/// <summary>How long a StatModifierGrant's modifier holds.</summary>
public enum StatModifierDurationKind : byte
{
    /// <summary>Until it is revoked.</summary>
    Permanent,

    /// <summary>StatModifierGrant.DurationFrames, scaled as every duration is.</summary>
    NumberOfFrames,

    /// <summary>StatModifierGrant.DurationFrames as written (StatModifierGrant.FixedDuration).</summary>
    NumberOfFramesNeverScaled,
}
