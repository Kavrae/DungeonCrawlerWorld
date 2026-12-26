using Game.Modules.Health;
using Game.Modules.Health.Components;

namespace Game.Effects;

/// <summary>Which body part a record names: a BodyPartTargetingKind, or the BodyPartType it is aimed at.</summary>
/// <remarks>Every BodyPartType has a member of its own name here (BodyPartChoiceTests).</remarks>
public enum BodyPartChoice : byte
{
    Unspecified,
    GroundContact,
    Random,
    Head,
    Torso,
    Arm,
    Leg,
    Hand,
    Foot,
    Internal,
    Wing,
    Binding,
}

/// <summary>A BodyPartTargeting as the one choice a record holds, and back.</summary>
public static class BodyPartChoices
{
    /// <summary>The choices naming a part's type, the only ones a fallback is read for.</summary>
    public static IReadOnlyList<BodyPartChoice> PartTypes { get; } = [.. Enum.GetValues<BodyPartType>().Select(ChoiceOf)];

    public static BodyPartChoice Of(BodyPartTargeting targeting) => targeting.Kind switch
    {
        BodyPartTargetingKind.GroundContact => BodyPartChoice.GroundContact,
        BodyPartTargetingKind.Random => BodyPartChoice.Random,
        BodyPartTargetingKind.Type => ChoiceOf(targeting.PartType),
        _ => BodyPartChoice.Unspecified,
    };

    public static BodyPartTargeting ToTargeting(BodyPartChoice choice, BodyPartFallback fallback) => choice switch
    {
        BodyPartChoice.Unspecified => BodyPartTargeting.Unspecified,
        BodyPartChoice.GroundContact => BodyPartTargeting.GroundContact,
        BodyPartChoice.Random => BodyPartTargeting.Random,
        _ => BodyPartTargeting.Of(Enum.Parse<BodyPartType>(choice.ToString()), fallback),
    };

    private static BodyPartChoice ChoiceOf(BodyPartType partType) => Enum.Parse<BodyPartChoice>(partType.ToString());
}
