using Microsoft.Xna.Framework;
using UIEngine.UI.Fields;

namespace UIEngine.UI.Trees;

/// <summary>A control showing which of a tree's choices are chosen, by their full names, that opens the tree with a search box under itself (TreeChoicePopup).</summary>
/// <remarks>
/// Where several can be chosen the popup stays open and each change is reported as it is made; where one can, choosing it
/// closes the popup. Configure before Initialize, the usual contract. It opens on the update after its press, so the key
/// that opened it is never typed into the search box.
/// </remarks>
public sealed class TreeChoiceField(ElementServices services, DropdownController dropdowns)
    : ChosenLabelsField(services)
{
    private readonly SortedSet<int> _chosen = [];
    private IReadOnlyList<TreeChoiceNode> _nodes = [];
    private bool _allowsSeveral;
    private bool _opensOnUpdate;

    /// <summary>The open popup, or null.</summary>
    public TreeChoicePopup? Popup { get; private set; }

    /// <summary>The chosen choices' indices, in order.</summary>
    public IReadOnlyList<int> ChosenIndices => [.. _chosen];

    /// <summary>Raised with every chosen index, in order, after each change the player makes.</summary>
    public event Action<IReadOnlyList<int>>? ChoicesChanged;

    public override bool IsListOpen => Popup is not null;

    public override void Build(Element? parent, ElementOptions options)
    {
        base.Build(parent, options);

        _nodes = [];
        _chosen.Clear();
        _opensOnUpdate = false;
        Popup = null;
    }

    /// <param name="nodes">Depth first, as TreeChoices takes them; every chosen index needs a node, whose full name the field shows.</param>
    public void Configure(IReadOnlyList<TreeChoiceNode> nodes, bool allowsSeveral, IEnumerable<int> chosenIndices)
    {
        _nodes = nodes;
        _allowsSeveral = allowsSeveral;
        ShowChosen(chosenIndices);
    }

    /// <summary>Shows other choices as chosen, in the open popup too, raising nothing: the owner's own data changed.</summary>
    public void SetChosen(IEnumerable<int> chosenIndices)
    {
        ShowChosen(chosenIndices);
        Popup?.SetChosen(ChosenIndices);
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        if (_opensOnUpdate)
        {
            _opensOnUpdate = false;
            OpenPopup();
        }
    }

    protected override void OpenList() => _opensOnUpdate = Enabled && _nodes.Count > 0;

    protected override void CloseList() => Popup?.Close();

    protected internal override void OnClosed()
    {
        Popup?.CloseWithOwner();
        base.OnClosed();
    }

    private void OpenPopup()
    {
        var popup = TreeChoicePopup.Show(ElementPoolService, dropdowns.Layers, () => dropdowns.ScreenBounds, this, _nodes, _allowsSeveral, ChosenIndices, OnChoicesChanged);
        popup.Closed += _ => Popup = null;
        Popup = popup;
        RequestFocus(popup.SearchBox);
    }

    private void OnChoicesChanged(IReadOnlyList<int> chosenIndices)
    {
        ShowChosen(chosenIndices);
        ChoicesChanged?.Invoke(chosenIndices);
    }

    private void ShowChosen(IEnumerable<int> chosenIndices)
    {
        int[] chosen = [.. chosenIndices];
        _chosen.Clear();
        _chosen.UnionWith(chosen);
        ShowChosenLabels(_chosen.SelectMany(index => _nodes.Where(node => node.ChoiceIndex == index).Take(1)).Select(static node => node.FullName));
    }
}
