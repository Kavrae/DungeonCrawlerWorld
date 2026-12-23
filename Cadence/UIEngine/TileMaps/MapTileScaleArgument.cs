namespace UIEngine.TileMaps;

/// <summary>The pixels a map tile is drawn at, asked for by a "--map-tile-scale=64" command-line argument: a scale whose tiles sit on whole pixels in the view it is drawn in (ITileProjection.WholePixelScaleStep).</summary>
/// <remarks>An argument that isn't one is ignored rather than stopping the program from starting; the first that is wins.</remarks>
public static class MapTileScaleArgument
{
    public const string ArgumentPrefix = "--map-tile-scale=";

    /// <summary>The smallest and largest scale taken.</summary>
    public const int SmallestScale = 8;

    public const int LargestScale = 512;

    /// <param name="wholePixelScaleStep">The view's ITileProjection.WholePixelScaleStep.</param>
    public static int? Parse(IEnumerable<string> arguments, int wholePixelScaleStep)
    {
        foreach (var argument in arguments)
        {
            if (argument.StartsWith(ArgumentPrefix, StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(argument[ArgumentPrefix.Length..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var scale) &&
                IsValid(scale, wholePixelScaleStep))
            {
                return scale;
            }
        }

        return null;
    }

    public static bool IsValid(int scale, int wholePixelScaleStep) => scale is >= SmallestScale and <= LargestScale && scale % wholePixelScaleStep == 0;

    public static string FormatArgument(int scale) => $"{ArgumentPrefix}{scale.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
}
