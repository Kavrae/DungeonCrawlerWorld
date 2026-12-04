using Game.Modules.StatusEffects;
using Game.World;

namespace Game.Modules.Immunity;

/// <summary>Published by Immunities.IsImmuneToStatus each time an immunity stops a status effect being granted to EntityId, only when the player is involved as the entity or the source.</summary>
public readonly record struct ImmunityBlockedEvent(int EntityId, StatusEffectType EffectType, ActionSource Source);
