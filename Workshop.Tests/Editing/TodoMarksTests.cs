using System.Text.Json.Nodes;
using Builders.Editing;
using Builders.Items;
using DungeonCrawlerWorld.Workshop;
using Engine.Content;
using Engine.Text;
using Game.Bootstrap;
using Game.Content;
using Game.Modules.Inventory;
using Workshop.Editing;
using Workshop.Notes;

namespace Workshop.Tests.Editing;

/// <summary>TODO marks: marked with a note or none, completed, undone and redone as edits, written with every save beside a copy of master, and dropped with a record gone for good.</summary>
[TestClass]
public sealed class TodoMarksTests
{
    private static readonly Lazy<GameSession> Session = new(() => ContentSession.Build(ContentSession.ValidateMods(Path.Combine(AppContext.BaseDirectory, "NoMods"), WorkshopTestContent.Master, []), WorkshopTestContent.Master, [], TextWriter.Null));
    private static readonly DateOnly Today = new(2026, 12, 13);

    private string _root = null!;
    private string _masterDirectory = null!;
    private string _draftsDirectory = null!;

    private string MarksPath => Path.Combine(_root, "Workshop", "TodoMarks.jsonl");

    [TestInitialize]
    public void CopyMaster()
    {
        _root = Path.Combine(Path.GetTempPath(), "WorkshopTodoMarks", Guid.NewGuid().ToString("N"));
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

    private (ContentEditing Editing, ContentEditingTable<ItemDefinition> Items) Open()
    {
        var saving = new ContentSaving(
            new ContentSaveSource(
                table => new ContentTableFiles(table, Path.Combine(_masterDirectory, GameContent.FileNameOf(table)), Path.Combine(_draftsDirectory, GameContent.FileNameOf(table))),
                () => ContentSession.ReadMasterFiles(_masterDirectory),
                files => ContentSession.TrialBuild(files, [])),
            () => Session.Value)
        {
            TodoMarksPath = MarksPath,
        };
        var session = Session.Value;
        var workspace = new ContentWorkspace(session, saving);
        var items = new ContentEditingTable<ItemDefinition>(workspace, GameContent.ItemsTable, "Items", [.. session.Catalogs.ItemCatalog.Definitions], item => item.Name, _ => null, session.ContentChecks.ProblemsOf, ActivatableAppearance.Of, ActivatableAppearance.Fields, ItemsTab.PlaceholderJsonOf);
        items.EvaluateAll();
        return (new ContentEditing(workspace), items);
    }

    private static ContentRecordDocument<ItemDefinition> Named(ContentEditingTable<ItemDefinition> items, string name) =>
        items.Documents.Single(document => document.Original.Name == name);

    [TestMethod]
    public void MarkingWithANote_MarksTheRecordWithIt_AndABlankNoteMarksItWithNone()
    {
        var (editing, items) = Open();
        var wand = Named(items, "Wand of Fireball");
        var potion = Named(items, "Health Potion");

        editing.Workspace.Mark(items, wand.Id, new WorkshopNote("  Needs a cooldown  ", Today), "Mark Wand of Fireball as TODO");
        editing.Workspace.Mark(items, potion.Id, new WorkshopNote("   ", Today), "Mark Health Potion as TODO");

        var wandMark = editing.Workspace.Marks.Find(GameContent.ItemsTable, wand.Id)!;
        Assert.AreEqual(new WorkshopNote("Needs a cooldown", Today), Assert.ContainsSingle(wandMark.Notes));
        Assert.AreEqual("2026-12-13: Needs a cooldown", wandMark.NotesText.Text);
        Assert.AreEqual(TextEmphasis.Bold, wandMark.NotesText.StyleAt(0).Emphasis & TextEmphasis.Bold, "The date is bold.");
        Assert.AreEqual(TextEmphasis.None, wandMark.NotesText.StyleAt("2026-12-13: ".Length).Emphasis & TextEmphasis.Bold, "The note isn't.");
        Assert.IsEmpty(editing.Workspace.Marks.Find(GameContent.ItemsTable, potion.Id)!.Notes);
        Assert.IsTrue(items.StateOf(wand).HasFlag(ContentRecordState.Todo));
        Assert.IsFalse(items.StateOf(items.Documents.First(document => document.Id != wand.Id && document.Id != potion.Id)).HasFlag(ContentRecordState.Todo));
        CollectionAssert.Contains(ContentRecordMarkers.MarkersOf(items.StateOf(wand)).ToList(), ContentRecordMarker.Todo);
        var marker = ContentRecordMarkers.Of(items.StateOf(wand), null, wandMark.NotesText).Single(marker => marker.Glyph == ContentRecordMarkers.SymbolOf(ContentRecordMarker.Todo).Glyph);
        Assert.AreEqual(wandMark.NotesText, marker.Tooltip);
        Assert.AreEqual("TODO", marker.TooltipTitle?.Text);
        Assert.AreEqual("No notes.", editing.Workspace.Marks.Find(GameContent.ItemsTable, potion.Id)!.NotesText.Text);
    }

    [TestMethod]
    public void MarkAndComplete_AreEachOneStep_ThatUndoAndRedoTakeBackAndPutBack_NotesIncluded()
    {
        var (editing, items) = Open();
        var wand = Named(items, "Wand of Fireball");
        var marks = editing.Workspace.Marks;

        editing.Workspace.Mark(items, wand.Id, new WorkshopNote("Check its charges", Today), "Mark Wand of Fireball as TODO");
        Assert.IsNull(editing.Workspace.Complete(items, wand.Id));
        Assert.IsFalse(marks.IsMarked(GameContent.ItemsTable, wand.Id));
        Assert.IsNotNull(editing.Workspace.Complete(items, wand.Id), "Completing a record that isn't marked is refused.");

        Assert.IsNotNull(editing.Workspace.Undo());
        Assert.AreEqual("Check its charges", Assert.ContainsSingle(marks.Find(GameContent.ItemsTable, wand.Id)!.Notes).Text);
        Assert.IsNotNull(editing.Workspace.Undo());
        Assert.IsFalse(marks.IsMarked(GameContent.ItemsTable, wand.Id));
        Assert.IsNotNull(editing.Workspace.Redo());
        Assert.IsTrue(marks.IsMarked(GameContent.ItemsTable, wand.Id));
    }

    [TestMethod]
    public void MarkingAndCompletingSeveral_AreEachOneStep_AndUndoSelectsThemAllInTheOpenTab()
    {
        var (editing, items) = Open();
        var view = new RecordingTableView(GameContent.ItemsTable, isOpen: true);
        editing.RegisterView(view);
        var wand = Named(items, "Wand of Fireball");
        var potion = Named(items, "Health Potion");
        var marks = editing.Workspace.Marks;

        var note = new WorkshopNote("Balance pass", Today);
        editing.Workspace.Mark("Mark 2 items as TODO", GameContent.ItemsTable, wand.Id, [(GameContent.ItemsTable, wand.Id, note), (GameContent.ItemsTable, potion.Id, note)]);
        Assert.IsNull(editing.Workspace.Complete(items, wand.Id, [wand.Id, potion.Id]));
        Assert.IsFalse(marks.IsMarked(GameContent.ItemsTable, wand.Id) || marks.IsMarked(GameContent.ItemsTable, potion.Id));
        Assert.IsNotNull(editing.Workspace.Complete(items, wand.Id, [wand.Id, potion.Id]), "Completing records none of which is marked is refused.");

        editing.Undo(null);
        Assert.IsTrue(marks.IsMarked(GameContent.ItemsTable, wand.Id) && marks.IsMarked(GameContent.ItemsTable, potion.Id), "One undo puts both marks back.");
        CollectionAssert.AreEquivalent(new[] { wand.Id, potion.Id }, view.ShownRecordIds.ToArray());
        Assert.AreEqual(wand.Id, view.ShownRecordId);
    }

    [TestMethod]
    public void MarkingAMarkedRecordAgain_KeepsItsNotes_AndAddsTheNewOne()
    {
        var (editing, items) = Open();
        var wand = Named(items, "Wand of Fireball");

        editing.Workspace.Mark(items, wand.Id, new WorkshopNote("First", Today), "Mark");
        editing.Workspace.Mark(items, wand.Id, new WorkshopNote("Second", Today), "Mark");

        CollectionAssert.AreEqual(new[] { "First", "Second" }, editing.Workspace.Marks.Find(GameContent.ItemsTable, wand.Id)!.Notes.Select(static note => note.Text).ToArray());
    }

    [TestMethod]
    public void AMark_IsUnsavedUntilASave_WhichWritesItsFile_AndANewWorkspaceReadsItBack()
    {
        var (editing, items) = Open();
        var wand = Named(items, "Wand of Fireball");
        editing.Workspace.Mark(items, wand.Id, new WorkshopNote("Line one\nline two", Today), "Mark Wand of Fireball as TODO");

        Assert.IsTrue(editing.Workspace.HasUnsavedChanges, "An unsaved mark is an unsaved change: the quit prompt asks.");
        Assert.AreEqual("Saved the TODO marks.", editing.Save());
        Assert.IsFalse(editing.Workspace.HasUnsavedChanges);
        Assert.HasCount(1, File.ReadAllLines(MarksPath));

        var (reopened, _) = Open();
        var mark = reopened.Workspace.Marks.Find(GameContent.ItemsTable, wand.Id)!;
        Assert.AreEqual(new WorkshopNote("Line one\nline two", Today), Assert.ContainsSingle(mark.Notes));
        Assert.IsEmpty(reopened.Workspace.Marks.ReadProblems);
    }

    [TestMethod]
    public void AMarksFileLine_ThatCantBeRead_IsLeftOutAndListed_TheRestRead()
    {
        var wandId = Session.Value.Catalogs.ItemCatalog.Definitions.Single(item => item.Name == "Wand of Fireball").Id;
        Directory.CreateDirectory(Path.GetDirectoryName(MarksPath)!);
        File.WriteAllText(MarksPath, $"{{\"t\":\"Items\",\"id\":\"{ContentGuid.Format(wandId)}\"}}\nnot json\n{{\"t\":\"Items\"}}\n");

        var marks = new TodoMarks(MarksPath);

        Assert.IsTrue(marks.IsMarked(GameContent.ItemsTable, wandId));
        Assert.HasCount(2, marks.ReadProblems);
        StringAssert.Contains(marks.ReadProblems[0], "line 2");
    }

    [TestMethod]
    public void AMarksFileLine_ThatCantBeRead_IsDroppedAtTheNextSave_AndItsWarningWithIt()
    {
        var wandId = Session.Value.Catalogs.ItemCatalog.Definitions.Single(item => item.Name == "Wand of Fireball").Id;
        Directory.CreateDirectory(Path.GetDirectoryName(MarksPath)!);
        File.WriteAllText(MarksPath, $"{{\"t\":\"Items\",\"id\":\"{ContentGuid.Format(wandId)}\"}}\nnot json\n");
        var (editing, _) = Open();
        var marks = editing.Workspace.Marks;
        var problemsVersion = marks.ReadProblemsVersion;

        Assert.IsTrue(editing.Workspace.HasUnsavedChanges, "A line the save will drop is an unsaved change.");
        Assert.AreEqual("Saved the TODO marks.", editing.Save());

        Assert.IsEmpty(marks.ReadProblems);
        Assert.AreNotEqual(problemsVersion, marks.ReadProblemsVersion);
        Assert.IsFalse(editing.Workspace.HasUnsavedChanges);
        Assert.HasCount(1, File.ReadAllLines(MarksPath));
        Assert.IsEmpty(new TodoMarks(MarksPath).ReadProblems);
    }

    [TestMethod]
    public void ARecordGoneForGood_TakesItsMarkWithIt_AtTheSaveThatMakesItGone()
    {
        var (editing, items) = Open();
        var json = JsonNode.Parse(items.JsonOf(Named(items, "Health Potion").Id))!.AsObject();
        var id = Guid.NewGuid();
        json[ContentTable.IdKey] = ContentGuid.Format(id);
        json["n"] = "Marked Draft Potion";
        var draft = items.CreateNew(json.ToJsonString(), "New Marked Draft Potion")!;
        editing.Save();
        editing.Workspace.Mark(items, draft.Id, null, "Mark");

        Assert.IsTrue(items.Delete(draft.Id, "Delete Marked Draft Potion"));
        Assert.IsTrue(editing.Workspace.Marks.IsMarked(GameContent.ItemsTable, draft.Id), "A deleted record keeps its mark until the deletion is final.");
        editing.Save();

        Assert.IsFalse(items.Contains(draft.Id));
        Assert.IsFalse(editing.Workspace.Marks.IsMarked(GameContent.ItemsTable, draft.Id));
        Assert.IsFalse(editing.Workspace.HasUnsavedChanges, "The marks are as the file last held them -- none -- so nothing is left to write.");

        editing.Workspace.Undo();
        Assert.IsTrue(editing.Workspace.Marks.IsMarked(GameContent.ItemsTable, draft.Id), "Undoing the deletion brings its mark back.");
    }

    private static WorkshopNote NoteOf(string text) => new(text, Today);

    [TestMethod]
    public void AMarkPulledFromGit_IsKeptByTheNextSave_BesideTheOneMadeHere()
    {
        var (editing, items) = Open();
        var wand = Named(items, "Wand of Fireball");
        var potion = Named(items, "Health Potion");
        editing.Workspace.Mark(items, wand.Id, NoteOf("Mine"), "Mark");
        Directory.CreateDirectory(Path.GetDirectoryName(MarksPath)!);
        File.WriteAllText(MarksPath, TodoMarks.LineOf(new TodoMark(GameContent.ItemsTable, potion.Id, [NoteOf("Pulled")])) + "\n");

        editing.Save();

        Assert.HasCount(2, File.ReadAllLines(MarksPath));
        Assert.AreEqual("Pulled", Assert.ContainsSingle(new TodoMarks(MarksPath).Find(GameContent.ItemsTable, potion.Id)!.Notes).Text);
        Assert.IsNotNull(editing.Workspace.Marks.Find(GameContent.ItemsTable, potion.Id));
    }

    [TestMethod]
    public void AMarkChangedHereAndInGit_KeepsBothNotes_AndTwoLinesForOneRecordAreReadAsOne()
    {
        var (editing, items) = Open();
        var wand = Named(items, "Wand of Fireball");
        editing.Workspace.Mark(items, wand.Id, NoteOf("Mine"), "Mark");
        Directory.CreateDirectory(Path.GetDirectoryName(MarksPath)!);
        string LineWith(string text) => TodoMarks.LineOf(new TodoMark(GameContent.ItemsTable, wand.Id, [NoteOf(text)])) + "\n";
        File.WriteAllText(MarksPath, LineWith("Pulled one") + LineWith("Pulled two"));

        editing.Save();

        CollectionAssert.AreEquivalent(new[] { "Mine", "Pulled one", "Pulled two" }, new TodoMarks(MarksPath).Find(GameContent.ItemsTable, wand.Id)!.Notes.Select(note => note.Text).ToArray());
    }

    [TestMethod]
    public void AMarksFileLeftInConflict_IsNotWrittenOver()
    {
        var (editing, items) = Open();
        editing.Workspace.Mark(items, Named(items, "Wand of Fireball").Id, NoteOf("Mine"), "Mark");
        Directory.CreateDirectory(Path.GetDirectoryName(MarksPath)!);
        const string conflicted = "<<<<<<< HEAD\n=======\n>>>>>>> other\n";
        File.WriteAllText(MarksPath, conflicted);

        StringAssert.Contains(editing.Save(), "Couldn't save the TODO marks");

        Assert.AreEqual(conflicted, File.ReadAllText(MarksPath));
        Assert.IsTrue(editing.Workspace.HasUnsavedChanges);
    }
}
