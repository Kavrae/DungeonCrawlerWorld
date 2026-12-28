using Engine.Tags;
using UIEngine.UI.Trees;

namespace Workshop.Editing;

/// <summary>The tree a tag field chooses in: each tag it lists under its parent, siblings alphabetically.</summary>
/// <remarks>
/// An ancestor that isn't listed itself only groups those under it. A row shows the tag's last segment, with its declared
/// description as tooltip, and is found by its full name or its display name. A name no module declares (one a record
/// holds) is placed by its segments alike, with no description.
/// </remarks>
public static class TagChoiceTree
{
    private const char SegmentSeparator = '.';

    /// <param name="tagNames">The full names listed; a node's ChoiceIndex is its name's place here.</param>
    public static IReadOnlyList<TreeChoiceNode> Build(IReadOnlyList<string> tagNames, GameplayTagRegistry tags)
    {
        var top = new Branch(string.Empty);
        for (var index = 0; index < tagNames.Count; index++)
        {
            var branch = top;
            foreach (var segment in tagNames[index].Split(SegmentSeparator))
            {
                branch = branch.ChildNamed(segment);
            }

            branch.ChoiceIndex = index;
        }

        var nodes = new List<TreeChoiceNode>();
        AddChildren(top, -1);
        return nodes;

        void AddChildren(Branch parent, int parentIndex)
        {
            foreach (var (segment, branch) in parent.Children)
            {
                nodes.Add(NodeOf(segment, branch, parentIndex, tags));
                AddChildren(branch, nodes.Count - 1);
            }
        }
    }

    private static TreeChoiceNode NodeOf(string segment, Branch branch, int parentIndex, GameplayTagRegistry tags)
    {
        var node = new TreeChoiceNode(segment, parentIndex, branch.ChoiceIndex) { FullName = branch.FullName };
        return GameplayTag.TryGet(branch.FullName, out var tag) && tags.IsDeclared(tag)
            ? node with { SearchText = $"{branch.FullName}\n{tags.GetDisplayName(tag)}", Tooltip = tags.GetDescription(tag) }
            : node;
    }

    private sealed class Branch(string fullName)
    {
        public string FullName { get; } = fullName;

        public int ChoiceIndex { get; set; } = -1;

        public SortedDictionary<string, Branch> Children { get; } = new(SegmentOrder);

        public Branch ChildNamed(string segment)
        {
            if (!Children.TryGetValue(segment, out var child))
            {
                child = new Branch(FullName.Length == 0 ? segment : FullName + SegmentSeparator + segment);
                Children.Add(segment, child);
            }

            return child;
        }
    }

    /// <summary>Every Workshop list's order, with names differing only in case kept apart.</summary>
    private static readonly Comparer<string> SegmentOrder = Comparer<string>.Create(static (left, right) =>
        ContentFieldValues.ChoiceOrder.Compare(left, right) is var order and not 0 ? order : string.CompareOrdinal(left, right));
}
