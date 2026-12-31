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

/// <summary>The Settings window's Keybinds tab: whose keys to change, the map's mouse buttons, then every input action with its key.</summary>
/// <remarks>
/// For All Characters it shows and changes the shared keys, saying where the played character has another. For This Character it shows
/// the keys in use, the shared ones in grey, and changes only that character's: a key chosen there is theirs even when it is
/// the shared one.
/// A key another action has is taken from it only after asking, and both change in one save. An action whose key is fixed is listed
/// with its field disabled, and its key is refused to the others.
/// </remarks>
/// <param name="settings">The shared keys.</param>
/// <param name="characterSettings">The played character's, over settings.</param>
/// <param name="sharedInputActions">The keys settings alone gives.</param>
/// <param name="inputActions">The keys characterSettings gives, which the game uses.</param>
/// <param name="ask">Opens a question in front of the window.</param>
/// <param name="layers">The layers the window is on.</param>
public sealed class KeybindsSettingsContent(
    UserSettingsStore settings, UserSettingsStore characterSettings, InputActionMap sharedInputActions, InputActionMap inputActions, PointerState pointerState, Action<ModalDialogRequest> ask, UiLayerStack layers, ElementPoolService elementPoolService, FontService fontService)
    : SettingsTabContent(settings, PlayerSettings.Keybinds, elementPoolService, fontService)
{
    /// <summary>One action's row.</summary>
    /// <param name="Clear">Leaves the action without a key; null for a fixed action, as is Reset.</param>
    /// <param name="Reset">Puts back the key the action has with none chosen; shown only while one is.</param>
    /// <param name="Note">What the played character has instead, for All Characters.</param>
    internal sealed record KeybindRow(KeybindField Field, Button? Clear, Button? Reset, Label? Note);

    private const int AllCharactersIndex = 0;
    private const int ThisCharacterIndex = 1;

    private static float ResetLeft => SettingsChrome.KeybindWidth + SettingsChrome.KeybindButtonWidth + SettingsChrome.PartGap * 2;

    private static float NoteLeft => ResetLeft + SettingsChrome.KeybindButtonWidth + SettingsChrome.PartGap;

    private readonly UserSettingsStore _sharedSettings = settings;
    private readonly FontService _fontService = fontService;
    private readonly Dictionary<InputAction, KeybindRow> _rows = [];

    private bool _isForThisCharacter;

    /// <summary>Where a change is being saved that would be the first not to be; null for none.</summary>
    private UserSettingsStore? _savingFirstTo;

    /// <summary>Whose keys the tab shows and changes.</summary>
    public RadioGroup KeysFor { get; private set; } = null!;

    public RadioGroup MoveWith { get; private set; } = null!;

    public RadioGroup ConfirmWith { get; private set; } = null!;

    protected override string ResetText => "Reset All";

    internal KeybindRow RowOf(InputAction action) => _rows[action];

    internal Button MoveWithReset { get; private set; } = null!;

    internal Label MoveWithNote { get; private set; } = null!;

    private InputActionMap ShownActions => _isForThisCharacter ? inputActions : sharedInputActions;

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        SayIfNotSaved();
    }

    protected override void AddRows()
    {
        _rows.Clear();
        KeysFor = AddRadioGroup("Change Keys For", "All Characters' keys are used unless a character has its own.",
            [new RadioOption("All Characters"), new RadioOption("This Character")], _isForThisCharacter ? ThisCharacterIndex : AllCharactersIndex);
        KeysFor.SelectionChanged += ShowKeysOf;
        AddHeading("Mouse");
        (MoveWith, MoveWithReset, MoveWithNote) = AddButtonRow(PlayerSettings.MoveWith, "Move With", "Walks, attacks and opens things on the map. The other button opens the context menu.");
        (ConfirmWith, _, _) = AddButtonRow(PlayerSettings.ConfirmWith, "Confirm With", "Uses the action or item you have armed. The other button cancels it.");
        foreach (var group in inputActions.Actions.GroupBy(static action => action.Group))
        {
            AddHeading(group.Key);
            foreach (var action in group)
            {
                AddKeyRow(action);
            }
        }
    }

    private void ShowKeysOf(int index)
    {
        _isForThisCharacter = index == ThisCharacterIndex;
        Settings = _isForThisCharacter ? characterSettings : _sharedSettings;
        ShowSettings();
    }

    protected override void OnResetPressed()
    {
        var resetSettings = Settings;
        var showSettings = WhileShown(ShowSettings);
        ask(new ModalDialogRequest(
            "Reset All",
            [
                new DialogButton("Reset All", () =>
                {
                    resetSettings.Reset(PlayerSettings.Keybinds);
                    showSettings();
                }),
                new DialogButton("Cancel", static () => { }),
            ],
            CancelButtonIndex: 1)
        {
            Message = _isForThisCharacter
                ? "Remove every key and mouse button this character has of its own, and use All Characters' instead?"
                : "Put every key and mouse button for all characters back to its default?",
            BodySize = SettingsChrome.KeybindQuestionSize,
        });
    }

    private (RadioGroup Options, Button Reset, Label Note) AddButtonRow(UserSetting<InputBinding> setting, string name, string explanation)
    {
        var options = AddRadioRow(setting, name, explanation,
        [
            (InputBinding.Of(MouseButton.Left), new RadioOption("Left Button")),
            (InputBinding.Of(MouseButton.Right), new RadioOption("Right Button")),
        ], SettingsChrome.KeybindWidth);
        var top = options.RelativePosition.Y;
        var reset = AddRowButton("Reset", ResetLeft, top, () =>
        {
            Settings.Reset([setting]);
            ShowSettings();
        });
        var note = AddRowNote(NoteLeft, top);
        options.SelectionChanged += _ => ShowRow();
        options.ChosenAgain += _ =>
        {
            if (IsShared(setting))
            {
                Change([(setting, Settings.Get(setting))]);
            }
        };
        OnShowValues(ShowRow);
        return (options, reset, note);

        void ShowRow()
        {
            options.SetLabelColor(IsShared(setting) ? WindowPalette.DimmedLabelTextColor : WindowPalette.ControlLabelTextColor);
            ShowReset(reset, options, Settings.IsSet(setting));
            ShowNote(note, characterSettings.IsSet(setting), characterSettings.Get(setting));
        }
    }

    /// <summary>Whether the tab is for this character and setting is one they haven't chosen.</summary>
    private bool IsShared(UserSetting<InputBinding> setting) => _isForThisCharacter && !characterSettings.IsSet(setting);

    /// <param name="focusWhenHidden">Takes the focus from a button that is hidden with it.</param>
    private static void ShowReset(Button reset, Element focusWhenHidden, bool isShown)
    {
        if (!isShown)
        {
            reset.PassFocusTo(focusWhenHidden);
        }

        reset.IsVisible = isShown;
    }

    /// <summary>Says which key the character has, for All Characters while it is theirs or not the shared one.</summary>
    private void ShowNote(Label note, bool characterDiffers, InputBinding characterBinding) =>
        note.SetText(characterDiffers && !_isForThisCharacter
            ? $"This character: {(characterBinding.IsNone ? KeybindField.NoKeyText : InputBindingText.LongNameOf(characterBinding))}"
            : string.Empty);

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
            _rows.Add(action, new KeybindRow(field, null, null, null));
            return;
        }

        var clear = AddRowButton("Clear", SettingsChrome.KeybindWidth + SettingsChrome.PartGap, top, () => Change([(action.Setting, InputBinding.None)]));
        var reset = AddRowButton("Reset", ResetLeft, top, () => Bind(action, Settings.GetIfReset(action.Setting), isReset: true));
        var note = AddRowNote(NoteLeft, top);
        field.KeyChosen += binding => Bind(action, binding);
        field.WaitingChanged += ShowRow;
        OnShowValues(ShowRow);
        _rows.Add(action, new KeybindRow(field, clear, reset, note));

        void ShowRow()
        {
            field.SetSize(new Vector2(field.IsWaiting ? ControlWidth : SettingsChrome.KeybindWidth, SettingsChrome.LineHeight));
            var binding = ShownActions.BindingOf(action);
            field.SetBinding(binding, isDimmed: IsShared(action.Setting) && ShownActions.KeyTakenBy(action) is null);
            clear.IsVisible = !field.IsWaiting;
            clear.Enabled = !binding.IsNone;
            ShowReset(reset, field, !field.IsWaiting && (Settings.IsSet(action.Setting) || ShownActions.KeyTakenBy(action) is not null));
            note.IsVisible = !field.IsWaiting;
            var characterBinding = inputActions.BindingOf(action);
            ShowNote(note, characterSettings.IsSet(action.Setting) || !characterBinding.Equals(binding), characterBinding);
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
        binding.IsNone ? null : ShownActions.Actions.FirstOrDefault(action => !ReferenceEquals(action, exceptFor) && ShownActions.BindingOf(action).Equals(binding));

    /// <summary>Gives action binding, asking first when another action has it.</summary>
    /// <param name="isReset">Whether binding is what the action has once its own is taken away, which is done rather than choosing it.</param>
    private void Bind(InputAction action, InputBinding binding, bool isReset = false)
    {
        IReadOnlyList<(UserSetting<InputBinding>, InputBinding)> chosen = isReset ? [] : [(action.Setting, binding)];
        IReadOnlyList<UserSetting> resets = isReset ? [action.Setting] : [];
        if (HolderOf(binding, action) is not { } holder)
        {
            Change(chosen, resets);
            return;
        }

        var changedSettings = Settings;
        var showSettings = WhileShown(ShowSettings);
        var key = InputBindingText.LongNameOf(binding);
        ask(new ModalDialogRequest(
            $"{key} Is in Use",
            [
                new DialogButton($"Use {key}", () =>
                {
                    Save(changedSettings, [.. OthersWanting(changedSettings, binding, action).Select(static other => (other.Setting, InputBinding.None)), .. chosen], resets);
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
    private IEnumerable<InputAction> OthersWanting(UserSettingsStore changedSettings, InputBinding binding, InputAction action) =>
        inputActions.Actions.Where(other => !ReferenceEquals(other, action) && !other.IsFixed && changedSettings.Get(other.Setting).Equals(binding));

    private void Change(IReadOnlyList<(UserSetting<InputBinding> Setting, InputBinding Value)> changes, IReadOnlyList<UserSetting>? resets = null)
    {
        Save(Settings, changes, resets);
        ShowSettings();
    }

    /// <summary>Makes changes, saying so in a dialog when they are the first that couldn't be saved: the tab's own line on it is below every row.</summary>
    private void Save(UserSettingsStore changedSettings, IReadOnlyList<(UserSetting<InputBinding> Setting, InputBinding Value)> changes, IReadOnlyList<UserSetting>? resets)
    {
        _savingFirstTo = changedSettings.SaveProblem is null ? changedSettings : null;
        changedSettings.Set(changes, resets);
        SayIfNotSaved();
    }

    private void SayIfNotSaved()
    {
        if (_savingFirstTo is not { IsSaving: false } saved)
        {
            return;
        }

        _savingFirstTo = null;
        if (saved.SaveProblem is { } problem)
        {
            ask(new ModalDialogRequest("Not Saved", [new DialogButton("OK", static () => { })], CancelButtonIndex: 0)
            {
                Message = $"The new key works until the game closes, but couldn't be saved. {problem}",
                BodySize = SettingsChrome.MoveQuestionSize,
            });
        }
    }
}
