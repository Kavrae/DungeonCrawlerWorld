namespace Game.Modules.Sight;

/// <summary>A sense of the map layer next to one's own, working both ways between its two layers (LayerSenses).</summary>
public enum LayerSense : byte
{
    /// <summary>Between Ground and Flying.</summary>
    Sky,

    /// <summary>Between Ground and Underground.</summary>
    Earth,
}
