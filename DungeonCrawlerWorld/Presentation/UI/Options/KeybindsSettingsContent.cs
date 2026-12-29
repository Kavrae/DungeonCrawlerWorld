using Engine.Settings;
using Presentation.Settings;
using UIEngine.Fonts;
using UIEngine.Input;
using UIEngine.UI;

namespace Presentation.UI.Options;

/// <summary>The Settings window's Keybinds tab.</summary>
public sealed class KeybindsSettingsContent(UserSettingsStore settings, ElementPoolService elementPoolService, FontService fontService)
    : SettingsTabContent(settings, PlayerSettings.Keybinds, elementPoolService, fontService)
{
    public RadioGroup MoveWith { get; private set; } = null!;

    public RadioGroup ConfirmWith { get; private set; } = null!;

    protected override void AddRows()
    {
        MoveWith = AddButtonRow(PlayerSettings.MoveWith, "Move With", "Walks, attacks and opens things on the map. The other button opens the context menu.");
        ConfirmWith = AddButtonRow(PlayerSettings.ConfirmWith, "Confirm With", "Uses the action or item you have armed. The other button cancels it.");
    }

    private RadioGroup AddButtonRow(UserSetting<InputBinding> setting, string name, string explanation) => AddRadioRow(setting, name, explanation,
    [
        (InputBinding.Of(MouseButton.Left), new RadioOption("Left Button")),
        (InputBinding.Of(MouseButton.Right), new RadioOption("Right Button")),
    ]);
}
