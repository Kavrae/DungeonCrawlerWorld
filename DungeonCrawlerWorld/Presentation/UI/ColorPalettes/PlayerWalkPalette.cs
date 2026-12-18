using Microsoft.Xna.Framework;

namespace Presentation.UI.ColorPalettes;

/// <summary>The player's walk on the map: the line along the path ahead, the outline where it ends, the mark on a tile it can't reach and the words over where it is going (MapGameOverlay).</summary>
/// <remarks>The path is lines and an outline rather than tile washes, so it never reads as one of the targeting, telegraph or container highlights washed over the same tiles.</remarks>
internal static class PlayerWalkPalette
{
    public static readonly Color PathLineColor = new Color(220, 40, 40) * 0.85f;
    public static readonly Color DestinationOutlineColor = new(220, 40, 40);
    public static readonly Color GuessedPathLineColor = PathLineColor * 0.5f;
    public static readonly Color GuessedDestinationOutlineColor = DestinationOutlineColor * 0.5f;
    public static readonly Color RefusedMarkColor = Color.Red * 0.45f;
    public static readonly Color ArrivalLabelColor = Color.White;
}
