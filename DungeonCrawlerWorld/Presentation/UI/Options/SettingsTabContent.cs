using Engine.Settings;
using Engine.Text;
using Microsoft.Xna.Framework;
using Presentation.UI.Chrome;
using Presentation.UI.ColorPalettes;
using UIEngine.Fonts;
using UIEngine.UI;
using UIEngine.UI.Chrome;
using UIEngine.UI.ColorPalettes;

namespace Presentation.UI.Options;

/// <summary>One tab of the Settings window: a row for each setting, then a button that resets them all.</summary>
/// <remarks>A tab taller than the window scrolls. A setting's name is grey while its control is disabled. A change applies and saves as it is made. A setting changes only here while its tab is shown, so the controls are brought up to date after a reset and nowhere else.</remarks>
/// <param name="tabSettings">What Reset puts back.</param>
public abstract class SettingsTabContent(UserSettingsStore settings, IReadOnlyList<UserSetting> tabSettings, ElementPoolService elementPoolService, FontService fontService) : IElementContent
{
    private readonly List<Action> _showValues = [];
    private Window _hostWindow = null!;
    private int _showingCount;
    private Label _saveProblem = null!;
    private string? _shownSaveProblem;
    private float _nextRowTop;
    private float _indent;
    private bool _isRowAboveOneLine;

    public Button ResetButton { get; private set; } = null!;

    /// <summary>Where the tab reads and changes its settings; after changing it, call ShowSettings.</summary>
    protected UserSettingsStore Settings { get; set; } = settings;

    protected virtual string ResetText => "Reset to defaults";

    /// <summary>Whether the tab has a reset button; ResetButton is null without one.</summary>
    protected virtual bool HasReset => true;

    /// <summary>Why the last change wasn't saved; null when it was.</summary>
    protected virtual string? SaveProblem => Settings.SaveProblem;

    /// <summary>Where the next row starts, from the top of the tab.</summary>
    protected float NextRowTop => _nextRowTop;

    /// <summary>What the tab says about the last change not having been saved; empty when it was.</summary>
    internal string SaveProblemText => _saveProblem.Text;

    public void Initialize(Window hostWindow)
    {
        _hostWindow = hostWindow;
        _showingCount++;
        _hostWindow.ContentPadding = Vector2.Zero;
        _showValues.Clear();
        _nextRowTop = SettingsChrome.Padding;
        _indent = 0;
        _isRowAboveOneLine = false;
        using (_hostWindow.BeginLayoutBatch())
        {
            AddRows();
            AddReset();
            ShowSettings();
        }
    }

    public virtual void Update(GameTime gameTime)
    {
        if (!ReferenceEquals(SaveProblem, _shownSaveProblem))
        {
            ShowSaveProblem();
        }
    }

    public void DrawContent(GameTime gameTime)
    {
    }

    protected abstract void AddRows();

    /// <summary>Adds a heading over the settings added after it, which are indented under it.</summary>
    protected void AddHeading(string text)
    {
        WidenGapAbove();
        _indent = SettingsChrome.HeadingIndent;
        var heading = elementPoolService.CreateElement<TextDivider>(_hostWindow, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(SettingsChrome.Padding, _nextRowTop), Size = new Vector2(RowWidth, SettingsChrome.HeadingHeight), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
        });
        _hostWindow.AddChild(heading);
        heading.Configure(text, GameWindowPalette.HeaderTextColor, widthFraction: 1f, textPosition: 0f, SettingsChrome.FontSize);
        _nextRowTop += SettingsChrome.HeadingHeight + SettingsChrome.PartGap;
    }

    /// <summary>Adds a setting chosen from options, one of which is always its value.</summary>
    /// <param name="explanation">The tooltip on the setting's name.</param>
    /// <param name="width">The options' width; the rest of the row when null.</param>
    protected RadioGroup AddRadioRow<T>(UserSetting<T> setting, string name, string explanation, IReadOnlyList<(T Value, RadioOption Option)> options, float? width = null)
        where T : notnull
    {
        WidenGapAbove();
        var group = AddRadioGroup(name, explanation, [.. options.Select(static option => option.Option)], IndexOfValue(), width);
        group.SelectionChanged += index => Change(setting, options[index].Value);
        _showValues.Add(() => group.SetSelectedIndex(IndexOfValue()));
        return group;

        int IndexOfValue()
        {
            var value = Settings.Get(setting);
            for (var index = 0; index < options.Count; index++)
            {
                if (options[index].Value.Equals(value))
                {
                    return index;
                }
            }

            throw new InvalidOperationException($"{setting.QualifiedName} is {value}, which no option stands for.");
        }
    }

    /// <summary>Adds a choice from options that is no setting: what it does is the caller's.</summary>
    /// <param name="explanation">The tooltip on its name.</param>
    /// <param name="width">The options' width; the rest of the row when null.</param>
    protected RadioGroup AddRadioGroup(string name, string explanation, IReadOnlyList<RadioOption> options, int selectedIndex, float? width = null) =>
        AddControl<RadioGroup>(name, explanation, RadioGroup.HeightFor(options.Count, SettingsChrome.LineHeight), control => control.Configure(
            options, selectedIndex, WindowPalette.ControlLabelTextColor, GameWindowPalette.ControlAccent, WindowPalette.ControlBackground, SettingsChrome.LineHeight), width: width);

    /// <summary>Adds a setting that is on or off, as a checkbox.</summary>
    /// <param name="explanation">The tooltip on the setting's name.</param>
    /// <param name="changed">Called after the player changed it.</param>
    protected Toggle AddToggleRow(UserSetting<bool> setting, string name, string explanation, Action? changed = null) =>
        AddToggleRow(name, explanation, () => Settings.Get(setting), isOn =>
        {
            Settings.Set(setting, isOn);
            changed?.Invoke();
        });

    /// <summary>Adds a checkbox that is no setting: what it shows and changes is the caller's.</summary>
    /// <param name="explanation">The tooltip on its name; null for a name that says it all.</param>
    protected Toggle AddToggleRow(string name, string? explanation, Func<bool> isOn, Action<bool> change)
    {
        var top = _nextRowTop;
        var nameLabel = AddName(name, explanation);
        var toggle = AddPart<Toggle>(0, top, new Vector2(SettingsChrome.LineHeight), isBox: false, control =>
        {
            control.ContentPadding = Vector2.Zero;
            control.Configure(isOn(), GameWindowPalette.ControlAccent, WindowPalette.ControlBackground, value =>
            {
                change(value);
                ShowResetAndSaveProblem();
            });
        });
        nameLabel.NamedControl = toggle;
        OnShowValues(() => toggle.SetIsOn(isOn()));
        EndOneLineRow(top);
        return toggle;
    }

    /// <summary>Adds a number chosen on a slider, changed once the player settles on it.</summary>
    /// <param name="explanation">The tooltip on the setting's name.</param>
    protected Slider AddSliderRow(UserSetting<double> setting, string name, string explanation, double minimum, double maximum, double step, Func<double, FormattedText> formatValue)
    {
        var slider = AddControl<Slider>(name, explanation, SettingsChrome.LineHeight, control =>
        {
            control.Configure(Settings.Get(setting), minimum, maximum, step, formatValue);
            control.AccentColor = GameWindowPalette.ControlAccent;
        }, isOneLine: true);
        slider.ValueCommitted += value => Change(setting, value);
        _showValues.Add(() => slider.SetValue(Settings.Get(setting)));
        return slider;
    }

    /// <summary>Adds a whole number typed or stepped, with its unit after it.</summary>
    /// <param name="explanation">The tooltip on the setting's name.</param>
    protected NumericField AddNumberRow(UserSetting<int> setting, string name, string explanation, int minimum, int maximum, string unit)
    {
        var top = _nextRowTop;
        var nameLabel = AddName(name, explanation);
        var field = AddPart<NumericField>(0, top, new Vector2(SettingsChrome.NumberWidth, SettingsChrome.LineHeight), isBox: true,
            control => control.Configure(Settings.Get(setting), minimum, maximum, showsSpinnerButtons: true));
        field.ValueChanged += value => Change(setting, (int)value);
        OnShowValues(() => field.SetValue(Settings.Get(setting)));
        nameLabel.NamedControl = field;
        var unitLabel = AddLabel(unit, new Vector2(ControlsLeft + SettingsChrome.NumberWidth + SettingsChrome.PartGap, top), new Vector2(ControlWidth - SettingsChrome.NumberWidth - SettingsChrome.PartGap, SettingsChrome.LineHeight), SettingsChrome.FontSize);
        unitLabel.NamedControl = field;
        EndOneLineRow(top);
        return field;
    }

    /// <summary>Where the controls start, from the left of the tab.</summary>
    private float ControlsLeft => SettingsChrome.Padding + _indent + SettingsChrome.ControlLeft;

    private float RowWidth => _hostWindow.ContentSize.X - SettingsChrome.Padding * 2;

    /// <summary>The width a row has for its control, right of the name.</summary>
    protected float ControlWidth => RowWidth - _indent - SettingsChrome.ControlLeft;

    /// <summary>Runs show when the tab opens and after a reset, to bring a control up to date with its setting.</summary>
    protected void OnShowValues(Action show) => _showValues.Add(show);

    /// <summary>action, doing nothing once this tab has closed or been left since: its controls belong to something else by then.</summary>
    protected Action WhileShown(Action action)
    {
        var showing = _showingCount;
        return () =>
        {
            if (showing == _showingCount && ReferenceEquals(_hostWindow.Content, this))
            {
                action();
            }
        };
    }

    /// <summary>Ends the row begun with AddName, of more than one line, at bottom, from the top of the tab.</summary>
    protected void EndRow(float bottom)
    {
        _nextRowTop = bottom + SettingsChrome.RowGap;
        _isRowAboveOneLine = false;
    }

    /// <summary>Ends the row of one line begun with AddName at top, from the top of the tab.</summary>
    protected void EndOneLineRow(float top)
    {
        _nextRowTop = top + SettingsChrome.LineHeight + SettingsChrome.OneLineRowGap;
        _isRowAboveOneLine = true;
    }

    /// <summary>Gives what comes next the full RowGap, for anything but another row of one line.</summary>
    private void WidenGapAbove()
    {
        if (_isRowAboveOneLine)
        {
            _nextRowTop += SettingsChrome.RowGap - SettingsChrome.OneLineRowGap;
            _isRowAboveOneLine = false;
        }
    }

    /// <summary>Adds a setting's name at the top of the next row; its NamedControl is the caller's to set.</summary>
    /// <param name="explanation">Its tooltip; null for a name that says it all.</param>
    protected Label AddName(string name, string? explanation = null)
    {
        var nameLabel = AddLabel(name, new Vector2(SettingsChrome.Padding + _indent, _nextRowTop), new Vector2(SettingsChrome.ControlLeft, SettingsChrome.LineHeight), SettingsChrome.FontSize);
        if (explanation is not null)
        {
            nameLabel.TooltipText = explanation;
            nameLabel.ShowsTooltipIndicator = true;
        }
        else
        {
            nameLabel.ShowsFullTextWhenCut = true;
        }

        return nameLabel;
    }

    /// <summary>Adds an element right of the names.</summary>
    /// <param name="left">From where the controls start.</param>
    /// <param name="isBox">Whether it is a dark box with a border to type in, rather than drawn straight on the tab.</param>
    protected T AddPart<T>(float left, float top, Vector2 size, bool isBox, Action<T>? configure = null)
        where T : Element
    {
        var part = elementPoolService.CreateElement<T>(_hostWindow, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions
            {
                RelativePosition = new Vector2(ControlsLeft + left, top),
                Size = size,
                DisplayMode = ElementDisplayMode.Fixed,
                IsTransparent = !isBox,
            },
            Chrome = new ElementChromeOptions { ShowBorder = isBox, ShowTitle = false },
            Content = isBox ? new ElementContentOptions { ContentColor = WindowPalette.ControlBackground } : null,
            Text = new TextOptions { TextColor = WindowPalette.ControlLabelTextColor },
        });
        configure?.Invoke(part);
        part.FocusBorderColor = GameWindowPalette.ControlAccent;
        _hostWindow.AddChild(part);
        return part;
    }

    /// <summary>Adds a line of small grey text right of the names, empty until it is given some, with its whole text in a tooltip when it is cut.</summary>
    /// <param name="left">From where the controls start; it takes the rest of the row.</param>
    protected Label AddRowNote(float left, float top)
    {
        var note = AddLabel(FormattedText.Empty, new Vector2(ControlsLeft + left, top), new Vector2(ControlWidth - left, SettingsChrome.LineHeight), SettingsChrome.NoteFontSize);
        note.TextColor = WindowPalette.DimmedLabelTextColor;
        note.ShowsFullTextWhenCut = true;
        return note;
    }

    /// <summary>Adds a line of small grey text across the tab, with its whole text in a tooltip when it is cut.</summary>
    protected Label AddNoteRow(string text)
    {
        WidenGapAbove();
        var note = AddLabel(text, new Vector2(SettingsChrome.Padding, _nextRowTop), new Vector2(RowWidth, SettingsChrome.LineHeight), SettingsChrome.NoteFontSize);
        note.TextColor = WindowPalette.DimmedLabelTextColor;
        note.ShowsFullTextWhenCut = true;
        _nextRowTop += SettingsChrome.LineHeight + SettingsChrome.PartGap;
        return note;
    }

    private T AddControl<T>(string name, string explanation, float height, Action<T> configure, bool isOneLine = false, float? width = null)
        where T : Element
    {
        var nameLabel = AddName(name, explanation);
        var control = AddPart(0, _nextRowTop, new Vector2(width ?? ControlWidth, height), isBox: false, configure);
        nameLabel.NamedControl = control;
        if (isOneLine)
        {
            EndOneLineRow(_nextRowTop);
        }
        else
        {
            EndRow(_nextRowTop + height);
        }

        return control;
    }

    private void AddReset()
    {
        WidenGapAbove();
        if (HasReset)
        {
            AddResetButton();
        }

        var textLeft = HasReset ? SettingsChrome.ResetButtonSize.X + SettingsChrome.ResetTextGap : 0f;
        _saveProblem = AddLabel(FormattedText.Empty, new Vector2(SettingsChrome.Padding + textLeft, _nextRowTop), new Vector2(RowWidth - textLeft, SettingsChrome.ResetButtonSize.Y), SettingsChrome.NoteFontSize);
        _saveProblem.ShowsFullTextWhenCut = true;
        _nextRowTop += SettingsChrome.ResetButtonSize.Y;
    }

    private void AddResetButton()
    {
        ResetButton = elementPoolService.CreateElement<Button>(_hostWindow, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(SettingsChrome.Padding, _nextRowTop), Size = SettingsChrome.ResetButtonSize, DisplayMode = ElementDisplayMode.Fixed },
            Content = new ElementContentOptions { ContentColor = WindowPalette.ControlBackground },
            Text = new TextOptions { TextColor = WindowPalette.ControlLabelTextColor },
        });
        ResetButton.FocusBorderColor = GameWindowPalette.ControlAccent;
        ResetButton.SetText(ResetText);
        ResetButton.Clicked += _ => OnResetPressed();
        _hostWindow.AddChild(ResetButton);
    }

    private Label AddLabel(FormattedText text, Vector2 position, Vector2 size, int fontSize)
    {
        var label = elementPoolService.CreateElement<Label>(_hostWindow, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = position, Size = size, DisplayMode = ElementDisplayMode.Fixed },
            Text = new TextOptions { Text = text, TextColor = WindowPalette.ControlLabelTextColor },
        });
        label.SetFont(fontService.GetFont(fontSize));
        _hostWindow.AddChild(label);
        return label;
    }

    private void Change<T>(UserSetting<T> setting, T value)
        where T : notnull
    {
        Settings.Set(setting, value);
        ShowResetAndSaveProblem();
    }

    /// <summary>What the reset button does: puts every setting of the tab back, unless the tab has something to ask first.</summary>
    protected virtual void OnResetPressed()
    {
        ResetSettings();
        ShowSettings();
    }

    protected void ResetSettings() => Settings.Reset(tabSettings);

    /// <summary>Brings every control up to date with its setting.</summary>
    protected void ShowSettings()
    {
        using var layoutBatch = _hostWindow.BeginLayoutBatch();
        foreach (var showValue in _showValues)
        {
            showValue();
        }

        ShowResetAndSaveProblem();
    }

    protected void ShowResetAndSaveProblem()
    {
        if (HasReset)
        {
            ResetButton.Enabled = tabSettings.Any(setting => Settings.IsSet(setting));
        }

        ShowSaveProblem();
    }

    /// <summary>A change is saved on another thread, so what this says may be known only some frames after it (Update).</summary>
    private void ShowSaveProblem()
    {
        _shownSaveProblem = SaveProblem;
        _saveProblem.SetText(_shownSaveProblem is { } problem ? $"Not saved: {problem}" : string.Empty);
    }
}
