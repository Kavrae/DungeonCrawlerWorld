namespace UIEngine.Rendering;

/// <summary>A sprite's picture made at several sizes, for icons to draw from.</summary>
public sealed class SpriteSizes(IEnumerable<(int Pixels, SpriteView Sprite)> sizes)
{
    private readonly (int Pixels, SpriteView Sprite)[] _sizes = [.. sizes];

    /// <summary>The picture for an icon pixels large, chosen among these and the sprite's own cell (IsBetterFor); null when that is its own cell.</summary>
    /// <param name="ownPixels">The longer edge of the sprite's own cell.</param>
    public SpriteView? For(int pixels, int ownPixels)
    {
        SpriteView? best = null;
        var bestPixels = ownPixels;
        foreach (var (sizePixels, sprite) in _sizes)
        {
            if (IsBetterFor(pixels, sizePixels, bestPixels))
            {
                (best, bestPixels) = (sprite, sizePixels);
            }
        }

        return best;
    }

    /// <summary>Whether an icon pixels large is drawn from a picture of candidatePixels over one of currentPixels: the exact size first, else the next larger, else the largest. The candidate wins a tie.</summary>
    public static bool IsBetterFor(int pixels, int candidatePixels, int currentPixels) =>
        candidatePixels >= pixels
            ? currentPixels < pixels || candidatePixels <= currentPixels
            : currentPixels < pixels && candidatePixels >= currentPixels;
}
