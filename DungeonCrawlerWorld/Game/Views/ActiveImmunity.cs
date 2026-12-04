using Game.Modules.Immunity;
using Game.World;

namespace Game.Views;

/// <summary>One immunity an entity holds: which, until when, and what granted it.</summary>
/// <param name="ExpiresAtFrame">FrameDeadline.Never for one held by a toggle or granted for good.</param>
public readonly record struct ActiveImmunity(ImmunityDefinition Immunity, uint ExpiresAtFrame, ActionSource Source = default);
