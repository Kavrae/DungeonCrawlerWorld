using SpriteFormat;
using UIEngine.TileMaps;

namespace Cadence.Tests.EngineTests.SpriteManifestFormat;

/// <summary>A sprite's sizes in the Sprites table: written and read back, and the rules that leave a sprite out.</summary>
[TestClass]
public sealed class SpriteManifestSizesTests
{
    private static readonly SpriteSheets Sheets = TestSpriteSheets.Of(
        TestSpriteSheets.Sheet("128.png", 128, 128),
        TestSpriteSheets.Sheet("24.png", 24, 24),
        TestSpriteSheets.Sheet("16.png"),
        TestSpriteSheets.Sheet("tall.png", 64, 128),
        TestSpriteSheets.Sheet("tall-24.png", 12, 24));

    private static SpriteManifestCell Master => TestSpriteSheets.Cell("128.png", 0, 0);

    private static SpriteManifestSize Size(int pixels, string sheetPath) => new(pixels, TestSpriteSheets.Cell(sheetPath, 1, 2));

    private static SpriteManifestEntry Entry(IReadOnlyList<SpriteManifestSize> sizes, params SpriteManifestCell?[] cells) =>
        new("Icon", [.. cells]) { Id = SpriteManifestEntry.IdFor("Icon"), Sizes = sizes };

    private static SpriteManifest Load(SpriteManifestEntry entry) =>
        SpriteManifest.Read(SpriteManifest.Serialize([entry]), SpriteManifest.FileName, Sheets, new ThreeQuarterProjection().PlacementRules);

    private static void AssertLeftOut(SpriteManifestEntry entry, string expectedInProblem)
    {
        var manifest = Load(entry);

        Assert.IsEmpty(manifest.Entries);
        Assert.Contains(expectedInProblem, Assert.ContainsSingle(manifest.Problems));
    }

    [TestMethod]
    public void Sizes_AreWrittenAndReadBack_InTheirOrder()
    {
        SpriteManifestSize[] sizes = [Size(24, "24.png"), Size(16, "16.png")];

        var manifest = Load(Entry(sizes, Master));

        Assert.IsEmpty(manifest.Problems);
        CollectionAssert.AreEqual(sizes, manifest.Entries.Single().Sizes.ToArray());
    }

    [TestMethod]
    public void ASpriteWithNoSizes_OmitsTheField()
    {
        Assert.DoesNotContain($"\"{SpriteContentCodecs.SizesKey}\"", SpriteManifest.Serialize([Entry([], Master)]));
        Assert.IsEmpty(Load(Entry([], Master)).Entries.Single().Sizes);
    }

    [TestMethod]
    public void ATallSpritesSize_IsItsLongerEdge() =>
        Assert.IsEmpty(Load(Entry([Size(24, "tall-24.png")], TestSpriteSheets.Cell("tall.png", 0, 0))).Problems);

    [TestMethod]
    public void ASizeListedTwice_LeavesTheSpriteOut() => AssertLeftOut(Entry([Size(24, "24.png"), Size(24, "24.png")], Master), "two 24 px sizes");

    [TestMethod]
    public void ACellOfAnotherSize_LeavesTheSpriteOut() => AssertLeftOut(Entry([Size(32, "24.png")], Master), "a 32 px size whose cell is 24x24");

    [TestMethod]
    public void ACellOfAnotherShape_LeavesTheSpriteOut() => AssertLeftOut(Entry([Size(24, "tall-24.png")], Master), "isn't the shape");

    [TestMethod]
    public void ACellOnASheetNoRecordHolds_LeavesTheSpriteOut() => AssertLeftOut(Entry([Size(24, "gone.png")], Master), "no Sheets record holds");

    [TestMethod]
    public void SizesOnALinkedSet_LeaveTheSpriteOut() =>
        AssertLeftOut(Entry([Size(24, "24.png")], Master, Master, Master, Master) with { Linking = SpriteLinking.Horizontal }, "linked set or a wall");

    [TestMethod]
    public void SizesOnAWall_LeaveTheSpriteOut() =>
        AssertLeftOut(Entry([Size(24, "24.png")], TestSpriteSheets.Cell("16.png", 0, 0)) with { Top = new SpriteManifestPart([TestSpriteSheets.Cell("16.png", 0, 0)]) }, "linked set or a wall");

    [TestMethod]
    public void SizesOnASpriteOfSeveralOptions_LeaveItOut() => AssertLeftOut(Entry([Size(24, "24.png")], Master, Master), "exactly one cell");

    [TestMethod]
    public void AllCells_HoldsTheSizesCells() =>
        CollectionAssert.AreEqual(new[] { Master, Size(24, "24.png").Cell }, Entry([Size(24, "24.png")], Master).AllCells.ToArray());
}
