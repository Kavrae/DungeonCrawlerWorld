using Engine.Settings;
using Game;
using Game.Bootstrap;
using Game.Modules.Actions;
using Presentation.Input;
using Presentation.UI;
using Presentation.UI.Chrome;
using UIEngine.Input;
using UIEngine.UI;

namespace Presentation.Settings;

/// <summary>The settings the player can change in the Settings window, one list per tab.</summary>
public static class PlayerSettings
{
    public const double MaximumHoverDelaySeconds = 3;
    public const double MinimumFloatingTextScale = 0.5;
    public const double MaximumFloatingTextScale = 2;
    public const double MinimumFloatingTextSeconds = 1;
    public const double MaximumFloatingTextSeconds = 4;

    private const string GameplayGroup = "Gameplay";
    private const string FloatingTextGroup = "FloatingText";
    internal const string KeybindsGroup = "Keybinds";

    /// <summary>The targeting mode a game starts in; T switches the mode without changing this.</summary>
    public static readonly UserSetting<TargetingMode> DefaultTargetingMode = UserSetting.OfEnum(GameplayGroup, "DefaultTargetingMode", TargetingMode.Ground);

    /// <summary>Whether using something out of range walks the player into range first.</summary>
    public static readonly UserSetting<bool> WalkIntoRange = UserSetting.Of(GameplayGroup, "WalkIntoRange", true);

    /// <summary>How long HoverActionDelay.Delayed waits.</summary>
    public static readonly UserSetting<double> HoverDelaySeconds = UserSetting.Of(
        GameplayGroup, "HoverDelaySeconds", (double)HoverDelays.DefaultDelayedSeconds,
        static seconds => seconds is >= 0 and <= MaximumHoverDelaySeconds ? null : $"The hover delay is from 0 to {MaximumHoverDelaySeconds} seconds.");

    /// <summary>The mode Item Details, Action Details and the Comparison window start a game in; their mode button switches it without changing this.</summary>
    public static readonly UserSetting<DetailsMode> DefaultItemMode = UserSetting.OfEnum(GameplayGroup, "DefaultItemMode", DetailsMode.Simple);

    /// <summary>The Gameplay tab's.</summary>
    public static readonly IReadOnlyList<UserSetting> Gameplay = [DefaultTargetingMode, WalkIntoRange, HoverDelaySeconds, DefaultItemMode];

    /// <summary>Whether any floating text shows over the map; off, no kind does.</summary>
    public static readonly UserSetting<bool> ShowFloatingText = UserSetting.Of(FloatingTextGroup, "Show", true);

    public static readonly UserSetting<bool> ShowDamageTakenText = UserSetting.Of(FloatingTextGroup, "DamageTaken", true);

    public static readonly UserSetting<bool> ShowHealingText = UserSetting.Of(FloatingTextGroup, "Healing", true);

    public static readonly UserSetting<bool> ShowRegenerationText = UserSetting.Of(FloatingTextGroup, "Regeneration", true);

    public static readonly UserSetting<bool> ShowStatusEffectText = UserSetting.Of(FloatingTextGroup, "StatusEffects", true);

    public static readonly UserSetting<bool> ShowDodgeAndImmuneText = UserSetting.Of(FloatingTextGroup, "DodgeAndImmune", true);

    /// <summary>How large floating text is, 1 being its usual size.</summary>
    public static readonly UserSetting<double> FloatingTextScale = UserSetting.Of(
        FloatingTextGroup, "Scale", 1d,
        static scale => scale is >= MinimumFloatingTextScale and <= MaximumFloatingTextScale ? null : $"The floating text size is from {MinimumFloatingTextScale} to {MaximumFloatingTextScale}.");

    /// <summary>How long a floating text lives, from appearing to fading out completely.</summary>
    public static readonly UserSetting<double> FloatingTextSeconds = UserSetting.Of(
        FloatingTextGroup, "Seconds", (double)FloatingTextChrome.LifetimeFrames / GameFrameRate.FramesPerSecond,
        static seconds => seconds is >= MinimumFloatingTextSeconds and <= MaximumFloatingTextSeconds ? null : $"The floating text duration is from {MinimumFloatingTextSeconds} to {MaximumFloatingTextSeconds} seconds.");

    /// <summary>The Visual tab's.</summary>
    public static readonly IReadOnlyList<UserSetting> Visual =
        [ShowFloatingText, ShowDamageTakenText, ShowHealingText, ShowRegenerationText, ShowStatusEffectText, ShowDodgeAndImmuneText, FloatingTextScale, FloatingTextSeconds];

    /// <summary>The mouse button that walks, attacks and opens on the map (MapMouseButtons).</summary>
    public static readonly UserSetting<InputBinding> MoveWith = MapButton("MoveWith");

    /// <summary>The mouse button that uses what is armed on the map (MapMouseButtons).</summary>
    public static readonly UserSetting<InputBinding> ConfirmWith = MapButton("ConfirmWith");

    /// <summary>The Keybinds tab's.</summary>
    public static readonly IReadOnlyList<UserSetting> Keybinds = [MoveWith, ConfirmWith, .. GameInputActions.Settings];

    /// <summary>The application's, the same for every character; the General tab's are PlayerStartupSettings.General.</summary>
    public static readonly IReadOnlyList<UserSetting> Application = [.. PlayerStartupSettings.All, .. Keybinds];

    /// <summary>Each character's own; a keybind only when they override the application's.</summary>
    public static readonly IReadOnlyList<UserSetting> Character = [.. Gameplay, .. Visual, .. Keybinds];

    private static UserSetting<InputBinding> MapButton(string name) => UserSetting.Of(
        KeybindsGroup, name, InputBinding.Of(MouseButton.Left),
        static binding => MapMouseButtons.ButtonOf(binding) is null ? $"The map can't use {binding}, only the left or right mouse button." : null);
}
