using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Nodes;
using Engine.Content;
using Workshop.Editing;

namespace Cadence.Tests.WorkshopTests.Editing;

/// <summary>The editing table and its saver over a record type no game declares, in a workspace with no game session: edit, undo, save to Drafts and publish to master.</summary>
[TestClass]
public sealed class ContentEditingTableTests
{
    private static readonly Guid CrateId = new("6b0f6f5e-6b8c-4b1e-9a51-0000000000c1");
    private static readonly Guid BarrelId = new("6b0f6f5e-6b8c-4b1e-9a51-0000000000c2");

    private string _directory = null!;

    [TestInitialize]
    public void Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), "WorkshopContentEditingTable", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        File.WriteAllText(MasterPath, ContentTable.Write(EditingTestSchema.TableName, [BoxNamed(CrateId, "Crate"), BoxNamed(BarrelId, "Barrel")], EditingTestSchema.Types));
    }

    [TestCleanup]
    public void Cleanup() => TestDirectory.TryDelete(_directory);

    private string MasterPath => Path.Combine(_directory, "Boxes.jsonl");

    private string DraftsPath => Path.Combine(_directory, "Drafts", "Boxes.jsonl");

    private static EditingTestSchema.Box BoxNamed(Guid id, string name) => new(id, name, 1, 0f, false, EditingTestSchema.Shade.Plain, null, null, [], string.Empty);

    private static ContentInspectorEdit Rename(string name) => new("Rename", record => record.SetField(ContentPath.Root, EditingTestSchema.Types.GetValueCodec(record.ValueType).Schema, "n", JsonValue.Create(name)), MergeKey: null, ChangesShape: false);

    /// <summary>The table opened over the files as they are now, its trial builds answered by trialBuild (passing when null).</summary>
    private (TestWorkspace Workspace, ContentEditingTable<EditingTestSchema.Box> Boxes) Open(Func<IReadOnlyDictionary<string, string>, ContentTrialOutcome>? trialBuild = null)
    {
        var workspace = new TestWorkspace(new ContentSaveSource(
            tableName => new ContentTableFiles(tableName, MasterPath, DraftsPath),
            () => new Dictionary<string, string> { ["Boxes.jsonl"] = File.ReadAllText(MasterPath) },
            trialBuild ?? (_ => new ContentTrialOutcome([], null))));
        var boxes = new ContentEditingTable<EditingTestSchema.Box>(workspace, EditingTestSchema.TableName, "Boxes", [], box => box.Name, _ => null, box => box.Name == "Refused" ? ["The name is refused."] : []);
        boxes.EvaluateAll();
        return (workspace, boxes);
    }

    [TestMethod]
    public void AnEdit_IsOneStep_UndoneAndRedone()
    {
        var (workspace, boxes) = Open();

        boxes.Apply(boxes.Find(CrateId)!, Rename("Chest"));
        Assert.AreEqual("Chest", boxes.Find(CrateId)!.LastGood.Name);
        Assert.IsTrue(boxes.HasChanges);

        workspace.Undo();
        Assert.AreEqual("Crate", boxes.Find(CrateId)!.LastGood.Name);
        Assert.IsFalse(boxes.HasChanges);

        workspace.Redo();
        Assert.AreEqual("Chest", boxes.Find(CrateId)!.LastGood.Name);
    }

    [TestMethod]
    public void Save_WritesADraft_AndLeavesMaster_AndReopeningShowsTheDraft()
    {
        var masterBefore = File.ReadAllText(MasterPath);
        var (workspace, boxes) = Open();
        boxes.Apply(boxes.Find(CrateId)!, Rename("Chest"));

        var report = workspace.Save(publishes: false);

        Assert.AreEqual(ContentSaveDestination.Drafts, report.Results.Single().Destination);
        Assert.AreEqual(masterBefore, File.ReadAllText(MasterPath));
        Assert.IsFalse(boxes.HasChanges);
        var reopened = Open().Boxes.Find(CrateId)!;
        Assert.AreEqual(("Chest", true, true), (reopened.LastGood.Name, reopened.IsDraft, reopened.IsInMaster));
    }

    [TestMethod]
    public void Publish_ChangesOnlyTheRecordsLine_AndTakesItsDraftAway()
    {
        var masterBefore = File.ReadAllLines(MasterPath);
        var (workspace, boxes) = Open();
        boxes.Apply(boxes.Find(CrateId)!, Rename("Chest"));
        workspace.Save(publishes: false);

        var report = workspace.Save(publishes: true);

        Assert.AreEqual(ContentSaveDestination.Master, report.Results.Single().Destination);
        var changed = masterBefore.Zip(File.ReadAllLines(MasterPath)).Where(lines => lines.First != lines.Second).ToList();
        StringAssert.Contains(changed.Single().Second, "Chest");
        Assert.IsFalse(Open().Boxes.Find(CrateId)!.IsDraft);
        Assert.IsFalse(boxes.HasUnpublishedChanges);
    }

    [TestMethod]
    public void ARecordFailingItsChecks_IsPublishedToDrafts_AndTheOthersToMaster()
    {
        var (workspace, boxes) = Open();
        boxes.Apply(boxes.Find(CrateId)!, Rename("Refused"));
        boxes.Apply(boxes.Find(BarrelId)!, Rename("Cask"));

        var report = workspace.Save(publishes: true);

        Assert.AreEqual(ContentSaveDestination.Drafts, report.Results.Single(result => result.Id == CrateId).Destination);
        Assert.AreEqual(ContentSaveDestination.Master, report.Results.Single(result => result.Id == BarrelId).Destination);
        var master = File.ReadAllText(MasterPath);
        StringAssert.Contains(master, "Crate");
        StringAssert.Contains(master, "Cask");
    }

    [TestMethod]
    public void ATrialBuildThatFailsTheRecord_KeepsItInDrafts_AndLeavesMaster()
    {
        var masterBefore = File.ReadAllText(MasterPath);
        var (workspace, boxes) = Open(files => files["Boxes.jsonl"].Contains("Chest", StringComparison.Ordinal)
            ? new ContentTrialOutcome([new ContentFailure("Boxes.jsonl", 2, CrateId, "Chests don't build.")], null)
            : new ContentTrialOutcome([], null));
        boxes.Apply(boxes.Find(CrateId)!, Rename("Chest"));

        var result = workspace.Save(publishes: true).Results.Single();

        Assert.AreEqual(ContentSaveDestination.Drafts, result.Destination);
        StringAssert.Contains(result.Reasons.Single(), "Chests don't build.");
        Assert.AreEqual(masterBefore, File.ReadAllText(MasterPath));
    }

    [TestMethod]
    public void ATrialBuildThatFailsWhole_ChangesNothingInMaster_ADeletionIncluded()
    {
        var masterBefore = File.ReadAllText(MasterPath);
        var (workspace, boxes) = Open(_ => new ContentTrialOutcome([], "Nothing builds."));
        boxes.Apply(boxes.Find(CrateId)!, Rename("Chest"));
        boxes.Delete(BarrelId, "Delete Barrel");

        var report = workspace.Save(publishes: true);

        Assert.AreEqual(ContentSaveDestination.Drafts, report.Results.Single().Destination);
        Assert.AreEqual(BarrelId, report.RefusedRemovals.Single().Key.Id);
        Assert.AreEqual(masterBefore, File.ReadAllText(MasterPath));
        Assert.IsTrue(boxes.IsDeleted(BarrelId));
    }

    /// <summary>The least a table needs of a workspace: its types, a log, and somewhere to save.</summary>
    private sealed class TestWorkspace(ContentSaveSource source) : IContentEditingWorkspace
    {
        private readonly List<IContentEditingTable> _tables = [];
        private readonly ContentEditLog _log = new();

        public ContentTypeRegistry Types => EditingTestSchema.Types;

        public ContentSaveReport Save(bool publishes) => new ContentSaver(source, _tables).Save(only: null, publishes);

        public void Undo()
        {
            foreach (var change in _log.Undo()!.Changes)
            {
                TableNamed(change.TableName)!.Restore(change.RecordId, change.Before);
            }
        }

        public void Redo()
        {
            foreach (var change in _log.Redo()!.Changes)
            {
                TableNamed(change.TableName)!.Restore(change.RecordId, change.After);
            }
        }

        public void Register(IContentEditingTable table) => _tables.Add(table);

        public ContentTableFiles? FilesOf(string tableName) => source.FilesOf(tableName);

        public bool IsMarked(string tableName, Guid id) => false;

        public IEnumerable<ContentAppearance> AllAppearances() => _tables.SelectMany(table => table.Appearances);

        public string? ResolvesToNothing(string tableName, Guid id) => null;

        public string? ReplacementProblem(IContentEditingTable table, Guid id, Guid replacement) => null;

        public void Record(IContentEditingTable table, EditableContentRecord record, ContentInspectorEdit edit)
        {
            var before = record.Json;
            edit.Apply(record);
            Record(table, edit.Description, new ContentEditChange(table.TableName, record.Id, before, record.Json));
        }

        public void RecordCreation(IContentEditingTable table, EditableContentRecord record, string description, Guid? originalId = null) =>
            RecordCreations(table, [record], description);

        public void RecordCreations(IContentEditingTable table, IReadOnlyList<EditableContentRecord> records, string description, IReadOnlyDictionary<Guid, Guid>? originalIds = null) =>
            Record(table, description, [.. records.Select(record => new ContentEditChange(table.TableName, record.Id, null, record.Json))]);

        public void RecordRemoval(IContentEditingTable table, EditableContentRecord record, string description) =>
            RecordRemovals(table, [record], description);

        public void RecordRemovals(IContentEditingTable table, IReadOnlyList<EditableContentRecord> records, string description) =>
            Record(table, description, [.. records.Select(record => new ContentEditChange(table.TableName, record.Id, record.Json, null))]);

        public void ReevaluateRecordsNaming(string tableName, Guid id)
        {
            foreach (var table in _tables)
            {
                table.ReevaluateRecordsNaming(tableName, id, TableNamed(tableName));
            }
        }

        public void RefreshCrossRecordProblems()
        {
            foreach (var table in _tables)
            {
                table.RefreshCrossRecordProblems();
            }
        }

        public bool Exists(string tableName, Guid id) => TableNamed(tableName)?.Contains(id) == true;

        public bool TryResolve<T>(Guid id, [MaybeNullWhen(false)] out T value)
            where T : class
        {
            value = null;
            return false;
        }

        private void Record(IContentEditingTable table, string description, params ContentEditChange[] changes) =>
            _log.Record(new ContentEditStep(description, table.TableName, changes[0].RecordId, changes));

        private IContentEditingTable? TableNamed(string tableName) => _tables.FirstOrDefault(table => table.TableName == tableName);
    }
}
