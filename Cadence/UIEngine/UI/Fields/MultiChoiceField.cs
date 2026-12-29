using Engine.Text;

namespace UIEngine.UI.Fields;

/// <summary>
/// A control showing which of a list of choices are chosen, joined by commas, that opens the shared Dropdown under itself
/// with a checkbox on every choice. Choosing one turns it on or off and leaves the list open, so several can be
/// turned in one visit; a press outside, Escape or a press on the field closes it.
/// </summary>
/// <remarks>
/// While the list is open, Space flips the highlighted choice; Shift+click sets every choice from the last one flipped to
/// the clicked one's new state; Shift+Up/Down/Home/End check what the highlight passes; Ctrl+A checks every choice, or
/// unchecks them when all are. Configure before Initialize, the usual contract.
/// </remarks>
public sealed class MultiChoiceField(ElementServices services, DropdownController dropdowns)
    : ChosenLabelsField(services)
{
    private readonly SortedSet<int> _chosen = [];

    private IReadOnlyList<FormattedText> _choices = [];

    /// <summary>The chosen choices' indices, in order.</summary>
    public IReadOnlyList<int> ChosenIndices => [.. _chosen];

    /// <summary>Raised with every chosen index, in order, once per gesture that turned any on or off.</summary>
    public event Action<IReadOnlyList<int>>? ChoicesChanged;

    public override bool IsListOpen => dropdowns.IsOpen && ReferenceEquals(dropdowns.Owner, this);

    public void Configure(IReadOnlyList<FormattedText> choices, IEnumerable<int> chosenIndices)
    {
        _choices = choices;
        _chosen.Clear();
        _chosen.UnionWith(chosenIndices.Where(index => index >= 0 && index < choices.Count));
        Placeholder = FormattedText.Empty;
        ShowChosen();
    }

    /// <summary>Shows other chosen choices, in an open list too, without raising ChoicesChanged -- the owner's own data changed.</summary>
    public void SetChosen(IEnumerable<int> chosenIndices)
    {
        var chosen = chosenIndices.Where(index => index >= 0 && index < _choices.Count).ToHashSet();
        if (_chosen.SetEquals(chosen))
        {
            return;
        }

        _chosen.Clear();
        _chosen.UnionWith(chosen);
        ShowChosen();
        dropdowns.ReplaceOptions(this, BuildOptions());
    }

    protected internal override void OnClosed()
    {
        CloseList();
        base.OnClosed();
    }

    protected override void CloseList()
    {
        if (IsListOpen)
        {
            dropdowns.Close();
        }
    }

    protected override void OpenList()
    {
        if (!Enabled || _choices.Count == 0)
        {
            return;
        }

        dropdowns.OpenBelow(this, BuildOptions(), -1, DropdownField.ListMaximumHeight, OnChecksChanged);
    }

    private DropdownOption[] BuildOptions()
    {
        var options = new DropdownOption[_choices.Count];
        for (var index = 0; index < _choices.Count; index++)
        {
            options[index] = new DropdownOption(_choices[index], null, Enabled: true, static () => { }) { IsChecked = _chosen.Contains(index) };
        }

        return options;
    }

    private void OnChecksChanged(IReadOnlyList<int> checkedIndices)
    {
        _chosen.Clear();
        _chosen.UnionWith(checkedIndices);
        ShowChosen();
        ChoicesChanged?.Invoke(ChosenIndices);
    }

    private void ShowChosen() => ShowChosenLabels(_chosen.Select(index => _choices[index]));
}
