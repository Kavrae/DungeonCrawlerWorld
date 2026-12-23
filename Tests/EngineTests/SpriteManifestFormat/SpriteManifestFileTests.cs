using Engine.Content;
using SpriteFormat;
using Tests.UIEngine;
using UIEngine.TileMaps;

namespace Tests.EngineTests.SpriteManifestFormat;

[TestClass]
public sealed class SpriteManifestFileTests
{
    /// <summary>The one problem reading reported, for a record it left out.</summary>
    private static string SingleProblem(SpriteManifest manifest)
    {
        Assert.HasCount(1, manifest.Problems);
        return manifest.Problems[0];
    }

    private static string CheckedInManifestPath => TestSprites.ManifestPath;

    private static string CheckedInSheetsPath => Path.Combine(Path.GetDirectoryName(CheckedInManifestPath)!, SpriteSheets.FileName);

    private static readonly SpriteSheets Sheets = TestSpriteSheets.Of("sheet.png");

    private static SpriteManifestEntry Entry(string name, int column, int rotation = 0) =>
        new(name, [TestSpriteSheets.Cell("sheet.png", column, 0, Rotation: rotation)]) { Id = SpriteManifestEntry.IdFor($"{name}#{column}") };

    private static string Table(params SpriteManifestEntry[] entries) =>
        string.Join('\n', [ContentTable.Header(SpriteManifest.TableName), .. entries.Select(entry => ContentTable.WriteLine(entry, SpriteManifest.Types)), string.Empty]);

    /// <summary>The table is canonical: reading the checked-in table and writing it back unchanged doesn't change a byte.</summary>
    [TestMethod]
    public void Serialize_TheCheckedInTable_WritesItBackUnchanged()
    {
        var text = File.ReadAllText(CheckedInManifestPath);

        var rewritten = SpriteManifest.Serialize(SpriteManifest.ReadEntries(CheckedInManifestPath));

        Assert.AreEqual(text, rewritten);
    }

    [TestMethod]
    public void Load_TheCheckedInTable_KeepsFileOrder_WhichIsGuidOrder()
    {
        var entries = SpriteManifest.ReadEntries(CheckedInManifestPath);

        var manifest = SpriteManifest.Load(CheckedInManifestPath, global::Presentation.MapRendering.GameMapView.PlacementRules);

        CollectionAssert.AreEqual(entries.Select(entry => entry.Id).ToList(), manifest.Entries.Select(entry => entry.Id).ToList());
        CollectionAssert.AreEqual(entries.Select(entry => entry.Id).Order(ContentGuid.FileOrder).ToList(), entries.Select(entry => entry.Id).ToList());
    }

    /// <summary>In 3/4 only art made for the isometric view may be left out: much of it reaches below its pivot, where 3/4 draws nothing. Every sprite on the 3/4 pack's sheets loads in both.</summary>
    [TestMethod]
    public void Load_TheCheckedInTable_InThreeQuarter_KeepsEverySpriteOfTheThreeQuarterPack()
    {
        var threeQuarter = SpriteManifest.Load(CheckedInManifestPath, new ThreeQuarterProjection().PlacementRules);
        var threeQuarterPack = SpriteManifest.ReadEntries(CheckedInManifestPath)
            .Where(static entry => entry.Cells.Any(static cell => cell is not null && Tests.UIEngine.TestSprites.Sheets.SheetOf(cell)!.Path.StartsWith("Pixel Crawler", StringComparison.Ordinal)))
            .ToList();

        Assert.IsNotEmpty(threeQuarterPack);
        foreach (var entry in threeQuarterPack)
        {
            Assert.IsTrue(threeQuarter.TryGetEntry(entry.Id, out _), entry.Name);
        }

        Assert.IsEmpty(SpriteManifest.Load(CheckedInManifestPath, new IsometricProjection().PlacementRules).Problems);
    }

    [TestMethod]
    public void Load_TheCheckedInTable_ReportsNoProblems_InTheGamesProjection()
    {
        var problems = SpriteManifest.Load(CheckedInManifestPath, global::Presentation.MapRendering.GameMapView.PlacementRules).Problems;
        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    [TestMethod]
    public void Read_ABrokenEntryBetweenTwoGoodOnes_LoadsTheGoodOnes()
    {
        var manifest = SpriteManifest.Read(Table(Entry("First", 0), Entry("Broken", 1, rotation: 45), Entry("Last", 2)), SpriteManifest.FileName, Sheets, new ThreeQuarterProjection().PlacementRules);

        CollectionAssert.AreEquivalent(new[] { "First", "Last" }, manifest.Entries.Select(entry => entry.Name).ToArray());
        StringAssert.Contains(SingleProblem(manifest), "'Broken'");
    }

    [TestMethod]
    public void Read_ALineThatDoesNotDecode_IsLeftOutNamingItsFileAndLine()
    {
        var table = Table(Entry("First", 0)) + "{\"id\":\"not a guid\",\"n\":\"Bad\"}\n";

        var manifest = SpriteManifest.Read(table, SpriteManifest.FileName, Sheets, new ThreeQuarterProjection().PlacementRules);

        Assert.AreEqual("First", manifest.Entries.Single().Name);
        StringAssert.Contains(SingleProblem(manifest), $"{SpriteManifest.FileName}:3");
    }

    [TestMethod]
    public void Load_TheCheckedInSheets_AreCanonicalInGuidOrder_WithNoProblems()
    {
        var text = File.ReadAllText(CheckedInSheetsPath);

        var sheets = SpriteSheets.Load(CheckedInSheetsPath);
        var ids = sheets.All.Select(static sheet => sheet.Id).ToList();

        Assert.IsEmpty(sheets.Problems);
        CollectionAssert.AreEqual(ids.Order(ContentGuid.FileOrder).ToList(), ids);
        Assert.AreEqual(text, ContentTable.Write(SpriteSheets.TableName, sheets.All, SpriteManifest.Types));
    }

    [TestMethod]
    public void Load_EveryCheckedInCell_IsOnACheckedInSheet()
    {
        var manifest = SpriteManifest.Load(CheckedInManifestPath, global::Presentation.MapRendering.GameMapView.PlacementRules);

        foreach (var entry in manifest.Entries)
        {
            foreach (var cell in entry.Cells.Concat(entry.Top?.Cells ?? []).OfType<SpriteManifestCell>())
            {
                Assert.IsNotNull(manifest.Sheets.SheetOf(cell), $"{entry.Name} has a cell on no sheet.");
            }
        }
    }

    [TestMethod]
    public void Read_ACellOnASheetNoRecordHolds_LeavesItsSpriteOut_NamingTheSheet()
    {
        var manifest = SpriteManifest.Read(Table(Entry("Kept", 0), new SpriteManifestEntry("Lost", [TestSpriteSheets.Cell("elsewhere.png", 0, 0)]) { Id = SpriteManifestEntry.IdFor("Lost") }), SpriteManifest.FileName, Sheets, new ThreeQuarterProjection().PlacementRules);

        Assert.AreEqual("Kept", manifest.Entries.Single().Name);
        StringAssert.Contains(SingleProblem(manifest), ContentGuid.Format(SpriteSheetRecord.IdFor("elsewhere.png")));
    }

    [TestMethod]
    public void Read_ANameTwice_KeepsOne_AndReportsTheOtherNamingIt()
    {
        var manifest = SpriteManifest.Read(Table(Entry("Twin", 0), Entry("Twin", 1)), SpriteManifest.FileName, Sheets, new ThreeQuarterProjection().PlacementRules);

        StringAssert.Contains(SingleProblem(manifest), "'Twin'");
        Assert.AreEqual("Twin", manifest.Entries.Single().Name);
    }

    [TestMethod]
    public void ReadEntries_NoFile_IsEmpty()
    {
        Assert.IsEmpty(SpriteManifest.ReadEntries(Path.Combine(AppContext.BaseDirectory, "NoSuchTable.jsonl")));
    }

    [TestMethod]
    public void TryGetEntry_AnAbsentName_IsAMiss()
    {
        var manifest = SpriteManifest.Load(CheckedInManifestPath, global::Presentation.MapRendering.GameMapView.PlacementRules);

        Assert.IsFalse(manifest.TryGetEntry("No such sprite", out _));
    }

    /// <summary>The format library builds on Engine's content tables and nothing else, so FNA and the game stay out of it.</summary>
    [TestMethod]
    public void SpriteFormat_ReferencesOnlyTheRuntimeAndEngine()
    {
        var references = typeof(SpriteManifest).Assembly.GetReferencedAssemblies().Select(reference => reference.Name!).ToList();

        var foreign = references.Where(name => !name.StartsWith("System", StringComparison.Ordinal) && name != "netstandard" && name != "mscorlib" && name != "Engine").ToList();

        Assert.IsEmpty(foreign, $"SpriteFormat references {string.Join(", ", foreign)}.");
    }

    /// <summary>Game only names sprites: what a name draws as is Presentation's, so Game never sees the manifest.</summary>
    [TestMethod]
    public void Game_DoesNotReferenceSpriteFormat()
    {
        var references = typeof(Game.World.World).Assembly.GetReferencedAssemblies().Select(reference => reference.Name).ToList();

        CollectionAssert.DoesNotContain(references, typeof(SpriteManifest).Assembly.GetName().Name);
    }

    /// <summary>The footprint cap is Game's rule and the reach box the game's chosen projection's; a Huge footprint must stay inside the box, or the walks would miss part of it.</summary>
    [TestMethod]
    public void MaximumFootprintTiles_StaysInsideTheReachBox()
    {
        var huge = new Microsoft.Xna.Framework.Point(Game.Blueprints.ResolvedBlueprint.MaximumFootprintTiles, Game.Blueprints.ResolvedBlueprint.MaximumFootprintTiles);

        Assert.IsTrue(global::Presentation.MapRendering.GameMapView.Projection.PlacementFrameFor(huge).HoldsItsFootprint);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("C:/art/walls.png")]
    [DataRow("/art/walls.png")]
    [DataRow("../Fonts/walls.png")]
    [DataRow("walls/../../walls.png")]
    [DataRow("walls\\stone.png")]
    [DataRow("walls//stone.png")]
    [DataRow("./walls.png")]
    public void ASheetPathThatCouldLeaveTheFolder_IsRefused_AndTheGameLeavesItsSheetOut(string path)
    {
        Assert.IsNotNull(SpriteSheetRecord.PathProblemOf(path));

        var sheets = SpriteSheets.FromRecords([TestSpriteSheets.Sheet(path)]);

        Assert.IsEmpty(sheets.All);
        Assert.HasCount(1, sheets.Problems);
    }

    [TestMethod]
    [DataRow("walls.png")]
    [DataRow("walls/stone.png")]
    [DataRow("walls/stone..old.png")]
    public void ASheetPathInsideTheFolder_IsAccepted(string path)
    {
        Assert.IsNull(SpriteSheetRecord.PathProblemOf(path));
    }

    [TestMethod]
    public void TheManifestAcrossLayers_HoldsAModsSprites_OnItsOwnSheetsAndMasters_AndAModsReplacementOfAMasterSprite()
    {
        var masterSheet = TestSpriteSheets.Sheet("sheet.png");
        var modSheet = TestSpriteSheets.Sheet("mod/sheet.png");
        var replaced = Entry("Replaced", 0);
        var modOnly = new SpriteManifestEntry("Mod Only", [TestSpriteSheets.Cell("mod/sheet.png", 1, 0)]) { Id = SpriteManifestEntry.IdFor("Mod Only") };
        string SheetsTable(params SpriteSheetRecord[] records) =>
            string.Join('\n', [ContentTable.Header(SpriteSheets.TableName), .. records.Select(record => ContentTable.WriteLine(record, SpriteManifest.Types)), string.Empty]);
        var layers = new ContentLayers(
        [
            ContentLayer.FromText("Master", ContentLayerKind.Master, new Dictionary<string, string> { [SpriteSheets.FileName] = SheetsTable(masterSheet), [SpriteManifest.FileName] = Table(replaced) }),
            ContentLayer.FromText("Mod Example", ContentLayerKind.Mod, new Dictionary<string, string> { [SpriteSheets.FileName] = SheetsTable(modSheet), [SpriteManifest.FileName] = Table(replaced with { Name = "Replaced by the mod" }, modOnly) }),
        ]);

        var manifest = SpriteManifest.Load(layers, new ThreeQuarterProjection().PlacementRules);

        Assert.IsEmpty(manifest.Problems);
        Assert.IsTrue(manifest.TryGetEntry(modOnly.Id, out var modEntry));
        Assert.AreEqual(modSheet.Id, modEntry.Cells[0]!.SheetId);
        Assert.IsTrue(manifest.TryGetEntry(replaced.Id, out var replacement));
        Assert.AreEqual("Replaced by the mod", replacement.Name);
    }

    [TestMethod]
    public void ASheetsGrid_StartsAfterItsMargin_AndSkipsItsSpacing_ACellSpanningSeveralCoveringTheGapsBetween()
    {
        var sheet = new SpriteSheetRecord("packed.png", 16, 8) { MarginX = 3, MarginY = 2, SpacingX = 2, SpacingY = 1 };
        var cell = new SpriteManifestCell(sheet.Id, 2, 1, ColumnSpan: 2, RowSpan: 3);

        Assert.AreEqual(3 + 2 * 18, sheet.LeftOf(2));
        Assert.AreEqual(2 + 1 * 9, sheet.TopOf(1));
        Assert.AreEqual(new SpriteSourceRectangle(39, 11, 34, 26), cell.SourceRectangleOn(sheet));
        Assert.AreEqual(4, sheet.ColumnsAcross(3 + 4 * 16 + 3 * 2), "Four cells and the three gaps between them fit exactly; no trailing gap is needed.");
        Assert.AreEqual(3, sheet.ColumnsAcross(3 + 4 * 16 + 3 * 2 - 1));
        Assert.AreEqual(1, sheet.ColumnAt(3 + 18 + 17), "A pixel in the gap after a column belongs to that column.");
        Assert.AreEqual(-1, sheet.ColumnAt(2));
        Assert.AreEqual(2, sheet.RowAt(2 + 2 * 9));
    }

    [TestMethod]
    public void ASheetsMarginAndSpacing_AreWrittenAndReadBack_AndOmittedWhenNone()
    {
        var spaced = new SpriteSheetRecord("packed.png") { Id = SpriteSheetRecord.IdFor("packed.png"), MarginX = 1, MarginY = 2, SpacingX = 3, SpacingY = 4 };
        var plain = new SpriteSheetRecord("plain.png") { Id = SpriteSheetRecord.IdFor("plain.png") };

        var spacedLine = ContentTable.WriteLine(spaced, SpriteManifest.Types);
        var plainLine = ContentTable.WriteLine(plain, SpriteManifest.Types);
        var read = SpriteSheets.Read(string.Join('\n', ContentTable.Header(SpriteSheets.TableName), spacedLine, plainLine, string.Empty), SpriteSheets.FileName);

        Assert.IsEmpty(read.Problems);
        Assert.IsTrue(read.TryGet(spaced.Id, out var readSpaced));
        Assert.AreEqual(spaced, readSpaced);
        StringAssert.Contains(spacedLine, "\"sx\":3");
        Assert.IsFalse(plainLine.Contains("\"sx\"") || plainLine.Contains("\"ox\""), plainLine);
    }

    [TestMethod]
    public void ASmoothSheet_IsWrittenAndReadBack_AndACrispOneOmitsTheField()
    {
        var smooth = new SpriteSheetRecord("painted.png", 128, 64) { Id = SpriteSheetRecord.IdFor("painted.png"), Smooth = true };
        var crisp = new SpriteSheetRecord("pixels.png") { Id = SpriteSheetRecord.IdFor("pixels.png") };

        var smoothLine = ContentTable.WriteLine(smooth, SpriteManifest.Types);
        var crispLine = ContentTable.WriteLine(crisp, SpriteManifest.Types);
        var read = SpriteSheets.Read(string.Join('\n', ContentTable.Header(SpriteSheets.TableName), smoothLine, crispLine, string.Empty), SpriteSheets.FileName);

        Assert.IsEmpty(read.Problems);
        Assert.IsTrue(read.TryGet(smooth.Id, out var readSmooth));
        Assert.IsTrue(readSmooth.Smooth);
        Assert.IsTrue(read.TryGet(crisp.Id, out var readCrisp));
        Assert.IsFalse(readCrisp.Smooth);
        StringAssert.Contains(smoothLine, "\"sm\":true");
        Assert.DoesNotContain("\"sm\"", crispLine);
    }
}
