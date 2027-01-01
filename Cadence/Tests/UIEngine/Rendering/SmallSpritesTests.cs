using Microsoft.Xna.Framework;
using UIEngine.Rendering;

namespace Cadence.Tests.UIEngine.Rendering;

[TestClass]
public sealed class SmallSpritesTests
{
    [TestMethod]
    [DataRow(128, 128, 14, 14, 14)]
    [DataRow(79, 99, 14, 11, 14)]
    [DataRow(113, 40, 14, 14, 5)]
    [DataRow(200, 1, 14, 14, 1)]
    public void SizeOf_FillsTheSquareAlongTheLongerEdge(int paintedWidth, int paintedHeight, int squareSize, int expectedWidth, int expectedHeight) =>
        Assert.AreEqual(new Point(expectedWidth, expectedHeight), SmallSprites.SizeOf(new Point(paintedWidth, paintedHeight), squareSize));

    [TestMethod]
    [DataRow(14, 9)]
    [DataRow(8, 8)]
    public void SizeOf_AFigureThatAlreadyFits_IsNull(int paintedWidth, int paintedHeight) =>
        Assert.IsNull(SmallSprites.SizeOf(new Point(paintedWidth, paintedHeight), 14));

    [TestMethod]
    public void Shrink_WeighsEachPixelByHowMuchOfItIsCovered()
    {
        Color[] pixels = [new(255, 0, 0), new(0, 255, 0), new(0, 0, 255)];

        var shrunk = SmallSprites.Shrink(pixels, 3, new Rectangle(0, 0, 3, 1), new Point(2, 1));

        CollectionAssert.AreEqual(new[] { new Color(170, 85, 0), new Color(0, 85, 170) }, shrunk);
    }

    [TestMethod]
    public void Shrink_ATransparentPixel_AddsNoColor()
    {
        Color[] pixels = [new(200, 100, 0, 255), new(255, 255, 255, 0)];

        Assert.AreEqual(new Color(100, 50, 0, 128), SmallSprites.Shrink(pixels, 2, new Rectangle(0, 0, 2, 1), new Point(1, 1)).Single());
    }

    [TestMethod]
    public void Shrink_ReadsOnlyItsPartOfTheSheet()
    {
        var pixels = Enumerable.Repeat(Color.White, 6 * 6).ToArray();
        for (var row = 1; row < 5; row++)
        {
            for (var column = 2; column < 6; column++)
            {
                pixels[row * 6 + column] = Color.Blue;
            }
        }

        var shrunk = SmallSprites.Shrink(pixels, 6, new Rectangle(2, 1, 4, 4), new Point(3, 3));

        CollectionAssert.AreEqual(Enumerable.Repeat(Color.Blue, 9).ToArray(), shrunk);
    }

    [TestMethod]
    public void PlaceIn_StandsOnTheBottomEdge_OnWholePixels() =>
        Assert.AreEqual(new Vector2(102, 53), SmallSprites.PlaceIn(new Vector2(100, 50), new Vector2(14, 14), new Point(9, 11)));
}
