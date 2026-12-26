namespace Game.Modules.Actions;

/// <summary>
/// Shared between every IActionActivator kind (SpellActivator, DirectAction, PotionActivator).
/// CooldownFrames is orthogonal to Category: any category may carry its own individual cooldown
/// on top of (Immediate/Delayed) or instead of (FreeCast) the shared ActionLock. A PotionActivator
/// always constructs Immediate with CooldownFrames: null today -- reusing this shared shape rather
/// than inventing its own flat ActionLockFrames field, the same way TargetingSpec is already
/// reused verbatim across both domains.
///
/// ActionLockFrames defaults to null, meaning "use the acting entity's own standard lock"
/// (StandardActionLockFrames: its Dexterity and ActionLockFrames modifiers) -- omit it entirely
/// unless this action/item genuinely needs a different
/// lock duration regardless of who casts it (see HotkeyExpansionPotion for the one current
/// override).
///
/// UsesMovementCooldown makes each use cost its user a step's time: it goes at once over a step's own
/// cooldown and adds a step's length to what is left (MovementCooldown.AddDodge), waiting only for
/// another such use's. The cost is the user's movement, not a cooldown of the action or the item's unit.
/// It replaces CooldownFrames and is FreeCast only; the reader refuses a record that breaks either.
/// Dodge uses it.
///
/// CancelsWindup makes a successful activation cancel the acting entity's windup, if any, and free the
/// action lock and movement the windup held -- never a lock an attack set. Dodge uses it.
/// </summary>
public sealed record ActionTiming(ActionTimingCategory Category, ushort? ActionLockFrames = null, ushort? CooldownFrames = null, bool CancelsWindup = false, bool UsesMovementCooldown = false)
{
    public ActionCooldownKind Cooldown =>
        UsesMovementCooldown ? ActionCooldownKind.CostsMovement : CooldownFrames is null ? ActionCooldownKind.None : ActionCooldownKind.NumberOfFrames;
}
