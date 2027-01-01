using Engine.Modules;

namespace Cadence.Tests.EngineTests.Modules;

/// <summary>A catalog that registers definitions as they are asked for, over a definition type no game declares.</summary>
[TestClass]
public sealed class LoadingCatalogTests
{
    private static readonly Guid FirstId = new("0c1e3a5b-7d9f-4b2d-8e6a-0000000000b1");
    private static readonly Guid SecondId = new("0c1e3a5b-7d9f-4b2d-8e6a-0000000000b2");
    private static readonly Guid ThirdId = new("0c1e3a5b-7d9f-4b2d-8e6a-0000000000b3");

    private readonly LoadingCatalog<Badge, BadgeSummary> _catalog = new(static badge => badge.Id, static badge => new BadgeSummary(badge.Id, badge.Name), static summary => summary.Id);

    [TestMethod]
    public void ARegisteredDefinition_IsFoundWithoutAskingASource()
    {
        var source = new RegisteringSource(_catalog, new Badge(FirstId, "From the source"));
        _catalog.AddDefinitionSource(source);
        _catalog.Register(new Badge(FirstId, "Registered"));

        Assert.AreEqual("Registered", _catalog.Get(FirstId).Name);
        Assert.AreEqual(0, source.TimesAsked);
    }

    [TestMethod]
    public void AMissingDefinition_ComesFromTheFirstSourceAddedThatKnowsIt_AndIsAskedForOnce()
    {
        var unknowing = new RegisteringSource(_catalog, new Badge(SecondId, "Another"));
        var first = new RegisteringSource(_catalog, new Badge(FirstId, "First source"));
        var second = new RegisteringSource(_catalog, new Badge(FirstId, "Second source"));
        _catalog.AddDefinitionSource(unknowing);
        _catalog.AddDefinitionSource(first);
        _catalog.AddDefinitionSource(second);

        Assert.AreEqual("First source", _catalog.Get(FirstId).Name);
        Assert.AreEqual("First source", _catalog.Get(FirstId).Name);
        Assert.AreEqual(1, unknowing.TimesAsked);
        Assert.AreEqual(1, first.TimesAsked);
        Assert.AreEqual(0, second.TimesAsked);
    }

    [TestMethod]
    public void AnIdNoSourceKnows_IsNotFound()
    {
        _catalog.AddDefinitionSource(new RegisteringSource(_catalog, new Badge(FirstId, "First")));

        Assert.IsFalse(_catalog.TryGet(SecondId, out _));
    }

    [TestMethod]
    public void ARedirect_FromAGuidNoSourceMakes_IsFollowedToTheRegisteredDefinition()
    {
        _catalog.AddDefinitionSource(new RegisteringSource(_catalog, new Badge(ThirdId, "Another")));
        _catalog.Register(new Badge(SecondId, "Replacement"));
        _catalog.AddRedirect(FirstId, SecondId);

        Assert.AreEqual("Replacement", _catalog.Get(FirstId).Name);
    }

    [TestMethod]
    public void ARedirect_ToADefinitionOnlyASourceMakes_IsFollowedBeforeAnythingElseLoadsIt()
    {
        _catalog.AddDefinitionSource(new RegisteringSource(_catalog, new Badge(SecondId, "From the source")));
        _catalog.AddRedirect(FirstId, SecondId);

        Assert.IsTrue(_catalog.TryGet(FirstId, out var badge));
        Assert.AreEqual("From the source", badge!.Name);
    }

    [TestMethod]
    public void ADefinitionASourceMakes_WinsOverARedirectFromItsGuid()
    {
        _catalog.AddDefinitionSource(new RegisteringSource(_catalog, new Badge(FirstId, "From the source")));
        _catalog.Register(new Badge(SecondId, "Replacement"));
        _catalog.AddRedirect(FirstId, SecondId);

        Assert.AreEqual("From the source", _catalog.Get(FirstId).Name);
    }

    [TestMethod]
    public void WithNoSummarySource_TheSummariesAreTheRegisteredDefinitions_ByGuid()
    {
        _catalog.Register(new Badge(SecondId, "Second"));
        _catalog.Register(new Badge(FirstId, "First"));

        CollectionAssert.AreEqual(new[] { new BadgeSummary(FirstId, "First"), new BadgeSummary(SecondId, "Second") }, _catalog.Summaries.ToArray());
    }

    [TestMethod]
    public void TheSummaries_AreTheSourcesAndThoseRegisteredBesideIt_ByGuid_TheSourcesWinning()
    {
        _catalog.UseSummaries(() => [new BadgeSummary(FirstId, "In the content"), new BadgeSummary(ThirdId, "Third")]);
        _catalog.Register(new Badge(FirstId, "Loaded"));
        _catalog.Register(new Badge(SecondId, "Beside"));

        CollectionAssert.AreEqual(
            new[] { new BadgeSummary(FirstId, "In the content"), new BadgeSummary(SecondId, "Beside"), new BadgeSummary(ThirdId, "Third") },
            _catalog.Summaries.ToArray());
    }

    [TestMethod]
    public void TheSummaries_AreBuiltAgainOnlyAfterARegistrationARemovalOrANewSource()
    {
        var timesBuilt = 0;
        _catalog.UseSummaries(() =>
        {
            timesBuilt++;
            return [new BadgeSummary(FirstId, "First")];
        });

        Assert.AreSame(_catalog.Summaries, _catalog.Summaries);
        Assert.AreEqual(1, timesBuilt);

        _catalog.Register(new Badge(SecondId, "Second"));
        Assert.HasCount(2, _catalog.Summaries);
        _catalog.Remove(SecondId);
        Assert.HasCount(1, _catalog.Summaries);
        Assert.AreEqual(3, timesBuilt);

        _catalog.UseSummaries(static () => []);
        Assert.IsEmpty(_catalog.Summaries);
    }

    [TestMethod]
    public void LoadingWhatTheSourceSummarizes_KeepsTheSummaries_ButNotOnesAnotherRegistrationMadeStale()
    {
        _catalog.UseSummaries(() => [new BadgeSummary(FirstId, "First")]);
        var summaries = _catalog.Summaries;

        _catalog.RegisterSummarized(new Badge(FirstId, "First"));
        Assert.AreSame(summaries, _catalog.Summaries);

        _catalog.Register(new Badge(SecondId, "Second"));
        _catalog.RegisterSummarized(new Badge(FirstId, "First"));
        Assert.HasCount(2, _catalog.Summaries);
    }

    private sealed record Badge(Guid Id, string Name);

    private sealed record BadgeSummary(Guid Id, string Name);

    private sealed class RegisteringSource(Catalog<Badge> catalog, Badge known) : ICatalogDefinitionSource<Badge>
    {
        public int TimesAsked { get; private set; }

        public bool TryResolve(Guid id, out Badge definition)
        {
            TimesAsked++;
            definition = known;
            if (id != known.Id)
            {
                return false;
            }

            catalog.Register(known);
            return true;
        }
    }
}
