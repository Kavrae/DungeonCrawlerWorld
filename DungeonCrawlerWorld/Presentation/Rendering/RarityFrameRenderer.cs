using Game.Modules.Rarity;
using Microsoft.Xna.Framework;
using Presentation.UI.Chrome;
using UIEngine.Rendering;

namespace Presentation.Rendering;

/// <summary>The frame around an item's icon that says its rarity: the same for every kind of thing that has one, so the icon inside says only what the thing is.</summary>
public static class RarityFrameRenderer
{
    /// <summary>The largest an icon may be inside a frame and stay clear of its edges, as a fraction of the frame's size.</summary>
    private const float LargestIconFraction = 0.76f;

    /// <summary>The sizes icons are made at, smallest first.</summary>
    private static readonly int[] MadeIconSizes = [16, 24, 32, 36, 44];

    private const int FallbackThickness = 2;

    /// <summary>Draws rarity's frame over the area, or an outline in the rarity's colour when its sprite can't be drawn, and returns the area left inside it for the icon.</summary>
    public static (Vector2 TopLeft, Vector2 Size) Draw<TTarget>(TTarget target, SpriteSheetService spriteSheetService, ItemRarity rarity, Vector2 topLeft, Vector2 size, Color tint, float alpha = 1f)
        where TTarget : ISpriteDrawTarget
    {
        if (spriteSheetService.Sprites.FirstOrNull(PresentationSpriteIds.RarityFrames[rarity]) is { } frame && spriteSheetService.GetTexture(frame.Sheet) is { } texture)
        {
            SpriteRenderer.Draw(target, texture, frame.SourceRectangle, topLeft, size, SpriteFit.Fill, tint * alpha, frame.Transform);
        }
        else
        {
            var color = RarityChrome.ColorOf(rarity) * alpha;
            var (left, top, width, height) = ((int)topLeft.X, (int)topLeft.Y, (int)size.X, (int)size.Y);
            target.FillRectangle(new Rectangle(left, top, width, FallbackThickness), color, SpriteDrawStyle.Plain);
            target.FillRectangle(new Rectangle(left, top + height - FallbackThickness, width, FallbackThickness), color, SpriteDrawStyle.Plain);
            target.FillRectangle(new Rectangle(left, top + FallbackThickness, FallbackThickness, height - FallbackThickness * 2), color, SpriteDrawStyle.Plain);
            target.FillRectangle(new Rectangle(left + width - FallbackThickness, top + FallbackThickness, FallbackThickness, height - FallbackThickness * 2), color, SpriteDrawStyle.Plain);
        }

        return IconAreaWithin(topLeft, size);
    }

    /// <summary>The area a frame over topLeft and size leaves for the icon: the largest size icons are made at that clears the frame, a whole number of pixels in from each edge.</summary>
    public static (Vector2 TopLeft, Vector2 Size) IconAreaWithin(Vector2 topLeft, Vector2 size)
    {
        var largestIconSize = MathF.Min(size.X, size.Y) * LargestIconFraction;
        var iconSize = MathF.Floor(largestIconSize);
        foreach (var madeIconSize in MadeIconSizes)
        {
            if (madeIconSize <= largestIconSize)
            {
                iconSize = madeIconSize;
            }
        }

        var inset = new Vector2(MathF.Floor((size.X - iconSize) / 2f), MathF.Floor((size.Y - iconSize) / 2f));
        return (topLeft + inset, new Vector2(iconSize, iconSize));
    }
}
