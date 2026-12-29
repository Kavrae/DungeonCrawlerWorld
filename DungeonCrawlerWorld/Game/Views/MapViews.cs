using Engine.Math;
using Game.Modules.Containers;
using Game.Modules.Core.Components;
using Microsoft.Xna.Framework;

namespace Game.Views;

/// <summary>How an entity looks on the map: the sprite it is named by and the seed its variant is picked from, its glyph, and whether it is a corpse.</summary>
/// <remarks>A sprite always wins when the manifest has one by that name; the glyph is drawn otherwise. Which cell the name and seed mean is Presentation's to decide.</remarks>
/// <param name="SpriteId">The sprite manifest entry, or null for glyph only.</param>
/// <param name="SpriteSeed">The seed the entry's variant is picked from: the spawn record's, or a per-instance override's own.</param>
/// <param name="IsItem">Whether it looks like the item it holds (AppearanceFacet.ShowsOnlyItemHeld): SpriteId is that item's map sprite, else its icon, drawn with no variant picked.</param>
public readonly record struct EntityVisualView(Guid? SpriteId, uint SpriteSeed, string Glyph, Color GlyphColor, bool IsDead, bool IsItem = false);

/// <summary>Where an occupant sits and how the map draws it relative to the tile's other occupants.</summary>
/// <param name="Position">The occupant's origin tile -- a multi-tile occupant is drawn once, from here.</param>
/// <param name="Size">Footprint in tiles.</param>
/// <param name="Kind">Every non-blocking exemption it currently holds, combined.</param>
public readonly record struct OccupantView(Vector3Int Position, Vector2Byte Size, NonBlockingKind Kind, bool IsDead);

/// <summary>Whether an entity shows the loot-bag badge, and in which tint.</summary>
public enum LootBagState : byte
{
    None,
    Unlooted,
    Looted,
}

/// <summary>The per-entity status cues the map draws over an occupant.</summary>
/// <param name="HealthFraction">Current over modifier-effective maximum health, or null when the bar is hidden (no health, or full).</param>
/// <param name="IsContainer">Lootable while alive (a container that isn't a standing shop), so shows its loot bag without being a corpse.</param>
/// <param name="LootBag">The badge a container or corpse carrying items shows; None for anything else, and for a standing container drawn open.</param>
/// <param name="IsDodging">Inside a Dodge immunity window.</param>
public readonly record struct EntityStatusView(float? HealthFraction, bool IsContainer, LootBagState LootBag, bool IsDodging);

/// <summary>The action an entity is winding up, for the charging badge above it.</summary>
/// <param name="SpriteId">The action or item's icon (its first cell), or null for glyph only.</param>
public readonly record struct ChargingActionView(Guid? SpriteId, string Glyph, Color GlyphColor);

/// <summary>How a cell's terrain or structure looks: its sprite name and the cell's seed (CellSeeds), and its glyph for when there is no sprite.</summary>
public readonly record struct TerrainVisualView(Guid? SpriteId, uint Seed, string Glyph, Color GlyphColor);

/// <summary>A cell's terrain or structure, as the inspector and the context menu show it.</summary>
public readonly record struct TerrainView(string Name, string Description, TerrainVisualView Visual);

/// <summary>What the map needs to know about one thing on a tile to name it and open its items (ContainerAccess).</summary>
/// <param name="WindowKind">The window its items open in, if any.</param>
/// <param name="AccessRefusal">Why the player can't reach its items now, or None.</param>
/// <param name="IsContainer">A chest, an item pile or a shop -- a holder of items rather than a corpse.</param>
/// <param name="HoldsAnything">It holds an item or some currency -- what its loot bag shows, and what Take All needs.</param>
/// <param name="CanBeAttacked">A click on it attacks it (AttackTargets).</param>
public readonly record struct EntityInteractionView(string Name, ContainerWindowKind WindowKind, ContainerAccessRefusal AccessRefusal, bool IsContainer, bool HoldsAnything, bool CanBeAttacked);
