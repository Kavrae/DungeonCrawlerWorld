namespace SpriteFormat;

/// <summary>Which way a projection places sprites on its footprints.</summary>
public enum SpritePlacementView : byte
{
    /// <summary>Tiles counted from the footprint's top-left, each axis scaled by the footprint's tiles along it (SpritePlacementFrame.ThreeQuarter).</summary>
    ThreeQuarter = 0,

    /// <summary>Tile widths and tile heights from the footprint's south corner, scaled by its width on screen (SpritePlacementFrame.Isometric).</summary>
    Isometric = 1,
}

/// <summary>How a projection measures a placed sprite: its reach box and the frame it places by, so a load check holds content to exactly what the map draws.</summary>
public readonly record struct SpritePlacementRules(SpriteReachBox ReachBox, SpritePlacementView View)
{
    /// <summary>The frame a sprite on a footprint footprintColumns by footprintRows is placed in.</summary>
    /// <param name="raisedRows">How many rows above the footprint's bottom the sprite sits: a wall's top on its face, in the 3/4 view only.</param>
    public SpritePlacementFrame FrameFor(int footprintColumns, int footprintRows, int raisedRows = 0) => View switch
    {
        SpritePlacementView.Isometric => SpritePlacementFrame.Isometric(footprintColumns, footprintRows, ReachBox),
        SpritePlacementView.ThreeQuarter => SpritePlacementFrame.ThreeQuarter(footprintColumns, footprintRows, ReachBox, raisedRows),
        _ => throw new InvalidOperationException($"No sprite placement frame for view {View}."),
    };
}
