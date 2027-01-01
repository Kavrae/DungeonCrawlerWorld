using Engine.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.Input;
using UIEngine.UI;

namespace Cadence.Tests.UIEngine;

[TestClass]
[DoNotParallelize]
public sealed class KeybindFieldTests
{
    private const string Refusal = "K can't be used.";

    private readonly ControlTestHarness _ui = new();
    private readonly List<InputBinding> _chosen = [];
    private readonly KeybindField _field;

    public KeybindFieldTests()
    {
        _ui.Pool.RegisterFactory(() => new KeybindField(TestElementServices.For(_ui.Pool, TestFonts.Shared)));
        _field = AddField(100);
        _field.SetBinding(InputBinding.Of(Keys.Q));
        _field.KeyChosen += _chosen.Add;
    }

    private KeybindField AddField(float top) =>
        _ui.AddRoot<KeybindField>(new Vector2(100, top), new Vector2(200, 24), field => field.Configure(_ui.Layers, TestFonts.Shared.GetFont(14), static binding => binding.Key == Keys.K ? (FormattedText?)Refusal : null));

    [TestMethod]
    public void AClick_WaitsForAKey_AndTheOwnerDecidesWhatIsShownAfter()
    {
        Assert.AreEqual("Q", _field.Text);
        _ui.Click(_field);
        Assert.IsTrue(_field.IsWaiting);
        Assert.AreEqual(KeybindField.WaitingText, _field.Text);

        _ui.Press(Keys.E);

        Assert.IsFalse(_field.IsWaiting);
        CollectionAssert.AreEqual(new[] { InputBinding.Of(Keys.E) }, _chosen);
        Assert.AreEqual("Q", _field.Text);
        _field.SetBinding(InputBinding.None);
        Assert.AreEqual(KeybindField.NoKeyText, _field.Text);
    }

    [TestMethod]
    public void AModifierAlone_GoesOnWaiting_ForTheKeyPressedWithIt()
    {
        _ui.Click(_field);

        _ui.Press(Keys.LeftControl);
        Assert.IsTrue(_field.IsWaiting);

        _ui.Press(Keys.LeftControl, Keys.LeftShift, Keys.E);
        CollectionAssert.AreEqual(new[] { InputBinding.Of(Keys.E, KeyModifiers.Control | KeyModifiers.Shift) }, _chosen);
    }

    [TestMethod]
    [DataRow(Keys.Tab)]
    [DataRow(Keys.Enter)]
    [DataRow(Keys.Space)]
    [DataRow(Keys.Up)]
    public void KeysThatDoSomethingElsewhere_AreOfferedWhileItWaits(Keys key)
    {
        AddField(200);
        _ui.Click(_field);

        _ui.Press(key);

        CollectionAssert.AreEqual(new[] { InputBinding.Of(key) }, _chosen);
        Assert.IsTrue(_field.IsFocused);
        Assert.IsFalse(_field.IsWaiting);
    }

    [TestMethod]
    [DataRow(MouseButton.Middle)]
    [DataRow(MouseButton.Side1)]
    [DataRow(MouseButton.Side2)]
    public void AMiddleOrSideButton_IsChosen_WhereverThePointerIs(MouseButton button)
    {
        _ui.Click(_field);
        _ui.MoveTo(new Point(1500, 900));

        _ui.PressButton(button, Keys.LeftControl);

        CollectionAssert.AreEqual(new[] { InputBinding.Of(button, KeyModifiers.Control) }, _chosen);
        Assert.IsFalse(_field.IsWaiting);
    }

    [TestMethod]
    public void AMiddleButton_WithoutAWait_ChoosesNothing()
    {
        _ui.Input.FocusElement(_field);
        _ui.PressButton(MouseButton.Middle);

        Assert.IsFalse(_field.IsWaiting);
        Assert.IsEmpty(_chosen);
    }

    [TestMethod]
    public void ARefusedKey_SaysWhy_AndTheWaitGoesOn()
    {
        _ui.Click(_field);

        _ui.Press(Keys.K);
        Assert.AreEqual(Refusal, _field.Text);
        Assert.IsTrue(_field.IsWaiting);
        Assert.IsEmpty(_chosen);

        _ui.Press(Keys.E);
        CollectionAssert.AreEqual(new[] { InputBinding.Of(Keys.E) }, _chosen);
    }

    [TestMethod]
    public void Escape_APressElsewhere_AndLosingFocus_StopTheWait_ChangingNothing()
    {
        var other = AddField(200);

        _ui.Click(_field);
        _ui.Press(Keys.Escape);
        CheckStopped();

        _ui.Click(_field);
        _ui.Click(other);
        CheckStopped();
        Assert.IsFalse(other.IsWaiting, "The press that stopped the wait does nothing else.");

        _ui.Click(_field);
        _ui.Click(new Point(1500, 900));
        CheckStopped();

        _ui.Click(_field);
        _ui.Input.FocusElement(other);
        CheckStopped();

        void CheckStopped()
        {
            Assert.IsFalse(_field.IsWaiting);
            Assert.AreEqual("Q", _field.Text);
            Assert.IsEmpty(_chosen);
            Assert.IsNull(_ui.Layers.TopmostLightDismiss);
        }
    }

    [TestMethod]
    public void AClickOnItWhileItWaits_GoesOnWaiting()
    {
        _ui.Click(_field);
        _ui.Click(_field);
        Assert.IsTrue(_field.IsWaiting);
    }

    [TestMethod]
    [DataRow(Keys.Enter)]
    [DataRow(Keys.Space)]
    public void TheKeyThatStartsTheWait_IsNotTheKeyChosen(Keys key)
    {
        _ui.Input.FocusElement(_field);
        _ui.Frame();

        _ui.Press(key);

        Assert.IsTrue(_field.IsWaiting);
        Assert.IsEmpty(_chosen);
    }

    [TestMethod]
    [DataRow(Keys.Enter)]
    [DataRow(Keys.Space)]
    public void ADisabledField_IsNotStartedFromTheKeyboard(Keys key)
    {
        _ui.Input.FocusElement(_field);
        _field.Enabled = false;
        _ui.Frame();
        Assert.IsTrue(_field.IsFocused);

        _ui.Press(key);

        Assert.IsFalse(_field.IsWaiting);
        Assert.AreEqual("Q", _field.Text);
    }

    [TestMethod]
    public void ClosedWhileWaiting_LeavesNothingOpen()
    {
        _ui.Click(_field);
        _field.Close();
        Assert.IsNull(_ui.Layers.TopmostLightDismiss);
    }
}
