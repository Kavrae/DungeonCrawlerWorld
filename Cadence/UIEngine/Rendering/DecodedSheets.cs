using Microsoft.Xna.Framework;

namespace UIEngine.Rendering;

/// <summary>A sheet's pixels as decoded from its file, not premultiplied, row by row from its top-left.</summary>
internal sealed record DecodedSheet(Color[] Pixels, int Width, int Height);

/// <summary>The sheets decoded lately, so making many small sprites of one sheet decodes its file once.</summary>
/// <remarks>
/// Held weakly: a sheet's pixels are megabytes, wanted only while the icons of a window just opened are being made, and the
/// next full garbage collection takes them back.
/// </remarks>
/// <param name="decode">Reads and decodes the sheet at a path.</param>
internal sealed class DecodedSheets(Func<string, DecodedSheet> decode)
{
    private readonly Dictionary<string, WeakReference<DecodedSheet>> _sheetsByPath = new(StringComparer.Ordinal);

    public DecodedSheet Get(string relativePath)
    {
        if (_sheetsByPath.TryGetValue(relativePath, out var reference) && reference.TryGetTarget(out var kept))
        {
            return kept;
        }

        var decoded = decode(relativePath);
        _sheetsByPath[relativePath] = new WeakReference<DecodedSheet>(decoded);
        return decoded;
    }

    /// <summary>Forgets every sheet, so each is read from its file again.</summary>
    public void Clear() => _sheetsByPath.Clear();
}
