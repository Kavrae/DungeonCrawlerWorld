namespace Game.Effects;

/// <summary>Why an entry can't be applied to its target now (IEffectEntry.CanApply), or None when it can.</summary>
/// <remarks>Each reason is shown with its own text, so a new way for an entry to refuse gets a new member rather than reusing one.</remarks>
public enum EffectRefusal : byte
{
    None,

    /// <summary>The target has no mana pool to take from.</summary>
    NoManaPool,

    /// <summary>The target has less mana than is asked of it.</summary>
    NotEnoughMana,

    /// <summary>The target has no health to take from.</summary>
    NoHealth,

    /// <summary>Taking what is asked would kill the target.</summary>
    NotEnoughHealth,

    /// <summary>The target already has the spell it would be taught.</summary>
    SpellAlreadyKnown,

    /// <summary>There is no map layer where the target would be moved.</summary>
    NoLayerThere,

    /// <summary>The target doesn't fit where it would be moved: a wall or another creature is in the way.</summary>
    NoRoomThere,
}
