using System.Numerics;
using Engine.Settings;

namespace UIEngine.Input;

/// <summary>Which key or mouse button each input action has now: the user's choices over the defaults.</summary>
/// <remarks>
/// No two actions have the same binding. When the settings give one to several, a fixed action keeps it, then one it is set for in
/// the store given, then one it is chosen for in the store below that, then one whose default it is, the first listed among equals;
/// the others have none until the settings change. So a default added later never takes a key from the user.
/// </remarks>
public sealed class InputActionMap
{
    private readonly record struct BoundAction(InputBinding Binding, InputAction? KeyTakenBy, string ShortName, string LongName);

    private readonly UserSettingsStore? _settings;
    private readonly Dictionary<InputAction, BoundAction> _boundActions = [];

    /// <param name="settings">Opened with every action's setting, the fixed ones' excepted; null leaves every action its default.</param>
    /// <param name="report">Told, a line of text at a time, of each action left without the key its setting gives it.</param>
    public InputActionMap(IReadOnlyList<InputAction> actions, UserSettingsStore? settings = null, Action<string>? report = null)
    {
        Actions = [.. actions];
        _settings = settings;
        Rebuild();

        foreach (var action in Actions)
        {
            if (KeyTakenBy(action) is { } holder)
            {
                report?.Invoke($"{action.Name} has no key: {InputBindingText.LongNameOf(WantedBindingOf(action))} is already {holder.Name}'s.");
            }
        }

        if (settings is not null)
        {
            settings.Changed += OnSettingChanged;
        }
    }

    /// <summary>A map of no actions.</summary>
    public static InputActionMap Empty { get; } = new([]);

    public IReadOnlyList<InputAction> Actions { get; }

    /// <summary>Changes whenever a binding may have, for what keeps something made from one.</summary>
    public int Version { get; private set; }

    /// <summary>The binding action has now; None when it has none.</summary>
    /// <exception cref="KeyNotFoundException">action isn't one of the map's.</exception>
    public InputBinding BindingOf(InputAction action) => _boundActions[action].Binding;

    /// <summary>The action that has the key action's setting gives it; null when action has it itself, or wants none.</summary>
    public InputAction? KeyTakenBy(InputAction action) => _boundActions[action].KeyTakenBy;

    /// <summary>InputBindingText.ShortNameOf action's binding, made once per change.</summary>
    public string ShortNameOf(InputAction action) => _boundActions[action].ShortName;

    /// <summary>InputBindingText.LongNameOf action's binding, made once per change.</summary>
    public string LongNameOf(InputAction action) => _boundActions[action].LongName;

    /// <summary>Whether press, with modifiers held, is action's.</summary>
    /// <remarks>
    /// Every modifier of its binding must be held, and any other held one be among those it tolerates. Of several actions a press
    /// fits, it is only the one's whose binding has the most modifiers: Shift+1 is never also 1's.
    /// </remarks>
    public bool Matches(InputAction action, InputPress press, KeyModifiers modifiers) =>
        BindingOf(action).Press == press && ReferenceEquals(FindPressed(press, modifiers), action);

    private InputAction? FindPressed(InputPress press, KeyModifiers heldModifiers)
    {
        InputAction? pressedAction = null;
        var pressedModifierCount = -1;
        foreach (var action in Actions)
        {
            var binding = BindingOf(action);
            if (binding.Press != press
                || (binding.Modifiers & ~heldModifiers) != 0
                || (heldModifiers & ~binding.Modifiers & ~action.ToleratedModifiers) != 0)
            {
                continue;
            }

            var modifierCount = BitOperations.PopCount((uint)binding.Modifiers);
            if (modifierCount > pressedModifierCount)
            {
                pressedAction = action;
                pressedModifierCount = modifierCount;
            }
        }

        return pressedAction;
    }

    private void OnSettingChanged(UserSetting setting)
    {
        if (Actions.Any(action => ReferenceEquals(action.Setting, setting)))
        {
            Rebuild();
        }
    }

    private void Rebuild()
    {
        var holders = new Dictionary<InputBinding, InputAction>();
        foreach (var action in Actions.OrderBy(ClaimOrderOf))
        {
            var wantedBinding = WantedBindingOf(action);
            var keyTakenBy = wantedBinding.IsNone || holders.TryAdd(wantedBinding, action) ? null : holders[wantedBinding];
            var binding = keyTakenBy is null ? wantedBinding : InputBinding.None;
            _boundActions[action] = new BoundAction(binding, keyTakenBy, InputBindingText.ShortNameOf(binding), InputBindingText.LongNameOf(binding));
        }

        Version++;
    }

    private int ClaimOrderOf(InputAction action)
    {
        if (action.IsFixed)
        {
            return 0;
        }

        if (_settings?.IsSet(action.Setting) == true)
        {
            return 1;
        }

        return WantedBindingOf(action).Equals(action.Setting.DefaultValue) ? 3 : 2;
    }

    private InputBinding WantedBindingOf(InputAction action) =>
        _settings is null || action.IsFixed ? action.Setting.DefaultValue : _settings.Get(action.Setting);
}
