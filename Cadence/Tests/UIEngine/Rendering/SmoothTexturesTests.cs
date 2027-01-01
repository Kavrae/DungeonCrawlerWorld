using Microsoft.Xna.Framework;
using UIEngine.Rendering;

namespace Cadence.Tests.UIEngine.Rendering;

[TestClass]
public sealed class SmoothTexturesTests
{
    [TestMethod]
    public void HalfSize_AveragesEachTwoByTwoBlock()
    {
        Color[] pixels =
        [
            new(200, 0, 0, 255), new(0, 0, 0, 255), new(10, 10, 10, 0), new(30, 30, 30, 0),
            new(200, 0, 0, 255), new(0, 0, 0, 255), new(10, 10, 10, 0), new(30, 30, 30, 0),
        ];

        var (half, width, height) = SmoothTextures.HalfSize(pixels, 4, 2);

        Assert.AreEqual(2, width);
        Assert.AreEqual(1, height);
        Assert.AreEqual(new Color(100, 0, 0, 255), half[0]);
        Assert.AreEqual(new Color(20, 20, 20, 0), half[1]);
    }

    [TestMethod]
    public void HalfSize_OfAnOddEdge_AveragesOnlyThePixelsItCovers()
    {
        Color[] pixels = [new(90, 90, 90, 255), new(30, 30, 30, 255), new(0, 0, 0, 0)];

        var (half, width, height) = SmoothTextures.HalfSize(pixels, 3, 1);

        Assert.AreEqual(1, width);
        Assert.AreEqual(1, height);
        Assert.AreEqual(new Color(60, 60, 60, 255), half[0]);
    }

    [TestMethod]
    public void HalfSize_OfOnePixel_IsThatPixel()
    {
        var (half, width, height) = SmoothTextures.HalfSize([Color.Orange], 1, 1);

        Assert.AreEqual((1, 1), (width, height));
        Assert.AreEqual(Color.Orange, half[0]);
    }
}
