using Builders.Browsing;
using Builders.Items;
using Engine.Content;
using Engine.Tags;
using Game.Bootstrap;
using Game.Modules.Inventory;
using Game.Tags;
using UIEngine.UI.Filtering;
using UIEngine.UI.Trees;

namespace Workshop.Tests.Browsing;

/// <summary>The groups every browser shares: Source (master and each mod that supplied a record) and a group over a fixed set of values, over the built-in items; and Tags, over records of the test's own.</summary>
[TestClass]
public sealed class RecordFilterGroupsTests
{
    private static readonly Lazy<GameSession> Session = new(() => DungeonCrawlerWorld.Workshop.ContentSession.Build(DungeonCrawlerWorld.Workshop.ContentSession.ValidateMods(Path.Combine(AppContext.BaseDirectory, "NoMods"), WorkshopTestContent.Master, []), WorkshopTestContent.Master, [], TextWriter.Null));

    private static IReadOnlyList<ItemDefinition> Items => [.. Session.Value.Catalogs.ItemCatalog.Definitions];

    private static string? ModOf(ItemDefinition item) => item.Name switch
    {
        "Health Potion" => "ExampleMod",
        "Wand of Fireball" => "Another Mod",
        _ => null,
    };

    [TestMethod]
    public void Source_OffersMaster_ThenEachModThatSuppliedARecord_ByName()
    {
        var group = RecordFilterGroups.Source(Items, ModOf);

        Assert.AreEqual(ListFilterGroupMatch.AnyOf, group.Match);
        Assert.AreEqual("Source: any of", group.Heading);
        CollectionAssert.AreEqual(new[] { RecordFilterGroups.MasterLabel, "Another Mod", "ExampleMod" }, group.Choices.Select(choice => choice.Label.Text).ToArray());
        CollectionAssert.AreEqual(new[] { RecordFilterGroups.MasterChoiceId, "source:mod:Another Mod", "source:mod:ExampleMod" }, group.Choices.Select(choice => choice.Id).ToArray());
    }

    [TestMethod]
    public void MasterAndAMod_ListBoth_AndAModAloneListsOnlyItsOwn()
    {
        var filter = new ListFilter<ItemDefinition>([RecordFilterGroups.Source(Items, ModOf)]);

        filter.Selection.SetCheckedIds([RecordFilterGroups.ModChoiceId("ExampleMod")]);
        Assert.AreEqual("Health Potion", Items.Where(filter.Matches).Single().Name);

        filter.Selection.SetCheckedIds([RecordFilterGroups.MasterChoiceId, RecordFilterGroups.ModChoiceId("ExampleMod")]);
        Assert.AreEqual(Items.Count - 1, filter.CountMatching(Items));
    }

    [TestMethod]
    public void NoModSuppliedAnything_OffersMasterAlone()
    {
        var group = RecordFilterGroups.Source(Items, static _ => null);

        Assert.AreEqual(RecordFilterGroups.MasterChoiceId, group.Choices.Single().Id);
    }

    [TestMethod]
    public void TheItemsTypeGroup_ListsExactlyTheBrowsersSections()
    {
        var filter = new ListFilter<ItemDefinition>([RecordFilterGroups.OneOf<ItemDefinition>("type", "Type", ItemBrowserSections.HeadingsInOrder, ItemBrowserSections.HeadingOf)]);
        var sections = ItemBrowserSections.Build(Items, string.Empty, Session.Value.Catalogs.GameplayTags);

        filter.Selection.SetCheckedIds(["type:potions", "type:scrolls"]);

        var expected = sections.Where(section => section.Heading is "Potions" or "Scrolls").SelectMany(section => section.Records).ToList();
        CollectionAssert.AreEquivalent(expected, Items.Where(filter.Matches).ToList());
        Assert.IsNotEmpty(expected);
        Assert.AreEqual("Type: any of", filter.Groups[0].Heading);
    }

    private sealed record Tagged(string Name, GameplayTagSet Tags);

    private static readonly Tagged[] TaggedRecords =
    [
        new("Fire and blast", GameplayTagSet.Create([GameTags.DamageFire, GameTags.DamageBlast])),
        new("Fire wand", GameplayTagSet.Create([GameTags.DamageFire, GameTags.ItemWand])),
        new("Wand", GameplayTagSet.Create([GameTags.ItemWand])),
        new("Untagged", GameplayTagSet.Empty),
    ];

    private static ContentTypeRegistry Types => Session.Value.Catalogs.ContentTypes;

    private static ListFilter<Tagged> NewTagFilter() =>
        new([RecordFilterGroups.Tags<Tagged>(Types, GameTagDomains.Activation, static record => record.Tags)]);

    private static string[] ListedBy(params GameplayTag[] tags)
    {
        var filter = NewTagFilter();
        filter.Selection.SetCheckedIds([.. tags.Select(static tag => RecordFilterGroups.TagChoiceId(tag.Name))]);
        Assert.AreEqual(tags.Length, filter.Selection.CheckedCount);
        return [.. TaggedRecords.Where(filter.Matches).Select(static record => record.Name)];
    }

    [TestMethod]
    public void ATag_ListsEverythingWithItOrATagUnderIt_AndSeveralListWhatHasAllOfThem()
    {
        CollectionAssert.AreEqual(new[] { "Fire and blast", "Fire wand" }, ListedBy(GameTags.Damage));
        CollectionAssert.AreEqual(new[] { "Fire and blast" }, ListedBy(GameTags.DamageBlast));
        CollectionAssert.AreEqual(new[] { "Fire wand" }, ListedBy(GameTags.Damage, GameTags.ItemWand));
    }

    [TestMethod]
    public void EachTagChoice_IsNamedInFull_AndHasOneRowInTheTree()
    {
        var group = RecordFilterGroups.Tags<Tagged>(Types, GameTagDomains.Activation, static record => record.Tags);
        var tree = group.Tree;

        Assert.IsNotNull(tree);
        _ = new TreeChoices(tree.Nodes, allowsSeveral: true, []);
        var rows = tree.Nodes.Where(static node => node.IsChoice).ToList();
        CollectionAssert.AreEquivalent(Enumerable.Range(0, group.Choices.Count).ToArray(), rows.Select(static node => node.ChoiceIndex).ToArray());
        foreach (var row in rows)
        {
            var choice = group.Choices[row.ChoiceIndex];
            Assert.AreEqual(row.FullName.Text, choice.Label.Text);
            Assert.AreEqual(RecordFilterGroups.TagChoiceId(row.FullName.Text), choice.Id);
        }

        CollectionAssert.DoesNotContain(group.Choices.Select(static choice => choice.Label.Text).ToArray(), GameTags.ItemJunk.Name, "No record can hold it, nor has it any under it.");
    }

    [TestMethod]
    public void ASavedTagNoLongerDeclared_IsDropped_AndTheRestKept()
    {
        var filter = NewTagFilter();
        var kept = RecordFilterGroups.TagChoiceId(GameTags.DamageFire.Name);

        filter.Selection.SetCheckedIds([RecordFilterGroups.TagChoiceId("Damage.NoLongerDeclared"), kept]);

        CollectionAssert.AreEqual(new[] { kept }, filter.Selection.CheckedIds().ToArray());
    }
}
