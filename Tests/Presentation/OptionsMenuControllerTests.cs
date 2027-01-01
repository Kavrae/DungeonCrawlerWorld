using Engine.ECS.Components;
using Engine.Math;
using Engine.Settings;
using Game.Bootstrap;
using Game.Modules.Actions;
using Game.Modules.Actions.Components;
using Game.Views;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Presentation.Input;
using Presentation.Settings;
using Presentation.UI.Chrome;
using Presentation.UI.Menus;
using Presentation.UI.Options;
using UIEngine.Input;
using UIEngine.UI;

namespace Tests.Presentation;

/// <summary>The options menu through a real UiInputController: Escape opening and closing it, its entries, and the one window beside it, opened by click, key or hotkey.</summary>
[TestClass]
[DoNotParallelize]
public sealed class OptionsMenuControllerTests
{
    private const int PlayerEntityId = 1;
    private const int LongHoldFrames = 40;

    private static readonly Vector2 ScreenSize = ControlTestHarness.ScreenSize;
    private static readonly Guid WideCommandId = new("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid NarrowCommandId = new("aaaaaaaa-0000-0000-0000-000000000002");
    private static readonly Guid SwitchCommandId = new("aaaaaaaa-0000-0000-0000-000000000003");
    private static readonly Guid DisabledCommandId = new("aaaaaaaa-0000-0000-0000-000000000004");
    private static readonly Guid PlacedCommandId = new("aaaaaaaa-0000-0000-0000-000000000005");
    private static readonly Vector2 PlacedDefaultSize = new(600, 300);

    private readonly ControlTestHarness _ui = new();
    private readonly MenuCommandCatalog _commands = new();
    private readonly ComponentManager _components = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 10));
    private readonly WindowLifecycle<Window> _wide;
    private readonly WindowLifecycle<Window> _narrow;
    private readonly WindowLifecycle<Window> _placed;
    private readonly PlacedWindows _placedWindows = new(TestPlayerSettings.NewUiLayout(), ScreenSize);
    private readonly ContextMenuController _contextMenus;
    private readonly OptionsMenuController _options;
    private readonly UiInputController _input;
    private int _exits;
    private int _switches;
    private bool _canRunDisabled;

    public OptionsMenuControllerTests()
    {
        _wide = LifecycleOf(new Vector2(1200, 455));
        _narrow = LifecycleOf(new Vector2(300, 200));
        _contextMenus = new ContextMenuController(_ui.Dropdowns);
        _placed = new WindowLifecycle<Window>(CreatePlacedWindow, static () => false, _ui.Layers, static () => { });
        Register(WideCommandId, "Wide", _wide.Toggle, static () => true, () => _wide.Window);
        Register(NarrowCommandId, "Narrow", _narrow.Toggle, static () => true, () => _narrow.Window);
        Register(SwitchCommandId, "Switch targeting mode", () => _switches++, static () => true, openWindow: null);
        Register(DisabledCommandId, "Disabled", static () => Assert.Fail("A command that can't run ran."), () => _canRunDisabled, openWindow: null);

        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(20, 20, 1)), playerEntityId: PlayerEntityId);
        var services = TestElementServices.For(_ui.Pool, TestFonts.Shared);
        var settings = UserSettingsStore.Open(Path.Combine(Path.GetTempPath(), $"OptionsMenuControllerTests-{Guid.NewGuid():N}.json"), TestPlayerSettings.All, static problem => Assert.Fail(problem));
        var folders = new PlayerFolders(Path.Combine(Path.GetTempPath(), $"OptionsMenuControllerTests-{Guid.NewGuid():N}"));
        SettingsWindowTests.RegisterControls(_ui.Pool, settings, new PlayerSaveLocation(settings, folders, folders), _ui.Pointer);
        _ui.Pool.RegisterFactory(() => new OptionsMenuWindow(services, _commands, new HotkeyBindingView(_components), TestFrameKeys.DefaultGameActions, world));

        _options = new OptionsMenuController(_ui.Pool, _ui.Layers, ScreenSize, _commands, _placedWindows, () => _exits++);
        IUiInputHandler[] handlers =
        [
            new OptionsMenuInputHandler(_options),
            new KeyPressInputHandler(Keys.I, () => _commands.TryRun(WideCommandId)),
            new KeyPressInputHandler(Keys.U, () => _commands.TryRun(NarrowCommandId)),
            new KeyPressInputHandler(Keys.P, () => _commands.TryRun(PlacedCommandId)),
        ];
        _input = new UiInputController(_ui.Layers, ScreenSize, _ui.Pointer, handlers, [], _ui.Dropdowns) { StartTextInput = static () => { }, StopTextInput = static () => { } };
        _options.FocusElement = _input.FocusElement;
    }

    private WindowLifecycle<Window> LifecycleOf(Vector2 size) => new(
        () => _ui.Pool.CreateElement<Window>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(100, 150), Size = size, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowTitle = true, ShowBorder = true, CanUserClose = true },
        }),
        static () => false, _ui.Layers, static () => { });

    private void RegisterPlacedWindow() => Register(PlacedCommandId, "Placed", _placed.Toggle, static () => true, () => _placed.Window);

    private Window CreatePlacedWindow()
    {
        var setting = UiLayoutSettings.HealthPlacement;
        var (position, size) = _placedWindows.BoundsFor(setting, PlacedDefaultSize, static _ => new Vector2(100, 150));
        var window = _ui.Pool.CreateElement<Window>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = position, Size = size, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowTitle = true, ShowBorder = true, CanUserClose = true, CanUserMove = true, CanUserResize = true },
        });
        _placedWindows.Follow(window, setting, PlacedDefaultSize, static _ => new Vector2(100, 150));
        DynamicHudContextMenus.WireWindowMenu(window, _contextMenus, _ui.Layers, _placedWindows);
        return window;
    }

    private void Register(Guid id, string name, Action run, Func<bool> canRun, Func<Window?>? openWindow) =>
        _commands.Register(new MenuCommand(id, name, name, SpriteId: null, "?", Color.Black, "Open", run, canRun) { OpenWindow = openWindow });

    private void Frame(MouseState mouse, params Keys[] keys)
    {
        _input.Update(new KeyboardState(keys), mouse);
        foreach (var layer in UiLayerStack.LayersAscending())
        {
            foreach (var element in _ui.Layers[layer].ToArray())
            {
                element.Update(new GameTime());
            }
        }
    }

    private void Press(Keys key, int frames = 1)
    {
        for (var frame = 0; frame < frames; frame++)
        {
            Frame(new MouseState(), key);
        }

        Frame(new MouseState());
    }

    private void Click(Point position)
    {
        Frame(MouseAt(position, ButtonState.Released));
        Frame(MouseAt(position, ButtonState.Pressed));
        Frame(MouseAt(position, ButtonState.Released));
    }

    private void Click(Element element) => Click(element.Rectangle.Center);

    private static MouseState MouseAt(Point position, ButtonState left) =>
        new(position.X, position.Y, 0, left, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);

    private OptionsMenuWindow OpenMenu()
    {
        Press(Keys.Escape);
        Assert.IsNotNull(_options.Menu);
        return _options.Menu;
    }

    private void AssertBesideMenu(Window? window)
    {
        Assert.IsNotNull(window);
        Assert.AreSame(window, _options.WindowBeside);
        Assert.AreEqual(_options.Menu!.Rectangle.Right + OptionsMenuChrome.WindowGap, window.Rectangle.Left);
        Assert.IsTrue(ControlTestHarness.ScreenBounds.Contains(window.Rectangle));
        Assert.IsTrue(ControlTestHarness.ScreenBounds.Contains(_options.Menu.Rectangle));
    }

    [TestMethod]
    public void Escape_OpensTheMenuCentredAndPausing_AndClosesItAgain()
    {
        var menu = OpenMenu();

        Assert.IsTrue(_ui.Layers.IsMenuModeActive);
        Assert.AreEqual(ScreenSize.X / 2f, menu.RelativePosition.X + menu.CurrentSize.X / 2f, 1f);
        Assert.AreEqual(ScreenSize.Y / 2f, menu.RelativePosition.Y + menu.CurrentSize.Y / 2f, 1f);

        Press(Keys.Escape);
        Assert.IsNull(_options.Menu);
        Assert.IsFalse(_ui.Layers.IsMenuModeActive);
    }

    [TestMethod]
    public void HoldingTheEscapeThatOpensTheMenu_KeepsItOpen()
    {
        Press(Keys.Escape, LongHoldFrames);

        Assert.IsNotNull(_options.Menu);
    }

    [TestMethod]
    public void Escape_WithAWindowOpen_ClosesOnlyIt()
    {
        Press(Keys.I);
        Assert.IsNotNull(_wide.Window);

        Press(Keys.Escape);

        Assert.IsNull(_wide.Window);
        Assert.IsNull(_options.Menu);
    }

    [TestMethod]
    public void TheMenuListsEveryCommandInOrder_BetweenSettingsAndExit_WithoutScrolling()
    {
        var menu = OpenMenu();

        Button[] expected = [menu.SettingsEntry, .. _commands.Commands.Select(command => menu.EntryOf(command.Id)!), menu.ExitEntry];
        CollectionAssert.AreEqual(expected, menu.Entries.ToArray());
        for (var index = 1; index < expected.Length; index++)
        {
            Assert.IsGreaterThan(expected[index - 1].Rectangle.Bottom, expected[index].Rectangle.Top);
        }

        foreach (var entry in expected)
        {
            Assert.IsTrue(menu.ContentRectangle.Contains(entry.Rectangle), entry.Rectangle.ToString());
            Assert.IsFalse(entry.ChildElements.OfType<Label>().Any(static label => label.IsCut));
        }
    }

    [TestMethod]
    public void ClickingAnEntry_OpensItsWindowBesideTheMenu_AndClickingItAgainClosesIt()
    {
        var menu = OpenMenu();
        var entry = menu.EntryOf(NarrowCommandId)!;
        var centred = menu.RelativePosition;

        Click(entry);
        AssertBesideMenu(_narrow.Window);
        Assert.AreEqual(centred, menu.RelativePosition);
        Assert.IsTrue(entry.IsSelected);

        Click(entry);
        Assert.IsNull(_narrow.Window);
        Assert.IsNull(_options.WindowBeside);
        Assert.IsFalse(entry.IsSelected);
        Assert.IsNotNull(_options.Menu);
    }

    [TestMethod]
    public void AHotkeyWithTheMenuOpen_ReplacesTheWindowBesideIt_AndTheMenuStaysWhereItMoved()
    {
        var menu = OpenMenu();
        var centred = menu.RelativePosition;

        Press(Keys.I);
        AssertBesideMenu(_wide.Window);
        var moved = menu.RelativePosition;
        Assert.IsLessThan(centred.X, moved.X);

        Press(Keys.U);
        Assert.IsNull(_wide.Window);
        AssertBesideMenu(_narrow.Window);
        Assert.AreEqual(moved, menu.RelativePosition);
        Assert.AreSame(menu.EntryOf(NarrowCommandId), menu.OpenEntry);
    }

    [TestMethod]
    public void AWindowLeftTooWideToFit_IsNarrowedBesideTheMenu_AndOpensAsWideAsItWasLeftOtherwise()
    {
        RegisterPlacedWindow();
        Press(Keys.P);
        TestWindowPlaces.LeaveAt(_placed.Window!, Vector2.Zero, ScreenSize);
        Press(Keys.P);

        OpenMenu();
        Press(Keys.P);
        AssertBesideMenu(_placed.Window);
        _options.Menu!.Close();

        Press(Keys.P);
        Assert.AreEqual(ScreenSize, _placed.Window!.CurrentSize);
    }

    [TestMethod]
    public void ResettingTheWindowBesideTheMenu_KeepsItThere_AtItsDefaultSize()
    {
        RegisterPlacedWindow();
        Press(Keys.P);
        TestWindowPlaces.LeaveAt(_placed.Window!, new Vector2(40, 50), new Vector2(200, 200));
        Press(Keys.P);
        OpenMenu();
        Press(Keys.P);

        TestWindowPlaces.ResetPlacement(_placed.Window!, _contextMenus);

        AssertBesideMenu(_placed.Window);
        Assert.AreEqual(PlacedDefaultSize, _placed.Window!.CurrentSize);
        Assert.IsFalse(_placedWindows.CanReset(_placed.Window));
    }

    [TestMethod]
    public void Settings_OpensBesideTheMenu_InPlaceOfAnotherWindow_AndClosesFromItsEntry()
    {
        var menu = OpenMenu();
        Press(Keys.U);

        Click(menu.SettingsEntry);

        Assert.IsNull(_narrow.Window);
        Assert.IsInstanceOfType<SettingsWindow>(_options.WindowBeside);
        AssertBesideMenu(_options.WindowBeside);
        Assert.IsTrue(menu.SettingsEntry.IsSelected);
        Assert.IsFalse(menu.EntryOf(NarrowCommandId)!.IsSelected);

        Click(menu.SettingsEntry);
        Assert.IsNull(_options.WindowBeside);
        Assert.IsFalse(menu.SettingsEntry.IsSelected);
        Assert.IsTrue(menu.SettingsEntry.IsFocused);
    }

    [TestMethod]
    public void AHotkeyReplacesTheSettingsWindow_WhichOpensAgainAfterwards()
    {
        var menu = OpenMenu();
        Click(menu.SettingsEntry);

        Press(Keys.U);
        AssertBesideMenu(_narrow.Window);
        Assert.AreSame(menu.EntryOf(NarrowCommandId), menu.OpenEntry);

        Click(menu.SettingsEntry);
        Assert.IsNull(_narrow.Window);
        Assert.IsInstanceOfType<SettingsWindow>(_options.WindowBeside);

        _options.Menu!.Close();
        Assert.IsNull(_options.WindowBeside);
        Assert.IsFalse(_ui.Layers.IsMenuModeActive);
    }

    [TestMethod]
    public void ACommandWithNoWindow_RunsAndLeavesTheWindowBesideTheMenu()
    {
        var menu = OpenMenu();
        Click(menu.EntryOf(NarrowCommandId)!);

        Click(menu.EntryOf(SwitchCommandId)!);

        Assert.AreEqual(1, _switches);
        AssertBesideMenu(_narrow.Window);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Escape_ClosesTheWindowBesideTheMenu_ThenTheMenu(bool clicksTheMenuFirst)
    {
        var menu = OpenMenu();
        Click(menu.EntryOf(NarrowCommandId)!);
        if (clicksTheMenuFirst)
        {
            Click(menu.EntryOf(DisabledCommandId)!);
        }

        Press(Keys.Escape);
        Assert.IsNull(_narrow.Window);
        Assert.IsNotNull(_options.Menu);

        Press(Keys.Escape);
        Assert.IsNull(_options.Menu);
    }

    [TestMethod]
    public void ClosingTheMenu_ClosesTheWindowBesideIt()
    {
        OpenMenu();
        Press(Keys.I);

        _options.Menu!.Close();

        Assert.IsNull(_wide.Window);
        Assert.IsNull(_options.WindowBeside);
        Assert.IsFalse(_ui.Layers.IsMenuModeActive);
    }

    [TestMethod]
    public void AfterTheMenuCloses_AWindowOpensWhereItAlwaysDid_AndTheMenuReopensCentred()
    {
        var centred = OpenMenu().RelativePosition;
        Press(Keys.I);
        _options.Menu!.Close();

        Press(Keys.I);
        Assert.AreEqual(new Vector2(100, 150), _wide.Window!.RelativePosition);
        Assert.IsNull(_options.WindowBeside);
        Press(Keys.I);

        Assert.AreEqual(centred, OpenMenu().RelativePosition);
    }

    [TestMethod]
    public void UpDownAndEnter_MoveBetweenTheEntriesThatCanBeChosen_AndChooseOne()
    {
        var menu = OpenMenu();
        Assert.IsTrue(menu.SettingsEntry.IsFocused);

        Press(Keys.Down);
        Press(Keys.Down);
        Press(Keys.Enter);
        AssertBesideMenu(_narrow.Window);
        Assert.IsTrue(menu.EntryOf(NarrowCommandId)!.IsFocused);

        Press(Keys.Down);
        Press(Keys.Down);
        Assert.IsTrue(menu.ExitEntry.IsFocused, "The command that can't run is passed over.");
        Press(Keys.Up);
        Assert.IsTrue(menu.EntryOf(SwitchCommandId)!.IsFocused);
    }

    [TestMethod]
    public void ClosingTheWindowBesideTheMenu_GivesFocusBackToItsEntry()
    {
        var menu = OpenMenu();
        Press(Keys.U);
        Click(new Point(_narrow.Window!.Rectangle.Center.X, _narrow.Window.Rectangle.Bottom - 20));
        Assert.IsFalse(menu.EntryOf(NarrowCommandId)!.IsFocused);

        Press(Keys.Escape);

        Assert.IsTrue(menu.EntryOf(NarrowCommandId)!.IsFocused);
    }

    [TestMethod]
    public void AnEntryIsGreyWhileItsCommandCannotRun()
    {
        var menu = OpenMenu();
        Assert.IsFalse(menu.EntryOf(DisabledCommandId)!.Enabled);
        Click(menu.EntryOf(DisabledCommandId)!);

        _canRunDisabled = true;
        Frame(new MouseState());

        Assert.IsTrue(menu.EntryOf(DisabledCommandId)!.Enabled);
    }

    [TestMethod]
    public void AnEntryShowsTheKeyItsCommandIsBoundTo_AsItChanges()
    {
        var menu = OpenMenu();
        Assert.AreEqual(string.Empty, menu.KeyTextOf(NarrowCommandId));

        _components.Merge(PlayerEntityId, new MenuCommandHotkeyBindingComponent(HotkeySlot.Menu2, NarrowCommandId));
        Frame(new MouseState());

        Assert.AreEqual(HotkeySlotLayout.GetKeyLabel(HotkeySlot.Menu2, TestFrameKeys.DefaultGameActions), menu.KeyTextOf(NarrowCommandId));
    }

    [TestMethod]
    public void ExitGame_ClosesTheGame()
    {
        Click(OpenMenu().ExitEntry);

        Assert.AreEqual(1, _exits);
    }
}
