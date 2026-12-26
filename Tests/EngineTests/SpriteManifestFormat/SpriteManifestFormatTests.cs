using System.Collections.Concurrent;
using System.Text.Json;
using SpriteFormat;
using UIEngine.TileMaps;

namespace Tests.EngineTests.SpriteManifestFormat;

[TestClass]
public sealed class SpriteManifestFormatTests
{
    /// <summary>The one problem parsing reported, for an entry it left out.</summary>
    private static string SingleProblem(SpriteManifest manifest)
    {
        Assert.HasCount(1, manifest.Problems);
        return manifest.Problems[0];
    }

    private const string Sheet = "sheet.png";

    /// <summary>A Sprites table holding entries, each given an id of its own (by name and place, so a repeated name is still its own record).</summary>
    private static string ManifestJson(params SpriteManifestEntry[] entries) =>
        SpriteManifest.Serialize(entries.Select((entry, index) => entry with { Id = SpriteManifestEntry.IdFor($"{entry.Name}#{index}") }));

    private static readonly ConcurrentDictionary<string, SpriteSheetRecord> SheetsUsed = new([new(Sheet, TestSpriteSheets.Sheet(Sheet))]);

    /// <summary>The 16x16 sheet and every sized one a test has asked for (SizedCell).</summary>
    private static SpriteSheets AllSheets => TestSpriteSheets.Of([.. SheetsUsed.Values]);

    /// <summary>A cell on a sheet of width x height cells, one sheet per size.</summary>
    private static SpriteManifestCell SizedCell(int column, int row, int width, int height)
    {
        var path = $"sheet-{width}x{height}.png";
        SheetsUsed.TryAdd(path, TestSpriteSheets.Sheet(path, width, height));
        return TestSpriteSheets.Cell(path, column, row);
    }

    private static SpriteSheetRecord SheetOf(SpriteManifestCell cell) => AllSheets.SheetOf(cell)!;

    private static SpriteManifest ParseTable(string table) => SpriteManifest.Read(table, SpriteManifest.FileName, AllSheets, new ThreeQuarterProjection().PlacementRules);

    /// <summary>The one record line of a table of entry alone.</summary>
    private static string RecordLine(SpriteManifestEntry entry) => ManifestJson(entry).Split('\n')[1];

    private static SpriteManifestEntry PlacedEntry(string name, int sourceWidth, int sourceHeight, int pixelsPerTile, int? pivotX = null, int? pivotY = null) =>
        new(name, [SizedCell(0, 0, sourceWidth, sourceHeight)], pixelsPerTile, pivotX, pivotY);

    private static List<SpriteManifestCell?> Cells(int count) =>
        [.. Enumerable.Range(0, count).Select(index => TestSpriteSheets.Cell(Sheet, index, 0))];

    private static SpriteManifestEntry ParsedEntry(string json, string name) =>
        ParseTable(json).TryGetEntry(name, out var entry) ? entry : throw new AssertFailedException($"No entry '{name}' was parsed.");

    [TestMethod]
    public void Deserialize_EntryWithoutNewFields_ReadsAsOneByOneUnplacedUnlinked()
    {
        var entry = ParsedEntry(ManifestJson(new SpriteManifestEntry("Old", [TestSpriteSheets.Cell(Sheet, 2, 3)])), "Old");
        var cell = entry.Cells.Single()!;

        Assert.AreEqual(1, cell.EffectiveColumnSpan);
        Assert.AreEqual(1, cell.EffectiveRowSpan);
        Assert.AreEqual(new SpriteSourceRectangle(32, 48, 16, 16), cell.SourceRectangleOn(SheetOf(cell)));
        Assert.IsNull(entry.PlacementFor(cell, SheetOf(cell)));
        Assert.AreEqual(SpriteLinking.None, entry.Linking);
    }

    [TestMethod]
    public void Serialize_APlainEntry_WritesOnlyItsIdNameAndCellPositions()
    {
        var entry = new SpriteManifestEntry("Old", [TestSpriteSheets.Cell(Sheet, 2, 3)]);

        var line = RecordLine(entry);

        Assert.AreEqual($$"""{"id":"{{Engine.Content.ContentGuid.Format(SpriteManifestEntry.IdFor("Old#0"))}}","n":"Old","c":[{"sh":"{{Engine.Content.ContentGuid.Format(SpriteSheetRecord.IdFor(Sheet))}}","x":2,"y":3}]}""", line);
    }

    [TestMethod]
    public void Serialize_ACellOnASheetOfAnotherSize_WritesNoSize_ItsSheetHoldsIt()
    {
        var line = RecordLine(new SpriteManifestEntry("Big", [SizedCell(0, 0, 24, 32)]));

        Assert.DoesNotContain("\"w\"", line);
        Assert.DoesNotContain("\"h\"", line);
    }

    [TestMethod]
    public void Serialize_AnUnfinishedLinkedSet_WritesItsEmptySlotsAsNullInPlace()
    {
        List<SpriteManifestCell?> cells = [.. Cells(16)];
        cells[3] = null;
        cells[15] = null;

        var parsed = ParsedEntry(ManifestJson(new SpriteManifestEntry("Unfinished", cells, Linking: SpriteLinking.Cardinal)), "Unfinished");

        CollectionAssert.AreEqual(cells, parsed.Cells);
    }

    [TestMethod]
    public void Serialize_VariantWeights_RoundTrip()
    {
        var entry = new SpriteManifestEntry("Weighted", Cells(32), Linking: SpriteLinking.Cardinal, VariantWeights: [70, 30]);

        var parsed = ParsedEntry(ManifestJson(entry), "Weighted");

        CollectionAssert.AreEqual(new[] { 70, 30 }, parsed.VariantWeights);
    }

    [TestMethod]
    public void Serialize_PlacementSpansAndLinking_RoundTrip()
    {
        var original = new SpriteManifestEntry(
            "Linked",
            [.. Cells(16).Select(cell => cell! with { ColumnSpan = 2, RowSpan = 3 })],
            PixelsPerTile: 32,
            PivotX: 16,
            PivotY: 48,
            Linking: SpriteLinking.Cardinal,
            ColumnSpan: 2,
            RowSpan: 3);

        var json = ManifestJson(original);
        var roundTripped = ParsedEntry(json, "Linked");

        StringAssert.Contains(json, "\"lk\":\"Cardinal\"");
        Assert.AreEqual(32, roundTripped.PixelsPerTile);
        Assert.AreEqual(16, roundTripped.PivotX);
        Assert.AreEqual(48, roundTripped.PivotY);
        Assert.AreEqual(SpriteLinking.Cardinal, roundTripped.Linking);
        Assert.AreEqual(2, roundTripped.ColumnSpan);
        Assert.AreEqual(3, roundTripped.RowSpan);
        CollectionAssert.AreEqual(original.Cells, roundTripped.Cells);
    }

    [TestMethod]
    public void Parse_AnUndeclaredKey_LeavesTheRecordOutAtItsLine()
    {
        var table = ManifestJson(new SpriteManifestEntry("Good", Cells(1)), new SpriteManifestEntry("Odd", Cells(1)));
        var lines = table.Split('\n');
        var oddLine = Array.FindIndex(lines, line => line.Contains("\"Odd\""));
        lines[oddLine] = lines[oddLine].Replace("}]}", "}],\"lg\":\"stone-wall\"}");

        var manifest = ParseTable(string.Join('\n', lines));

        Assert.AreEqual("Good", manifest.Entries.Single().Name);
        StringAssert.Contains(SingleProblem(manifest), $"{SpriteManifest.FileName}:{oddLine + 1}");
    }

    [TestMethod]
    public void SourceRectangle_TwoByOneSpan_IsTwoCellsWideFromItsOriginCell()
    {
        var cell = TestSpriteSheets.Cell(Sheet, 3, 2, ColumnSpan: 2, RowSpan: 1);

        Assert.AreEqual(new SpriteSourceRectangle(48, 32, 32, 16), cell.SourceRectangleOn(SheetOf(cell)));
    }

    [TestMethod]
    public void PlacementFor_NoPivot_DefaultsToTheCellsBottomCentre()
    {
        var entry = PlacedEntry("Tall", 32, 64, 32);

        Assert.AreEqual(new SpritePlacement(32, 16, 64), entry.PlacementFor(entry.Cells[0]!, SheetOf(entry.Cells[0]!)));
    }

    [TestMethod]
    [DataRow(15)]
    [DataRow(17)]
    [DataRow(0)]
    public void Parse_LinkedEntryNotAMultipleOfSixteen_LeavesItOutNamingTheEntry(int cellCount)
    {
        var json = ManifestJson(new SpriteManifestEntry("Broken-Top", Cells(cellCount), Linking: SpriteLinking.Cardinal));

        var problem = SingleProblem(ParseTable(json));

        StringAssert.Contains(problem, "'Broken-Top'");
    }

    [TestMethod]
    [DataRow(16)]
    [DataRow(32)]
    public void Parse_LinkedEntryInWholeSetsOfSixteen_Loads(int cellCount)
    {
        var json = ManifestJson(new SpriteManifestEntry("Top", Cells(cellCount), Linking: SpriteLinking.Cardinal));

        Assert.HasCount(cellCount, ParsedEntry(json, "Top").Cells);
    }

    [TestMethod]
    public void Serialize_RotationAndFlips_RoundTripAndAreOmittedWhenUnset()
    {
        var transformed = TestSpriteSheets.Cell(Sheet, 1, 1, Rotation: 90, FlipHorizontal: true);
        var plainJson = RecordLine(new SpriteManifestEntry("Plain", [TestSpriteSheets.Cell(Sheet, 1, 1)]));

        var json = ManifestJson(new SpriteManifestEntry("Turned", [transformed]));
        var roundTripped = ParsedEntry(json, "Turned").Cells.Single();

        Assert.AreEqual(transformed, roundTripped);
        Assert.DoesNotContain("\"rot\"", plainJson);
        Assert.DoesNotContain("\"fh\"", plainJson);
        Assert.DoesNotContain("\"fv\"", plainJson);
    }

    [TestMethod]
    [DataRow(45)]
    [DataRow(360)]
    [DataRow(-90)]
    public void Parse_RotationNotAQuarterTurn_LeavesItOutNamingTheEntry(int rotation)
    {
        var json = ManifestJson(new SpriteManifestEntry("Askew", [TestSpriteSheets.Cell(Sheet, 0, 0, Rotation: rotation)]));

        var problem = SingleProblem(ParseTable(json));

        StringAssert.Contains(problem, "'Askew'");
    }

    [TestMethod]
    [DataRow(90)]
    [DataRow(270)]
    public void Parse_QuarterTurnOfANonSquareCell_LeavesItOutNamingTheEntry(int rotation)
    {
        var json = ManifestJson(new SpriteManifestEntry("Lanky", [TestSpriteSheets.Cell(Sheet, 0, 0, RowSpan: 2, Rotation: rotation)]));

        var problem = SingleProblem(ParseTable(json));

        StringAssert.Contains(problem, "'Lanky'");
    }

    [TestMethod]
    public void Parse_HalfTurnOfANonSquareCell_Loads()
    {
        var json = ManifestJson(new SpriteManifestEntry("Upended", [TestSpriteSheets.Cell(Sheet, 0, 0, RowSpan: 2, Rotation: 180, FlipVertical: true)]));

        Assert.IsTrue(ParseTable(json).TryGetEntry("Upended", out _));
    }

    private static SpriteManifestEntry Wall(string name, int faceHeightPixels, int topHeightPixels, int pixelsPerTile = 16) =>
        new(
            name,
            [SizedCell(0, 0, 16, faceHeightPixels)],
            PixelsPerTile: pixelsPerTile,
            Top: new SpriteManifestPart([.. Enumerable.Range(0, 16).Select(index => (SpriteManifestCell?)SizedCell(index, 0, 16, topHeightPixels))], PixelsPerTile: pixelsPerTile, Linking: SpriteLinking.Cardinal));

    [TestMethod]
    public void Serialize_WallTop_RoundTripsAndIsOmittedWithoutOne()
    {
        var wall = Wall("Stone", 32, 16);

        var parsed = ParsedEntry(ManifestJson(wall), "Stone");

        Assert.AreEqual(SpriteLinking.Cardinal, parsed.Top!.Linking);
        CollectionAssert.AreEqual(wall.Top!.Cells, parsed.Top.Cells);
        Assert.DoesNotContain("\"top\"", RecordLine(new SpriteManifestEntry("Plain", Cells(1))));
    }

    [TestMethod]
    [DataRow(16, 1)]
    [DataRow(32, 2)]
    [DataRow(24, 2)]
    public void HeightRows_PlacedFace_CountsEveryRowItReaches(int faceHeightPixels, int expectedRows)
    {
        Assert.AreEqual(expectedRows, Wall("Stone", faceHeightPixels, 16).Face.HeightRows(AllSheets));
    }

    [TestMethod]
    public void HeightRows_StretchedFace_IsOneRow()
    {
        Assert.AreEqual(1, new SpriteManifestPart([TestSpriteSheets.Cell(Sheet, 0, 0, RowSpan: 3)]).HeightRows(AllSheets));
    }

    [TestMethod]
    [DataRow(16, 16)]
    [DataRow(32, 16)]
    [DataRow(16, 32)]
    public void Parse_WallWhoseFaceAndTopFitThreeRows_Loads(int faceHeightPixels, int topHeightPixels)
    {
        var json = ManifestJson(Wall("Stone", faceHeightPixels, topHeightPixels));

        Assert.IsNotNull(ParsedEntry(json, "Stone").Top);
    }

    [TestMethod]
    [DataRow(48, 16)]
    [DataRow(32, 32)]
    public void Parse_WallWhoseFaceAndTopPassThreeRows_LeavesItOutNamingTheTop(int faceHeightPixels, int topHeightPixels)
    {
        var json = ManifestJson(Wall("Tower", faceHeightPixels, topHeightPixels));

        var problem = SingleProblem(ParseTable(json));

        StringAssert.Contains(problem, "'Tower' (top");
    }

    [TestMethod]
    public void Parse_StretchedTopOnAThreeRowFace_LeavesItOut()
    {
        var wall = new SpriteManifestEntry(
            "Tall",
            [SizedCell(0, 0, 16, 48)],
            PixelsPerTile: 16,
            Top: new SpriteManifestPart([TestSpriteSheets.Cell(Sheet, 1, 0)]));

        var problem = SingleProblem(ParseTable(ManifestJson(wall)));

        StringAssert.Contains(problem, "on a 3-row face");
    }

    [TestMethod]
    public void Parse_UnfinishedWallTop_LoadsWithEmptySlots()
    {
        var wall = Wall("Stone", 16, 16);
        wall.Top!.Cells[5] = null;

        var parsed = ParsedEntry(ManifestJson(wall), "Stone");

        Assert.IsNull(parsed.Top!.Cells[5]);
    }

    private static SpriteManifestEntry WallWithFace(List<SpriteManifestCell?> faceCells) =>
        new("Stone", faceCells, Linking: SpriteLinking.Horizontal, Top: Wall("Stone", 16, 16).Top);

    [TestMethod]
    public void Parse_HorizontalFaceWithOnlyItsStandalonePiece_Loads()
    {
        var faceCells = Cells(4);
        faceCells[SpriteLinks.HorizontalEast] = null;
        faceCells[SpriteLinks.HorizontalWest] = null;
        faceCells[SpriteLinks.HorizontalEast | SpriteLinks.HorizontalWest] = null;

        var entry = ParsedEntry(ManifestJson(WallWithFace(faceCells)), "Stone");

        Assert.AreEqual(SpriteLinking.Horizontal, entry.Linking);
    }

    [TestMethod]
    public void Parse_HorizontalFaceMissingAStandalonePiece_LeavesItOutNamingTheSet()
    {
        var faceCells = Cells(8);
        faceCells[4 + SpriteLinks.Standalone] = null;

        var problem = SingleProblem(ParseTable(ManifestJson(WallWithFace(faceCells))));

        StringAssert.Contains(problem, "'Stone'");
        StringAssert.Contains(problem, "variant set 2");
    }

    [TestMethod]
    [DataRow(3)]
    [DataRow(5)]
    public void Parse_HorizontalFaceNotInWholeSetsOfFour_LeavesItOut(int cellCount)
    {
        SingleProblem(ParseTable(ManifestJson(WallWithFace(Cells(cellCount)))));
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(SpriteLinks.HorizontalEast, SpriteLinks.HorizontalEast)]
    [DataRow(SpriteLinks.HorizontalWest, SpriteLinks.HorizontalWest)]
    [DataRow(SpriteLinks.HorizontalEast | SpriteLinks.HorizontalWest, SpriteLinks.HorizontalEast | SpriteLinks.HorizontalWest)]
    public void CellIndexFor_HorizontalWithEveryPiece_PicksThePieceForTheMask(int mask, int expectedIndex)
    {
        var part = new SpriteManifestPart(Cells(4), Linking: SpriteLinking.Horizontal);

        Assert.AreEqual(expectedIndex, SpriteLinks.CellIndexFor(part, 0, mask));
    }

    [TestMethod]
    [DataRow(SpriteLinks.HorizontalEast)]
    [DataRow(SpriteLinks.HorizontalWest)]
    [DataRow(SpriteLinks.HorizontalEast | SpriteLinks.HorizontalWest)]
    public void CellIndexFor_HorizontalPieceMissing_FallsBackToStandalone(int mask)
    {
        var cells = Cells(8);
        cells[4 + mask] = null;
        var part = new SpriteManifestPart(cells, Linking: SpriteLinking.Horizontal);

        Assert.AreEqual(4 + SpriteLinks.Standalone, SpriteLinks.CellIndexFor(part, 1, mask));
    }

    [TestMethod]
    public void CellIndexFor_CardinalPieceMissing_FallsBackToFullyJoined()
    {
        var cells = Cells(16);
        cells[SpriteLinks.North | SpriteLinks.East] = null;
        var part = new SpriteManifestPart(cells, Linking: SpriteLinking.Cardinal);

        Assert.AreEqual(15, SpriteLinks.CellIndexFor(part, 0, SpriteLinks.North | SpriteLinks.East));
    }

    [TestMethod]
    public void CellIndexFor_VariantSetWrapsByTheSetCount()
    {
        var part = new SpriteManifestPart(Cells(8), Linking: SpriteLinking.Horizontal);

        Assert.AreEqual(4 + SpriteLinks.HorizontalWest, SpriteLinks.CellIndexFor(part, 3, SpriteLinks.HorizontalWest));
    }

    [TestMethod]
    [DataRow("#FF8000", 255, 128, 0, 255)]
    [DataRow("#ff800040", 255, 128, 0, 64)]
    public void SpriteTint_TryParse_ReadsRgbAndRgba(string text, int red, int green, int blue, int alpha)
    {
        Assert.IsTrue(SpriteTint.TryParse(text, out var tint));
        Assert.AreEqual(new SpriteColor((byte)red, (byte)green, (byte)blue, (byte)alpha), tint);
    }

    [TestMethod]
    [DataRow("FF8000")]
    [DataRow("#FF80")]
    [DataRow("#GG8000")]
    [DataRow("#FF80001")]
    public void SpriteTint_TryParse_RefusesAnythingElse(string text)
    {
        Assert.IsFalse(SpriteTint.TryParse(text, out _));
    }

    [TestMethod]
    public void SpriteTint_Format_RoundTripsThroughTryParse()
    {
        foreach (var tint in new[] { new SpriteColor(18, 52, 86), new SpriteColor(18, 52, 86, 120) })
        {
            Assert.IsTrue(SpriteTint.TryParse(SpriteTint.Format(tint), out var parsed));
            Assert.AreEqual(tint, parsed);
        }
    }

    [TestMethod]
    public void SpriteTint_Multiply_MultipliesEachChannel_AndWhiteChangesNothing()
    {
        var tint = new SpriteColor(200, 100, 50, 255);

        Assert.AreEqual(tint, SpriteTint.Multiply(SpriteColor.White, tint));
        Assert.AreEqual(new SpriteColor(100, 50, 25, 255), SpriteTint.Multiply(new SpriteColor(128, 128, 128, 255), tint));
        Assert.AreEqual(new SpriteColor(0, 0, 0, 0), SpriteTint.Multiply(new SpriteColor(0, 0, 0, 0), tint));
    }

    [TestMethod]
    public void Parse_ATintedCell_RoundTripsItsTint_AndAnUntintedOneWritesNone()
    {
        var tinted = TestSpriteSheets.Cell(Sheet, 0, 0, Tint: "#80C0FF");

        var parsed = ParseTable(ManifestJson(new SpriteManifestEntry("Mossy", [tinted]))).Entries.Single().Cells.Single()!;

        Assert.AreEqual("#80C0FF", parsed.Tint);
        Assert.AreEqual(new SpriteColor(128, 192, 255), parsed.TintColor);
        Assert.DoesNotContain("\"tn\"", RecordLine(new SpriteManifestEntry("Plain", Cells(1))));
    }

    [TestMethod]
    [DataRow("blue")]
    [DataRow("#12345")]
    public void FromEntries_AMalformedTint_LeavesItOutNamingTheEntry_AndTheTableRefusesToWriteIt(string tint)
    {
        var smudged = new SpriteManifestEntry("Smudged", [TestSpriteSheets.Cell(Sheet, 0, 0, Tint: tint)]);

        var problem = SingleProblem(SpriteManifest.FromEntries([smudged], AllSheets, new ThreeQuarterProjection().PlacementRules));

        StringAssert.Contains(problem, "'Smudged'");
        Assert.ThrowsExactly<InvalidOperationException>(() => ManifestJson(smudged));
    }

    [TestMethod]
    public void Read_ADisabledRecord_ResolvesItsGuidToItsReplacement_AndOneWithNoneToNothing()
    {
        var kept = new SpriteManifestEntry("Kept", Cells(1)) { Id = SpriteManifestEntry.IdFor("Kept") };
        var retired = SpriteManifestEntry.IdFor("Retired");
        var dropped = SpriteManifestEntry.IdFor("Dropped");
        var table = string.Join('\n',
            Engine.Content.ContentTable.Header(SpriteManifest.TableName),
            Engine.Content.ContentTable.WriteLine(kept, SpriteManifest.Types),
            Engine.Content.ContentTable.WriteDisabled(new SpriteManifestEntry("Retired", Cells(1)) { Id = retired }, kept.Id, SpriteManifest.Types),
            Engine.Content.ContentTable.WriteDisabled(new SpriteManifestEntry("Dropped", Cells(1)) { Id = dropped }, null, SpriteManifest.Types),
            string.Empty);

        var manifest = ParseTable(table);

        Assert.IsTrue(manifest.TryGetEntry(retired, out var resolved));
        Assert.AreEqual("Kept", resolved.Name);
        Assert.IsFalse(manifest.TryGetEntry(dropped, out _));
        Assert.IsFalse(manifest.TryGetEntry("Retired", out _));
        Assert.AreEqual("Kept", manifest.Entries.Single().Name);
    }

    [TestMethod]
    public void Read_ACycleOfReplacements_IsAMiss()
    {
        var first = SpriteManifestEntry.IdFor("First");
        var second = SpriteManifestEntry.IdFor("Second");
        var table = string.Join('\n',
            Engine.Content.ContentTable.Header(SpriteManifest.TableName),
            Engine.Content.ContentTable.WriteDisabled(new SpriteManifestEntry("First", Cells(1)) { Id = first }, second, SpriteManifest.Types),
            Engine.Content.ContentTable.WriteDisabled(new SpriteManifestEntry("Second", Cells(1)) { Id = second }, first, SpriteManifest.Types),
            string.Empty);

        Assert.IsFalse(ParseTable(table).TryGetEntry(first, out _));
    }

    [TestMethod]
    public void SetIndexFor_WithChances_PicksTheSetWhoseCumulativeChanceThePercentileFallsUnder()
    {
        var part = new SpriteManifestPart(Cells(12), Linking: SpriteLinking.Horizontal, VariantWeights: [70, 20, 10]);

        Assert.AreEqual(0, SpriteLinks.SetIndexFor(part, 0, 3));
        Assert.AreEqual(0, SpriteLinks.SetIndexFor(part, 69, 3));
        Assert.AreEqual(1, SpriteLinks.SetIndexFor(part, 70, 3));
        Assert.AreEqual(1, SpriteLinks.SetIndexFor(part, 89, 3));
        Assert.AreEqual(2, SpriteLinks.SetIndexFor(part, 90, 3));
        Assert.AreEqual(2, SpriteLinks.SetIndexFor(part, 99, 3));
    }

    [TestMethod]
    public void SetIndexFor_AZeroChanceSet_IsNeverPicked()
    {
        var part = new SpriteManifestPart(Cells(12), Linking: SpriteLinking.Horizontal, VariantWeights: [50, 0, 50]);

        var picked = Enumerable.Range(0, SpriteLinks.PercentileRange).Select(percentile => SpriteLinks.SetIndexFor(part, percentile, 3)).ToHashSet();

        CollectionAssert.AreEquivalent(new[] { 0, 2 }, picked.ToArray());
    }

    [TestMethod]
    public void SetIndexFor_WithoutChances_SpreadsEvenly()
    {
        var part = new SpriteManifestPart(Cells(12), Linking: SpriteLinking.Horizontal);

        Assert.AreEqual(2, SpriteLinks.SetIndexFor(part, 5, 3));
    }

    [TestMethod]
    public void Parse_VariantChancesThatAddUpTo100_Load_AndRoundTrip()
    {
        var json = ManifestJson(new SpriteManifestEntry("Mossy", Cells(8), Linking: SpriteLinking.Horizontal, VariantWeights: [75, 25]));

        CollectionAssert.AreEqual(new[] { 75, 25 }, ParsedEntry(json, "Mossy").VariantWeights!.ToArray());
        Assert.DoesNotContain("VariantWeights", ManifestJson(new SpriteManifestEntry("Plain", Cells(8), Linking: SpriteLinking.Horizontal)));
    }

    [TestMethod]
    [DataRow(new[] { 60, 30 })]
    [DataRow(new[] { 100 })]
    [DataRow(new[] { 110, -10 })]
    public void Parse_VariantChancesNotOnePerSetAddingTo100_LeavesItOutNamingTheEntry(int[] chances)
    {
        var json = ManifestJson(new SpriteManifestEntry("Lopsided", Cells(8), Linking: SpriteLinking.Horizontal, VariantWeights: [.. chances]));

        var problem = SingleProblem(ParseTable(json));

        StringAssert.Contains(problem, "'Lopsided'");
    }

    [TestMethod]
    public void Parse_VariantChancesOnAPlainOptionsEntry_LeavesItOut()
    {
        var json = ManifestJson(new SpriteManifestEntry("Options", Cells(2), VariantWeights: [50, 50]));

        SingleProblem(ParseTable(json));
    }

    [TestMethod]
    public void Parse_UnfinishedLinkedSetWithEmptySlots_Loads()
    {
        var cells = Cells(16);
        cells[3] = null;
        cells[15] = null;
        var json = ManifestJson(new SpriteManifestEntry("Unfinished-Top", cells, Linking: SpriteLinking.Cardinal));

        var entry = ParsedEntry(json, "Unfinished-Top");

        Assert.IsNull(entry.Cells[3]);
        Assert.IsNotNull(entry.Cells[4]);
    }

    [TestMethod]
    public void Parse_OptionsEntryWithAnEmptyCell_LeavesItOutNamingTheEntry()
    {
        var cells = Cells(2);
        cells[1] = null;
        var json = ManifestJson(new SpriteManifestEntry("Gappy", cells));

        var problem = SingleProblem(ParseTable(json));

        StringAssert.Contains(problem, "'Gappy'");
    }

    [TestMethod]
    public void Parse_EntrySpan_DoesNotChangeItsCells()
    {
        var json = ManifestJson(new SpriteManifestEntry("Tall", [TestSpriteSheets.Cell(Sheet, 0, 0, RowSpan: 2)], ColumnSpan: 1, RowSpan: 2));

        var cell = ParsedEntry(json, "Tall").Cells.Single()!;

        Assert.AreEqual(new SpriteSourceRectangle(0, 0, 16, 32), cell.SourceRectangleOn(SheetOf(cell)));
    }

    [TestMethod]
    public void Parse_ThreeRowsAbove_LeavesItOutNamingTheEntryAndItsReach()
    {
        var json = ManifestJson(PlacedEntry("Tower", 16, 64, 16));

        var problem = SingleProblem(ParseTable(json));

        StringAssert.Contains(problem, "'Tower'");
        StringAssert.Contains(problem, "reaches 3 rows above");
    }

    [TestMethod]
    public void Parse_ThreeColumnsToOneSide_LeavesItOutNamingTheEntryAndItsReach()
    {
        var json = ManifestJson(PlacedEntry("Banner", 16, 16, 16, pivotX: 56));

        var problem = SingleProblem(ParseTable(json));

        StringAssert.Contains(problem, "'Banner'");
        StringAssert.Contains(problem, "3 columns left");
    }

    [TestMethod]
    public void Parse_BelowTheFootprint_LeavesItOutNamingTheEntryAndItsReach()
    {
        var json = ManifestJson(PlacedEntry("Sunken", 16, 16, 16, pivotY: 8));

        var problem = SingleProblem(ParseTable(json));

        StringAssert.Contains(problem, "'Sunken'");
        StringAssert.Contains(problem, "0.5 rows below");
    }

    [TestMethod]
    public void Parse_ExactlyTwoRowsAboveAndTwoColumnsEitherSide_Loads()
    {
        var json = ManifestJson(PlacedEntry("Giant", 80, 48, 16));

        var reach = SpriteReach.Of(80, 48, new SpritePlacement(16, 40, 48), new ThreeQuarterProjection().PlacementRules);

        Assert.IsTrue(ParseTable(json).TryGetEntry("Giant", out _));
        Assert.AreEqual(new SpriteReach(2, 2, 2, 0, RaisedRows: 0, IsWithinReachBox: true, ThreeQuarterProjection.ViewReachBox, SpritePlacementView.ThreeQuarter), reach);
    }

    [TestMethod]
    public void Reach_InIsometric_IsMeasuredInTileWidthsAndHeightsFromTheDiamond_UpToItsBox()
    {
        var rules = new IsometricProjection().PlacementRules;

        var widest = SpriteReach.Of(512, 288, new SpritePlacement(128, 256, 288), rules);

        Assert.AreEqual(new SpriteReach(4, 1.5, 1.5, 0, RaisedRows: 0, IsWithinReachBox: true, rules.ReachBox, SpritePlacementView.Isometric), widest);
    }

    [TestMethod]
    public void Reach_InIsometric_PastItsBoxAbove_IsOutsideIt_AndSaysHowFar()
    {
        var rules = new IsometricProjection().PlacementRules;

        var reach = SpriteReach.Of(128, 512, new SpritePlacement(128, 64, 512), rules);

        Assert.IsFalse(reach.IsWithinReachBox);
        StringAssert.Contains(reach.DescribeOutsideReachBox("Spire"), "reaches 7.5 rows above");
        StringAssert.Contains(reach.DescribeOutsideReachBox("Spire"), "at most 7 rows above, 1.5 columns to either side and 0.5 below");
    }

    [TestMethod]
    public void Parse_ZeroPixelsPerTile_LeavesItOutNamingTheEntry()
    {
        var json = ManifestJson(PlacedEntry("Flat", 16, 16, 0));

        var problem = SingleProblem(ParseTable(json));

        StringAssert.Contains(problem, "'Flat'");
    }

    /// <summary>Catches a builder that wrote a shape the game can't read, or an entry outside the reach box.</summary>
    [TestMethod]
    public void Parse_CheckedInManifest_LoadsWithEveryEntryInsideTheReachBox()
    {
        var json = File.ReadAllText(Tests.UIEngine.TestSprites.ShippedManifestPath);

        var entries = SpriteManifest.Read(json, SpriteManifest.FileName, Tests.UIEngine.TestSprites.ShippedSheets, global::Presentation.MapRendering.GameMapView.PlacementRules);

        Assert.IsNotEmpty(entries.Entries);
        Assert.IsEmpty(entries.Problems);
    }
}
