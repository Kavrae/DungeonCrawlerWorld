using Microsoft.Xna.Framework;
using SpriteFormat;
using UIEngine.TileMaps;
using Workshop.Editing;
using Workshop.Sprites;

namespace Workshop.Tests.Browsing;

/// <summary>A sprite's sizes in the Sprites tab: added, pointed at a picture, removed and picked, and the sizes it is previewed at.</summary>
[TestClass]
public sealed class SpriteSizesTests
{
    private static readonly SpriteSheets Sheets = TestSpriteSheets.Of(
        TestSpriteSheets.Sheet("icons/@128.png", 128, 128),
        TestSpriteSheets.Sheet("icons/@44.png", 44, 44),
        TestSpriteSheets.Sheet("icons/@24.png", 24, 24),
        TestSpriteSheets.Sheet("other/@16.png"),
        TestSpriteSheets.Sheet("alone.png", 64, 64));

    private static SpriteManifestSize Size(int pixels) => new(pixels, TestSpriteSheets.Cell($"icons/@{pixels}.png", 3, 2));

    private static SpriteManifestEntry Icon(params SpriteManifestSize[] sizes) => new("Icon", [TestSpriteSheets.Cell("icons/@128.png", 3, 2)]) { Sizes = sizes };

    private static SpriteEntryView View(SpriteManifestEntry entry) => SpriteEntryView.Of(entry, Sheets, static _ => true, new ThreeQuarterProjection().PlacementRules);

    [TestMethod]
    public void AddingASize_TakesTheSmallestSheetOfTheSameArtItLacks_AtTheSameColumnAndRow_AndKeepsThemInOrder()
    {
        var first = SpritePartEdits.AddSize(Icon(Size(44)), Sheets);

        CollectionAssert.AreEqual(new[] { Size(24), Size(44) }, first.Entry!.Sizes.ToArray());
        Assert.AreEqual(SpriteCellSelection.OfSize(0), first.Selects);
        Assert.IsEmpty(View(first.Entry).Problems);
    }

    [TestMethod]
    public void AddingASize_WithNoSheetOfTheSameArtLeft_StartsAsTheSpritesOwnCell_OnlyOnce()
    {
        var added = SpritePartEdits.AddSize(Icon(Size(24), Size(44)), Sheets);

        Assert.AreEqual(Size(128), added.Entry!.Sizes[^1]);
        Assert.AreEqual(SpriteCellSelection.OfSize(2), added.Selects);
        Assert.IsTrue(SpritePartEdits.AddSize(added.Entry, Sheets).IsRefused);
    }

    [TestMethod]
    public void AddingASize_ToASpriteOfSeveralOptionsOrALinkedSet_IsRefused()
    {
        var cell = TestSpriteSheets.Cell("alone.png", 0, 0);

        Assert.IsTrue(SpritePartEdits.AddSize(new SpriteManifestEntry("Two", [cell, cell]), Sheets).IsRefused);
        Assert.IsTrue(SpritePartEdits.AddSize(new SpriteManifestEntry("Linked", [cell, cell, cell, cell], Linking: SpriteLinking.Horizontal), Sheets).IsRefused);
        Assert.IsTrue(SpritePartEdits.AddSize(new SpriteManifestEntry("Empty", []), Sheets).IsRefused);
    }

    [TestMethod]
    public void PlacingASize_PointsItAtTheCell_AndMakesItThatManyPixels_KeepingItsTint()
    {
        var entry = Icon(Size(24), new SpriteManifestSize(128, TestSpriteSheets.Cell("icons/@128.png", 3, 2, Tint: "#FF8800")));

        var placed = SpritePartEdits.PlaceSize(entry, 1, TestSpriteSheets.Cell("other/@16.png", 5, 1), Sheets);

        Assert.AreEqual(new SpriteManifestSize(16, TestSpriteSheets.Cell("other/@16.png", 5, 1, Tint: "#FF8800")), placed.Entry!.Sizes[0]);
        Assert.AreEqual(SpriteCellSelection.OfSize(0), placed.Selects);
    }

    [TestMethod]
    public void PlacingASize_AsLargeAsAnother_IsRefused_AndPlacingItOverItselfIsNot()
    {
        var entry = Icon(Size(24), Size(44));

        Assert.IsTrue(SpritePartEdits.PlaceSize(entry, 1, TestSpriteSheets.Cell("icons/@24.png", 0, 0), Sheets).IsRefused);
        Assert.IsFalse(SpritePartEdits.PlaceSize(entry, 1, TestSpriteSheets.Cell("icons/@44.png", 0, 0), Sheets).IsRefused);
    }

    [TestMethod]
    public void RemovingASize_SelectsTheNext_AndTheLastOneLeavesTheSpritesOwnCellSelected()
    {
        var one = SpritePartEdits.RemoveSize(Icon(Size(24), Size(44)), 0);

        CollectionAssert.AreEqual(new[] { Size(44) }, one.Entry!.Sizes.ToArray());
        Assert.AreEqual(SpriteCellSelection.OfSize(0), one.Selects);
        Assert.AreEqual(new SpriteCellSelection(0, 0), SpritePartEdits.RemoveSize(one.Entry, 0).Selects);
    }

    [TestMethod]
    public void ASpriteWithSizes_TakesNoSecondCell_AndIsMadeNoLinkedSetOrWall()
    {
        var entry = Icon(Size(24));

        Assert.IsTrue(SpritePartEdits.Place(entry, 0, null, TestSpriteSheets.Cell("alone.png", 0, 0)).IsRefused);
        Assert.IsTrue(SpritePartEdits.ChangeKind(entry, SpriteEntryKind.LinkedSet).IsRefused);
        Assert.IsTrue(SpritePartEdits.ChangeKind(entry, SpriteEntryKind.Wall).IsRefused);
        Assert.IsFalse(SpritePartEdits.ChangeKind(Icon(), SpriteEntryKind.LinkedSet).IsRefused);
    }

    [TestMethod]
    public void ASizeIsSelectedAsACellIs_ButIsNotCountedAmongThem()
    {
        var view = View(Icon(Size(24), Size(44)));
        var size = SpriteCellSelection.OfSize(1);

        Assert.AreEqual(Size(44).Cell, size.CellIn(view));
        Assert.AreEqual(size, SpriteCellSelection.Resolve(view, size));
        Assert.AreEqual("Size 44 px (2 of 2)", size.Describe(view));
        Assert.HasCount(1, SpriteCellSelection.AllOf(view));
        Assert.AreEqual(new SpriteCellSelection(0, 0), SpriteCellSelection.Resolve(view, SpriteCellSelection.OfSize(2)), "A size it no longer has leaves its first cell.");
        CollectionAssert.AreEqual(new[] { "icons/@128.png", "icons/@24.png", "icons/@44.png" }, view.SheetPaths.ToArray());
    }

    [TestMethod]
    public void CellAt_APathInsideASize_IsThatSize()
    {
        var path = ContentPath.Root.Key(SpriteContentCodecs.SizesKey).Element(1).Key(SpriteContentCodecs.SizeCellKey).Key(SpriteContentCodecs.ColumnKey);

        Assert.AreEqual(SpriteCellSelection.OfSize(1), Builders.Sprites.SpritesTab.CellAt(path));
    }

    [TestMethod]
    public void ThePreview_ShowsEverySizeItHasAndEverySizeTheGameDraws_EachWithWhatItIsDrawnFrom()
    {
        var shown = SpriteSizesPreview.SizesOf(Icon(Size(44), Size(24)), Sheets, [14, 24, 43, 80]);

        CollectionAssert.AreEqual(new SpriteSizeShown[] { new(14, 24), new(24, 24), new(43, 44), new(44, 44), new(80, 128), new(128, 128) }, shown.ToArray());
    }

    [TestMethod]
    public void ThePreview_CountsTheSpritesOwnCellAmongItsSizes()
    {
        var entry = new SpriteManifestEntry("Small", [TestSpriteSheets.Cell("icons/@24.png", 3, 2)]) { Sizes = [Size(44)] };

        var shown = SpriteSizesPreview.SizesOf(entry, Sheets, [20, 30, 80]);

        CollectionAssert.AreEqual(new SpriteSizeShown[] { new(20, 24), new(24, 24), new(30, 44), new(44, 44), new(80, 44) }, shown.ToArray());
    }

    [TestMethod]
    [DataRow(120)]
    [DataRow(360)]
    [DataRow(1000)]
    public void ThePreviewsPictures_AreInsideItsWidthAndHeight_AndNeverOverlap(int width)
    {
        var shown = SpriteSizesPreview.SizesOf(Icon(Size(44), Size(24)), Sheets, [14, 20, 24, 32, 43, 80]);
        var (positions, height) = SpriteSizesPreview.PositionsIn(shown, width);

        var pictures = shown.Zip(positions, static (size, position) => new Rectangle(position.X, position.Y - size.Pixels, size.Pixels, size.Pixels)).ToList();
        for (var index = 0; index < pictures.Count; index++)
        {
            Assert.IsGreaterThanOrEqualTo(0, pictures[index].Top);
            Assert.IsLessThanOrEqualTo(height, positions[index].Y);
            Assert.IsTrue(pictures[index].Width > width - 12 || pictures[index].Right <= width, $"{pictures[index]}");
            Assert.IsFalse(pictures.Skip(index + 1).Any(pictures[index].Intersects), $"{pictures[index]}");
        }
    }
}
