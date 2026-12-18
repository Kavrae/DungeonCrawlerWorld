namespace Game.World;

/// <summary>The bounds of a path cost: what a terrain or an aura multiplies the cost of entering a tile by when a path is searched.</summary>
/// <remarks>
/// Neutral is plain ground with nothing on it. Above it a path goes around (lava); below it a path goes out of its way to
/// cross (Holy Ground). A tile's cost is its floor's times every aura's the field holds there, never below Minimum, so a
/// cheap tile can't make a path wander without end and the search stays exact (GridPathSearch).
/// </remarks>
public static class PathCosts
{
    public const float Neutral = 1f;

    /// <summary>The least a tile, or a terrain's or an aura's own cost, may be.</summary>
    public const float Minimum = 0.25f;

    /// <summary>The most a terrain's or an aura's own cost may be.</summary>
    public const float Maximum = 64f;

    /// <summary>Whether a terrain or an aura may hold cost: a number from Minimum to Maximum.</summary>
    public static bool IsValid(float cost) => cost is >= Minimum and <= Maximum;

    /// <summary>The problem a record named recordName has holding cost, for a content check.</summary>
    public static string ProblemText(string kind, string recordName, float cost) =>
        $"{kind} '{recordName}' has path cost {cost}: a path cost is from {Minimum} to {Maximum}, 1 being neutral.";
}
