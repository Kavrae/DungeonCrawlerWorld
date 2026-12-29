using FontStashSharp;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SpriteFormat;
using Tests.Presentation.MapRendering;
using UIEngine.Fonts;
using UIEngine.Rendering;

namespace Tests.UIEngine.Rendering;

/// <summary>Which of a sprite's sizes an icon is drawn from: the one of exactly its size, else the next larger, else the largest, its own cell among them; and that the map never draws from one.</summary>
[TestClass]
[DoNotParallelize]
public sealed class SpriteSizesTests
{
    private const int MasterPixels = 128;

    private static readonly Guid SpriteId = new("b3f0a1de-0000-4000-8000-000000000002");
    private static readonly int[] SizesMade = [44, 16, 24];

    private static FontStashTextMeasurer Measurer => TestFonts.Shared.GetTextMeasurer(TestFonts.Shared.GetFont(12));

    internal sealed class RecordingTarget : ISpriteDrawTarget
    {
        public readonly List<(Texture2D Texture, Rectangle Destination, Rectangle Source)> Sprites = [];

        public void Draw(Texture2D texture, Rectangle destination, Rectangle? source, Color color, SpriteDrawStyle style) => Sprites.Add((texture, destination, source!.Value));

        public void Draw(Texture2D texture, Vector2 position, Rectangle? source, Color color, float rotation, Vector2 origin, Vector2 scale, SpriteEffects effects, SpriteDrawStyle style) => throw new AssertFailedException("The icon isn't turned.");

        public void FillRectangle(Rectangle destination, Color color, SpriteDrawStyle style) => throw new AssertFailedException("An icon has no rectangle.");

        public void FillRectangle(Vector2 position, Vector2 size, float rotation, Vector2 normalizedOrigin, Color color, SpriteDrawStyle style) => throw new AssertFailedException("An icon has no rectangle.");

        public void FillDisc(Vector2 centre, float radius, Color color, SpriteDrawStyle style) => throw new AssertFailedException("Nothing here draws a disc.");

        public void FillDiamond(Vector2 topLeft, Vector2 size, Color color, SpriteDrawStyle style) => throw new AssertFailedException("An icon has no diamond.");

        public Vector2 SnapToWholePixel(Vector2 position) => position;

        public void DrawString(SpriteFontBase font, string text, Vector2 position, Color color, SpriteDrawStyle style, GlyphSynthesis glyphSynthesis) => throw new AssertFailedException("The sprite is drawn, not its glyph.");

        public void DrawOutlinedString(SpriteFontBase font, string text, Vector2 position, Color fillColor, float alphaMultiplier, SpriteDrawStyle style) => throw new AssertFailedException("The sprite is drawn, not its glyph.");
    }

    private static string SheetPathOf(int pixels) => $"icons-{pixels}.png";

    /// <summary>A service holding one sprite, its own cell ownPixels large and sizes besides, and the texture standing in for each sheet that isn't among missing.</summary>
    private static (SpriteSheetService Service, SpriteView Sprite, Dictionary<int, Texture2D> Textures) SpriteWith(int[] sizes, int ownPixels = MasterPixels, int[]? missing = null)
    {
        var entry = new SpriteManifestEntry("Flame", [TestSpriteSheets.Cell(SheetPathOf(ownPixels), 1, 0)])
        {
            Id = SpriteId,
            Sizes = [.. sizes.Select(static pixels => new SpriteManifestSize(pixels, TestSpriteSheets.Cell(SheetPathOf(pixels), 1, 0)))],
        };
        var sheets = TestSpriteSheets.Of([.. sizes.Append(ownPixels).Select(static pixels => TestSpriteSheets.Sheet(SheetPathOf(pixels), pixels, pixels))]);
        var manifest = SpriteManifest.FromEntries([entry], sheets, global::Presentation.MapRendering.GameMapView.PlacementRules);
        Assert.IsEmpty(manifest.Problems);

        var service = new SpriteSheetService(null, "NoSuchSpritesheets", new SpriteManifestResolver(manifest));
        Assert.IsTrue(service.Sprites.TryGetFirst(SpriteId, out var sprite));
        var textures = sizes.Append(ownPixels).Except(missing ?? []).ToDictionary(static pixels => pixels, static _ => MapDrawRecording.TextureStandIn());
        foreach (var (pixels, texture) in textures)
        {
            (pixels == ownPixels ? sprite : sprite.Sizes!.For(pixels, ownPixels)!.Value).Sheet.Texture = texture;
        }

        return (service, sprite, textures);
    }

    private static (int Pixels, Rectangle Destination, Rectangle Source) Drawn(int[] sizes, float boxSize, SpriteFit fit = SpriteFit.Contain, bool small = false, int ownPixels = MasterPixels)
    {
        var (service, sprite, textures) = SpriteWith(sizes, ownPixels);
        var target = new RecordingTarget();
        if (small)
        {
            SpriteOrGlyphRenderer.DrawSmall(target, service, sprite, Measurer, "?", Color.White, new Vector2(10f, 20f), new Vector2(boxSize));
        }
        else
        {
            SpriteOrGlyphRenderer.Draw(target, service, sprite, Measurer, "?", Color.White, new Vector2(10f, 20f), new Vector2(boxSize), fit, Color.White);
        }

        var (texture, destination, source) = target.Sprites.Single();
        return (textures.Single(pair => pair.Value == texture).Key, destination, source);
    }

    [TestMethod]
    [DataRow(24, 24, DisplayName = "Exactly a size")]
    [DataRow(25, 44, DisplayName = "Between two sizes: the next larger")]
    [DataRow(10, 16, DisplayName = "Below every size: the smallest")]
    [DataRow(45, MasterPixels, DisplayName = "Above every size: the sprite's own cell")]
    public void AnIcon_IsDrawnFromTheSizeThatFitsItBest_AndFillsItsBox(int boxSize, int expectedPixels)
    {
        var (pixels, destination, source) = Drawn(SizesMade, boxSize);

        Assert.AreEqual(expectedPixels, pixels);
        Assert.AreEqual(new Rectangle(expectedPixels, 0, expectedPixels, expectedPixels), source);
        Assert.AreEqual(new Rectangle(10, 20, boxSize, boxSize), destination);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnIconExactlyASizeLarge_IsDrawnPixelForPixel(bool small)
    {
        var (_, destination, source) = Drawn(SizesMade, 24, small: small);

        Assert.AreEqual(source.Width, destination.Width);
        Assert.AreEqual(source.Height, destination.Height);
    }

    [TestMethod]
    [DataRow(32, 32, 32, DisplayName = "Exactly its own cell")]
    [DataRow(30, 32, 32, DisplayName = "Its own cell is the next larger")]
    [DataRow(40, 32, 44, DisplayName = "A size is the next larger")]
    [DataRow(48, 32, 44, DisplayName = "Above them all: the largest, a size")]
    public void ASpritesOwnCell_SmallerThanASize_IsChosenAsASizeIs(int boxSize, int ownPixels, int expectedPixels)
    {
        Assert.AreEqual(expectedPixels, Drawn([44], boxSize, ownPixels: ownPixels).Pixels);
        Assert.AreEqual(expectedPixels, Drawn([44], boxSize, small: true, ownPixels: ownPixels).Pixels);
    }

    [TestMethod]
    public void AnIconAFractionLargerThanASize_IsDrawnFromThatSize_SinceItCoversThatManyWholePixels()
    {
        var (pixels, destination, _) = Drawn(SizesMade, 24.4f);

        Assert.AreEqual(24, pixels);
        Assert.AreEqual(24, destination.Width);
    }

    [TestMethod]
    [DataRow(24, 24)]
    [DataRow(14, 16)]
    [DataRow(60, MasterPixels)]
    public void AnIconTheSizeOfText_IsDrawnFromTheSizeThatFitsItBest(int boxSize, int expectedPixels) =>
        Assert.AreEqual(expectedPixels, Drawn(SizesMade, boxSize, small: true).Pixels);

    [TestMethod]
    public void TheMap_DrawsTheSpritesOwnCell_WhateverItsSizes() =>
        Assert.AreEqual(MasterPixels, Drawn(SizesMade, 24, SpriteFit.Fill).Pixels);

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ASpriteWithNoSizes_IsDrawnFromItsOwnCell(bool small)
    {
        var (pixels, destination, _) = Drawn([], 24, small: small);

        Assert.AreEqual(MasterPixels, pixels);
        Assert.AreEqual(new Rectangle(10, 20, 24, 24), destination);
    }

    [TestMethod]
    public void ASizeWhoseSheetCantBeDrawn_LeavesTheSpritesOwnCell()
    {
        var (service, sprite, textures) = SpriteWith(SizesMade, missing: [24]);
        var target = new RecordingTarget();

        SpriteOrGlyphRenderer.Draw(target, service, sprite, Measurer, "?", Color.White, Vector2.Zero, new Vector2(24f), SpriteFit.Contain, Color.White);

        Assert.AreSame(textures[MasterPixels], target.Sprites.Single().Texture);
    }
}
