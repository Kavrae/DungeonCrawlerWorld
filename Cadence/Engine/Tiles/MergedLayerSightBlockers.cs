namespace Engine.Tiles;

/// <summary>The walls of two map layers as one: a tile blocks when it does on either.</summary>
/// <remarks>For an effect that crosses from one layer to the other. It answers the same for every layer asked about, so a line or shape laid out on either of the two meets the walls of both.</remarks>
public sealed class MergedLayerSightBlockers(ISightBlockers walls, int firstLayer, int secondLayer) : ISightBlockers
{
    public int Version => walls.Version;

    public bool BlocksSight(int x, int y, int z) => walls.BlocksSight(x, y, firstLayer) || walls.BlocksSight(x, y, secondLayer);
}
