namespace Game.Modules.Core.Components;

/// <summary>A set of map layers.</summary>
[Flags]
public enum MapLayers : byte
{
    None = 0,
    UnderGround = 1 << MapLayer.UnderGround,
    Ground = 1 << MapLayer.Ground,
    Flying = 1 << MapLayer.Flying,
}

public static class MapLayersExtensions
{
    /// <summary>The layers in their order from the bottom up.</summary>
    private static readonly MapLayer[] BottomUp = [MapLayer.UnderGround, MapLayer.Ground, MapLayer.Flying];

    /// <summary>Whether layers holds layer; never for a number that is no layer (an entity off the map).</summary>
    public static bool Contains(this MapLayers layers, int layer) => (uint)layer < (uint)BottomUp.Length && ((int)layers & (1 << layer)) != 0;

    /// <summary>The layers it holds, from the bottom up.</summary>
    public static IEnumerable<MapLayer> InOrder(this MapLayers layers) => BottomUp.Where(layer => layers.Contains((int)layer));
}
