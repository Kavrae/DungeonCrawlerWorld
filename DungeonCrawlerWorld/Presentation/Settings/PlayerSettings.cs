using Engine.Settings;
using Game.Bootstrap;
using Game.Modules.Actions;
using Presentation.UI;
using UIEngine.Input;
using UIEngine.UI;

namespace Presentation.Settings;

/// <summary>The settings the player can change in the Settings window, one list per tab.</summary>
public static class PlayerSettings
{
    public const double MaximumHoverDelaySeconds = 3;

    private const string GameplayGroup = "Gameplay";
    private const string KeybindsGroup = "Keybinds";

    /// <summary>The targeting mode a game starts in; T switches the mode without changing this.</summary>
    public static readonly UserSetting<TargetingMode> DefaultTargetingMode = UserSetting.OfEnum(GameplayGroup, "DefaultTargetingMode", TargetingMode.Ground);

    /// <summary>Whether using something out of range walks the player into range first.</summary>
    public static readonly UserSetting<bool> WalkIntoRange = UserSetting.Of(GameplayGroup, "WalkIntoRange", true);

    /// <summary>How long HoverActionDelay.Delayed waits.</summary>
    public static readonly UserSetting<double> HoverDelaySeconds = UserSetting.Of(
        GameplayGroup, "HoverDelaySeconds", (double)HoverDelays.DefaultDelayedSeconds,
        static seconds => seconds is >= 0 and <= MaximumHoverDelaySeconds ? null : $"The hover delay is from 0 to {MaximumHoverDelaySeconds} seconds.");

    /// <summary>The Gameplay tab's.</summary>
    public static readonly IReadOnlyList<UserSetting> Gameplay = [DefaultTargetingMode, WalkIntoRange, HoverDelaySeconds];

    /// <summary>The mouse button that walks, attacks and opens on the map (MapMouseButtons).</summary>
    public static readonly UserSetting<InputBinding> MoveWith = MapButton("MoveWith");

    /// <summary>The mouse button that uses what is armed on the map (MapMouseButtons).</summary>
    public static readonly UserSetting<InputBinding> ConfirmWith = MapButton("ConfirmWith");

    /// <summary>The Keybinds tab's.</summary>
    public static readonly IReadOnlyList<UserSetting> Keybinds = [MoveWith, ConfirmWith];

    /// <summary>Every setting, for UserSettingsStore.Open; the General tab's are PlayerStartupSettings.General.</summary>
    public static readonly IReadOnlyList<UserSetting> All = [.. PlayerStartupSettings.All, .. Gameplay, .. Keybinds];

    private static UserSetting<InputBinding> MapButton(string name) => UserSetting.Of(
        KeybindsGroup, name, InputBinding.Of(MouseButton.Left),
        static binding => MapMouseButtons.ButtonOf(binding) is null ? $"The map can't use {binding}, only the left or right mouse button." : null);
}
