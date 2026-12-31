using Engine.Settings;
using Engine.Text;
using Microsoft.Xna.Framework;
using Presentation.Settings;
using Presentation.UI.Chrome;
using UIEngine.Fonts;
using UIEngine.Input;
using UIEngine.UI;
using UIEngine.UI.Chrome;
using UIEngine.UI.ColorPalettes;

namespace Presentation.UI.Options;

/// <summary>The Settings window's Keybinds tab: the map's mouse buttons, then every input action with its key.</summary>
/// <remarks>
/// A key another action has is taken from it only after asking, and both change in one save. An action whose key is fixed is listed
/// with its field disabled, and its key is refused to the others.
/// </remarks>
/// <param name="ask">Opens a question in front of the window.</param>
/// <param name="layers">The layers the window is on.</param>
public sealed class KeybindsSettingsContent(
    UserSettingsStore settings, InputActionMap inputActions, PointerState pointerState, Action<ModalDialogRequest> ask, UiLayerStack layers, ElementPoolService elementPoolService, FontService fontService)
    : SettingsTabContent(settings, PlayerSettings.Keybinds, elementPoolService, fontService)
{
    /// <summary>One action's row.</summary>
    /// <param name="Clear">Leaves the action without a key; null for a fixed action, as is Reset.</param>
    /// <param name="Reset">Puts the default key back; shown only while the action has another.</param>
    internal sealed record KeybindRow(KeybindField Field, Button? Clear, Button? Reset);

    private readonly UserSettingsStore _settings = settings;
    private readonly FontService _fontService = fontService;
    private readonly Dictionary<InputAction, KeybindRow> _rows = [];

    public RadioGroup MoveWith { get; private set; } = null!;

    public RadioGroup ConfirmWith { get; private set; } = null!;

    protected override string ResetText => "Reset All";

    internal KeybindRow RowOf(InputAction action) => _rows[action];

    protected override void AddRows()
    {
        _rows.Clear();
        AddHeading("Mouse");
        MoveWith = AddButtonRow(PlayerSettings.MoveWith, "Move With", "Walks, attacks and opens things on the map. The other button opens the context menu.");
        ConfirmWith = AddButtonRow(PlayerSettings.ConfirmWith, "Confirm With", "Uses the action or item you have armed. The other button cancels it.");
        foreach (var group in inputActions.Actions.GroupBy(static action => action.Group))
        {
            AddHeading(group.Key);
            foreach (var action in group)
            {
                AddKeyRow(action);
            }
        }
    }

    protected override void OnResetPressed()
    {
        var showSettings = WhileShown(ShowSettings);
        ask(new ModalDialogRequest(
            "Reset All",
            [
                new DialogButton("Reset All", () =>
                {
                    ResetSettings();
                    showSettings();
                }),
                new DialogButton("Cancel", static () => { }),
            ],
            CancelButtonIndex: 1)
        {
            Message = "Put every key and mouse button on this tab back to its default?",
            BodySize = SettingsChrome.KeybindQuestionSize,
        });
    }

    private RadioGroup AddButtonRow(UserSetting<InputBinding> setting, string name, string explanation) => AddRadioRow(setting, name, explanation,
    [
        (InputBinding.Of(MouseButton.Left), new RadioOption("Left Button")),
        (InputBinding.Of(MouseButton.Right), new RadioOption("Right Button")),
    ]);

    private void AddKeyRow(InputAction action)
    {
        var top = NextRowTop;
        var nameLabel = AddName(action.Name);
        var field = AddPart<KeybindField>(0, top, new Vector2(SettingsChrome.KeybindWidth, SettingsChrome.LineHeight), isBox: true,
            control => control.Configure(layers, _fontService.GetFont(SettingsChrome.FontSize), binding => WhyRefused(action, binding) is { } reason ? (FormattedText?)reason : null));
        nameLabel.NamedControl = field;
        EndOneLineRow(top);

        if (action.IsFixed)
        {
            field.Enabled = false;
            field.SetBinding(inputActions.BindingOf(action));
            _rows.Add(action, new KeybindRow(field, null, null));
            return;
        }

        var clearLeft = SettingsChrome.KeybindWidth + SettingsChrome.PartGap;
        var clear = AddRowButton("Clear", clearLeft, top, () => Change([(action.Setting, InputBinding.None)]));
        var reset = AddRowButton("Reset", clearLeft + SettingsChrome.KeybindButtonWidth + SettingsChrome.PartGap, top, () => Bind(action, action.Setting.DefaultValue));
        field.KeyChosen += binding => Bind(action, binding);
        field.WaitingChanged += ShowRow;
        OnShowValues(ShowRow);
        _rows.Add(action, new KeybindRow(field, clear, reset));

        void ShowRow()
        {
            field.SetSize(new Vector2(field.IsWaiting ? ControlWidth : SettingsChrome.KeybindWidth, SettingsChrome.LineHeight));
            field.SetBinding(inputActions.BindingOf(action));
            clear.IsVisible = !field.IsWaiting;
            clear.Enabled = !inputActions.BindingOf(action).IsNone;

            var showsReset = !field.IsWaiting && !inputActions.BindingOf(action).Equals(action.Setting.DefaultValue);
            if (!showsReset)
            {
                reset.PassFocusTo(field);
            }

            reset.IsVisible = showsReset;
        }
    }

    private Button AddRowButton(string text, float left, float top, Action press)
    {
        var button = AddPart<Button>(left, top, new Vector2(SettingsChrome.KeybindButtonWidth, SettingsChrome.LineHeight), isBox: true);
        button.SetContentColor(WindowPalette.ControlBackground);
        button.ContentFont = _fontService.GetFont(SettingsChrome.NoteFontSize);
        button.SetText(text);
        button.Clicked += _ => press();
        return button;
    }

    private string? WhyRefused(InputAction action, InputBinding binding) =>
        action.Setting.Validate(binding)
        ?? (HolderOf(binding, action) is { IsFixed: true } fixedAction ? $"{InputBindingText.LongNameOf(binding)} is always {fixedAction.Name}." : null);

    private InputAction? HolderOf(InputBinding binding, InputAction exceptFor) =>
        inputActions.Actions.FirstOrDefault(action => !ReferenceEquals(action, exceptFor) && inputActions.BindingOf(action).Equals(binding));

    /// <summary>Gives action binding, asking first when another action has it.</summary>
    private void Bind(InputAction action, InputBinding binding)
    {
        if (inputActions.BindingOf(action).Equals(binding))
        {
            return;
        }

        if (HolderOf(binding, action) is not { } holder)
        {
            Change([(action.Setting, binding)]);
            return;
        }

        var showSettings = WhileShown(ShowSettings);
        var key = InputBindingText.LongNameOf(binding);
        ask(new ModalDialogRequest(
            $"{key} Is in Use",
            [
                new DialogButton($"Use {key}", () =>
                {
                    Save([.. OthersWanting(binding, action).Select(static other => (other.Setting, InputBinding.None)), (action.Setting, binding)]);
                    showSettings();
                }),
                new DialogButton("Cancel", static () => { }),
            ],
            CancelButtonIndex: 1)
        {
            Message = $"{key} is used by {holder.Name}. Move it?",
            BodySize = SettingsChrome.KeybindQuestionSize,
            Anchor = new Rectangle(pointerState.CursorPosition.X, pointerState.CursorPosition.Y, 0, (int)PopupChrome.CursorHeight),
        });
    }

    /// <summary>The other actions whose setting gives them binding, the one that has it included: any left with it could keep it from action.</summary>
    private IEnumerable<InputAction> OthersWanting(InputBinding binding, InputAction action) =>
        inputActions.Actions.Where(other => !ReferenceEquals(other, action) && !other.IsFixed && _settings.Get(other.Setting).Equals(binding));

    private void Change(IReadOnlyList<(UserSetting<InputBinding> Setting, InputBinding Value)> changes)
    {
        Save(changes);
        ShowSettings();
    }

    /// <summary>Makes changes, saying so in a dialog when they are the first that couldn't be saved: the tab's own line on it is below every row.</summary>
    private void Save(IReadOnlyList<(UserSetting<InputBinding> Setting, InputBinding Value)> changes)
    {
        var couldSaveBefore = _settings.SaveProblem is null;
        _settings.Set(changes);
        if (couldSaveBefore && _settings.SaveProblem is { } problem)
        {
            ask(new ModalDialogRequest("Not Saved", [new DialogButton("OK", static () => { })], CancelButtonIndex: 0)
            {
                Message = $"The new key works until the game closes, but couldn't be saved. {problem}",
                BodySize = SettingsChrome.MoveQuestionSize,
            });
        }
    }
}
