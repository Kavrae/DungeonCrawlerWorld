using Game.Content;
using Microsoft.Xna.Framework;

namespace Game.Modules.Lootboxes;

/// <summary>A kind of loot box, such as Adventurer or Alchemist, which every rarity of that box shares.</summary>
/// <param name="Id">The type's identity; a mod replaces a built-in type by registering the same Id.</param>
/// <param name="Name">The type's name as a box shows it: "Adventurer" in "Bronze Adventurer Box".</param>
/// <param name="SpriteId">The sprite this type's box shows, whatever its rarity, which the frame around it says; null for the default loot box's (BuiltInSpriteIds.Lootbox).</param>
/// <param name="Glyph">The fallback glyph; null for the default loot box glyph.</param>
/// <param name="GlyphColor">The fallback glyph's color, the same for every rarity; null for the default loot box glyph color.</param>
/// <cleanupVersion>1</cleanupVersion>
public sealed record LootboxTypeDefinition(Guid Id, string Name, Guid? SpriteId = null, string? Glyph = null, Color? GlyphColor = null)
{
    /// <summary>The sprite its box shows: its own, else the default loot box's.</summary>
    public Guid ShownSpriteId => SpriteId ?? BuiltInSpriteIds.Lootbox;
}
