using Presentation.Input;
using UIEngine.Input;
using Engine.Settings;
using Game.Modules.Actions;
using Presentation.Settings;
using UIEngine.Fonts;
using UIEngine.UI;

namespace Presentation.UI.Options;

/// <summary>The Settings window's Gameplay tab.</summary>
public sealed class GameplaySettingsContent(UserSettingsStore settings, InputActionMap inputActions, ElementPoolService elementPoolService, FontService fontService)
    : SettingsTabContent(settings, PlayerSettings.Gameplay, elementPoolService, fontService)
{
    private const double HoverDelayStepSeconds = 0.1;

    public RadioGroup TargetingMode { get; private set; } = null!;

    public RadioGroup WalkIntoRange { get; private set; } = null!;

    public Slider HoverDelay { get; private set; } = null!;

    public RadioGroup ItemMode { get; private set; } = null!;

    private string TargetingModeExplanation() =>
        inputActions.LongNameOf(GameInputActions.SwitchTargetingMode) is { Length: > 0 } key
            ? $"{key} still switches the mode until you close the game."
            : "The Switch targeting mode command still switches it until you close the game.";

    protected override void AddRows()
    {
        TargetingMode = AddRadioRow(PlayerSettings.DefaultTargetingMode, "Default Targeting Mode", TargetingModeExplanation(),
        [
            (Game.Modules.Actions.TargetingMode.Ground, new RadioOption("Ground", "Aim at the tile under the cursor.")),
            (Game.Modules.Actions.TargetingMode.Target, new RadioOption("Target", "Mark the creature under the cursor, and follow it.")),
        ]);
        WalkIntoRange = AddRadioRow(PlayerSettings.WalkIntoRange, "Walk Into Range", "Off: use or drop things from where you stand, as with Shift held.",
        [
            (true, new RadioOption("On", "Walk to where what you are using can reach, then use it.")),
            (false, new RadioOption("Off", "Never walk to use or drop something.")),
        ]);
        HoverDelay = AddSliderRow(PlayerSettings.HoverDelaySeconds, "Hover Delay", "The wait before item, action and hotbar details open.",
            0, PlayerSettings.MaximumHoverDelaySeconds, HoverDelayStepSeconds, static seconds => $"{seconds:F1} s");
        ItemMode = AddRadioRow(PlayerSettings.DefaultItemMode, "Default Item Mode", "How much item and action details show. Their own button still switches it until you close the game.",
        [
            (DetailsMode.Simple, new RadioOption("Simple", "What it does.")),
            (DetailsMode.Advanced, new RadioOption("Advanced", "Also how it works, and what changes its values.")),
        ]);
    }
}
