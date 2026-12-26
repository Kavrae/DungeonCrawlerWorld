namespace Game.Modules.Health.Components;

/// <summary>Categorizes a BodyPartComponent instance.</summary>
/// <remarks>Minimal set for the Complex health path's first pass -- see the BodyPartType categorization follow-up (TODO.md) for the gameplay-effects-per-type pass this enum doesn't attempt yet.</remarks>
public enum BodyPartType : byte
{
    Head,
    Torso,
    Arm,
    Leg,
    Hand,
    Foot,
    Internal,
    Wing,

    /// <summary>The magic that binds a creature with no physical form to the physical world (Ghost).</summary>
    Binding,
}
