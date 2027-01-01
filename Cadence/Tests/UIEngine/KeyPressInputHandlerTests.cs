using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.Input;
using UIEngine.UI;

namespace Cadence.Tests.UIEngine;

[TestClass]
[DoNotParallelize]
public sealed class KeyPressInputHandlerTests
{
    private static readonly KeyboardState NoKeys = new();
    private static readonly MouseState NoMouse = new();

    [TestMethod]
    public void NoModifiersGiven_FiresWhateverIsHeld()
    {
        var presses = 0;
        var handler = new KeyPressInputHandler(Keys.F5, () => presses++);

        handler.HandleKeys(TestKeyboardFrames.Pressed(Keys.F5));
        handler.HandleKeys(TestKeyboardFrames.Pressed(Keys.F5, Keys.LeftControl));

        Assert.AreEqual(2, presses);
    }

    [TestMethod]
    public void ModifiersGiven_FiresOnlyForExactlyThose()
    {
        var plainPresses = 0;
        var controlPresses = 0;
        var plain = new KeyPressInputHandler(Keys.F5, () => plainPresses++, modifiers: KeyModifiers.None);
        var control = new KeyPressInputHandler(Keys.F5, () => controlPresses++, modifiers: KeyModifiers.Control);

        foreach (var pressed in new[] { new KeyboardState(Keys.F5), new KeyboardState(Keys.F5, Keys.RightControl), new KeyboardState(Keys.F5, Keys.LeftControl, Keys.LeftShift) })
        {
            plain.HandleKeys(TestKeyboardFrames.Of(pressed, NoKeys));
            control.HandleKeys(TestKeyboardFrames.Of(pressed, NoKeys));
        }

        Assert.AreEqual(1, plainPresses);
        Assert.AreEqual(1, controlPresses);
    }

    [TestMethod]
    [DataRow(false, false, 1)]
    [DataRow(false, true, 1)]
    [DataRow(true, false, 0)]
    [DataRow(true, true, 1)]
    public void ATypedKey_FiresOnlyAHotkeyThatWorksWhileTyping(bool isTyped, bool firesWhileTyping, int expectedPresses)
    {
        var presses = 0;
        var handler = new KeyPressInputHandler(Keys.F5, () => presses++, firesWhileTyping);

        handler.HandleKeys(isTyped ? TestKeyboardFrames.Typed(Keys.F5) : TestKeyboardFrames.Pressed(Keys.F5));

        Assert.AreEqual(expectedPresses, presses);
    }

    [TestMethod]
    public void TwoHandlersOnOneKey_OnlyTheFirstFires_UnlessItsModifiersArentHeld()
    {
        var firstPresses = 0;
        var secondPresses = 0;
        var first = new KeyPressInputHandler(Keys.F5, () => firstPresses++, modifiers: KeyModifiers.Control);
        var second = new KeyPressInputHandler(Keys.F5, () => secondPresses++);

        foreach (var keys in new[] { TestKeyboardFrames.Pressed(Keys.LeftControl, Keys.F5), TestKeyboardFrames.Pressed(Keys.F5) })
        {
            first.HandleKeys(keys);
            second.HandleKeys(keys);
        }

        Assert.AreEqual(1, firstPresses);
        Assert.AreEqual(1, secondPresses);
    }

    [TestMethod]
    public void UiInputController_AHandlerAddedAndRemovedAtRuntime_HearsKeysOnlyInBetween()
    {
        var presses = 0;
        var handler = new KeyPressInputHandler(Keys.F5, () => presses++);
        var controller = new UiInputController(new UiLayerStack(), new Vector2(800, 600), new PointerState(), [], []);

        controller.Update(new KeyboardState(Keys.F5), NoMouse);
        controller.Update(NoKeys, NoMouse);
        controller.AddInputHandler(handler);
        controller.Update(new KeyboardState(Keys.F5), NoMouse);
        controller.Update(NoKeys, NoMouse);
        Assert.IsTrue(controller.RemoveInputHandler(handler));
        controller.Update(new KeyboardState(Keys.F5), NoMouse);

        Assert.AreEqual(1, presses);
        Assert.IsFalse(controller.RemoveInputHandler(handler));
    }
}
