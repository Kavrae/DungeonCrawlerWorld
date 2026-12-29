using Engine.Settings;
using Game.Bootstrap;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;
using UIEngine.UI.Content;

namespace Presentation.UI.Options;

/// <summary>The Settings window: one tab per group of the player's settings, opened beside the options menu.</summary>
public sealed class SettingsWindow(ElementServices services, UserSettingsStore settings, PlayerSaveLocation saveLocation) : Window(services)
{
    public GeneralSettingsContent General { get; private set; } = null!;

    public GameplaySettingsContent Gameplay { get; private set; } = null!;

    public VisualSettingsContent Visual { get; private set; } = null!;

    public KeybindsSettingsContent Keybinds { get; private set; } = null!;

    /// <summary>Builds the tabs. Called after CreateElement and before Initialize.</summary>
    /// <param name="ask">Opens a question in front of the window.</param>
    public void Configure(Action<ModalDialogRequest> ask)
    {
        General = new GeneralSettingsContent(settings, saveLocation, ask, ElementPoolService, FontService);
        Gameplay = new GameplaySettingsContent(settings, ElementPoolService, FontService);
        Visual = new VisualSettingsContent(settings, ElementPoolService, FontService);
        Keybinds = new KeybindsSettingsContent(settings, ElementPoolService, FontService);
        SetContent(new TabbedContent(
            [new TabbedContent.TabDefinition("General", General), new TabbedContent.TabDefinition("Gameplay", Gameplay), new TabbedContent.TabDefinition("Visual", Visual), new TabbedContent.TabDefinition("Keybinds", Keybinds)],
            ElementPoolService, FontService, WindowPalette.PanelBackgroundColor, showsTabSearch: false));
    }
}
