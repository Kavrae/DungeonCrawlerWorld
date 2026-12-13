using Engine.ECS.Properties;

namespace Game.Modules.Core.Components;

/// <summary>
/// A per-instance sprite override: the sprite manifest entry this one entity draws as, and the seed its
/// variant is picked from, in place of its blueprint's appearance. Wins over a GlyphComponent and over the
/// blueprint -- see MapViewQuery.TryGetVisual. Which cell that means is Presentation's to decide.
/// </summary>
[DescribedComponent]
public partial struct SpriteComponent(Guid spriteId, uint seed)
{
    /// <summary>The sprite, by its Guid in the Sprites table.</summary>
    [PropertyMeaning(GamePropertyMeanings.SpriteId)]
    public Guid SpriteId { get; set; } = spriteId;

    /// <summary>The seed the entry's variant is picked from.</summary>
    public uint Seed { get; set; } = seed;
}
