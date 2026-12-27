using Microsoft.Xna.Framework;
using SpriteFormat;
using Tests.Presentation.MapRendering;
using UIEngine.Fonts;
using UIEngine.Rendering;

namespace Tests.UIEngine.Rendering;

/// <summary>The report of the sizes icons are drawn at says which size each sprite was asked for, from which picture, and in which window.</summary>
[TestClass]
[DoNotParallelize]
public sealed class IconSizeRecorderTests
{
    private static readonly Guid SpriteId = new("b3f0a1de-0000-4000-8000-000000000003");

    private static FontStashTextMeasurer Measurer => TestFonts.Shared.GetTextMeasurer(TestFonts.Shared.GetFont(12));

    private static SpriteSheetService FlameAt24And128()
    {
        var entry = new SpriteManifestEntry("Flame", [TestSpriteSheets.Cell("large.png", 1, 0)]) { Id = SpriteId, Sizes = [new SpriteManifestSize(24, TestSpriteSheets.Cell("small.png", 1, 0))] };
        var sheets = TestSpriteSheets.Of(TestSpriteSheets.Sheet("large.png", 128, 128), TestSpriteSheets.Sheet("small.png", 24, 24));
        var service = new SpriteSheetService(null, "NoSuchSpritesheets", new SpriteManifestResolver(SpriteManifest.FromEntries([entry], sheets, global::Presentation.MapRendering.GameMapView.PlacementRules)));
        Assert.IsTrue(service.Sprites.TryGetFirst(SpriteId, out var sprite));
        sprite.Sheet.Texture = MapDrawRecording.TextureStandIn();
        sprite.Sizes!.For(24, 128)!.Value.Sheet.Texture = MapDrawRecording.TextureStandIn();
        return service;
    }

    private static string ReportOf(params (int Pixels, SpriteFit Fit)[] draws)
    {
        var service = FlameAt24And128();
        var recorder = new IconSizeRecorder();
        using (IconDraws.Channel.Subscribe(recorder))
        {
            recorder.WindowDrawing(typeof(IconSizeRecorderTests));
            foreach (var (pixels, fit) in draws)
            {
                SpriteOrGlyphRenderer.Draw(new SpriteSizesTests.RecordingTarget(), service, service.Sprites.FirstOrNull(SpriteId), Measurer, "?", Color.White, Vector2.Zero, new Vector2(pixels), fit, Color.White);
            }
        }

        return recorder.Report(service.Sprites);
    }

    [TestMethod]
    public void AnExactSize_IsReportedAsExact_AndNotAmongTheResized()
    {
        var report = ReportOf((24, SpriteFit.Contain));

        StringAssert.Matches(report, new(@"24\s+exact\s+1 sprite\s+IconSizeRecorderTests"));
        Assert.DoesNotContain("Flame", report);
    }

    [TestMethod]
    public void ASizeItLacks_IsReportedWithThePictureItWasResizedFrom()
    {
        var report = ReportOf((20, SpriteFit.Contain), (43, SpriteFit.Contain), (43, SpriteFit.Contain));

        StringAssert.Contains(report, "Flame: 20 from 24, 43 from 128");
    }

    [TestMethod]
    public void WhatTheMapStretchesOverItsTiles_IsNoIcon() =>
        Assert.DoesNotContain("Flame", ReportOf((20, SpriteFit.Fill)));

    [TestMethod]
    public void OnlyADrawUnlikeThoseBefore_IsNews()
    {
        var service = FlameAt24And128();
        var sprite = service.Sprites.FirstOrNull(SpriteId)!.Value;
        var recorder = new IconSizeRecorder();
        recorder.IconDrawn(sprite, 20, sprite, isPixelForPixel: false);
        Assert.IsTrue(recorder.HasNews);

        recorder.Report(service.Sprites);
        recorder.IconDrawn(sprite, 20, sprite, isPixelForPixel: false);

        Assert.IsFalse(recorder.HasNews);
    }
}
