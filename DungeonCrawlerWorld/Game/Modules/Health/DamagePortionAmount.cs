using Engine.Tags;

namespace Game.Modules.Health;

/// <summary>One damage type's share of a hit as it reaches its target: everything on the source's side, a critical hit included, already applied.</summary>
/// <param name="Type">A Damage type tag, matched by the target's Damage-conditioned IncomingDamage modifiers.</param>
public readonly record struct DamagePortionAmount(GameplayTag Type, float Amount);
