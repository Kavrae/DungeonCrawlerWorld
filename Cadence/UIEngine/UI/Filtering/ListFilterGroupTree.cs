using Engine.Text;
using UIEngine.UI.Trees;

namespace UIEngine.UI.Filtering;

/// <summary>A group's choices as a tree, checked in a popup with a search box (TreeChoicePopup) that one row of the menu opens, in place of a row each.</summary>
/// <remarks>On one branch at most one is checked, as TreeChoices holds. For a group too long for the menu.</remarks>
/// <param name="OpenLabel">What the menu's row reads ("Tags...").</param>
/// <param name="Nodes">Depth first; a node's ChoiceIndex is its choice's place in the group.</param>
public sealed record ListFilterGroupTree(FormattedText OpenLabel, IReadOnlyList<TreeChoiceNode> Nodes);

/// <summary>What the popup of a group chosen in a tree reads and changes; every index is the choice's place in the group.</summary>
public interface IListFilterTree
{
    IReadOnlyList<TreeChoiceNode> Nodes { get; }

    /// <summary>The group's checked choices.</summary>
    IReadOnlyList<int> CheckedChoices();

    /// <summary>Checks exactly checkedChoices of the group, as one change.</summary>
    void SetChecked(IReadOnlyList<int> checkedChoices);

    /// <summary>How many of the host's items would match were exactly checkedChoices checked in the group, every other group as it is.</summary>
    int CountIfChecked(IReadOnlyList<int> checkedChoices);
}
