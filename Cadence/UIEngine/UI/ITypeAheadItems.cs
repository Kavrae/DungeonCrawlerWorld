namespace UIEngine.UI;

/// <summary>The items a TypeAheadSearch looks through, in the order shown.</summary>
public interface ITypeAheadItems
{
    int TypeAheadItemCount { get; }

    /// <summary>The text the item at index is found by, as shown and without markup.</summary>
    string TypeAheadTextOf(int index);

    /// <summary>Whether the search may move to the item at index -- an open list's choosable options only.</summary>
    bool CanTypeAheadMoveTo(int index);
}
