using UIEngine.Input;
using Engine.Settings;
using Game.Bootstrap;
using Game.Characters;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;
using UIEngine.UI.Content;

namespace Presentation.UI.Options;

/// <summary>The Settings window: one tab per group of the player's settings, opened beside the options menu.</summary>
/// <param name="settings">The application's: the General tab's, and the keybinds every character shares.</param>
/// <param name="characterSettings">The played character's, over settings: the Gameplay and Visual tabs', and the keybinds they override.</param>
/// <param name="mods">The played character's mods.</param>
/// <param name="sharedInputActions">The keys settings alone gives.</param>
/// <param name="inputActions">The keys the game uses, which characterSettings gives.</param>
public sealed class SettingsWindow(ElementServices services, UserSettingsStore settings, UserSettingsStore characterSettings, CharacterMods mods, PlayerSaveLocation saveLocation, InputActionMap sharedInputActions, InputActionMap inputActions, PointerState pointerState) : Window(services)
{
    public GeneralSettingsContent General { get; private set; } = null!;

    public GameplaySettingsContent Gameplay { get; private set; } = null!;

    public VisualSettingsContent Visual { get; private set; } = null!;

    public KeybindsSettingsContent Keybinds { get; private set; } = null!;

    public ModsSettingsContent Mods { get; private set; } = null!;

    /// <summary>Builds the tabs. Called after CreateElement and before Initialize.</summary>
    /// <param name="ask">Opens a question in front of the window.</param>
    /// <param name="layers">The layers the window opens on.</param>
    public void Configure(Action<ModalDialogRequest> ask, UiLayerStack layers)
    {
        General = new GeneralSettingsContent(settings, saveLocation, ask, ElementPoolService, FontService);
        Gameplay = new GameplaySettingsContent(characterSettings, inputActions, ElementPoolService, FontService);
        Visual = new VisualSettingsContent(characterSettings, ElementPoolService, FontService);
        Keybinds = new KeybindsSettingsContent(settings, characterSettings, sharedInputActions, inputActions, pointerState, ask, layers, ElementPoolService, FontService);
        Mods = new ModsSettingsContent(characterSettings, mods, ElementPoolService, FontService);
        SetContent(new TabbedContent(
            [new TabbedContent.TabDefinition("General", General), new TabbedContent.TabDefinition("Gameplay", Gameplay), new TabbedContent.TabDefinition("Visual", Visual), new TabbedContent.TabDefinition("Keybinds", Keybinds), new TabbedContent.TabDefinition("Mods", Mods)],
            ElementPoolService, FontService, WindowPalette.PanelBackgroundColor, showsTabSearch: false));
    }
}
