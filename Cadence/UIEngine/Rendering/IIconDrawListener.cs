namespace UIEngine.Rendering;

/// <summary>Hears every icon drawn from a sprite, on the IconDraws channel.</summary>
public interface IIconDrawListener
{
    /// <summary>Icons drawn from now on belong to a window of windowType; null when no window is being drawn.</summary>
    void WindowDrawing(Type? windowType);

    /// <summary>sprite was drawn as an icon pixels large along its longer edge.</summary>
    /// <param name="drawnFrom">The picture it was drawn from: one of sprite's sizes, or sprite itself.</param>
    /// <param name="isPixelForPixel">Whether that picture was drawn at its own size rather than resized.</param>
    void IconDrawn(in SpriteView sprite, int pixels, in SpriteView drawnFrom, bool isPixelForPixel);
}
