using Engine.Math;
using Game.Modules.Actions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Presentation.Input;
using Presentation.UI;
using UIEngine.Input;
using UIEngine.UI;

namespace Tests.Presentation;

/// <summary>Game actions on the middle and side mouse buttons, as real button states through a UiInputController over a real map.</summary>
[TestClass]
[DoNotParallelize]
public sealed class BoundMouseButtonTests
{
    private static readonly MouseState Released = new();

    private readonly InputActionMap _inputActions = TestInputActions.With((GameInputActions.Pause, "Mouse.Middle"), (GameInputActions.MoveRight, "Mouse.Side1"));
    private readonly TestMapWindows.MapWindowHarness _map;
    private readonly UiInputController _input;

    public BoundMouseButtonTests()
    {
        _map = TestMapWindows.Create(300, 300, 1, new Vector3Int(100, 100, 0), inputActions: _inputActions);
        var layers = new UiLayerStack();
        layers.Add(UiLayer.Base, _map.MapWindow);
        _input = new UiInputController(layers, new Vector2(1256, 776), _map.PointerState, [], [], _map.MapWindow.ContextMenuController.Dropdowns, inputActions: _inputActions)
        {
            StartTextInput = static () => { },
            StopTextInput = static () => { },
        };
    }

    private void Press(MouseButton button)
    {
        _input.Update(new KeyboardState(), TestMouse.Holding(button));
        _input.Update(new KeyboardState(), Released);
    }

    [TestMethod]
    public void AMapAction_RunsOncePerPress_OnlyWhileTheMapHasFocus()
    {
        Press(MouseButton.Middle);
        Assert.IsFalse(_map.MapWindow.IsPaused);

        _input.FocusElement(_map.MapWindow);

        Press(MouseButton.Middle);
        Assert.IsTrue(_map.MapWindow.IsPaused);
        Press(MouseButton.Side2);
        Assert.IsTrue(_map.MapWindow.IsPaused);
        Press(MouseButton.Middle);
        Assert.IsFalse(_map.MapWindow.IsPaused);
    }

    [TestMethod]
    public void AMovementButton_IsHeldAsAKeyIs()
    {
        var keys = new FrameKeys(_inputActions);
        var held = TestMouse.Holding(MouseButton.Side1);

        keys.Begin(new KeyboardState(), new KeyboardState(), held, Released);
        keys.Begin(new KeyboardState(), new KeyboardState(), held, held);

        Assert.AreEqual(MovementDirections.Right, MovementKeys.HeldIn(keys));
    }

    [TestMethod]
    public void ASlotOnAButton_ShowsItsShortName()
    {
        var inputActions = TestInputActions.With((GameInputActions.ForSlot(HotkeySlot.Base1)!, "Shift+Mouse.Side2"));

        Assert.AreEqual("⬆M5", inputActions.ShortNameOf(GameInputActions.ForSlot(HotkeySlot.Base1)!));
    }
}
