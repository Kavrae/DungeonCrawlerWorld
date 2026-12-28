using Engine.Text;

namespace UIEngine.UI.Filtering;

/// <summary>One row of a filter's menu: a group's heading, a choice with the count of items a flip of it would leave, or what opens a group's tree.</summary>
/// <param name="ChoiceIndex">The choice's index in the selection; -1 for a heading or a tree.</param>
public readonly record struct ListFilterMenuRow(FormattedText Label, int ChoiceIndex, int CountIfFlipped)
{
    public bool IsHeading => ChoiceIndex < 0 && Tree is null;

    /// <summary>The tree the row opens; null for a heading or a choice.</summary>
    public IListFilterTree? Tree { get; init; }

    /// <summary>The choice's icon; none for a heading or a choice without one.</summary>
    public GlyphIcon? Icon { get; init; }

    /// <summary>The choice's tooltip; none for a heading or a choice without one.</summary>
    public FormattedText? TooltipText { get; init; }
}

/// <summary>What a filter button's menu reads, whatever the type of item the filter tests: the selection it flips, and its rows with their counts.</summary>
public interface IListFilterMenuSource
{
    ListFilterSelection Selection { get; }

    /// <summary>Every group's heading and choices in order (one row after the heading for a group chosen in a tree), each choice counted over the host's items as they are now.</summary>
    IReadOnlyList<ListFilterMenuRow> MenuRows();

    /// <summary>The label of the choice at choiceIndex, as the menu and a chip show it.</summary>
    FormattedText ChoiceLabel(int choiceIndex);

    /// <summary>The icon of the choice at choiceIndex, as the menu and a chip show it; null for none.</summary>
    GlyphIcon? ChoiceIcon(int choiceIndex);

    /// <summary>The tooltip of the choice at choiceIndex, as the menu and a chip show it; null for none.</summary>
    FormattedText? ChoiceTooltip(int choiceIndex);
}
