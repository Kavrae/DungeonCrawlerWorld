using Engine.Tags;
using Game.Modules.StatModifiers;

namespace Game.Blueprints;

/// <summary>A permanent stat modifier a blueprint definition gives every entity built with it.</summary>
/// <remarks>Declared rather than written by Build, so it is granted with the definition's Guid as its grantor (StatModifierComponent.GrantorId) and can be taken back by it when a class goes.</remarks>
/// <param name="CanModify">See StatModifierComponent.CanModify.</param>
/// <param name="ConditionTag">See StatModifierComponent.ConditionTag; none is unconditional.</param>
public sealed record BlueprintStatModifier(
    StatModifierTarget Target,
    StatModifierOperation Operation,
    StatModifierPolarity Polarity,
    float Magnitude,
    bool CanModify = true,
    GameplayTag ConditionTag = default);
