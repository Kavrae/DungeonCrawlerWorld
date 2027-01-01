using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;

namespace Cadence.Tests.UIEngine;

[TestClass]
[DoNotParallelize]
public sealed class NumberEntryPopupTests
{
    private sealed class Asked
    {
        public readonly ControlTestHarness Harness = new();
        public readonly List<int> Accepted = [];
        public readonly NumberEntryPopup Popup;

        public Asked(int maximum = 20, string title = "Potion", Action? onAccepted = null)
        {
            Popup = NumberEntryPopup.Show(Harness.Pool, Harness.Layers, ControlTestHarness.ScreenBounds,
                new NumberEntryRequest(title, "Sell", 1, maximum) { Suffix = "of 20", DescriptionOf = static number => $"Total: {number * 10}", Note = "A note" },
                number =>
                {
                    Accepted.Add(number);
                    onAccepted?.Invoke();
                });
            Harness.Input.FocusElement(Popup.NumberBox);
            Harness.Frame();
        }

        public bool IsOpen => Harness.Layers[UiLayer.DynamicHud].OfType<NumberEntryPopup>().Any();
    }

    [TestMethod]
    public void EnterAtOnce_AcceptsTheMinimum()
    {
        var asked = new Asked();
        Assert.AreEqual("Total: 10", asked.Popup.Description!.Value.Text);

        asked.Harness.Press(Keys.Enter);

        CollectionAssert.AreEqual(new[] { 1 }, asked.Accepted);
        Assert.IsFalse(asked.IsOpen);
        Assert.IsFalse(asked.Harness.Layers.IsMenuModeActive);
    }

    [TestMethod]
    public void Typing_ReplacesTheNumber_AndTheDescriptionFollows_AndTheButtonAccepts()
    {
        var asked = new Asked();

        asked.Harness.Type("7");
        Assert.AreEqual("Total: 70", asked.Popup.Description!.Value.Text);
        asked.Harness.Click(asked.Popup.AcceptButton);

        CollectionAssert.AreEqual(new[] { 7 }, asked.Accepted);
        Assert.IsFalse(asked.IsOpen);
    }

    [TestMethod]
    public void TheBoxItsSuffixAndTheButton_ShareOneRow_TheButtonLastAndNamedForTheAction()
    {
        var popup = new Asked().Popup;
        var suffix = popup.ChildElements.OfType<Label>().First();

        Assert.AreEqual("Potion", popup.TitleText.Text);
        Assert.AreEqual("Sell", popup.AcceptButton.Text);
        Assert.AreEqual("of 20", suffix.ShownText);
        Assert.AreEqual(popup.NumberBox.Rectangle.Top, popup.AcceptButton.Rectangle.Top);
        Assert.AreEqual(popup.NumberBox.Rectangle.Top, suffix.Rectangle.Top);
        Assert.IsGreaterThan(popup.NumberBox.Rectangle.Right, suffix.Rectangle.Left);
        Assert.IsGreaterThan(suffix.Rectangle.Right, popup.AcceptButton.Rectangle.Left);
        Assert.AreEqual(popup.ContentAbsolutePosition.X + popup.ContentSize.X, popup.AcceptButton.Rectangle.Right, 1f);
        Assert.AreEqual(WindowPalette.PanelBackgroundColor, popup.ContentColor);
    }

    [TestMethod]
    public void ALongTitle_WidensThePopup_OnlySoFar()
    {
        var plain = new Asked().Popup.CurrentSize.X;
        var longer = new Asked(title: "Greater Potion of Remarkable Healing").Popup.CurrentSize.X;
        var longest = new Asked(title: new string('m', 400)).Popup.CurrentSize.X;
        var longerThanLongest = new Asked(title: new string('m', 800)).Popup.CurrentSize.X;

        Assert.IsGreaterThan(plain, longer);
        Assert.IsGreaterThanOrEqualTo(longer, longest);
        Assert.AreEqual(longest, longerThanLongest);
    }

    [TestMethod]
    [DataRow("500")]
    [DataRow("99999999999999")]
    public void ANumberAboveTheMaximum_ShowsAndAcceptsTheMaximum(string typed)
    {
        var asked = new Asked();

        asked.Harness.Type(typed);
        Assert.AreEqual("20", asked.Popup.NumberBox.OriginalText);
        Assert.AreEqual("Total: 200", asked.Popup.Description!.Value.Text);
        asked.Harness.Press(Keys.Enter);

        CollectionAssert.AreEqual(new[] { 20 }, asked.Accepted);
    }

    [TestMethod]
    public void AnEmptyBoxOrZero_AcceptsNothing()
    {
        var asked = new Asked();

        asked.Harness.Press(Keys.Back);
        Assert.IsFalse(asked.Popup.AcceptButton.Enabled);
        asked.Harness.Press(Keys.Enter);
        Assert.IsTrue(asked.IsOpen);

        asked.Popup.NumberBox.SelectAll();
        asked.Harness.Type("0");
        Assert.IsFalse(asked.Popup.AcceptButton.Enabled);
        asked.Harness.Press(Keys.Enter);

        Assert.IsTrue(asked.IsOpen);
        Assert.IsEmpty(asked.Accepted);
    }

    [TestMethod]
    public void KeysAndTheWheel_StepTheNumber_WithinTheLimits()
    {
        var asked = new Asked();

        asked.Harness.Press(Keys.End);
        Assert.AreEqual("Total: 200", asked.Popup.Description!.Value.Text);
        asked.Harness.Press(Keys.Up);
        Assert.AreEqual("20", asked.Popup.NumberBox.OriginalText);
        asked.Harness.Press(Keys.Down);
        asked.Harness.Wheel(asked.Popup.NumberBox.Rectangle.Center, -1);

        Assert.AreEqual("Total: 180", asked.Popup.Description!.Value.Text);
    }

    [TestMethod]
    public void Escape_ClosesIt_AndAcceptsNothing()
    {
        var asked = new Asked();

        asked.Harness.Press(Keys.Escape);

        Assert.IsFalse(asked.IsOpen);
        Assert.IsFalse(asked.Harness.Layers.IsMenuModeActive);
        Assert.IsEmpty(asked.Accepted);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void APressOutside_ClosesIt_OnAnotherWindowOrOnNothing_AndAPressInsideDoesnt(bool pressesAnotherWindow)
    {
        var asked = new Asked();
        var other = asked.Harness.Pool.CreateElement<Window>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = new Vector2(100, 100), DisplayMode = ElementDisplayMode.Fixed },
        });
        other.Initialize();
        asked.Harness.Layers.Add(UiLayer.DynamicHud, other);
        asked.Harness.Click(new Point(asked.Popup.Rectangle.Center.X, asked.Popup.Rectangle.Bottom - 5));
        Assert.IsTrue(asked.IsOpen);

        asked.Harness.Click(pressesAnotherWindow ? new Point(50, 50) : new Point(150, 50));

        Assert.IsFalse(asked.IsOpen);
        Assert.IsEmpty(asked.Accepted);
        Assert.IsNull(asked.Harness.Layers.TopmostLightDismiss);
    }

    [TestMethod]
    public void WhatIsAccepted_RunsWithThePopupClosed_AndMayAskAgain()
    {
        Asked asked = null!;
        var wasOpen = true;
        asked = new Asked(onAccepted: () =>
        {
            wasOpen = asked.IsOpen;
            asked.Harness.Layers.CloseAllClosableWindows(ClosableWindowSweep.ForInput);
        });

        asked.Harness.Press(Keys.Enter);

        CollectionAssert.AreEqual(new[] { 1 }, asked.Accepted);
        Assert.IsFalse(wasOpen);
        Assert.IsFalse(asked.Harness.Layers.IsMenuModeActive);

        var again = NumberEntryPopup.Show(asked.Harness.Pool, asked.Harness.Layers, ControlTestHarness.ScreenBounds, new NumberEntryRequest("Arrow", "Drop", 1, 5), asked.Accepted.Add);
        Assert.IsNull(again.Description);
        asked.Harness.Input.FocusElement(again.NumberBox);
        asked.Harness.Press(Keys.End);
        asked.Harness.Press(Keys.Enter);
        CollectionAssert.AreEqual(new[] { 1, 5 }, asked.Accepted);
        Assert.IsFalse(asked.IsOpen);
    }
}
