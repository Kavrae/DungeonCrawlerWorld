using Engine.Math;
using Microsoft.Xna.Framework;

namespace Presentation.UI;

/// <summary>What an aimed tile means to a Dodge, for a caster of any footprint: a step of the whole footprint one tile toward it, and the tile beside it that step aims at.</summary>
/// <remarks>
/// The step a dodge key queues toward the cursor or the held WASD keys (ActionTargetingController.TryDodgeAtOnce, the keys
/// read through MovementKeys) and the tile it aims at both read this.
/// </remarks>
public static class DodgeFootprint
{
    /// <summary>1 / tan(22.5 degrees): how many times as far along one axis as the other a tile lies where a straight step becomes nearer in angle than a diagonal one.</summary>
    private const double StraightStepRatio = 2.414213562373095;

    /// <summary>The one-tile step toward aimedTile from the footprint at footprintPosition: whichever of the eight directions is nearest in angle to the tile, measured from the footprint's tile nearest it. Null for a tile inside the footprint, a Dodge in place.</summary>
    public static Vector3Int? StepDirection(Vector3Int aimedTile, Vector3Int footprintPosition, Vector2Byte footprintSize)
    {
        var tilesX = TilesOutside(aimedTile.X, footprintPosition.X, footprintSize.X);
        var tilesY = TilesOutside(aimedTile.Y, footprintPosition.Y, footprintSize.Y);
        if (tilesX == 0 && tilesY == 0)
        {
            return null;
        }

        var distanceX = System.Math.Abs(tilesX);
        var distanceY = System.Math.Abs(tilesY);
        var stepX = distanceY > distanceX * StraightStepRatio ? 0 : System.Math.Sign(tilesX);
        var stepY = distanceX > distanceY * StraightStepRatio ? 0 : System.Math.Sign(tilesY);
        return new Vector3Int(stepX, stepY, 0);
    }

    /// <summary>Whether pointerTilePosition (in tiles, a whole number a tile's corner) lies clockwise of the line from the footprint's centre along direction, as seen with y pointing down -- the side a blocked dodge turns to first. On the line counts as clockwise.</summary>
    public static bool LeansClockwise(Vector2 pointerTilePosition, Vector3Int direction, Vector3Int footprintPosition, Vector2Byte footprintSize)
    {
        var fromCenterX = pointerTilePosition.X - (footprintPosition.X + footprintSize.X / 2f);
        var fromCenterY = pointerTilePosition.Y - (footprintPosition.Y + footprintSize.Y / 2f);
        return direction.X * fromCenterY - direction.Y * fromCenterX >= 0f;
    }

    /// <summary>The tile just outside the footprint's side in cardinal direction that its key aims at and its letter is drawn on: the side's middle tile, or for an even size the first of its two middles (the left, or the upper).</summary>
    public static Vector3Int SideTile(Vector3Int direction, Vector3Int footprintPosition, Vector2Byte footprintSize) =>
        new(SideAlong(direction.X, footprintPosition.X, footprintSize.X), SideAlong(direction.Y, footprintPosition.Y, footprintSize.Y), footprintPosition.Z);

    private static int TilesOutside(int tile, int footprintStart, int footprintLength) =>
        tile < footprintStart ? tile - footprintStart : System.Math.Max(0, tile - (footprintStart + footprintLength - 1));

    private static int SideAlong(int step, int footprintStart, int footprintLength) =>
        step < 0 ? footprintStart - 1 : step > 0 ? footprintStart + footprintLength : footprintStart + (footprintLength - 1) / 2;
}
