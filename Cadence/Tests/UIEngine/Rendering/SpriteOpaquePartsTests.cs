using Microsoft.Xna.Framework;
using SpriteFormat;
using UIEngine.Rendering;

namespace Cadence.Tests.UIEngine.Rendering;

/// <summary>The painted part of a sprite's cell: the box round its opaque pixels, and where it lands when the cell is drawn flipped or turned.</summary>
[TestClass]
public sealed class SpriteOpaquePartsTests
{
    [TestMethod]
    public void PaintedIn_IsTheBoxRoundTheOpaquePixels_IgnoringAFaintShadow()
    {
        var pixels = new Color[5 * 4];
        pixels[1 + 1 * 5] = Color.White;
        pixels[3 + 2 * 5] = Color.White;
        pixels[4 + 3 * 5] = new Color(0, 0, 0, 30);

        Assert.AreEqual(new Rectangle(1, 1, 3, 2), new SpritePaintMask(pixels, 5, 4).PaintedIn(new Rectangle(0, 0, 5, 4)));
    }

    [TestMethod]
    public void PaintedIn_AnEmptyCell_IsAllOfIt() =>
        Assert.AreEqual(new Rectangle(0, 0, 5, 4), new SpritePaintMask(new Color[20], 5, 4).PaintedIn(new Rectangle(0, 0, 5, 4)));

    [TestMethod]
    public void PaintedIn_ACellPartwayAcrossASheet_IsMeasuredFromTheCellsCorner()
    {
        const int Width = 70;
        var pixels = new Color[Width * 10];
        pixels[66 + 5 * Width] = Color.White;
        pixels[2 + 5 * Width] = Color.White;
        var mask = new SpritePaintMask(pixels, Width, 10);

        Assert.AreEqual(new Rectangle(2, 1, 1, 1), mask.PaintedIn(new Rectangle(64, 4, 6, 6)));
        Assert.AreEqual(new Rectangle(0, 0, 6, 6), mask.PaintedIn(new Rectangle(66, 4, 6, 6)), "A cell reaching off the sheet is all of it.");
    }

    [TestMethod]
    [DataRow(false, false, 0, 100, 200, 20, 40)]
    [DataRow(true, false, 0, 180, 200, 20, 40)]
    [DataRow(false, true, 0, 100, 260, 20, 40)]
    [DataRow(false, false, 180, 180, 260, 20, 40)]
    [DataRow(false, false, 90, 160, 200, 40, 20)]
    public void AreaOf_FollowsTheCellsFlipAndTurn(bool flipHorizontal, bool flipVertical, int rotation, int x, int y, int width, int height)
    {
        var transform = new SpriteCellTransform(rotation, flipHorizontal, flipVertical);

        var area = SpriteOpaqueParts.AreaOf(new Rectangle(0, 0, 2, 4), new Point(10, 10), transform, new Vector2(100, 200), new Vector2(100, 100));

        Assert.IsLessThanOrEqualTo(1, Math.Abs(area.X - x) + Math.Abs(area.Y - y), $"{area}");
        Assert.IsLessThanOrEqualTo(2, Math.Abs(area.Width - width) + Math.Abs(area.Height - height), $"{area}");
    }
}
