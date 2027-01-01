using System.Diagnostics.CodeAnalysis;
using Engine.Content;
using Engine.Modules;

namespace Cadence.Tests.EngineTests.ContentTables;

/// <summary>Tables read a record at a time across layers, and the loader that registers them in a catalog, over two record types no game declares that can name each other.</summary>
[TestClass]
public sealed class IndexedContentTableTests
{
    private const string BadgesTable = "Badges";
    private const string BadgesFile = "Badges.jsonl";
    private const string RibbonsTable = "Ribbons";
    private const string RibbonsFile = "Ribbons.jsonl";
    private const string RefusedName = "Refused";

    private static readonly Guid FirstBadgeId = new("0c1e3a5b-7d9f-4b2d-8e6a-0000000000c1");
    private static readonly Guid SecondBadgeId = new("0c1e3a5b-7d9f-4b2d-8e6a-0000000000c2");
    private static readonly Guid ThirdBadgeId = new("0c1e3a5b-7d9f-4b2d-8e6a-0000000000c3");
    private static readonly Guid FirstRibbonId = new("0c1e3a5b-7d9f-4b2d-8e6a-0000000000d1");
    private static readonly Guid SecondRibbonId = new("0c1e3a5b-7d9f-4b2d-8e6a-0000000000d2");
    private static readonly ContentTypeRegistry Types = ContentTypeRegistry.ForOwners(new TestTypes());

    private static string Record(Guid id, string name, Guid? named = null) =>
        named is { } namedId
            ? $"{{\"id\":\"{ContentGuid.Format(id)}\",\"n\":\"{name}\",\"r\":\"{ContentGuid.Format(namedId)}\"}}"
            : $"{{\"id\":\"{ContentGuid.Format(id)}\",\"n\":\"{name}\"}}";

    private static string Undecodable(Guid id) => $"{{\"id\":\"{ContentGuid.Format(id)}\",\"n\":\"Broken\",\"nonsense\":1}}";

    private static string Table(string tableName, params string[] lines) => ContentTable.Header(tableName) + "\n" + string.Join("\n", lines) + "\n";

    private static ContentLayer Layer(ContentLayerKind kind, params string[] badges) =>
        ContentLayer.FromText(kind.ToString(), kind, new Dictionary<string, string> { [BadgesFile] = Table(BadgesTable, badges) });

    private static IReadOnlyList<string> ProblemsOf(Badge badge) => badge.Name == RefusedName ? ["The name is refused."] : [];

    [TestMethod]
    public void ARecord_IsDecodedOnlyWhenAskedFor_AndIsTheSameInstanceFromEveryThread()
    {
        var tables = new Tables(Layer(ContentLayerKind.Master, Record(FirstBadgeId, "First"), Record(SecondBadgeId, "Second")));
        CollectionAssert.AreEqual(new[] { "First", "Second" }, tables.Badges.Summaries.Select(summary => summary.Name).ToArray());
        Assert.AreEqual(0, tables.Badges.LoadedCount);

        var loaded = new Badge?[32];
        Parallel.For(0, loaded.Length, index => tables.Badges.TryLoad(FirstBadgeId, out loaded[index]));

        Assert.IsTrue(loaded.All(badge => badge is not null && ReferenceEquals(badge, loaded[0])));
        Assert.AreEqual(1, tables.Badges.LoadedCount);
        Assert.IsTrue(tables.Badges.IsDecoded(FirstBadgeId));
        Assert.IsFalse(tables.Badges.IsDecoded(SecondBadgeId));
        Assert.IsFalse(tables.Badges.Has(ThirdBadgeId));
    }

    [TestMethod]
    public void ASavesRecordThatDoesntDecode_IsLeftOutForTheOneBeneath_AndCounted()
    {
        var master = Layer(ContentLayerKind.Master, Record(FirstBadgeId, "Master's"));
        var save = Layer(ContentLayerKind.Save, Undecodable(FirstBadgeId));
        var tables = new Tables(master, save);

        Assert.IsTrue(tables.Badges.TryLoad(FirstBadgeId, out var badge));

        Assert.AreEqual("Master's", badge.Name);
        Assert.IsTrue(tables.Badges.TryGetLocation(FirstBadgeId, out var location));
        Assert.AreSame(master, location.Layer);
        Assert.AreEqual(new ContentTableCounts(1, 1, 0), tables.Badges.CountIn(master));
        Assert.AreEqual(new ContentTableCounts(0, 0, 1), tables.Badges.CountIn(save));
    }

    [TestMethod]
    public void AMasterRecordThatDoesntDecode_StopsAReadThatThrows_AndIsLeftOutOfOneThatCollects()
    {
        var master = Layer(ContentLayerKind.Master, Undecodable(FirstBadgeId));

        Assert.ThrowsExactly<InvalidOperationException>(() => new Tables(master).Badges.TryLoad(FirstBadgeId, out _));

        var collecting = new Tables([master], throwsOnFailure: false);
        Assert.IsFalse(collecting.Badges.TryLoad(FirstBadgeId, out _));
        Assert.IsTrue(collecting.Badges.IsDecoded(FirstBadgeId));
        Assert.ContainsSingle(collecting.State.Failures);
    }

    [TestMethod]
    public void ASavesRecordThatFailsItsChecks_IsReported_AndTheOneBeneathLoaded_AndAMastersThrows()
    {
        var master = Layer(ContentLayerKind.Master, Record(FirstBadgeId, "Master's"), Record(SecondBadgeId, RefusedName));
        var save = Layer(ContentLayerKind.Save, Record(FirstBadgeId, RefusedName), Record(ThirdBadgeId, RefusedName));
        var tables = new Tables(master, save);
        var reported = new List<ContentFailure>();

        Assert.IsTrue(tables.Badges.TryLoadChecked(FirstBadgeId, ProblemsOf, reported.Add, out var badge));
        Assert.AreEqual("Master's", badge.Name);
        Assert.IsTrue(tables.Badges.TryLoad(FirstBadgeId, out var loadedAfter));
        Assert.AreSame(badge, loadedAfter);

        Assert.IsFalse(tables.Badges.TryLoadChecked(ThirdBadgeId, ProblemsOf, reported.Add, out _));
        CollectionAssert.AreEqual(new Guid?[] { FirstBadgeId, ThirdBadgeId }, reported.Select(failure => failure.RecordId).ToArray());
        Assert.IsTrue(reported.All(failure => failure.Layer == save.Name && failure.File == BadgesFile));

        Assert.ThrowsExactly<InvalidOperationException>(() => tables.Badges.TryLoadChecked(SecondBadgeId, ProblemsOf, reported.Add, out _));
    }

    /// <summary>Each thread stops inside its own record's decode until the other is inside its own too, or gives up waiting: with a lock per table both would get there, and each then need the other's.</summary>
    [TestMethod]
    public void RecordsOfTwoTablesNamingEachOthers_LoadFromTwoThreadsWithoutDeadlock()
    {
        var layer = ContentLayer.FromText("Master", ContentLayerKind.Master, new Dictionary<string, string>
        {
            [BadgesFile] = Table(BadgesTable, Record(FirstBadgeId, "Names a ribbon", FirstRibbonId), Record(SecondBadgeId, "Plain")),
            [RibbonsFile] = Table(RibbonsTable, Record(FirstRibbonId, "Plain"), Record(SecondRibbonId, "Names a badge", SecondBadgeId)),
        });
        using var bothDecoding = new Barrier(participantCount: 2);
        var tables = new Tables([layer], throwsOnFailure: true, resolving: () => bothDecoding.SignalAndWait(TimeSpan.FromMilliseconds(200)));

        var badge = Task.Factory.StartNew(() => tables.Badges.TryLoad(FirstBadgeId, out var loaded) ? loaded : null, TaskCreationOptions.LongRunning);
        var ribbon = Task.Factory.StartNew(() => tables.Ribbons.TryLoad(SecondRibbonId, out var loaded) ? loaded : null, TaskCreationOptions.LongRunning);

        Assert.IsTrue(Task.WaitAll([badge, ribbon], TimeSpan.FromSeconds(20)), "Each thread waits for a record the other is decoding.");
        Assert.AreEqual("Plain", badge.Result!.Ribbon!.Name);
        Assert.AreEqual("Plain", ribbon.Result!.Badge!.Name);
    }

    [TestMethod]
    public void AServedCatalog_LoadsARecordWhenItIsAskedFor_CountingOnlyWhatNothingPrefetched()
    {
        var disabled = $"{{\"id\":\"{ContentGuid.Format(ThirdBadgeId)}\",\"off\":true,\"rep\":\"{ContentGuid.Format(SecondBadgeId)}\"}}";
        var tables = new Tables(Layer(ContentLayerKind.Master, Record(FirstBadgeId, "First"), Record(SecondBadgeId, "Second"), disabled));
        var catalog = new LoadingCatalog<Badge, BadgeSummary>(static badge => badge.Id, static badge => new BadgeSummary(badge.Name), static _ => Guid.Empty);
        var heldRegisteredFirst = new List<string>();
        var loader = new CatalogTableLoader<Badge, BadgeSummary>(() => tables.Badges, catalog, ProblemsOf, static _ => { }, badge =>
        {
            Assert.IsFalse(catalog.Definitions.Contains(badge));
            heldRegisteredFirst.Add(badge.Name);
        });
        loader.Serve();

        tables.Badges.Prefetch([FirstBadgeId]);
        loader.Register([FirstBadgeId]);
        Assert.AreEqual(1, catalog.Count);
        Assert.AreEqual(0, loader.MissedPlanLoads);

        Assert.AreEqual("Second", catalog.Get(ThirdBadgeId).Name);
        Assert.AreEqual("Second", catalog.Get(SecondBadgeId).Name);
        Assert.AreEqual(1, loader.MissedPlanLoads);
        CollectionAssert.AreEqual(new[] { "First", "Second" }, heldRegisteredFirst);

        Assert.IsFalse(catalog.TryGet(FirstRibbonId, out _));
        Assert.AreEqual(1, loader.MissedPlanLoads);
    }

    private sealed record Badge(Guid Id, string Name, Ribbon? Ribbon);

    private sealed record Ribbon(Guid Id, string Name, Badge? Badge);

    private sealed record BadgeSummary(string Name);

    /// <summary>The two tables of one read, each record's references resolved through the other's.</summary>
    private sealed class Tables : IContentReferences
    {
        private readonly Action? _resolving;

        public Tables(params ContentLayer[] layers)
            : this(layers, throwsOnFailure: true)
        {
        }

        public Tables(IReadOnlyList<ContentLayer> layers, bool throwsOnFailure, Action? resolving = null)
        {
            _resolving = resolving;
            State = new ContentReadState(new ContentLayers(layers), Types, throwsOnFailure);
            var failures = new List<ContentFailure>();
            var badges = State.Layers.IndexTable(BadgesFile, BadgesTable, static record => new BadgeSummary(record.GetProperty("n").GetString()!), failures);
            var ribbons = State.Layers.IndexTable(RibbonsFile, RibbonsTable, static record => record.GetProperty("n").GetString()!, failures);
            State.AddFailures(failures);
            Badges = new IndexedContentTable<Badge, BadgeSummary>(State, BadgesTable, BadgesFile, () => badges, this);
            Ribbons = new IndexedContentTable<Ribbon, string>(State, RibbonsTable, RibbonsFile, () => ribbons, this);
        }

        public ContentReadState State { get; }

        public IndexedContentTable<Badge, BadgeSummary> Badges { get; }

        public IndexedContentTable<Ribbon, string> Ribbons { get; }

        public bool TryResolve<T>(Guid id, [MaybeNullWhen(false)] out T value)
            where T : class
        {
            _resolving?.Invoke();
            object? resolved = null;
            if (typeof(T) == typeof(Badge) && Badges.TryLoad(id, out var badge))
            {
                resolved = badge;
            }
            else if (typeof(T) == typeof(Ribbon) && Ribbons.TryLoad(id, out var ribbon))
            {
                resolved = ribbon;
            }

            value = (T)resolved!;
            return resolved is not null;
        }
    }

    private sealed class BadgeCodec : ContentCodec<Badge>
    {
        public override ContentSchema Schema { get; } = new(nameof(Badge),
        [
            ContentField.Guid(ContentTable.IdKey, "Id", isRequired: true),
            ContentField.Text("n", "Name", isRequired: true),
            ContentField.Reference("r", "Ribbon", RibbonsTable),
        ]);

        public override void WriteProperties(ContentWriter writer, Badge value) => throw new NotSupportedException();

        public override Badge Read(ContentObject element) =>
            new(element.Guid(ContentTable.IdKey), element.String("n"), element.OptionalGuid("r") is null ? null : element.Reference<Ribbon>("r"));
    }

    private sealed class RibbonCodec : ContentCodec<Ribbon>
    {
        public override ContentSchema Schema { get; } = new(nameof(Ribbon),
        [
            ContentField.Guid(ContentTable.IdKey, "Id", isRequired: true),
            ContentField.Text("n", "Name", isRequired: true),
            ContentField.Reference("r", "Badge", BadgesTable),
        ]);

        public override void WriteProperties(ContentWriter writer, Ribbon value) => throw new NotSupportedException();

        public override Ribbon Read(ContentObject element) =>
            new(element.Guid(ContentTable.IdKey), element.String("n"), element.OptionalGuid("r") is null ? null : element.Reference<Badge>("r"));
    }

    private sealed class TestTypes : IContentTypeOwner
    {
        public string Name => "Test";

        public void DeclareContentTypes(ContentTypeDeclarations contentTypes)
        {
            contentTypes.RegisterValue(new BadgeCodec());
            contentTypes.RegisterValue(new RibbonCodec());
        }
    }

    [TestMethod]
    public void ARecordHoldingAKeyTwice_IsReported()
    {
        var twice = $"{{\"id\":\"{ContentGuid.Format(FirstBadgeId)}\",\"n\":\"New name\",\"n\":\"Old name\"}}";
        var tables = new Tables([Layer(ContentLayerKind.Master, twice)], throwsOnFailure: false);

        Assert.IsFalse(tables.Badges.TryLoad(FirstBadgeId, out _));

        StringAssert.Contains(Assert.ContainsSingle(tables.State.Failures).Reason, "more than once");
    }

    [TestMethod]
    [DataRow("\"true\"")]
    [DataRow("1")]
    public void AnOffThatIsntTrueOrFalse_IsReported(string value)
    {
        var line = $"{{\"id\":\"{ContentGuid.Format(FirstBadgeId)}\",\"n\":\"Badge\",\"off\":{value}}}";

        var tables = new Tables([Layer(ContentLayerKind.Master, line)], throwsOnFailure: false);

        StringAssert.Contains(Assert.ContainsSingle(tables.State.Failures).Reason, "\"off\"");
    }

    [TestMethod]
    public void AnOverrideThatDoesntDecode_LeavesTheReplacementTheLowerLayerNamed()
    {
        var disabled = $"{{\"id\":\"{ContentGuid.Format(FirstBadgeId)}\",\"off\":true,\"rep\":\"{ContentGuid.Format(SecondBadgeId)}\"}}";
        var master = Layer(ContentLayerKind.Master, disabled, Record(SecondBadgeId, "Replacement"));
        var mod = Layer(ContentLayerKind.Mod, Undecodable(FirstBadgeId));
        var tables = new Tables([master, mod], throwsOnFailure: false);

        Assert.IsTrue(tables.Badges.TryLoad(FirstBadgeId, out var badge));

        Assert.AreEqual("Replacement", badge.Name);
    }

    [TestMethod]
    public void AByteOrderMark_IsSkipped_InALayerHeldInMemory_AsInAFolder()
    {
        var directory = Directory.CreateTempSubdirectory().FullName;
        try
        {
            File.WriteAllText(Path.Combine(directory, "Area.json"), "{}", new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            Assert.IsTrue(ContentLayer.ReadWhole("Master", ContentLayerKind.Master, directory).TryReadText("Area.json", out var held));
            Assert.IsTrue(ContentLayer.FromDirectory("Master", ContentLayerKind.Master, directory).TryReadText("Area.json", out var read));

            Assert.AreEqual("{}", held);
            Assert.AreEqual("{}", read);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
