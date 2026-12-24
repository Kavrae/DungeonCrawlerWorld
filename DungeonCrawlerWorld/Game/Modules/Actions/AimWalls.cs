using Engine.Tiles;
using Game.Modules.Core.Components;

namespace Game.Modules.Actions;

/// <summary>The walls an aim is held to: the map's on the caster's own layer, and those of both layers when it is aimed at another.</summary>
public sealed class AimWalls(ISightBlockers walls)
{
    private static readonly int LayerCount = Enum.GetValues<MapLayer>().Length;

    /// <summary>One per pair of layers aimed between so far, by the lower layer times LayerCount plus the higher.</summary>
    private readonly MergedLayerSightBlockers?[] _merged = new MergedLayerSightBlockers?[LayerCount * LayerCount];

    /// <inheritdoc cref="ISightBlockers.Version"/>
    public int Version => walls.Version;

    /// <summary>The walls for a caster on casterLayer aiming at aimedLayer.</summary>
    public ISightBlockers Between(int casterLayer, int aimedLayer)
    {
        var (lower, higher) = casterLayer < aimedLayer ? (casterLayer, aimedLayer) : (aimedLayer, casterLayer);
        return lower == higher || lower < 0 || higher >= LayerCount
            ? walls
            : _merged[lower * LayerCount + higher] ??= new MergedLayerSightBlockers(walls, lower, higher);
    }
}
