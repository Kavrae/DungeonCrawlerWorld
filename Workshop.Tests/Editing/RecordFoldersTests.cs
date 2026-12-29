using System.Text.Json.Nodes;
using Builders.Editing;
using Builders.Items;
using DungeonCrawlerWorld.Workshop;
using Engine.Content;
using Game.Bootstrap;
using Game.Content;
using Game.Modules.Inventory;
using SpriteFormat;
using UIEngine.UI.Folders;
using Workshop.Editing;

namespace Workshop.Tests.Editing;

/// <summary>The folders records are listed under: changed as undo steps, written with every save beside a copy of master, read back, and rid of records gone for good.</summary>
[TestClass]
public sealed class RecordFoldersTests
{
    private static readonly Lazy<GameSession> Session = new(() => ContentSession.Build(ContentSession.ValidateMods(Path.Combine(AppContext.BaseDirectory, "NoMods"), WorkshopTestContent.Master, []), WorkshopTestContent.Master, [], TextWriter.Null));

    private string _root = null!;
    private string _masterDirectory = null!;
    private string _draftsDirectory = null!;

    private string FoldersPath => Path.Combine(_root, "Workshop", "RecordFolders.jsonl");

    [TestInitialize]
    public void CopyMaster()
    {
        _root = Path.Combine(Path.GetTempPath(), "WorkshopRecordFolders", Guid.NewGuid().ToString("N"));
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

    private sealed class Bench
    {
        public required ContentEditing Editing { get; init; }

        public required ContentEditingTable<ItemDefinition> Items { get; init; }

        public required RecordFolderEdits Edits { get; init; }

        public required List<string> Status { get; init; }

        public ContentWorkspace Workspace => Editing.Workspace;

        public ListFolders<Guid> Folders => Workspace.Folders.For(GameContent.ItemsTable);

        public Guid Wand => IdOf("Wand of Fireball");

        public Guid Potion => IdOf("Health Potion");

        public Guid IdOf(string name) => Items.Documents.Single(document => document.LastGood.Name == name).Id;
    }

    /// <param name="modOnlyItem">An item only a mod supplies; null for none.</param>
    private Bench Open(ItemDefinition? modOnlyItem = null)
    {
        var saving = new ContentSaving(
            new ContentSaveSource(
                table => new ContentTableFiles(table, Path.Combine(_masterDirectory, GameContent.FileNameOf(table)), Path.Combine(_draftsDirectory, GameContent.FileNameOf(table))),
                () => ContentSession.ReadMasterFiles(_masterDirectory),
                files => ContentSession.TrialBuild(files, [])),
            () => Session.Value)
        {
            RecordFoldersPath = FoldersPath,
        };
        var session = Session.Value;
        var workspace = new ContentWorkspace(session, saving);
        List<ItemDefinition> definitions = [.. session.Catalogs.ItemCatalog.Definitions];
        if (modOnlyItem is not null)
        {
            definitions.Add(modOnlyItem);
        }

        var items = new ContentEditingTable<ItemDefinition>(workspace, GameContent.ItemsTable, "Items", definitions, item => item.Name, item => item.Id == modOnlyItem?.Id ? "TestMod" : null, session.ContentChecks.ProblemsOf, ActivatableAppearance.Of, ActivatableAppearance.Fields, ItemsTab.PlaceholderJsonOf);
        items.EvaluateAll();
        var status = new List<string>();
        return new Bench { Editing = new ContentEditing(workspace), Items = items, Edits = new RecordFolderEdits(workspace, items, status.Add), Status = status };
    }

    private static string CopyOf(Bench bench, Guid id, Guid copyId, string name)
    {
        var json = JsonNode.Parse(bench.Items.JsonOf(id))!.AsObject();
        json[ContentTable.IdKey] = ContentGuid.Format(copyId);
        json["n"] = name;
        return json.ToJsonString();
    }

    [TestMethod]
    public void EachChange_IsOneStep_ThatUndoAndRedoTakeBackAndPutBack()
    {
        var bench = Open();
        var folderId = bench.Edits.Create("Magic", [bench.Wand, bench.Potion]);
        Assert.AreEqual("Moved 2 items to the new folder Magic.", bench.Status[^1]);

        bench.Workspace.Undo();
        Assert.IsNull(bench.Folders.Find(folderId), "One undo takes the folder and both moves back.");
        Assert.IsNull(bench.Folders.FolderOf(bench.Wand));
        bench.Workspace.Redo();
        Assert.AreEqual(folderId, bench.Folders.FolderOf(bench.Potion)?.Id);

        bench.Edits.Rename(folderId, "Arcane");
        bench.Workspace.Undo();
        Assert.AreEqual("Magic", bench.Folders.Find(folderId)!.Name);

        bench.Edits.Move([bench.Wand], null);
        Assert.IsNull(bench.Folders.FolderOf(bench.Wand));
        bench.Workspace.Undo();
        Assert.AreEqual(folderId, bench.Folders.FolderOf(bench.Wand)?.Id);
    }

    [TestMethod]
    public void DeletingAFullFolder_PutsItsRecordsOutside_AndOneUndoPutsEverythingBack()
    {
        var bench = Open();
        var folderId = bench.Edits.Create("Magic", [bench.Wand, bench.Potion]);

        bench.Edits.Delete(folderId);
        Assert.AreEqual("Deleted the folder Magic: 2 items now outside folders.", bench.Status[^1]);
        Assert.IsNull(bench.Folders.FolderOf(bench.Wand));

        bench.Workspace.Undo();
        Assert.AreEqual("Magic", bench.Folders.Find(folderId)?.Name);
        CollectionAssert.AreEquivalent(new[] { bench.Wand, bench.Potion }, bench.Folders.KeysIn(folderId).ToArray());

        bench.Workspace.Redo();
        Assert.IsNull(bench.Folders.Find(folderId));
        Assert.IsNull(bench.Folders.FolderOf(bench.Potion));
    }

    [TestMethod]
    public void AChange_IsUnsavedUntilASave_ThatANewWorkspaceReadsBack_AndNeverMarksTheRecordChanged()
    {
        var bench = Open();
        var folderId = bench.Edits.Create("Magic", [bench.Wand]);

        Assert.IsTrue(bench.Workspace.HasUnsavedChanges);
        Assert.IsFalse(bench.Items.HasChanges, "Moving a record isn't a change to it.");
        Assert.AreEqual("Saved the folders.", bench.Editing.Save());
        Assert.IsFalse(bench.Workspace.HasUnsavedChanges);
        Assert.HasCount(2, File.ReadAllLines(FoldersPath));

        var reopened = Open();
        Assert.AreEqual(("Magic", folderId), (reopened.Folders.FolderOf(reopened.Wand)?.Name, reopened.Folders.FolderOf(reopened.Wand)?.Id));
        Assert.IsEmpty(reopened.Workspace.Folders.ReadProblems);
        Assert.IsFalse(reopened.Workspace.HasUnsavedChanges);
    }

    [TestMethod]
    public void UndoneBackToWhatWasSaved_NothingIsUnsaved()
    {
        var bench = Open();
        var folderId = bench.Edits.Create("Magic", [bench.Wand]);
        bench.Editing.Save();

        bench.Edits.Delete(folderId);
        Assert.IsTrue(bench.Workspace.HasUnsavedChanges);
        bench.Workspace.Undo();

        Assert.IsFalse(bench.Workspace.HasUnsavedChanges);
    }

    [TestMethod]
    public void AFileInAnyOrder_IsRead_AndABadLineOrAMissingFolder_IsReportedAndDroppedAtTheNextSave()
    {
        var bench = Open();
        var folderId = Guid.NewGuid();
        Directory.CreateDirectory(Path.GetDirectoryName(FoldersPath)!);
        File.WriteAllLines(FoldersPath,
        [
            RecordFolders.LineOf(GameContent.ItemsTable, bench.Wand, folderId),
            RecordFolders.LineOf(GameContent.ItemsTable, new ListFolder(folderId, "Magic")),
            "not json",
            RecordFolders.LineOf(GameContent.ItemsTable, new ListFolder(Guid.NewGuid(), "magic")),
            RecordFolders.LineOf(GameContent.ItemsTable, bench.Potion, Guid.NewGuid()),
        ]);

        var opened = Open();

        Assert.AreEqual("Magic", opened.Folders.FolderOf(opened.Wand)?.Name, "A record's line may come before its folder's.");
        Assert.IsNull(opened.Folders.FolderOf(opened.Potion));
        Assert.HasCount(3, opened.Workspace.Folders.ReadProblems);
        foreach (var lineNumber in new[] { 3, 4, 5 })
        {
            Assert.IsTrue(opened.Workspace.Folders.ReadProblems.Any(problem => problem.Contains($"line {lineNumber}:", StringComparison.Ordinal)), $"Line {lineNumber} is reported.");
        }

        opened.Editing.Save();
        Assert.IsEmpty(opened.Workspace.Folders.ReadProblems);
        Assert.HasCount(2, File.ReadAllLines(FoldersPath));
    }

    [TestMethod]
    public void ADuplicate_JoinsItsOriginalsFolder_InTheSameStep_AndANewRecordStartsOutside()
    {
        var bench = Open();
        var folderId = bench.Edits.Create("Magic", [bench.Wand]);
        var copyId = Guid.NewGuid();

        Assert.IsNotNull(bench.Items.CreateNew(CopyOf(bench, bench.Wand, copyId, "Wand copy"), "Duplicate Wand of Fireball", bench.Wand));
        Assert.AreEqual(folderId, bench.Folders.FolderOf(copyId)?.Id);
        StringAssert.EndsWith(bench.Editing.Undo(null), ": 1 item.", "The copy's folder isn't counted beside the copy.");
        Assert.IsFalse(bench.Items.Contains(copyId));
        Assert.IsNull(bench.Folders.FolderOf(copyId));
        bench.Workspace.Redo();
        Assert.AreEqual(folderId, bench.Folders.FolderOf(copyId)?.Id);

        var pastedId = Guid.NewGuid();
        bench.Items.CreateNew(CopyOf(bench, bench.Wand, pastedId, "Wand pasted"), "Paste Wand");
        Assert.IsNull(bench.Folders.FolderOf(pastedId));
    }

    [TestMethod]
    public void ADeletedRecord_KeepsItsFolderUntilItIsGoneForGood()
    {
        var bench = Open();
        var draftId = Guid.NewGuid();
        bench.Items.CreateNew(CopyOf(bench, bench.Potion, draftId, "Draft Potion"), "New Draft Potion");
        var folderId = bench.Edits.Create("Drafts", [draftId]);
        bench.Editing.Save();

        Assert.IsTrue(bench.Items.Delete(draftId, "Delete Draft Potion"));
        Assert.AreEqual(folderId, bench.Folders.FolderOf(draftId)?.Id);
        bench.Editing.Save();

        Assert.IsNull(bench.Folders.FolderOf(draftId));
        Assert.HasCount(1, File.ReadAllLines(FoldersPath), "Only the folder is left.");
        Assert.IsFalse(bench.Workspace.HasUnsavedChanges);

        bench.Workspace.Undo();
        Assert.IsTrue(bench.Items.Contains(draftId));
        Assert.AreEqual(folderId, bench.Folders.FolderOf(draftId)?.Id, "Undoing the deletion brings its folder back.");
        bench.Editing.Save();
        Assert.HasCount(2, File.ReadAllLines(FoldersPath));
    }

    [TestMethod]
    public void MovedToAFolderGoneSince_NothingMoves_AndTheStatusLineSaysSo()
    {
        var bench = Open();
        var folderId = bench.Edits.Create("Magic", []);
        bench.Workspace.Undo();

        bench.Edits.Move([bench.Wand], folderId);

        Assert.IsNull(bench.Folders.FolderOf(bench.Wand));
        Assert.AreEqual("That folder is gone, so nothing was moved.", bench.Status[^1]);
    }

    [TestMethod]
    public void ARecordOnlyAModHas_CantBeMoved()
    {
        var source = Open();
        var modId = Guid.NewGuid();
        source.Items.CreateNew(CopyOf(source, source.Potion, modId, "Mod Potion"), "New Mod Potion");
        var bench = Open(source.Items.Find(modId)!.LastGood);

        Assert.AreEqual("Mod Potion is supplied by a mod, so it can't be put in a folder.", bench.Edits.MoveRefusal([bench.Wand, modId])?.Text);
        Assert.IsNull(bench.Edits.MoveRefusal([bench.Wand]));
    }

    [TestMethod]
    public void UndoingAMove_ShowsTheRecordsMoved_AndUndoingAFoldersOwnChange_OpensItsClosedTab()
    {
        var bench = Open();
        var view = new RecordingTableView(GameContent.ItemsTable, isOpen: true);
        bench.Editing.RegisterView(view);
        bench.Edits.Create("Magic", [bench.Wand, bench.Potion]);

        bench.Editing.Undo(null);
        CollectionAssert.AreEquivalent(new[] { bench.Wand, bench.Potion }, view.ShownRecordIds.ToArray());

        var other = Open();
        other.Editing.RegisterView(new RecordingTableView(GameContent.ItemsTable, isOpen: false));
        other.Edits.Create("Empty", []);
        var itemsTab = new RecordingEditingTab("Items");
        var navigator = new TabNavigator([new RecordingEditingTab("Other"), itemsTab], _ => { }, new SilentStatus());
        other.Editing.Undo(navigator);
        Assert.IsTrue(navigator.ProcessPendingRequest());
        Assert.IsNull(itemsTab.SelectedRecordId);
    }

    [TestMethod]
    public void TheShippedFolders_ReadWithoutProblems_AndHoldOnlyShippedRecords()
    {
        var shippedPath = Path.Combine(TestRepository.Root, "DungeonCrawlerWorld", "Content", "Workshop", "RecordFolders.jsonl");
        var folders = new RecordFolders(shippedPath);

        Assert.IsEmpty(folders.ReadProblems);
        foreach (var fileName in new[] { SpriteManifest.FileName, "Sheets.jsonl" })
        {
            var tableFolders = folders.For(Path.GetFileNameWithoutExtension(fileName));
            var recordIds = tableFolders.InNameOrder.SelectMany(folder => tableFolders.KeysIn(folder.Id)).ToHashSet();
            var master = File.ReadLines(ShippedMaster.PathOf(fileName));
            var masterIds = master.Select(static line => ContentTable.TryReadId(line, out var id) ? id : (Guid?)null).OfType<Guid>().ToHashSet();
            Assert.IsEmpty(recordIds.Except(masterIds), "No line is about a record master doesn't have.");
        }
    }

    [TestMethod]
    public void AFoldersFilePulledFromGit_IsMergedByTheNextSave_WithWhatChangedHere()
    {
        var bench = Open();
        var magicId = bench.Edits.Create("Magic", [bench.Wand]);
        bench.Editing.Save();
        var pulledBench = Open();
        var suppliesId = pulledBench.Edits.Create("Supplies", [pulledBench.Potion]);
        pulledBench.Edits.Rename(magicId, "Arcane");
        pulledBench.Editing.Save();
        var idol = bench.IdOf("Toxic Idol");

        bench.Edits.Move([idol], magicId);
        bench.Editing.Save();

        var saved = Open();
        Assert.AreEqual("Arcane", saved.Folders.Find(magicId)?.Name);
        Assert.AreEqual(magicId, saved.Folders.FolderOf(bench.Wand)?.Id);
        Assert.AreEqual(magicId, saved.Folders.FolderOf(idol)?.Id);
        Assert.AreEqual(suppliesId, saved.Folders.FolderOf(bench.Potion)?.Id);
        Assert.AreEqual("Arcane", bench.Folders.Find(magicId)?.Name, "The open tab shows what was taken in.");
        Assert.IsFalse(bench.Workspace.HasUnsavedChanges);
    }

    [TestMethod]
    public void APulledFolderNamedAsOneMadeHere_GetsANumber_AndADeletedOneStaysWhileARecordMovedHereIsInIt()
    {
        var bench = Open();
        var keptId = bench.Edits.Create("Kept", [bench.Wand]);
        bench.Editing.Save();
        var pulledBench = Open();
        var pulledId = pulledBench.Edits.Create("Magic", [pulledBench.Wand]);
        pulledBench.Edits.Delete(keptId);
        pulledBench.Editing.Save();

        var madeId = bench.Edits.Create("Magic", []);
        bench.Edits.Move([bench.Potion], keptId);
        bench.Editing.Save();

        var saved = Open();
        Assert.AreEqual("Magic", saved.Folders.Find(madeId)?.Name);
        Assert.AreEqual("Magic 2", saved.Folders.Find(pulledId)?.Name);
        Assert.AreEqual(keptId, saved.Folders.FolderOf(bench.Potion)?.Id);
        Assert.AreEqual(pulledId, saved.Folders.FolderOf(bench.Wand)?.Id);
    }
}
