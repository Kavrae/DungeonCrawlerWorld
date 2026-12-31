using Engine.Settings;
using Game.Modules.Actions;
using Microsoft.Xna.Framework.Input;
using Presentation.Settings;
using UIEngine.Input;

namespace Presentation.Input;

/// <summary>Everything the game does on a key or a middle or side mouse button, with its default key: the only place the game names one.</summary>
/// <remarks>
/// A hotbar or sidebar slot's action presses the slot; what that does is what the slot holds. The keys a control uses while it
/// has focus (arrows in a list, Enter in a dialog) are the control's own, and not here.
/// </remarks>
public static class GameInputActions
{
    private const string MovementGroup = "Movement";
    private const string HotbarGroup = "Hotbar";
    private const string MenuGroup = "Menu";
    private const string OtherGroup = "Other";

    private const KeyModifiers AnyModifiers = KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Alt;

    public static readonly InputAction MoveUp = Movement("MoveUp", "Move Up", Keys.W);
    public static readonly InputAction MoveDown = Movement("MoveDown", "Move Down", Keys.S);
    public static readonly InputAction MoveLeft = Movement("MoveLeft", "Move Left", Keys.A);
    public static readonly InputAction MoveRight = Movement("MoveRight", "Move Right", Keys.D);

    public static readonly InputAction Pause = Other("Pause", "Pause", Keys.Space);
    public static readonly InputAction LayerUp = Other("LayerUp", "Show Layer Above", Keys.PageUp);
    public static readonly InputAction LayerDown = Other("LayerDown", "Show Layer Below", Keys.PageDown);
    public static readonly InputAction SwitchTargetingMode = Other("SwitchTargetingMode", "Switch Targeting Mode", Keys.T);
    public static readonly InputAction ToggleDiagnostics = Other("ToggleDiagnostics", "Diagnostics", Keys.F3);

    /// <summary>Admin Mode's.</summary>
    public static readonly InputAction CenterCamera = Other("CenterCamera", "Center Camera", Keys.Home);

#if DEBUG
    public static readonly InputAction ToggleAdminMode = Other("ToggleAdminMode", "Admin Mode", Keys.F12, worksWhileTyping: true);
#endif

    public static readonly InputAction SelectAllItems = new(
        UserSetting.Of(PlayerSettings.KeybindsGroup, "SelectAllItems", InputBinding.Of(Keys.A, KeyModifiers.Control)), "Select All Items", OtherGroup)
    {
        IsFixed = true,
    };

    private static readonly IReadOnlyDictionary<HotkeySlot, InputAction> SlotActions = BuildSlotActions();

    public static readonly IReadOnlyList<InputAction> All =
    [
        MoveUp, MoveDown, MoveLeft, MoveRight,
        .. SlotActions.OrderBy(static entry => entry.Key).Select(static entry => entry.Value),
        Pause, LayerUp, LayerDown, SwitchTargetingMode, ToggleDiagnostics, CenterCamera,
#if DEBUG
        ToggleAdminMode,
#endif
        SelectAllItems,
    ];

    /// <summary>Every action on its default key, for what shows keys without a player's settings, such as the Workshop.</summary>
    public static readonly InputActionMap DefaultMap = new(All);

    /// <summary>The settings of every action the player can give another key.</summary>
    public static readonly IReadOnlyList<UserSetting> Settings = [.. All.Where(static action => !action.IsFixed).Select(static action => action.Setting)];

    /// <summary>What presses slot; null for DefaultAttack, which a click on a creature uses.</summary>
    public static InputAction? ForSlot(HotkeySlot slot) => SlotActions.GetValueOrDefault(slot);

    private static Dictionary<HotkeySlot, InputAction> BuildSlotActions()
    {
        Keys[] numberRow = [Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.D5];
        Keys[] letterRow = [Keys.Z, Keys.X, Keys.C, Keys.V, Keys.B];
        var slotActions = new Dictionary<HotkeySlot, InputAction>();

        AddSlots(HotkeySlot.Base1, "Quickslot", HotbarGroup, firstNumber: 1, [Keys.Q, Keys.E, Keys.R]);
        slotActions.Add(HotkeySlot.Utility1, Slot(HotkeySlot.Utility1, "Utility Slot", HotbarGroup, InputBinding.Of(Keys.F)));
        AddSlots(HotkeySlot.Slot1, "Unlockable Slot", HotbarGroup, firstNumber: 1, [.. numberRow, .. letterRow]);
        AddSlots(HotkeySlot.Slot11, "Unlockable Slot", HotbarGroup, firstNumber: 11, [.. numberRow, .. letterRow], KeyModifiers.Shift);
        AddSlots(HotkeySlot.Menu1, "Sidebar Slot", MenuGroup, firstNumber: 1, [Keys.Y, Keys.U, Keys.I, Keys.O, Keys.P]);
        return slotActions;

        void AddSlots(HotkeySlot firstSlot, string name, string group, int firstNumber, Keys[] defaultKeys, KeyModifiers modifiers = KeyModifiers.None)
        {
            for (var index = 0; index < defaultKeys.Length; index++)
            {
                var slot = (HotkeySlot)((int)firstSlot + index);
                slotActions.Add(slot, Slot(slot, $"{name} {firstNumber + index}", group, InputBinding.Of(defaultKeys[index], modifiers)));
            }
        }
    }

    private static InputAction Slot(HotkeySlot slot, string name, string group, InputBinding defaultBinding) =>
        new(Keybind(slot.ToString(), defaultBinding, allowsModifiers: true), name, group)
        {
            ToleratedModifiers = KeyModifiers.Control | KeyModifiers.Alt,
        };

    private static InputAction Movement(string settingName, string name, Keys defaultKey) =>
        new(Keybind(settingName, InputBinding.Of(defaultKey), allowsModifiers: false), name, MovementGroup)
        {
            ToleratedModifiers = KeyModifiers.Shift | KeyModifiers.Alt,
        };

    private static InputAction Other(string settingName, string name, Keys defaultKey, bool worksWhileTyping = false) =>
        new(Keybind(settingName, InputBinding.Of(defaultKey), allowsModifiers: true), name, OtherGroup)
        {
            ToleratedModifiers = AnyModifiers,
            WorksWhileTyping = worksWhileTyping,
        };

    private static UserSetting<InputBinding> Keybind(string settingName, InputBinding defaultBinding, bool allowsModifiers) =>
        UserSetting.Of(PlayerSettings.KeybindsGroup, settingName, defaultBinding, binding => WhyNotAllowed(binding, allowsModifiers));

    private static string? WhyNotAllowed(InputBinding binding, bool allowsModifiers)
    {
        if (binding.IsNone)
        {
            return null;
        }

        if (binding.Button is MouseButton.Left or MouseButton.Right)
        {
            return "The left and right buttons can't be used.";
        }

        if (binding.Key is { } key && key is Keys.Escape or Keys.Tab
            or Keys.LeftControl or Keys.RightControl or Keys.LeftShift or Keys.RightShift or Keys.LeftAlt or Keys.RightAlt
            or Keys.LeftWindows or Keys.RightWindows)
        {
            return $"{InputBindingText.LongNameOf(key)} can't be used.";
        }

        if (!allowsModifiers && binding.Modifiers != KeyModifiers.None)
        {
            return "Movement keys can't have Ctrl, Shift or Alt.";
        }

        return (binding.Modifiers & KeyModifiers.Alt) != 0 ? "Alt can't be used: it is Force Move." : null;
    }
}
