using Microsoft.Xna.Framework;
using Presentation.Rendering;

namespace Tests.Presentation.Rendering;

[TestClass]
public sealed class RarityFrameRendererTests
{
    [TestMethod]
    [DataRow(32, 24)]
    [DataRow(36, 24)]
    [DataRow(44, 32)]
    [DataRow(16, 12)]
    public void TheIconInsideAFrame_IsAWholeSize_CentredOnWholePixels(int frameSize, int expectedIconSize)
    {
        var (topLeft, size) = RarityFrameRenderer.IconAreaWithin(new Vector2(10, 5), new Vector2(frameSize, frameSize));

        var inset = (frameSize - expectedIconSize) / 2;
        Assert.AreEqual(new Vector2(expectedIconSize, expectedIconSize), size);
        Assert.AreEqual(new Vector2(10 + inset, 5 + inset), topLeft);
    }
}
