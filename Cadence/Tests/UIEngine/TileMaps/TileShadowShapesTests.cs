using SpriteFormat;
using UIEngine.TileMaps;

namespace Cadence.Tests.UIEngine.TileMaps;

[TestClass]
public sealed class TileShadowShapesTests
{
    private const byte Alone = 0;

    [TestMethod]
    public void AnOpenEdge_FadesOut_AndAJoinedOneStaysFull()
    {
        Assert.AreEqual(0f, TileShadowShapes.AlphaAt(1f, 0.5f, Alone), 0.001f);
        Assert.AreEqual(1f, TileShadowShapes.AlphaAt(0.5f, 0.5f, Alone), 0.001f);
        Assert.AreEqual(1f, TileShadowShapes.AlphaAt(1f, 0.5f, SpriteLinks.East), 0.001f);
        Assert.AreEqual(0f, TileShadowShapes.AlphaAt(1.01f, 0.5f, SpriteLinks.East), "Never past its tile.");
    }

    [TestMethod]
    [DataRow(false, 1f)]
    [DataRow(true, 0f)]
    public void AShape_IsTheTilesGroundAsTheProjectionDrawsIt(bool isIsometric, float expectedInTheCorner)
    {
        ITileProjection projection = isIsometric ? new IsometricProjection() : new ThreeQuarterProjection();
        const int JoinedAllRound = TileShadowShapes.ShapeCount - 1;

        var (alphas, height) = TileShadowShapes.ShapesFor(projection);

        float At(int x, int y) => alphas[y * TileShadowShapes.ShapeCount * TileShadowShapes.ShapeWidth + JoinedAllRound * TileShadowShapes.ShapeWidth + x];
        Assert.AreEqual(expectedInTheCorner, At(0, 0));
        Assert.AreEqual(1f, At(TileShadowShapes.ShapeWidth / 2, height / 2));
    }
}
