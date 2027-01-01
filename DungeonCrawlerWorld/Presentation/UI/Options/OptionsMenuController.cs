using Microsoft.Xna.Framework;
using Presentation.UI.Chrome;
using Presentation.UI.Menus;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;

namespace Presentation.UI.Options;

/// <summary>Owns the options menu: opened by Escape when it had nothing else to do (OptionsMenuInputHandler), with one window at a time beside it.</summary>
/// <remarks>
/// While the menu is open, whatever runs a menu command that opens a window -- an entry, its hotkey, the sidebar -- puts that
/// window at the menu's right and closes the one before it, since all of them run it through MenuCommandCatalog.TryRun. The
/// Settings window, which only its own entry opens, takes the same place. The menu moves left when the window needs the room, and stays there until it closes.
/// A window the player made too wide to fit is narrowed while it is there, which isn't saved. Closing the menu closes that window.
/// </remarks>
public sealed class OptionsMenuController
{
    private readonly ElementPoolService _elementPoolService;
    private readonly UiLayerStack _layers;
    private readonly Vector2 _screenSize;
    private readonly Action _exitGame;
    private readonly WindowLifecycle<OptionsMenuWindow> _menu;
    private readonly WindowLifecycle<SettingsWindow> _settings;
    private Window? _windowBeside;

    /// <param name="exitGame">Closes the game.</param>
    public OptionsMenuController(ElementPoolService elementPoolService, UiLayerStack layers, Vector2 screenSize, MenuCommandCatalog menuCommands, PlacedWindows placedWindows, Action exitGame)
    {
        _elementPoolService = elementPoolService;
        _layers = layers;
        _screenSize = screenSize;
        _exitGame = exitGame;
        _menu = new WindowLifecycle<OptionsMenuWindow>(CreateMenu, static () => false, layers, () => _windowBeside?.Close());
        _settings = new WindowLifecycle<SettingsWindow>(CreateSettings, static () => false, layers, static () => { });
        menuCommands.CommandRan += PlaceWindowOf;
        placedWindows.WasReset += PlaceAgain;
    }

    /// <summary>Gives an element keyboard focus; wired by ShellBootstrapper once the input controller exists.</summary>
    public Action<Element>? FocusElement { get; set; }

    /// <summary>The open menu, if any.</summary>
    public OptionsMenuWindow? Menu => _menu.Window;

    /// <summary>The window open beside the menu, if any.</summary>
    public Window? WindowBeside => _windowBeside;

    /// <summary>Opens the menu in the middle of the screen; nothing while it is open.</summary>
    public void OpenMenu()
    {
        if (_menu.Window is not null)
        {
            return;
        }

        _menu.Open();
        if (_menu.Window is { } menu)
        {
            menu.SetRelativePosition(OptionsMenuLayout.Centre(_screenSize, menu.CurrentSize));
            Focus(menu.Entries.First(static entry => entry.Enabled));
        }
    }

    /// <summary>Closes the window beside the menu when the menu was clicked since it opened, and so is in front of it. Returns whether it did.</summary>
    /// <remarks>Escape closes the frontmost window, which would otherwise be the menu, and the window with it.</remarks>
    public bool TryCloseWindowBehindMenu()
    {
        if (_windowBeside is not { } window || _menu.Window is not { } menu || !ReferenceEquals(_layers.TopmostMenuWindow, menu))
        {
            return false;
        }

        window.Close();
        return true;
    }

    private void PlaceWindowOf(MenuCommand command)
    {
        if (_menu.Window is { } menu && command.OpenWindow is { } openWindow)
        {
            PlaceBeside(menu, openWindow(), menu.EntryOf(command.Id));
        }
    }

    private void ToggleSettings()
    {
        _settings.Toggle();
        if (_menu.Window is { } menu)
        {
            PlaceBeside(menu, _settings.Window, menu.SettingsEntry);
        }
    }

    /// <summary>Puts the window entry opened at the menu's right, in place of the one there, and focuses entry; a null window, just closed by entry, only focuses it.</summary>
    private void PlaceBeside(OptionsMenuWindow menu, Window? openedWindow, Button? entry)
    {
        if (openedWindow is { } window && !ReferenceEquals(window, _windowBeside))
        {
            var previous = _windowBeside;
            _windowBeside = window;
            previous?.Close();
            window.Closed += HandleWindowClosed;

            FitBeside(menu, window);
            menu.OpenEntry = entry;
        }

        if (entry is not null)
        {
            Focus(entry);
        }
    }

    private void PlaceAgain(Window window)
    {
        if (_menu.Window is { } menu && ReferenceEquals(window, _windowBeside))
        {
            FitBeside(menu, window);
        }
    }

    private void FitBeside(OptionsMenuWindow menu, Window window)
    {
        var widest = OptionsMenuLayout.WidestBeside(_screenSize, menu.CurrentSize);
        if (window.CanUserResize && window.CurrentSize.X > widest)
        {
            window.SetSize(new Vector2(widest, window.CurrentSize.Y));
        }

        var plan = OptionsMenuLayout.Plan(_screenSize, menu.RelativePosition, menu.CurrentSize, window.CurrentSize);
        menu.SetRelativePosition(plan.MenuPosition);
        window.SetRelativePosition(plan.WindowPosition);
    }

    private void HandleWindowClosed(Element closedWindow)
    {
        if (!ReferenceEquals(closedWindow, _windowBeside))
        {
            return;
        }

        _windowBeside = null;
        if (_menu.Window is { OpenEntry: { } entry } menu)
        {
            menu.OpenEntry = null;
            Focus(entry);
        }
    }

    private void Focus(Element element) => FocusElement?.Invoke(element);

    private OptionsMenuWindow CreateMenu()
    {
        var menu = _elementPoolService.CreateElement<OptionsMenuWindow>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical, ChildGap = OptionsMenuChrome.RowGap },
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, DisplayMode = ElementDisplayMode.WrapContent },
            Chrome = new ElementChromeOptions
            {
                ShowTitle = true,
                TitleText = "Options",
                ShowBorder = true,
                CanUserClose = true,
                CanUserMinimize = false,
                CanUserMove = false,
                CanUserResize = false,
                CanUserFocus = true,
            },
            Content = new ElementContentOptions { ContentColor = WindowPalette.PanelBackgroundColor },
        });
        menu.ContentPadding = new Vector2(OptionsMenuChrome.Padding);
        menu.Configure(_exitGame, ToggleSettings, Focus);
        return menu;
    }

    private SettingsWindow CreateSettings()
    {
        var window = _elementPoolService.CreateElement<SettingsWindow>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = SettingsChrome.WindowSize, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions
            {
                ShowTitle = true,
                TitleText = "Settings",
                ShowBorder = true,
                CanUserClose = true,
                CanUserMinimize = false,
                CanUserMove = true,
                CanUserResize = false,
                CanUserFocus = true,
            },
            Content = new ElementContentOptions { ContentColor = WindowPalette.PanelBackgroundColor },
        });
        window.Configure(Ask, _layers);
        return window;
    }

    private void Ask(ModalDialogRequest request) =>
        Focus(ModalDialog.Show(_elementPoolService, _layers, new Rectangle(0, 0, (int)_screenSize.X, (int)_screenSize.Y), request));
}
