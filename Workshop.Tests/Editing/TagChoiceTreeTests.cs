using DungeonCrawlerWorld.Workshop;
using Engine.Modules;
using Engine.Tags;
using Game.Bootstrap;
using Game.Tags;
using UIEngine.UI.Trees;
using Workshop.Editing;

namespace Workshop.Tests.Editing;

/// <summary>The tree a tag field chooses in, made of the names it lists.</summary>
[TestClass]
public sealed class TagChoiceTreeTests
{
    private static readonly Lazy<GameSession> Session = new(() => ContentSession.Build(ContentSession.ValidateMods(Path.Combine(AppContext.BaseDirectory, "NoMods"), WorkshopTestContent.Master, []), WorkshopTestContent.Master, [], TextWriter.Null));

    private static GameplayTagRegistry Tags => Session.Value.Catalogs.ContentTypes.Tags;

    private static string[] LabelsIndented(IReadOnlyList<TreeChoiceNode> nodes)
    {
        var tree = new TreeChoices(nodes, allowsSeveral: true, []);
        return [.. nodes.Select((node, index) => new string('>', tree.DepthOf(index)) + node.Label.Text + (node.IsChoice ? $" {node.ChoiceIndex}" : string.Empty))];
    }

    private sealed class NamedTagModule : IModule
    {
        public string Name => "Letters";

        public Guid Id { get; } = new("6b0f6f5e-6b8c-4b1e-9a51-0000000000c1");

        public void DeclareTags(GameplayTagDeclarations tags)
        {
            tags.DeclareRoot(GameplayTag.Get("Alpha"), "A letter.");
            tags.Declare(GameplayTag.Get("Alpha.Beta"), "Another letter.", "Second letter");
        }

        public void RegisterComponents(ComponentRegistration registration)
        {
        }
    }

    [TestMethod]
    public void EveryDomainsTags_AreEachOneChoice_UnderTheirOwnParent_WithTheirDescription()
    {
        foreach (var domain in Tags.Domains)
        {
            var names = ContentSchemas.TagNames(Session.Value.Catalogs.ContentTypes, domain);

            var nodes = TagChoiceTree.Build(names, Tags);

            CollectionAssert.AreEquivalent(Enumerable.Range(0, names.Count).ToArray(), nodes.Where(static node => node.IsChoice).Select(static node => node.ChoiceIndex).ToArray(), domain.Name);
            _ = new TreeChoices(nodes, allowsSeveral: true, []);
            foreach (var node in nodes)
            {
                var tag = GameplayTag.Get(node.FullName.Text);
                Assert.AreEqual(tag.LastSegment, node.Label.Text);
                Assert.AreEqual(tag.Parent.IsNone ? null : tag.Parent.Name, node.ParentIndex < 0 ? null : nodes[node.ParentIndex].FullName.Text);
                Assert.AreEqual(Tags.GetDescription(tag), node.Tooltip?.Text);
                if (node.IsChoice)
                {
                    Assert.AreEqual(names[node.ChoiceIndex], node.FullName.Text);
                }
            }
        }
    }

    [TestMethod]
    public void AnAncestorThatIsNotListed_OnlyGroups()
    {
        var nodes = TagChoiceTree.Build([GameTags.DamageFire.Name, GameTags.DamagePhysicalBlunt.Name, GameTags.DamagePhysical.Name], Tags);

        CollectionAssert.AreEqual(new[] { "Damage", ">Fire 0", ">Physical 2", ">>Blunt 1" }, LabelsIndented(nodes));
    }

    [TestMethod]
    public void NamesInAnyOrder_AreListedAlphabetically_IgnoringCase_UndeclaredOnesToo()
    {
        var nodes = TagChoiceTree.Build(["Magic", "Damage.void", "Damage.Fire", "Damage.Toxic"], Tags);

        CollectionAssert.AreEqual(new[] { "Damage", ">Fire 2", ">Toxic 3", ">void 1", "Magic 0" }, LabelsIndented(nodes));
        Assert.IsNull(nodes[3].Tooltip);
    }

    [TestMethod]
    public void ASearch_FindsATag_ByItsFullNameOrItsDisplayName()
    {
        var tree = new TreeChoices(TagChoiceTree.Build(["Alpha.Beta"], GameplayTagRegistry.Declare([new NamedTagModule()])), allowsSeveral: true, []);

        foreach (var search in new[] { "alpha.b", "second letter" })
        {
            tree.SetSearchText(search);
            Assert.AreEqual(1, tree.FirstMatch(), search);
        }
    }
}
