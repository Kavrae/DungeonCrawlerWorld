namespace Game.Modules.Sight;

/// <summary>How a light fades with straight-line distance from its source: (1 - (d/r)²)² / (1 + 0.05·d²) of its power, exactly 0 at its radius r.</summary>
/// <remarks>
/// IMPLEMENTATION-NOTES "Aura look": the inverse square gives the bright middle, the window takes it to 0 with no visible edge.
/// Held in whole units, UnitsPerPower to a power, so light added and taken out again leaves exactly what was there, in a
/// table per power and radius, made the first time each is asked for.
/// </remarks>
public sealed class LightFalloff
{
    /// <summary>The units a source's own tile gets for each of its power.</summary>
    public const int UnitsPerPower = 32;

    private const float InverseSquareStrength = 0.05f;

    private readonly Dictionary<(int Power, int Radius), int[]> _tables = [];

    /// <summary>The units a source of power gives a tile it can see, by the square of the tile's distance: 0 at the radius, and nothing for a tile past the end.</summary>
    public ReadOnlySpan<int> UnitsByDistanceSquared(int power, int radius)
    {
        if (!_tables.TryGetValue((power, radius), out var units))
        {
            units = BuildTable(power, radius);
            _tables.Add((power, radius), units);
        }

        return units;
    }

    /// <summary>The fraction of its power, 1 to 0, a light of radius gives at the square of a distance, unrounded.</summary>
    public static float StrengthAt(float distanceSquared, int radius)
    {
        if (distanceSquared <= 0f)
        {
            return 1f;
        }

        var radiusSquared = (float)(radius * radius);
        if (distanceSquared >= radiusSquared)
        {
            return 0f;
        }

        var window = 1f - (distanceSquared / radiusSquared);
        return window * window / (1f + (InverseSquareStrength * distanceSquared));
    }

    private static int[] BuildTable(int power, int radius)
    {
        var radiusSquared = radius * radius;
        var units = new int[radiusSquared + 1];
        units[0] = power * UnitsPerPower;
        for (var distanceSquared = 1; distanceSquared < radiusSquared; distanceSquared++)
        {
            units[distanceSquared] = (int)MathF.Round(power * UnitsPerPower * StrengthAt(distanceSquared, radius));
        }

        return units;
    }
}
