using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SpriteFormat;
using UIEngine.Rendering;

namespace Cadence.Tests.UIEngine.Rendering;

[TestClass]
public sealed class SpriteEffectQuadsTests
{
    [TestMethod]
    public void OnWholeScreenPixel_LandsTextsStartOnAWholePixel_OnceAHalfPixelDrawOffsetIsAdded()
    {
        var drawOffset = new Vector2(612.5f, 195.5f);

        var position = SpriteEffectQuads.OnWholeScreenPixel(new Vector2(3f, 7f), drawOffset);
        var onScreen = position + drawOffset;

        Assert.AreEqual(MathF.Round(onScreen.X), onScreen.X);
        Assert.AreEqual(MathF.Round(onScreen.Y), onScreen.Y);
        Assert.IsLessThanOrEqualTo(0.5f, MathF.Abs(onScreen.X - 615.5f));
        Assert.IsLessThanOrEqualTo(0.5f, MathF.Abs(onScreen.Y - 202.5f));
    }

    private const float Tolerance = 0.001f;
    private static readonly Rectangle Destination = new(10, 20, 32, 32);
    private static readonly Rectangle WholeCell = new(0, 0, 16, 16);

    private static SpriteEffectVertex[] RectangleQuad(Rectangle destination, Rectangle? source, Point textureSize, Color color = default, SpriteDrawStyle style = default, SpriteEffectClipRectangle? clip = null)
    {
        var corners = new SpriteEffectVertex[4];
        SpriteEffectQuads.Write(corners, new Vector2(destination.X, destination.Y), new Vector2(destination.Width, destination.Height), 0f, Vector2.Zero, SpriteEffectQuads.NormalizedSource(source, textureSize), color, SpriteEffects.None, style.ToVertexStyle(), clip ?? SpriteEffectClipRectangle.None);
        return corners;
    }

    /// <summary>The quad SpriteEffectBatch.Draw writes for SpriteRenderer's turned or flipped cell, from the same arguments SpriteBatch would be given.</summary>
    private static SpriteEffectVertex[] TransformedQuad(SpriteCellTransform transform)
    {
        var arguments = TransformedDrawArguments.For(transform, WholeCell, new Vector2(Destination.X, Destination.Y), new Vector2(Destination.Width, Destination.Height));
        var sourceSize = new Vector2(WholeCell.Width, WholeCell.Height);
        var corners = new SpriteEffectVertex[4];
        SpriteEffectQuads.Write(corners, arguments.Position, sourceSize * arguments.Scale, arguments.Rotation, arguments.Origin / sourceSize, SpriteEffectQuads.NormalizedSource(WholeCell, new Point(16, 16)), Color.White, arguments.Effects, default, SpriteEffectClipRectangle.None);
        return corners;
    }

    private static void AssertPosition(Vector2 expected, SpriteEffectVertex vertex, string corner)
    {
        Assert.AreEqual(expected.X, vertex.Position.X, Tolerance, $"{corner} x");
        Assert.AreEqual(expected.Y, vertex.Position.Y, Tolerance, $"{corner} y");
    }

    [TestMethod]
    public void RectangleDraw_CornersTopLeftTopRightBottomLeftBottomRight_OnTheDestination()
    {
        var corners = RectangleQuad(Destination, null, new Point(64, 64));

        AssertPosition(new Vector2(10, 20), corners[0], "top-left");
        AssertPosition(new Vector2(42, 20), corners[1], "top-right");
        AssertPosition(new Vector2(10, 52), corners[2], "bottom-left");
        AssertPosition(new Vector2(42, 52), corners[3], "bottom-right");
    }

    [TestMethod]
    public void RectangleDraw_SourceIsNormalizedByTheTexture()
    {
        var corners = RectangleQuad(Destination, new Rectangle(16, 32, 16, 8), new Point(64, 128));

        Assert.AreEqual(new Vector2(0.25f, 0.25f), corners[0].TextureCoordinate);
        Assert.AreEqual(new Vector2(0.5f, 0.25f), corners[1].TextureCoordinate);
        Assert.AreEqual(new Vector2(0.25f, 0.3125f), corners[2].TextureCoordinate);
        Assert.AreEqual(new Vector2(0.5f, 0.3125f), corners[3].TextureCoordinate);
    }

    [TestMethod]
    public void RectangleDraw_NoSource_IsTheWholeTexture()
    {
        var corners = RectangleQuad(Destination, null, new Point(64, 64));

        Assert.AreEqual(Vector2.Zero, corners[0].TextureCoordinate);
        Assert.AreEqual(Vector2.One, corners[3].TextureCoordinate);
    }

    [TestMethod]
    public void EveryCorner_CarriesTheColourAndTheStyle()
    {
        var colour = new Color(10, 20, 30, 40);
        var corners = RectangleQuad(Destination, null, new Point(64, 64), colour, SpriteDrawStyle.Plain);

        Assert.IsTrue(corners.All(corner => corner.Color == colour && corner.Style == SpriteDrawStyle.Plain.ToVertexStyle()));
    }

    /// <summary>A mode that reads away from its own texel stays half a texel inside its cell, whose neighbours are other sprites.</summary>
    [TestMethod]
    public void SourceBounds_AreHalfATexelInsideTheCell()
    {
        var textureSize = new Point(64, 32);

        var bounds = SpriteEffectSourceBounds.Within(SpriteEffectQuads.NormalizedSource(new Rectangle(16, 8, 16, 16), textureSize), textureSize);

        Assert.AreEqual(16.5f / 64f, bounds.Left / (float)short.MaxValue, Tolerance);
        Assert.AreEqual(8.5f / 32f, bounds.Top / (float)short.MaxValue, Tolerance);
        Assert.AreEqual(31.5f / 64f, bounds.Right / (float)short.MaxValue, Tolerance);
        Assert.AreEqual(23.5f / 32f, bounds.Bottom / (float)short.MaxValue, Tolerance);
    }

    [TestMethod]
    [DataRow(32f, 64f, 0)]
    [DataRow(64f, 64f, 0)]
    [DataRow(128f, 64f, 16)]
    [DataRow(256f, 64f, 32)]
    public void MipLevel_IsHowFarTheSourceIsShrunk(float sourcePixels, float drawnPixels, int expectedSixteenths) =>
        Assert.AreEqual((byte)expectedSixteenths, SpriteEffectVertexStyle.MipLevelOf(sourcePixels, drawnPixels));

    /// <summary>A picture near its own size is read whole; a larger one from the mip level its reads need, when it has any.</summary>
    [TestMethod]
    [DataRow(32f, 64f, true, 3)]
    [DataRow(64f, 64f, true, 3 + 16)]
    [DataRow(256f, 64f, true, 3 + 16 * 5)]
    [DataRow(256f, 64f, false, 3)]
    [DataRow(1e9f, 1f, true, 3 + 16 * 15)]
    public void Blur_PacksItsRadiusAndMipLevel(float sourcePixels, float drawnPixels, bool hasMipLevels, int expected) =>
        Assert.AreEqual((byte)expected, SpriteEffectVertexStyle.BlurParameterOf(3, sourcePixels, drawnPixels, hasMipLevels));

    /// <summary>What a grown quad showed stays where it was: the point a third of the way across the old source is still at the same place, plain, turned or flipped.</summary>
    [TestMethod]
    [DataRow(0f, SpriteEffects.None)]
    [DataRow(MathHelper.PiOver2, SpriteEffects.None)]
    [DataRow(0f, SpriteEffects.FlipHorizontally)]
    [DataRow(MathHelper.PiOver2, SpriteEffects.FlipVertically)]
    public void Grown_LeavesThePictureInPlace(float rotation, SpriteEffects effects)
    {
        var size = new Vector2(40, 60);
        var origin = new Vector2(0.5f, 0.25f);
        var source = new Vector4(0.25f, 0.5f, 0.125f, 0.25f);
        var plain = new SpriteEffectVertex[4];
        SpriteEffectQuads.Write(plain, new Vector2(100, 80), size, rotation, origin, source, Color.White, effects, default, SpriteEffectClipRectangle.None);

        var (grownSize, grownOrigin, grownSource) = SpriteEffectQuads.Grown(size, origin, source, 5f);
        var grown = new SpriteEffectVertex[4];
        SpriteEffectQuads.Write(grown, new Vector2(100, 80), grownSize, rotation, grownOrigin, grownSource, Color.White, effects, default, SpriteEffectClipRectangle.None);

        Assert.AreEqual(new Vector2(50, 70), grownSize);
        var texCoord = new Vector2(source.X + source.Z / 3f, source.Y + source.W / 3f);
        var expected = PositionShowing(plain, texCoord);
        var actual = PositionShowing(grown, texCoord);
        Assert.AreEqual(expected.X, actual.X, 0.01f);
        Assert.AreEqual(expected.Y, actual.Y, 0.01f);
    }

    private static Vector2 PositionShowing(SpriteEffectVertex[] corners, Vector2 texCoord)
    {
        static Vector2 PositionOf(SpriteEffectVertex corner) => new(corner.Position.X, corner.Position.Y);
        var across = (texCoord.X - corners[0].TextureCoordinate.X) / (corners[1].TextureCoordinate.X - corners[0].TextureCoordinate.X);
        var down = (texCoord.Y - corners[0].TextureCoordinate.Y) / (corners[2].TextureCoordinate.Y - corners[0].TextureCoordinate.Y);
        return PositionOf(corners[0]) + (PositionOf(corners[1]) - PositionOf(corners[0])) * across + (PositionOf(corners[2]) - PositionOf(corners[0])) * down;
    }

    /// <summary>The pattern of clods is laid out from the map's own tiles wherever on the map they are, west and north of its origin included.</summary>
    [TestMethod]
    public void ChurnsFirstTile_WrapsWithinOneRepeat()
    {
        Assert.AreEqual(new Vector2(1, 63), new SpriteEffectChurn(null, new Point(65, -1), 0f).WrappedFirstTile);
        Assert.AreEqual(Vector2.Zero, new SpriteEffectChurn(null, new Point(-128, 64), 0f).WrappedFirstTile);
    }

    /// <summary>SpriteBatch places an unrotated sprite at position minus its origin times its scale.</summary>
    [TestMethod]
    public void OriginAndScale_PlaceTheSpriteAsSpriteBatchDoes()
    {
        var corners = new SpriteEffectVertex[4];
        var origin = new Vector2(4, 2);
        var scale = new Vector2(2, 3);
        var sourceSize = new Vector2(16, 8);

        SpriteEffectQuads.Write(corners, new Vector2(100, 50), sourceSize * scale, 0f, origin / sourceSize, new Vector4(0, 0, 1, 1), Color.White, SpriteEffects.None, default, SpriteEffectClipRectangle.None);

        AssertPosition(new Vector2(100 - 4 * 2, 50 - 2 * 3), corners[0], "top-left");
        AssertPosition(new Vector2(100 - 8 + 32, 50 - 6 + 24), corners[3], "bottom-right");
    }

    /// <summary>A turned or flipped cell covers exactly the rectangle a plain one does (SpriteRenderer's promise), whichever way it is turned.</summary>
    [TestMethod]
    [DataRow(0, false, false)]
    [DataRow(90, false, false)]
    [DataRow(180, false, false)]
    [DataRow(270, false, false)]
    [DataRow(0, true, false)]
    [DataRow(0, false, true)]
    [DataRow(90, true, false)]
    [DataRow(270, false, true)]
    public void TransformedCell_CoversExactlyTheDestination(int rotation, bool flipHorizontal, bool flipVertical)
    {
        var corners = TransformedQuad(new SpriteCellTransform(rotation, flipHorizontal, flipVertical));

        Assert.AreEqual(Destination.Left, corners.Min(corner => corner.Position.X), Tolerance);
        Assert.AreEqual(Destination.Right, corners.Max(corner => corner.Position.X), Tolerance);
        Assert.AreEqual(Destination.Top, corners.Min(corner => corner.Position.Y), Tolerance);
        Assert.AreEqual(Destination.Bottom, corners.Max(corner => corner.Position.Y), Tolerance);
    }

    /// <summary>Which corner of the cell lands on the screen's top-left: flips swap texture coordinates, turns are clockwise on screen.</summary>
    [TestMethod]
    [DataRow(0, false, false, 0f, 0f)]
    [DataRow(0, true, false, 1f, 0f)]
    [DataRow(0, false, true, 0f, 1f)]
    [DataRow(90, false, false, 0f, 1f)]
    [DataRow(180, false, false, 1f, 1f)]
    [DataRow(270, false, false, 1f, 0f)]
    public void TransformedCell_ShowsTheExpectedCornerAtTheScreensTopLeft(int rotation, bool flipHorizontal, bool flipVertical, float expectedU, float expectedV)
    {
        var corners = TransformedQuad(new SpriteCellTransform(rotation, flipHorizontal, flipVertical));

        var screenTopLeft = corners.MinBy(corner => corner.Position.X + corner.Position.Y);

        Assert.AreEqual(expectedU, screenTopLeft.TextureCoordinate.X, Tolerance);
        Assert.AreEqual(expectedV, screenTopLeft.TextureCoordinate.Y, Tolerance);
    }

    [TestMethod]
    public void EveryCorner_CarriesTheClip()
    {
        var clip = SpriteEffectClipRectangle.From(new Rectangle(5, 6, 100, 50));
        var corners = RectangleQuad(Destination, null, new Point(64, 64), clip: clip);

        Assert.IsTrue(corners.All(corner => corner.Clip == clip));
        Assert.AreEqual(new SpriteEffectClipRectangle(5, 6, 105, 56), clip);
    }

    [TestMethod]
    public void ClipRectangle_BeyondAShort_IsClamped()
    {
        Assert.AreEqual(new SpriteEffectClipRectangle(short.MinValue, -5, short.MaxValue, 10), SpriteEffectClipRectangle.From(new Rectangle(-40000, -5, 80000, 15)));
    }

    [TestMethod]
    [DataRow(42, 20, 10, 10, true)]
    [DataRow(0, 0, 10, 20, true)]
    [DataRow(0, 0, 11, 21, false)]
    [DataRow(41, 51, 10, 10, false)]
    [DataRow(20, 30, 4, 4, false)]
    [DataRow(10, 52, 32, 8, true)]
    public void LiesOutside_OnlyWhenTheQuadMissesTheClipEntirely(int clipX, int clipY, int clipWidth, int clipHeight, bool expected)
    {
        var corners = RectangleQuad(Destination, null, new Point(64, 64));

        Assert.AreEqual(expected, SpriteEffectQuads.LiesOutside(corners, new Rectangle(clipX, clipY, clipWidth, clipHeight)));
    }

    [TestMethod]
    public void LiesOutside_ReadsATurnedQuadsCorners()
    {
        var corners = TransformedQuad(new SpriteCellTransform(90, false, false));

        Assert.IsFalse(SpriteEffectQuads.LiesOutside(corners, new Rectangle(Destination.Right - 1, Destination.Bottom - 1, 5, 5)));
        Assert.IsTrue(SpriteEffectQuads.LiesOutside(corners, new Rectangle(Destination.Right, Destination.Bottom, 5, 5)));
    }

    [TestMethod]
    public void RunLength_CountsOnlyTheSameObjectInARow()
    {
        var first = new object();
        var second = new object();
        object[] textures = [first, first, second, first];

        Assert.AreEqual(2, SpriteEffectQuads.RunLength<object>(textures, 0));
        Assert.AreEqual(1, SpriteEffectQuads.RunLength<object>(textures, 2));
        Assert.AreEqual(1, SpriteEffectQuads.RunLength<object>(textures, 3));
    }

    /// <summary>SpriteBatch's index pattern -- two triangles over each quad's four corners -- which its winding under the default cull mode assumes.</summary>
    [TestMethod]
    public void Indices_TwoTrianglesPerQuad_InSpriteBatchsOrder()
    {
        var indices = SpriteEffectQuads.Indices(2);

        CollectionAssert.AreEqual(new short[] { 0, 1, 2, 1, 3, 2, 4, 5, 6, 5, 7, 6 }, indices);
    }
}
