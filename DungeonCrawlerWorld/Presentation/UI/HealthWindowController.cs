using Game.World;
using Microsoft.Xna.Framework;
using Presentation.Settings;
using Presentation.UI.Chrome;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;

namespace Presentation.UI;

/// <summary>Owns the HealthWindow: opened and closed by the Health menu command (BuiltInMenuCommands), from whichever hotkey slot holds it.</summary>
public sealed class HealthWindowController(
    ElementPoolService elementPoolService,
    World world,
    ContextMenuController contextMenuController,
    PlacedWindows placedWindows)
{
    private WindowLifecycle<HealthWindow> _slot = null!;
    private UiLayerStack _layers = null!;

    /// <summary>The open Health window, if any.</summary>
    public HealthWindow? Window => _slot.Window;

    /// <summary>Opens the Health window, or closes it if it is open -- the Health menu command.</summary>
    public void ToggleHealthWindow() => _slot.Toggle();

    public void Initialize(UiLayerStack layers)
    {
        _layers = layers;
        _slot = new WindowLifecycle<HealthWindow>(CreateHealthWindow, () => false, layers, () => { });
    }

    private static Vector2 DefaultPositionOf(Vector2 size) => HealthWindowChrome.WindowPosition;

    private HealthWindow CreateHealthWindow()
    {
        var (position, size) = placedWindows.BoundsFor(UiLayoutSettings.HealthPlacement, HealthWindowChrome.WindowSize, DefaultPositionOf);
        var window = elementPoolService.CreateElement<HealthWindow>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions
            {
                RelativePosition = position,
                Size = size,
                DisplayMode = ElementDisplayMode.Fixed,
            },
            Chrome = new ElementChromeOptions
            {
                ShowTitle = true,
                TitleText = "Health",
                ShowBorder = true,
                CanUserClose = true,
                CanUserMinimize = false,
                CanUserMove = true,
                CanUserResize = true,
                CanUserFocus = true,
            },
            Content = new ElementContentOptions { ContentColor = WindowPalette.PanelBackgroundColor },
        });
        window.Configure(world.PlayerEntityId);
        placedWindows.Follow(window, UiLayoutSettings.HealthPlacement, HealthWindowChrome.WindowSize, DefaultPositionOf);
        DynamicHudContextMenus.WireWindowMenu(window, contextMenuController, _layers, placedWindows);
        return window;
    }
}
