using Engine.Text;
using Microsoft.Xna.Framework;
using UIEngine.UI.Chrome;

namespace UIEngine.UI;

/// <summary>One option of a RadioGroup: its label, what its tooltip says, and whether it can be chosen.</summary>
public sealed record RadioOption(FormattedText Label, FormattedText? Tooltip = null, bool Enabled = true);

/// <summary>A column of options of which exactly one is chosen.</summary>
/// <remarks>
/// A click on an option's circle or label chooses it, as do the arrow keys from the focused one, wrapping at the ends and
/// passing over disabled options. Tab stops once on the whole group. SelectionChanged is raised only when the player
/// chooses another option; SetSelectedIndex shows the owner's own choice and raises nothing.
/// </remarks>
public sealed class RadioGroup(ElementServices services)
    : Window(services)
{
    public const float DefaultRowHeight = 24f;

    private readonly List<RadioButton> _optionButtons = [];
    private IReadOnlyList<RadioOption> _options = [];
    private Color _labelColor;
    private Color _onColor;
    private Color _offColor;
    private float _rowHeight = DefaultRowHeight;

    public int OptionCount => _options.Count;

    public int SelectedIndex { get; private set; }

    /// <summary>Raised with the option's index after the player chose another one.</summary>
    public event Action<int>? SelectionChanged;

    /// <summary>The player clicked the option already chosen, or pressed Enter or Space on it, for a group where that says something: that it is wanted for itself, not only shown.</summary>
    public event Action<int>? ChosenAgain;

    /// <summary>The option Tab stops at: the chosen one, or the first enabled one while the chosen one is disabled; -1 when none is enabled.</summary>
    internal int TabStopIndex
    {
        get
        {
            if (_options.Count == 0 || _options[SelectedIndex].Enabled)
            {
                return SelectedIndex;
            }

            for (var index = 0; index < _options.Count; index++)
            {
                if (_options[index].Enabled)
                {
                    return index;
                }
            }

            return -1;
        }
    }

    /// <summary>The option Tab stops at, once the options are built and one is enabled.</summary>
    internal override Element FocusTarget => TabStopIndex is var index and >= 0 && index < _optionButtons.Count ? _optionButtons[index] : this;

    /// <summary>The height a group of optionCount options takes.</summary>
    public static float HeightFor(int optionCount, float rowHeight = DefaultRowHeight) => optionCount * rowHeight;

    public override void Build(Element? parent, ElementOptions options)
    {
        base.Build(parent, options);

        ContentPadding = Vector2.Zero;
        _optionButtons.Clear();
        _options = [];
        _rowHeight = DefaultRowHeight;
        SelectedIndex = 0;
    }

    /// <summary>Must be called after CreateElement but before Initialize, the usual Configure contract.</summary>
    /// <param name="onColor">The chosen option's circle.</param>
    /// <param name="offColor">Every other option's circle.</param>
    /// <exception cref="ArgumentOutOfRangeException">selectedIndex names no option, or there are no options.</exception>
    public void Configure(IReadOnlyList<RadioOption> options, int selectedIndex, Color labelColor, Color onColor, Color offColor, float rowHeight = DefaultRowHeight)
    {
        ThrowIfNoSuchOption(selectedIndex, options.Count);
        _options = options;
        SelectedIndex = selectedIndex;
        _labelColor = labelColor;
        _onColor = onColor;
        _offColor = offColor;
        _rowHeight = rowHeight;
    }

    /// <summary>Option index's button.</summary>
    public RadioButton OptionButton(int index) => _optionButtons[index];

    /// <summary>Shows option index as the chosen one, raising nothing.</summary>
    /// <exception cref="ArgumentOutOfRangeException">index names no option.</exception>
    public void SetSelectedIndex(int index)
    {
        ThrowIfNoSuchOption(index, _options.Count);
        SelectedIndex = index;
    }

    public void SetLabelColor(Color color)
    {
        _labelColor = color;
        for (var index = 0; index < _optionButtons.Count; index++)
        {
            _optionButtons[index].SetLabel(_options[index].Label, FontService.GetFont(FontChrome.DefaultFontSize), color);
        }
    }

    /// <summary>The player chose option index: raises SelectionChanged, or ChosenAgain when it was chosen already.</summary>
    internal void Choose(int index)
    {
        if (index == SelectedIndex)
        {
            ChosenAgain?.Invoke(index);
            return;
        }

        SelectedIndex = index;
        SelectionChanged?.Invoke(index);
    }

    /// <summary>The nearest enabled option from index in direction (1 or -1), wrapping; index itself when no other is enabled.</summary>
    internal int NextEnabledIndex(int index, int direction)
    {
        var next = index;
        do
        {
            next = (next + direction + _options.Count) % _options.Count;
        }
        while (next != index && !_options[next].Enabled);

        return next;
    }

    /// <summary>Builds the buttons once ContentSize is real, as ToggleList does.</summary>
    protected override void OnChildrenInitialized()
    {
        base.OnChildrenInitialized();

        var font = FontService.GetFont(FontChrome.DefaultFontSize);
        for (var index = 0; index < _options.Count; index++)
        {
            var option = _options[index];
            var button = ElementPoolService.CreateElement<RadioButton>(this, new ElementOptions
            {
                Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
                Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0, index * _rowHeight), Size = new Vector2(System.Math.Max(1, ContentSize.X), _rowHeight), DisplayMode = ElementDisplayMode.Fixed },
                Chrome = new ElementChromeOptions { ShowBorder = false, CanUserFocus = option.Enabled },
                Content = new ElementContentOptions { ContentColor = Color.Transparent },
            });
            button.Configure(this, index, _onColor, _offColor);
            button.SetLabel(option.Label, font, _labelColor);
            button.TooltipText = option.Tooltip;
            button.FocusBorderColor = FocusBorderColor;
            button.Enabled = option.Enabled;
            _optionButtons.Add(button);
            AddChild(button);
        }
    }

    private static void ThrowIfNoSuchOption(int index, int optionCount)
    {
        if (index < 0 || index >= optionCount)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, $"A radio group always has one of its options chosen; there are {optionCount}.");
        }
    }
}
