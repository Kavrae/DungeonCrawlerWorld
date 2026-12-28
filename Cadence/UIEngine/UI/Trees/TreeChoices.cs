namespace UIEngine.UI.Trees;

/// <summary>A tree of choices without its drawing: which nodes are chosen, open and shown.</summary>
/// <remarks>
/// <para>
/// Where several can be chosen, at most one on a branch is: choosing a node drops every chosen ancestor and
/// everything chosen under it, however deep, shown or not. Choices given from outside may break the rule; they are kept,
/// and any of them can be dropped. A chosen choice no node stands for is kept too, so choosing another never loses it.
/// </para>
/// <para>
/// Every branch starts open. A search shows the nodes it matches and their ancestors, all open; the branches closed before
/// it are closed again once it is cleared.
/// </para>
/// </remarks>
public sealed class TreeChoices
{
    private readonly IReadOnlyList<TreeChoiceNode> _nodes;
    private readonly int[] _depths;
    private readonly SortedSet<int> _chosen = [];
    private readonly HashSet<int> _closed = [];
    private readonly HashSet<int> _closedInSearch = [];
    private readonly bool[] _isInSearch;
    private readonly bool[] _hasChildrenInSearch;

    /// <param name="nodes">Depth first: each node directly after its parent or after what is under an earlier sibling.</param>
    /// <exception cref="ArgumentException">nodes isn't depth first.</exception>
    public TreeChoices(IReadOnlyList<TreeChoiceNode> nodes, bool allowsSeveral, IEnumerable<int> chosenChoices)
    {
        _nodes = nodes;
        AllowsSeveral = allowsSeveral;
        _depths = new int[nodes.Count];
        _isInSearch = new bool[nodes.Count];
        _hasChildrenInSearch = new bool[nodes.Count];
        for (var index = 0; index < nodes.Count; index++)
        {
            var parentIndex = nodes[index].ParentIndex;
            if (parentIndex >= 0 && (parentIndex >= index || !IsSelfOrUnder(index - 1, parentIndex)))
            {
                throw new ArgumentException($"Node {index} ('{nodes[index].Label.Text}') doesn't follow its parent, node {parentIndex}: a tree's nodes are listed depth first.", nameof(nodes));
            }

            _depths[index] = parentIndex < 0 ? 0 : _depths[parentIndex] + 1;
        }

        SetChosen(chosenChoices);
        ApplySearch();
    }

    public IReadOnlyList<TreeChoiceNode> Nodes => _nodes;

    /// <summary>Whether several can be chosen at once; otherwise choosing one replaces the one before.</summary>
    public bool AllowsSeveral { get; }

    /// <summary>The chosen choices' indices, ascending.</summary>
    public IReadOnlyList<int> Chosen => [.. _chosen];

    /// <summary>What the shown nodes are narrowed to; empty for every node.</summary>
    public string SearchText { get; private set; } = string.Empty;

    private bool IsSearching => SearchText.Length > 0;

    private HashSet<int> ClosedNow => IsSearching ? _closedInSearch : _closed;

    /// <summary>The first node the search itself finds, not one kept as an ancestor; -1 for none, or with no search.</summary>
    public int FirstMatch()
    {
        for (var index = 0; IsSearching && index < _nodes.Count; index++)
        {
            if (IsMatch(index))
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>How many ancestors the node has.</summary>
    public int DepthOf(int nodeIndex) => _depths[nodeIndex];

    /// <summary>Whether the node has any under it that the search leaves in.</summary>
    public bool HasChildren(int nodeIndex) => _hasChildrenInSearch[nodeIndex];

    public bool IsOpen(int nodeIndex) => HasChildren(nodeIndex) && !ClosedNow.Contains(nodeIndex);

    /// <summary>Whether the node has a row now: the search leaves it in and every ancestor is open.</summary>
    public bool IsShown(int nodeIndex)
    {
        if (!_isInSearch[nodeIndex])
        {
            return false;
        }

        for (var ancestor = _nodes[nodeIndex].ParentIndex; ancestor >= 0; ancestor = _nodes[ancestor].ParentIndex)
        {
            if (ClosedNow.Contains(ancestor))
            {
                return false;
            }
        }

        return true;
    }

    public bool IsChosen(int nodeIndex) => _nodes[nodeIndex].IsChoice && _chosen.Contains(_nodes[nodeIndex].ChoiceIndex);

    /// <summary>Chooses the node, or drops it when it is chosen and several can be; returns whether anything changed.</summary>
    public bool Choose(int nodeIndex)
    {
        var chosen = ChosenAfter(nodeIndex);
        if (_chosen.SetEquals(chosen))
        {
            return false;
        }

        SetChosen(chosen);
        return true;
    }

    /// <summary>What Choose would leave chosen, ascending, changing nothing.</summary>
    public IReadOnlyList<int> ChosenAfter(int nodeIndex)
    {
        var node = _nodes[nodeIndex];
        if (!node.IsChoice)
        {
            return Chosen;
        }

        if (!AllowsSeveral)
        {
            return [node.ChoiceIndex];
        }

        var chosen = new SortedSet<int>(_chosen);
        if (chosen.Remove(node.ChoiceIndex))
        {
            return [.. chosen];
        }

        for (var ancestor = node.ParentIndex; ancestor >= 0; ancestor = _nodes[ancestor].ParentIndex)
        {
            chosen.Remove(_nodes[ancestor].ChoiceIndex);
        }

        for (var under = nodeIndex + 1; under < _nodes.Count && _depths[under] > _depths[nodeIndex]; under++)
        {
            chosen.Remove(_nodes[under].ChoiceIndex);
        }

        chosen.Add(node.ChoiceIndex);
        return [.. chosen];
    }

    /// <summary>Replaces what is chosen, whether or not it follows the branch rule.</summary>
    public void SetChosen(IEnumerable<int> chosenChoices)
    {
        _chosen.Clear();
        _chosen.UnionWith(chosenChoices);
    }

    /// <summary>Opens or closes the node's branch; nothing for a node with none.</summary>
    public void SetOpen(int nodeIndex, bool isOpen)
    {
        if (!HasChildren(nodeIndex))
        {
            return;
        }

        if (isOpen)
        {
            ClosedNow.Remove(nodeIndex);
        }
        else
        {
            ClosedNow.Add(nodeIndex);
        }
    }

    /// <summary>Narrows the tree to the nodes whose SearchText holds searchText, case ignored, and their ancestors; empty shows every node again.</summary>
    public void SetSearchText(string searchText)
    {
        if (searchText == SearchText)
        {
            return;
        }

        SearchText = searchText;
        _closedInSearch.Clear();
        ApplySearch();
    }

    private bool IsMatch(int nodeIndex) => _nodes[nodeIndex].SearchText.Contains(SearchText, StringComparison.OrdinalIgnoreCase);

    private void ApplySearch()
    {
        Array.Clear(_isInSearch);
        Array.Clear(_hasChildrenInSearch);
        for (var index = _nodes.Count - 1; index >= 0; index--)
        {
            _isInSearch[index] |= IsMatch(index);
            if (_isInSearch[index] && _nodes[index].ParentIndex is var parentIndex and >= 0)
            {
                _isInSearch[parentIndex] = true;
                _hasChildrenInSearch[parentIndex] = true;
            }
        }
    }

    private bool IsSelfOrUnder(int nodeIndex, int ancestorIndex)
    {
        for (var index = nodeIndex; index >= 0; index = _nodes[index].ParentIndex)
        {
            if (index == ancestorIndex)
            {
                return true;
            }
        }

        return false;
    }
}
