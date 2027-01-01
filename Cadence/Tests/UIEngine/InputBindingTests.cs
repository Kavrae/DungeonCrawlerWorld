using Microsoft.Xna.Framework.Input;
using UIEngine.Input;

namespace Cadence.Tests.UIEngine;

[TestClass]
public sealed class InputBindingTests
{
    [TestMethod]
    public void ItsText_NamesTheDevice_AndReadsBack()
    {
        (InputBinding Binding, string Text)[] cases =
        [
            (InputBinding.Of(MouseButton.Left), "Mouse.Left"),
            (InputBinding.Of(Keys.Left), "Key.Left"),
            (InputBinding.Of(Keys.D1), "Key.D1"),
            (InputBinding.Of(Keys.Q, KeyModifiers.Shift | KeyModifiers.Control), "Control+Shift+Key.Q"),
            (InputBinding.Of(MouseButton.Side1, KeyModifiers.Alt), "Alt+Mouse.Side1"),
            (InputBinding.None, "None"),
        ];

        foreach (var (binding, text) in cases)
        {
            Assert.AreEqual(text, binding.ToString());
            Assert.AreEqual(binding, InputBinding.Parse(text, null));
        }
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("Left")]
    [DataRow("Key.")]
    [DataRow("Key.None")]
    [DataRow("Key.65")]
    [DataRow("Key.A,B")]
    [DataRow("Mouse.Q")]
    [DataRow("Shift+")]
    [DataRow("Shift+Shift+Key.Q")]
    [DataRow("None+Key.Q")]
    [DataRow("Shift+None")]
    [DataRow("Key.Q+Shift")]
    public void TextThatNamesNoSingleInput_IsNotRead(string text) => Assert.IsFalse(InputBinding.TryParse(text, null, out _));
}
