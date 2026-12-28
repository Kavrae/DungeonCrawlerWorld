using Engine.Content;
using Engine.Tags;
using Game.Tags;
using UIEngine.UI.Filtering;
using Workshop.Editing;

namespace Builders.Browsing;

/// <summary>The filter groups browsers share: where a record came from, which of a fixed set of values a record has, and its tags.</summary>
/// <remarks>Source and a value are any-of groups -- a record has exactly one source, one value -- and tags all-of, since a record has several; each is headed so the menu says so ("Source: any of").</remarks>
public static class RecordFilterGroups
{
    public const string SourceGroupId = "source";
    public const string MasterChoiceId = "source:master";
    public const string MasterLabel = "Master";

    public const string TagsOpenLabel = "Tags...";

    private const string TagsHeading = "Tags: all of";
    private const string TagChoicePrefix = "tag:";
    private const string AnyOfSuffix = ": any of";
    private const string ModChoicePrefix = "source:mod:";

    /// <summary>Source: Master, then each mod that supplied any of records, by name -- a mod with no record of the table isn't offered.</summary>
    /// <param name="modOf">The mod a record came from; null for master.</param>
    public static ListFilterGroup<TRecord> Source<TRecord>(IEnumerable<TRecord> records, Func<TRecord, string?> modOf)
    {
        var mods = records.Select(modOf).OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase).ToList();
        List<ListFilterChoice<TRecord>> choices = [new(MasterChoiceId, MasterLabel, record => modOf(record) is null)];
        choices.AddRange(mods.Select(mod => new ListFilterChoice<TRecord>(ModChoiceId(mod), mod, record => string.Equals(modOf(record), mod, StringComparison.Ordinal))));
        return new ListFilterGroup<TRecord>(SourceGroupId, "Source" + AnyOfSuffix, ListFilterGroupMatch.AnyOf, choices);
    }

    /// <summary>The choice id naming the mod modName.</summary>
    public static string ModChoiceId(string modName) => ModChoicePrefix + modName;

    /// <summary>A group of the values a record can have, alphabetically as every Workshop menu lists its choices, each choice the records whose valueOf is it; ids "{groupId}:{value}", lower case.</summary>
    public static ListFilterGroup<TRecord> OneOf<TRecord>(string groupId, string heading, IReadOnlyList<string> values, Func<TRecord, string> valueOf) =>
        new(groupId, heading + AnyOfSuffix, ListFilterGroupMatch.AnyOf,
            [.. values.Order(StringComparer.OrdinalIgnoreCase).Select(value => new ListFilterChoice<TRecord>($"{groupId}:{value.ToLowerInvariant()}", value, record => string.Equals(valueOf(record), value, StringComparison.Ordinal)))]);

    /// <summary>The id of the choice naming tagName in full.</summary>
    public static string TagChoiceId(string tagName) => TagChoicePrefix + tagName;

    /// <summary>Tags: every declared tag of domain, chosen in the tags' tree, each choice the records with that tag or any under it.</summary>
    /// <remarks>A tag no record can hold (ContentTagValidation.CanBeHeld) is offered only for those under it. Built from what is declared, not what records hold now, so a tag first used by an edit is offered already.</remarks>
    /// <param name="tagsOf">The tags the browser's search looks in.</param>
    public static ListFilterGroup<TRecord> Tags<TRecord>(ContentTypeRegistry types, GameplayTagDomain domain, Func<TRecord, GameplayTagSet> tagsOf)
    {
        var tags = ContentSchemas.TagNames(types, domain).Select(GameplayTag.Get).ToList();
        var offered = tags.Where(tag => ContentTagValidation.CanBeHeld(tag) || tags.Any(other => other != tag && other.IsSelfOrDescendantOf(tag))).ToList();
        return new ListFilterGroup<TRecord>("tag", TagsHeading, ListFilterGroupMatch.AllOf,
            [.. offered.Select(tag => new ListFilterChoice<TRecord>(TagChoiceId(tag.Name), tag.Name, record => tagsOf(record).Has(tag)) { TooltipText = types.Tags.GetDescription(tag) })])
        {
            Tree = new ListFilterGroupTree(TagsOpenLabel, TagChoiceTree.Build([.. offered.Select(static tag => tag.Name)], types.Tags)),
        };
    }
}
