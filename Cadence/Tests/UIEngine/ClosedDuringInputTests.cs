using Microsoft.Xna.Framework;
using UIEngine.Input;
using UIEngine.UI;

namespace Cadence.Tests.UIEngine;

/// <summary>What the input controller holds across frames, when its element is closed and the pool hands the same instance out again.</summary>
[TestClass]
[DoNotParallelize]
public sealed class ClosedDuringInputTests
{
    private static readonly Vector2 Size = new(200, 40);

    private static T CloseAndReuse<T>(ControlTestHarness harness, T element, Vector2 position)
        where T : Element
    {
        harness.Layers.Remove(UiLayer.DynamicHud, element);
        harness.Pool.CloseElement(element);
        var reused = harness.AddRoot<T>(position, Size);
        Assert.AreSame(element, reused, "Precondition: the pool hands the same instance out again.");
        return reused;
    }

    [TestMethod]
    public void AButtonClosedWhileHeld_IsNoLongerThePressedControl()
    {
        var harness = new ControlTestHarness();
        var button = harness.AddRoot<Button>(Vector2.Zero, Size);
        harness.Hold(button.Rectangle.Center);
        Assert.AreSame(button, harness.Input.PressedPressable, "Precondition: the button is held.");

        var reused = CloseAndReuse(harness, button, new Vector2(500, 500));
        var clicks = 0;
        reused.Clicked += _ => clicks++;

        Assert.IsNull(harness.Input.PressedPressable);
        Assert.AreEqual(ElementInteraction.NotHit, harness.Input.ActiveInteraction);
        harness.Release();
        Assert.AreEqual(0, clicks);
    }

    [TestMethod]
    public void ATextBoxClosedMidSelection_SelectsNothingInItsNextUse()
    {
        var harness = new ControlTestHarness();
        var textBox = harness.AddRoot<TextBox>(Vector2.Zero, Size);
        textBox.SetText("some text to select");
        harness.Hold(new Point(20, 20));
        harness.MoveHeld(new Point(80, 20));
        Assert.IsTrue(textBox.HasSelection, "Precondition: the drag selects.");

        var reused = CloseAndReuse(harness, textBox, Vector2.Zero);
        reused.SetText("other text in the same box");
        harness.MoveHeld(new Point(120, 20));

        Assert.IsFalse(reused.HasSelection);
    }

    [TestMethod]
    public void AnElementClosedByTheOneLosingFocus_IsNotFocused()
    {
        var harness = new ControlTestHarness();
        var first = harness.AddRoot<TextBox>(Vector2.Zero, Size);
        var second = harness.AddRoot<TextBox>(new Vector2(0, 100), Size);
        harness.Click(first);
        Assert.AreSame(first, harness.Input.FocusedElement, "Precondition: the first box is focused.");
        TextBox? reused = null;
        first.FocusChanged += _ =>
        {
            if (!first.IsFocused && reused is null)
            {
                reused = CloseAndReuse(harness, second, new Vector2(500, 500));
            }
        };

        harness.Click(new Point(100, 120));

        Assert.IsNotNull(reused);
        Assert.IsFalse(reused.IsFocused);
        Assert.AreNotSame(reused, harness.Input.FocusedElement);
    }

    [TestMethod]
    public void AnElementFocusedByTheOneLosingFocus_GivesWayToTheOneClicked()
    {
        var harness = new ControlTestHarness();
        var first = harness.AddRoot<TextBox>(Vector2.Zero, Size);
        var second = harness.AddRoot<TextBox>(new Vector2(0, 100), Size);
        var third = harness.AddRoot<TextBox>(new Vector2(0, 200), Size);
        harness.Click(first);
        first.FocusChanged += _ =>
        {
            if (!first.IsFocused)
            {
                harness.Input.FocusElement(third);
            }
        };

        harness.Click(second);

        Assert.AreSame(second, harness.Input.FocusedElement);
        Assert.IsTrue(second.IsFocused);
        Assert.IsFalse(third.IsFocused);
    }
}
