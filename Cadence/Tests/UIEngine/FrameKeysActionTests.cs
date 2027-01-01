using Engine.Settings;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.Input;
using UIEngine.UI;

namespace Cadence.Tests.UIEngine;

[TestClass]
[DoNotParallelize]
public sealed class FrameKeysActionTests
{
    private static readonly KeyboardState NoKeys = new();

    private static InputAction ActionOn(InputBinding binding, KeyModifiers toleratedModifiers = KeyModifiers.None, bool worksWhileTyping = false) =>
        new(UserSetting.Of("Test", "Action", binding), "Action", "Test") { ToleratedModifiers = toleratedModifiers, WorksWhileTyping = worksWhileTyping };

    [TestMethod]
    public void APress_IsTakenOnce()
    {
        var pause = ActionOn(InputBinding.Of(Keys.Space));
        var keys = TestKeyboardFrames.Of(new InputActionMap([pause]), new KeyboardState(Keys.Space));

        Assert.IsTrue(keys.CanTake(pause));
        Assert.IsTrue(keys.TryTake(pause));
        Assert.IsFalse(keys.TryTake(pause));
        Assert.IsFalse(keys.TryTake(Keys.Space));
        Assert.IsFalse(keys.IsHeld(pause));
    }

    [TestMethod]
    public void AnActionWithNoKey_IsNeverPressedOrHeld()
    {
        var unbound = ActionOn(InputBinding.None);
        var keys = TestKeyboardFrames.Of(new InputActionMap([unbound]), new KeyboardState(Keys.Space));

        Assert.IsFalse(keys.TryTake(unbound));
        Assert.IsFalse(keys.IsHeld(unbound));
    }

    [TestMethod]
    [DataRow(Keys.F12, KeyModifiers.None, true, true)]
    [DataRow(Keys.F12, KeyModifiers.None, false, false)]
    [DataRow(Keys.K, KeyModifiers.None, true, false)]
    [DataRow(Keys.K, KeyModifiers.Shift, true, false)]
    [DataRow(Keys.K, KeyModifiers.Control, true, true)]
    [DataRow(Keys.K, KeyModifiers.Control | KeyModifiers.Alt, true, false)]
    public void WhileTyping_OnlyAKeyThatTypesNothingWorks_ForAnActionThatMay(Keys key, KeyModifiers modifiers, bool worksWhileTyping, bool expected)
    {
        var action = ActionOn(InputBinding.Of(key, modifiers), worksWhileTyping: worksWhileTyping);
        List<Keys> pressed = [key];
        if ((modifiers & KeyModifiers.Control) != 0)
        {
            pressed.Add(Keys.LeftControl);
        }

        if ((modifiers & KeyModifiers.Shift) != 0)
        {
            pressed.Add(Keys.LeftShift);
        }

        if ((modifiers & KeyModifiers.Alt) != 0)
        {
            pressed.Add(Keys.LeftAlt);
        }

        var keys = TestKeyboardFrames.Of(new InputActionMap([action]), new KeyboardState([.. pressed]));
        for (var pressIndex = 0; pressIndex < keys.PressCount; pressIndex++)
        {
            keys.MarkUsed(pressIndex, KeyPressState.Typing);
        }

        Assert.AreEqual(expected, keys.TryTake(action));
    }

    [TestMethod]
    public void AHold_IsDecidedByTheModifiersItsKeyWasPressedWith()
    {
        var walk = ActionOn(InputBinding.Of(Keys.A));
        var inputActions = new InputActionMap([walk]);
        var plain = new KeyboardState(Keys.A);
        var withControl = new KeyboardState(Keys.A, Keys.LeftControl);
        var onlyControl = new KeyboardState(Keys.LeftControl);

        Assert.IsTrue(TestKeyboardFrames.Of(inputActions, plain, withControl).IsHeld(walk));
        Assert.IsFalse(TestKeyboardFrames.Of(inputActions, onlyControl, withControl).IsHeld(walk));
        Assert.IsFalse(TestKeyboardFrames.Of(inputActions, onlyControl, withControl, plain).IsHeld(walk));
        Assert.IsTrue(TestKeyboardFrames.Of(inputActions, onlyControl, withControl, NoKeys, plain).IsHeld(walk));
    }

    [TestMethod]
    [DataRow(MouseButton.Middle)]
    [DataRow(MouseButton.Side1)]
    [DataRow(MouseButton.Side2)]
    public void AMouseButton_IsPressedOnce_HeldUntilReleased_AndUsedAsAKeyIs(MouseButton button)
    {
        var action = ActionOn(InputBinding.Of(button));
        var keys = new FrameKeys(new InputActionMap([action]));
        var released = new MouseState();
        var held = TestMouse.Holding(button);

        keys.Begin(NoKeys, NoKeys, held, released);
        Assert.IsTrue(keys.CanTake(action));
        Assert.IsTrue(keys.IsHeld(action));

        keys.Begin(NoKeys, NoKeys, held, held);
        Assert.IsFalse(keys.CanTake(action));
        Assert.IsTrue(keys.IsHeld(action));

        keys.Begin(NoKeys, NoKeys, released, held);
        Assert.IsFalse(keys.IsHeld(action));

        keys.Begin(NoKeys, NoKeys, held, released);
        Assert.IsTrue(keys.TryTake(action));
        Assert.IsFalse(keys.TryTake(action));
        keys.Begin(NoKeys, NoKeys, held, held);
        Assert.IsFalse(keys.IsHeld(action), "Its press was used.");
    }

    [TestMethod]
    [DataRow(MouseButton.Left)]
    [DataRow(MouseButton.Right)]
    public void TheLeftAndRightButtons_ArePressedForNoAction(MouseButton button)
    {
        var action = ActionOn(InputBinding.Of(button));
        var keys = new FrameKeys(new InputActionMap([action]));

        keys.Begin(NoKeys, NoKeys, TestMouse.Holding(button), new MouseState());

        Assert.IsFalse(keys.CanTake(action));
        Assert.IsFalse(keys.IsHeld(action));
    }

    [TestMethod]
    public void AMouseButtonsBinding_WithMoreModifiers_WinsAsAKeysDoes()
    {
        var plain = ActionOn(InputBinding.Of(MouseButton.Side1), KeyModifiers.Shift);
        var withShift = ActionOn(InputBinding.Of(MouseButton.Side1, KeyModifiers.Shift));
        var keys = new FrameKeys(new InputActionMap([plain, withShift]));

        keys.Begin(new KeyboardState(Keys.LeftShift), NoKeys, TestMouse.Holding(MouseButton.Side1), new MouseState());

        Assert.IsFalse(keys.CanTake(plain));
        Assert.IsTrue(keys.CanTake(withShift));
    }

    [TestMethod]
    public void AMouseButton_WorksWhileTextIsTyped_AndTypesNothing()
    {
        var action = ActionOn(InputBinding.Of(MouseButton.Side1));
        var handler = new PressCounter(action);
        var ui = new ControlTestHarness();
        var textBox = ui.AddRoot<TextBox>(new Vector2(100, 100), new Vector2(200, 24));
        var controller = new UiInputController(ui.Layers, ControlTestHarness.ScreenSize, new PointerState(), [handler], [], ui.Dropdowns, inputActions: new InputActionMap([action])) { StartTextInput = static () => { }, StopTextInput = static () => { } };
        controller.FocusElement(textBox);
        controller.Update(NoKeys, new MouseState());
        Assert.IsTrue(controller.IsTakingTypedText);

        controller.Update(NoKeys, TestMouse.Holding(MouseButton.Side1));

        Assert.AreEqual(1, handler.Presses);
        Assert.IsTrue(textBox.IsFocused);
    }

    [TestMethod]
    public void AnInputHandler_CanAskForTheControllersActions()
    {
        var pause = ActionOn(InputBinding.Of(Keys.Space));
        var handler = new PressCounter(pause);
        var controller = new UiInputController(new UiLayerStack(), new Vector2(800, 600), new PointerState(), [handler], [], inputActions: new InputActionMap([pause]));

        controller.Update(new KeyboardState(Keys.Space), new MouseState());
        controller.Update(new KeyboardState(Keys.Space), new MouseState());

        Assert.AreEqual(1, handler.Presses);
    }

    private sealed class PressCounter(InputAction action) : IUiInputHandler
    {
        public int Presses { get; private set; }

        public void HandleKeys(FrameKeys keys)
        {
            if (keys.TryTake(action))
            {
                Presses++;
            }
        }
    }
}
