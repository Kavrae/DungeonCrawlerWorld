using Engine.Content;
using Engine.Persistence;

namespace Cadence.Tests.EngineTests.Persistence;

/// <summary>One table of a save, over a record type no game declares: what is saved, overridden, drafted and published.</summary>
[TestClass]
public sealed class ContentStoreTableTests
{
    private const string NameProblem = "The name is empty.";

    private static readonly Guid LowerId = new("0c1e3a5b-7d9f-4b2d-8e6a-0000000000a1");
    private static readonly Guid IdNamespace = new("0c1e3a5b-7d9f-4b2d-8e6a-0000000000ff");
    private static readonly ContentTypeRegistry Types = ContentTypeRegistry.ForOwners(new BadgeTypes());

    private readonly Dictionary<Guid, Badge> _registered = [];
    private string _directory = null!;

    [TestInitialize]
    public void CreateDirectory() => _directory = Directory.CreateTempSubdirectory().FullName;

    [TestCleanup]
    public void DeleteDirectory() => Directory.Delete(_directory, recursive: true);

    private SaveFolder OpenSave() => SaveFolder.OpenOrCreate(_directory, "Test");

    private ContentStoreTable<Badge> TableOver(SaveFolder save)
    {
        var lower = new Dictionary<Guid, Badge> { [LowerId] = new(LowerId, "Lower") };
        var rules = new ContentStoreTableRules<Badge>(
            "Badges",
            "Badges.jsonl",
            "badge",
            IdNamespace,
            static badge => badge.Id,
            static (badge, id) => badge with { Id = id },
            (Guid id, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out Badge badge) => _registered.TryGetValue(id, out badge),
            badge => _registered.Add(badge.Id, badge),
            static badge => badge.Name.Length == 0 ? [NameProblem] : []);
        return new ContentStoreTable<Badge>(rules, save, Types, NoContentReferences.Instance, (Guid id, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out Badge badge) => lower.TryGetValue(id, out badge), overriddenIds: []);
    }

    private static string[] RecordLines(SaveFolder save, string path)
    {
        save.Writer.Flush();
        return File.Exists(path) ? [.. File.ReadAllLines(path).Skip(1)] : [];
    }

    [TestMethod]
    public void TheSameDefinitionTwice_IsOneRecord_RegisteredOnce()
    {
        using var save = OpenSave();
        var table = TableOver(save);

        var first = table.CreatePersistent(new Badge(Guid.NewGuid(), "Star"));
        var second = table.CreatePersistent(new Badge(Guid.NewGuid(), "Star"));

        Assert.AreEqual(ContentStoreOutcome.Saved, first.Outcome);
        Assert.AreEqual(ContentStoreOutcome.AlreadySaved, second.Outcome);
        Assert.AreEqual(first.Id, second.Id);
        Assert.AreEqual("Star", _registered[first.Id].Name);
        Assert.HasCount(1, RecordLines(save, table.DefinitionsPath));
    }

    [TestMethod]
    public void AnOverride_IsWrittenButNotRegistered_AndRemovingItGivesBackTheLowerDefinition()
    {
        using var save = OpenSave();
        var table = TableOver(save);

        Assert.AreEqual(ContentStoreOutcome.Saved, table.Override(new Badge(LowerId, "Changed")).Outcome);
        Assert.AreEqual(ContentStoreOutcome.AlreadySaved, table.Override(new Badge(LowerId, "Changed")).Outcome);
        Assert.Contains(LowerId, table.OverriddenIds);
        Assert.IsEmpty(_registered);

        var removed = table.RemoveOverride(LowerId);

        Assert.AreEqual(ContentStoreOutcome.Removed, removed.Outcome);
        Assert.AreEqual("Lower", removed.Definition!.Name);
        Assert.IsEmpty(table.OverriddenIds);
        CollectionAssert.AreEqual(
            new[] { ContentTable.WriteLine(new Badge(LowerId, "Changed"), Types), ContentTable.WriteRemoval(LowerId) },
            RecordLines(save, table.DefinitionsPath));
    }

    [TestMethod]
    public void OverridingAGuidNoLowerLayerHas_IsRefused_NamingTheRecordByTheTablesNoun()
    {
        using var save = OpenSave();
        var table = TableOver(save);

        var refused = table.Override(new Badge(Guid.NewGuid(), "Star"));

        Assert.AreEqual(ContentStoreOutcome.Refused, refused.Outcome);
        Assert.Contains("badge", refused.Problems.Single());
        Assert.IsEmpty(RecordLines(save, table.DefinitionsPath));
    }

    [TestMethod]
    public void ADraftThatNowPasses_IsPublishedUnderItsDerivedGuid_AndOneThatDoesntStays()
    {
        using var save = OpenSave();
        var table = TableOver(save);
        var failing = table.CreatePersistent(new Badge(Guid.Empty, string.Empty));
        var stillFailing = table.CreatePersistent(new Badge(Guid.Empty, string.Empty));
        Assert.AreEqual(ContentStoreOutcome.SavedAsDraft, failing.Outcome);
        Assert.AreEqual(NameProblem, failing.Problems.Single());
        Assert.IsEmpty(_registered);
        table.SaveDraft(failing.Definition! with { Name = "Star" });

        var published = table.PublishDrafts();

        Assert.AreEqual(ContentStoreOutcome.Saved, published[0].Outcome);
        Assert.AreEqual(table.DerivedIdOf(new Badge(Guid.Empty, "Star")), published[0].Id);
        Assert.AreEqual(ContentStoreOutcome.KeptAsDraft, published[1].Outcome);
        Assert.AreEqual("Star", _registered.Values.Single().Name);
        CollectionAssert.AreEqual(new[] { stillFailing.Id }, table.DraftIds().ToArray());
    }

    private sealed record Badge(Guid Id, string Name);

    private sealed class BadgeCodec : ContentCodec<Badge>
    {
        public override ContentSchema Schema { get; } = new(nameof(Badge),
        [
            ContentField.Guid(ContentTable.IdKey, "Id", isRequired: true),
            ContentField.Text("n", "Name", isRequired: true),
        ]);

        public override void WriteProperties(ContentWriter writer, Badge value)
        {
            writer.Guid(ContentTable.IdKey, value.Id);
            writer.String("n", value.Name);
        }

        public override Badge Read(ContentObject element) => new(element.Guid(ContentTable.IdKey), element.String("n"));
    }

    private sealed class BadgeTypes : IContentTypeOwner
    {
        public string Name => "Badges";

        public void DeclareContentTypes(ContentTypeDeclarations contentTypes) => contentTypes.RegisterValue(new BadgeCodec());
    }
}
