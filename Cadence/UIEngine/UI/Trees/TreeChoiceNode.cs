using Engine.Text;

namespace UIEngine.UI.Trees;

/// <summary>One row of a tree of choices.</summary>
/// <param name="Label">What its row shows.</param>
/// <param name="ParentIndex">The parent's place in the tree's list of nodes, or -1 for a node at the top.</param>
/// <param name="ChoiceIndex">Which choice it is, or -1 for a node that only groups those under it.</param>
public sealed record TreeChoiceNode(FormattedText Label, int ParentIndex = -1, int ChoiceIndex = -1)
{
    private readonly FormattedText? _fullName;
    private readonly string? _searchText;

    /// <summary>What names it away from its row, where its ancestors aren't in sight; Label unless set.</summary>
    public FormattedText FullName
    {
        get => _fullName ?? Label;
        init => _fullName = value;
    }

    /// <summary>What a search looks in; FullName's characters unless set.</summary>
    public string SearchText
    {
        get => _searchText ?? FullName.Text;
        init => _searchText = value;
    }

    public FormattedText? Tooltip { get; init; }

    /// <summary>Shown at the row's right end (a count); null for nothing.</summary>
    public FormattedText? EndText { get; init; }

    public bool IsChoice => ChoiceIndex >= 0;
}
