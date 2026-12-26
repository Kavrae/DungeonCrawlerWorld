namespace Game.Modules.Actions;

/// <summary>What an ActionTiming's use makes its user wait for before the next.</summary>
public enum ActionCooldownKind : byte
{
    None,

    /// <summary>The action's or item's own cooldown (ActionTiming.CooldownFrames).</summary>
    NumberOfFrames,

    /// <summary>A step of the user's movement cooldown (ActionTiming.UsesMovementCooldown).</summary>
    CostsMovement,
}
