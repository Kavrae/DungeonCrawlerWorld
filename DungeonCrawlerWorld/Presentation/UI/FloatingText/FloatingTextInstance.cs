using Game.Modules.StatusEffects;
using Game.World;
using Microsoft.Xna.Framework;

namespace Presentation.UI.FloatingText;

/// <summary>One floating text on screen.</summary>
/// <param name="FootprintCenterTiles">The centre of its entity's footprint, in map tile coordinates.</param>
/// <param name="FootprintSizeTiles">Its entity's footprint, in tiles: the text starts at that footprint's top on screen (rising) or its bottom (falling).</param>
/// <param name="JitterTiles">How far across the screen from the footprint's centre it starts, in tile widths (TileMapCamera.TileScale); FloatingTextMotion moves it on from there.</param>
/// <param name="HorizontalDirection">-1 drifts left, 1 drifts right.</param>
/// <param name="VerticalDirection">-1 rises, 1 falls.</param>
public record struct FloatingTextInstance(
    Vector2 FootprintCenterTiles,
    Vector2 FootprintSizeTiles,
    float JitterTiles,
    int MapLayer,
    FloatingTextKind Kind,
    ushort Amount,
    StatusEffectType EffectType,
    FloatingTextFlags Flags,
    int AgeFrames,
    sbyte HorizontalDirection,
    sbyte VerticalDirection);
