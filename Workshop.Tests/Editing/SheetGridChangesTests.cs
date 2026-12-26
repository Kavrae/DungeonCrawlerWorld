using System.Text.Json.Nodes;
using Builders.Editing;
using Builders.Sprites;
using DungeonCrawlerWorld.Workshop;
using Engine.Content;
using Game.Bootstrap;
using Game.Content;
using SpriteFormat;
using Workshop.Editing;

namespace Workshop.Tests.Editing;

/// <summary>A sheet's grid change asked about at Save and Publish: which sprites it re-cuts, when it asks nothing, and what OK and Cancel do.</summary>
[TestClass]
public sealed class SheetGridChangesTests
{
    private static readonly Lazy<GameSession> Session = new(() => ContentSession.Build(ContentSession.ValidateMods(Path.Combine(AppContext.BaseDirectory, "NoMods"), WorkshopTestContent.Master, []), WorkshopTestContent.Master, [], TextWriter.Null));
    private static readonly DateOnly Today = new(2026, 12, 13);

    private string _root = null!;
    private string _masterDirectory = null!;
    private string _draftsDirectory = null!;

    [TestInitialize]
    public void CopyMaster()
    {
        _root = Path.Combine(Path.GetTempPath(), "WorkshopSheetGridChanges", Guid.NewGuid().ToString("N"));
        _masterDirectory = Path.Combine(_root, "Master");
        _draftsDirectory = Path.Combine(_root, "Drafts");
        foreach (var path in Directory.GetFiles(TestMaster.Directory, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(_masterDirectory, Path.GetRelativePath(TestMaster.Directory, path));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(path, target);
        }
    }

    [TestCleanup]
    public void DeleteCopy() => TestDirectory.TryDelete(_root);

    private sealed record Opened(ContentEditing Editing, ContentEditingTable<SpriteSheetRecord> Sheets, ContentEditingTable<SpriteManifestEntry> Sprites, SheetGridChanges Check);

    private Opened Open()
    {
        var saving = new ContentSaving(
            new ContentSaveSource(
                table => new ContentTableFiles(table, Path.Combine(_masterDirectory, GameContent.FileNameOf(table)), Path.Combine(_draftsDirectory, GameContent.FileNameOf(table))),
                () => ContentSession.ReadMasterFiles(_masterDirectory),
                files => ContentSession.TrialBuild(files, [])),
            () => Session.Value)
        {
            TodoMarksPath = Path.Combine(_root, "Workshop", "TodoMarks.jsonl"),
        };
        var workspace = new ContentWorkspace(Session.Value, saving);
        var sheets = new ContentEditingTable<SpriteSheetRecord>(workspace, GameContent.SheetsTable, SheetsTab.TabTitle, SpriteSheets.Load(Path.Combine(_masterDirectory, GameContent.SheetsFileName)).All, static sheet => sheet.DisplayName, static _ => null, static _ => [], placeholderJsonOf: SheetsTab.PlaceholderJsonOf, newRecords: SheetsTab.NewRecords, offersCascade: false);
        sheets.EvaluateAll();
        var sprites = new ContentEditingTable<SpriteManifestEntry>(workspace, GameContent.SpritesTable, SpritesTab.TabTitle, SpriteManifest.Load(Path.Combine(_masterDirectory, GameContent.SpritesFileName), global::Presentation.MapRendering.GameMapView.PlacementRules).Entries, static entry => entry.Name, static _ => null, static _ => [], placeholderJsonOf: SpritesTab.PlaceholderJsonOf, newRecords: SpritesTab.NewRecords, offersCascade: false);
        sprites.EvaluateAll();
        var check = new SheetGridChanges(sheets, sprites, () => Today);
        var editing = new ContentEditing(workspace);
        editing.AddSaveCheck(check);
        return new Opened(editing, sheets, sprites, check);
    }

    private static void SetPixels(Opened opened, Guid sheetId, string key, int pixels)
    {
        var schema = opened.Editing.Workspace.Types.GetValueCodec(typeof(SpriteSheetRecord)).Schema;
        var document = opened.Sheets.Documents.Single(document => document.Id == sheetId);
        opened.Sheets.Apply(document, new ContentInspectorEdit($"Change {key}", record => record.SetField(ContentPath.Root, schema, key, JsonValue.Create(pixels)), key, ChangesShape: false));
    }

    private static IEnumerable<SpriteManifestCell> CellsOf(SpriteManifestEntry entry) => entry.Cells.Concat(entry.Top?.Cells ?? []).OfType<SpriteManifestCell>();

    /// <summary>A sheet a sprite draws a cell past the first column of from, the one most sprites do: a spacing change re-cuts it.</summary>
    private static Guid BusiestSheet(Opened opened) =>
        opened.Sprites.Documents.SelectMany(document => CellsOf(document.LastGood).Where(static cell => cell.Column > 0).Select(static cell => cell.SheetId).Distinct()).GroupBy(static id => id).OrderByDescending(static group => group.Count()).First().Key;

    [TestMethod]
    public void ASpacingChange_MarksOnlyTheSpritesWithACellItReCuts()
    {
        var opened = Open();
        var sheetId = BusiestSheet(opened);
        var expected = opened.Sprites.Documents
            .Where(document => CellsOf(document.LastGood).Any(cell => cell.SheetId == sheetId && (cell.Column > 0 || cell.EffectiveColumnSpan > 1)))
            .Select(static document => document.Id)
            .ToHashSet();
        Assert.IsNotEmpty(expected);

        SetPixels(opened, sheetId, SpriteContentCodecs.SpacingXKey, 3);
        var result = opened.Check.Check(only: null)!;

        CollectionAssert.AreEquivalent(expected.ToList(), result.Marks.Select(static mark => mark.Id).ToList());
        var sheetName = opened.Sheets.NameOf(sheetId);
        StringAssert.StartsWith(result.Marks[0].Note.Text, $"{sheetName}'s grid changed from ");
        StringAssert.Contains(result.Marks[0].Note.Text, "spacing 3 x 0");
        Assert.AreEqual(Today, result.Marks[0].Note.Written);
    }

    [TestMethod]
    public void AGridChangedAndChangedBack_AndASheetNothingDrawsFrom_AskNothing()
    {
        var opened = Open();
        var sheetId = BusiestSheet(opened);
        var width = opened.Sheets.Documents.Single(document => document.Id == sheetId).LastGood.CellWidth;
        SetPixels(opened, sheetId, SpriteContentCodecs.CellWidthKey, width + 8);
        SetPixels(opened, sheetId, SpriteContentCodecs.CellWidthKey, width);
        Assert.IsNull(opened.Check.Check(only: null));

        var unused = opened.Sheets.CreateNew($"{{\"id\":\"{ContentGuid.Format(Guid.NewGuid())}\",\"p\":\"unused-sheet.png\"}}", "New sheet")!;
        Assert.StartsWith("Saved", opened.Editing.Save());
        SetPixels(opened, unused.Id, SpriteContentCodecs.CellWidthKey, 32);
        Assert.IsNull(opened.Check.Check(only: null));
    }

    [TestMethod]
    public void ASheetSavedAsADraft_IsntAskedAboutAgainAtPublish_AndASaveOfAnotherRecordAsksNothing()
    {
        var opened = Open();
        var sheetId = BusiestSheet(opened);
        SetPixels(opened, sheetId, SpriteContentCodecs.MarginXKey, 2);
        var other = opened.Sprites.Documents[0].Id;

        Assert.IsNull(opened.Check.Check(new HashSet<ContentRecordKey> { new(GameContent.SpritesTable, other) }));
        Assert.IsNotNull(opened.Check.Check(only: null));
        opened.Editing.Save();

        Assert.IsNull(opened.Check.Check(only: null));
    }

    [TestMethod]
    public void OK_MarksEveryReCutSpriteInOneStep_ThenSaves_TheMarksWithIt()
    {
        var opened = Open();
        var sheetId = BusiestSheet(opened);
        SetPixels(opened, sheetId, SpriteContentCodecs.MarginYKey, 1);
        var expected = opened.Check.Check(only: null)!.Marks.Select(static mark => mark.Id).ToList();

        var outcome = opened.Editing.SaveChecked();
        var question = outcome.Question!;
        Assert.AreEqual("Save grid changes?", question.Title);
        Assert.HasCount(expected.Count, question.Items);
        StringAssert.StartsWith(question.Confirm(), "Saved");

        var marks = opened.Editing.Workspace.Marks;
        CollectionAssert.AreEquivalent(expected, marks.All.Where(static mark => mark.TableName == GameContent.SpritesTable).Select(static mark => mark.Id).ToList());
        Assert.IsFalse(opened.Editing.Workspace.HasUnsavedChanges, "The sheet and the marks are saved together.");
        Assert.IsNull(opened.Editing.SaveChecked().Question, "Saved, the sheet asks nothing more.");

        Assert.IsNotNull(opened.Editing.Workspace.Undo());
        Assert.IsEmpty(marks.All, "Every mark was one step.");
    }

    [TestMethod]
    public void Cancel_LeavesTheRecordsTheMarksAndTheLogAsTheyWere()
    {
        var opened = Open();
        var sheetId = BusiestSheet(opened);
        SetPixels(opened, sheetId, SpriteContentCodecs.CellHeightKey, 24);

        var question = opened.Editing.PublishChecked(opened.Sheets, sheetId).Question!;

        Assert.AreEqual("Publish grid changes?", question.Title);
        Assert.AreEqual("Nothing published.", question.CancelledStatus);
        Assert.IsEmpty(opened.Editing.Workspace.Marks.All);
        Assert.IsTrue(opened.Sheets.Documents.Single(document => document.Id == sheetId).IsChanged);
        Assert.IsNotNull(opened.Editing.Workspace.Undo());
        Assert.IsFalse(opened.Sheets.Documents.Single(document => document.Id == sheetId).IsChanged, "The grid edit was the latest step: asking recorded none.");
    }

    [TestMethod]
    public void WhileAQuestionIsOpen_AnotherSaveIsRefused_SoOKAddsEachNoteOnce()
    {
        var opened = Open();
        var sheetId = BusiestSheet(opened);
        SetPixels(opened, sheetId, SpriteContentCodecs.MarginYKey, 1);

        var question = opened.Editing.SaveChecked().Question!;
        Assert.IsTrue(opened.Editing.IsAsking);
        var second = opened.Editing.SaveChecked();
        Assert.IsNull(second.Question);
        Assert.IsNull(opened.Editing.PublishAllChecked().Question);
        Assert.IsEmpty(opened.Editing.Workspace.Marks.All, "A refused save marks nothing.");

        question.Answered?.Invoke();
        question.Confirm();

        Assert.IsFalse(opened.Editing.IsAsking);
        Assert.IsTrue(opened.Editing.Workspace.Marks.All.All(static mark => mark.Notes.Count == 1));
    }

    [TestMethod]
    public void ACancelledQuestion_LetsTheNextSaveAskAgain()
    {
        var opened = Open();
        var sheetId = BusiestSheet(opened);
        SetPixels(opened, sheetId, SpriteContentCodecs.CellHeightKey, 24);

        var question = opened.Editing.SaveChecked().Question!;
        question.Answered?.Invoke();

        Assert.IsFalse(opened.Editing.IsAsking);
        Assert.IsNotNull(opened.Editing.SaveChecked().Question);
    }

    [TestMethod]
    public void WithNoGridChange_SavingAsksNothing()
    {
        var opened = Open();

        Assert.IsNull(opened.Editing.SaveChecked().Question);
    }
}
