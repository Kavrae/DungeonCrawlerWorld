using Game.World;

namespace Game.Modules.Immunity;

/// <summary>Published by HealthDamage when the target's immunities stop every portion of a hit, so nothing lands, only when the player is involved as the entity or the source.</summary>
/// <param name="DamageType">What dealt the hit, as EntityDamagedEvent names it ("Magic Missile").</param>
public readonly record struct DamageImmunityBlockedEvent(int EntityId, string DamageType, ActionSource Source);
