using Game.Content;
using Microsoft.Xna.Framework;

namespace Game.Modules.Lootboxes;

/// <summary>A kind of loot box, such as Adventurer or Alchemist, which every rarity of that box shares.</summary>
/// <param name="Id">The type's identity; a mod replaces a built-in type by registering the same Id.</param>
/// <param name="Name">The type's name as a box shows it: "Adventurer" in "Bronze Adventurer Box".</param>
/// <param name="SpriteIds">The sprite this type's box shows at each rarity, each a tinted sprite of its own; null for the default loot box's (BuiltInSpriteIds.Lootboxes). A rarity it doesn't name shows the glyph.</param>
/// <param name="Glyph">The fallback glyph; null for the default loot box glyph.</param>
/// <param name="GlyphColor">The fallback glyph's color, the same for every rarity; null for the default loot box glyph color.</param>
/// <cleanupVersion>1</cleanupVersion>
public sealed record LootboxTypeDefinition(Guid Id, string Name, IReadOnlyDictionary<LootboxRarity, Guid>? SpriteIds = null, string? Glyph = null, Color? GlyphColor = null)
{
    /// <summary>The sprite a box of this type and rarity shows, or null for its glyph.</summary>
    public Guid? SpriteIdFor(LootboxRarity rarity) =>
        (SpriteIds ?? BuiltInSpriteIds.Lootboxes).TryGetValue(rarity, out var spriteId) ? spriteId : null;
}
