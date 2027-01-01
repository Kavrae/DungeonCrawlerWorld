using Microsoft.Xna.Framework.Input;
using UIEngine.Input;

namespace Cadence.Tests.UIEngine;

[TestClass]
public sealed class InputBindingTextTests
{
    [TestMethod]
    public void ABinding_HasALongAndAShortName()
    {
        (InputBinding Binding, string LongName, string ShortName)[] cases =
        [
            (InputBinding.None, "", ""),
            (InputBinding.Of(Keys.Q), "Q", "Q"),
            (InputBinding.Of(Keys.D1, KeyModifiers.Shift), "Shift+1", "⬆1"),
            (InputBinding.Of(Keys.S, KeyModifiers.Control | KeyModifiers.Shift), "Ctrl+Shift+S", "^⬆S"),
            (InputBinding.Of(Keys.Delete), "Del", "Del"),
            (InputBinding.Of(Keys.PageUp), "Page Up", "PgUp"),
            (InputBinding.Of(Keys.NumPad7), "Num 7", "N7"),
            (InputBinding.Of(Keys.OemTilde), "`", "`"),
            (InputBinding.Of(MouseButton.Side1), "Side Button 1", "M4"),
        ];

        foreach (var (binding, longName, shortName) in cases)
        {
            Assert.AreEqual(longName, InputBindingText.LongNameOf(binding));
            Assert.AreEqual(shortName, InputBindingText.ShortNameOf(binding));
        }
    }

    [TestMethod]
    public void NoTwoInputs_ShareAName()
    {
        InputBinding[] bindings =
        [
            .. Enum.GetValues<Keys>().Distinct().Where(static key => key != Keys.None).Select(static key => InputBinding.Of(key)),
            .. Enum.GetValues<MouseButton>().Select(static button => InputBinding.Of(button)),
        ];

        CollectionAssert.AllItemsAreUnique(bindings.Select(InputBindingText.LongNameOf).ToArray());
        CollectionAssert.AllItemsAreUnique(bindings.Select(InputBindingText.ShortNameOf).ToArray());
    }
}
