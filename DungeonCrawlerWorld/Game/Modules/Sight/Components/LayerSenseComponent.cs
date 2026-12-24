using Engine.ECS.Properties;

namespace Game.Modules.Sight.Components;

/// <summary>One LayerSense an entity has, from its blueprint or from a toggle it has on.</summary>
/// <remarks>A Multi pool: one instance per toggle holding a sense, and one for a sense no toggle holds. Written only through LayerSenses, apart from a blueprint's own.</remarks>
/// <param name="heldGrantKey">The key of the toggle holding it (EffectContext.HeldGrantKey), or NoHeldGrantKey.</param>
[DescribedComponent]
public partial struct LayerSenseComponent(LayerSense sense, uint heldGrantKey = LayerSenseComponent.NoHeldGrantKey)
{
    /// <summary>HeldGrantKey of a sense no toggle holds.</summary>
    public const uint NoHeldGrantKey = 0;

    public LayerSense Sense { get; set; } = sense;

    [PropertyMeaning(GamePropertyMeanings.HeldGrantKey)]
    [ReadOnlyProperty]
    public uint HeldGrantKey { get; init; } = heldGrantKey;
}
