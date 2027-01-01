using Microsoft.Xna.Framework;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;
using UIEngine.UI.Fields;
using UIEngine.UI.Filtering;

namespace Cadence.Tests.UIEngine;

/// <summary>What elements hand to Element.Draw's steps: the focus border, the hover highlight and the header fill.</summary>
[TestClass]
[DoNotParallelize]
public sealed class ElementDrawStepsTests
{
    private static readonly Vector2 Position = new(100, 100);
    private static readonly Vector2 Size = new(120, 30);

    private static List<ElementHighlight> HighlightsUnderContentOf(Element element)
    {
        var highlights = new List<ElementHighlight>();
        element.AddHighlightsUnderContent(highlights);
        return highlights;
    }

    [TestMethod]
    public void ControlsThatTakeFocus_ShowItAroundThemselves()
    {
        var harness = new ControlTestHarness();
        harness.Pool.RegisterFactory(() => new MultiChoiceField(TestElementServices.For(harness.Pool), harness.Dropdowns));
        Element[] controls =
        [
            harness.AddRoot<TextBox>(Position, Size),
            harness.AddRoot<DropdownField>(Position, Size),
            harness.AddRoot<MultiChoiceField>(Position, Size),
            harness.AddRoot<ListFilterButton>(Position, Size),
            harness.AddRoot<Button>(Position, Size),
        ];

        foreach (var control in controls)
        {
            Assert.AreEqual(control.Rectangle, control.FocusBorderRectangle, control.GetType().Name);
        }
    }

    [TestMethod]
    public void AToggle_ShowsFocusAroundItsCheckbox()
    {
        var harness = new ControlTestHarness();
        var toggle = harness.AddRoot<Toggle>(Position, Size);

        var checkboxOnScreen = toggle.MarkRectangle();
        checkboxOnScreen.Offset(toggle.ContentRectangle.Location);
        var border = toggle.FocusBorderRectangle!.Value;
        var gap = checkboxOnScreen.Left - border.Left;
        Assert.IsGreaterThan(0, gap);
        checkboxOnScreen.Inflate(gap, gap);
        Assert.AreEqual(checkboxOnScreen, border, "The same gap on every side.");
    }

    [TestMethod]
    public void AWindow_ShowsNoFocusBorder()
    {
        var harness = new ControlTestHarness();

        Assert.IsNull(harness.AddRoot<Window>(Position, Size).FocusBorderRectangle);
    }

    [TestMethod]
    public void AHiddenControlHoldingFocus_DrawsNothing()
    {
        var harness = new ControlTestHarness();
        var textBox = harness.AddRoot<TextBox>(Position, Size);
        harness.Click(textBox);
        Assert.IsTrue(textBox.IsFocused);

        textBox.IsVisible = false;

        Assert.IsTrue(textBox.IsFocused);
        textBox.Draw(new GameTime());
    }

    [TestMethod]
    public void AButton_IsHighlightedOnlyWhileHovered()
    {
        var harness = new ControlTestHarness();
        var button = harness.AddRoot<Button>(Position, Size);
        Assert.IsEmpty(HighlightsUnderContentOf(button));

        harness.MoveTo(button.Rectangle.Center);
        Assert.AreEqual(ElementHighlight.Fill(WindowPalette.HoverDark), HighlightsUnderContentOf(button)[0]);

        harness.MoveTo(new Point(10, 10));
        Assert.IsEmpty(HighlightsUnderContentOf(button));
    }

    [TestMethod]
    public void AButtonWhoseHolderShowsWhichIsCurrent_IsNeverHighlighted()
    {
        var harness = new ControlTestHarness();
        var button = harness.AddRoot<Button>(Position, Size);
        button.ShowsHoverHighlight = false;

        harness.MoveTo(button.Rectangle.Center);

        Assert.IsTrue(button.IsHovered);
        Assert.IsEmpty(HighlightsUnderContentOf(button));
    }

    [TestMethod]
    public void AHoveredToggle_IsNotHighlightedAsAWhole()
    {
        var harness = new ControlTestHarness();
        var toggle = harness.AddRoot<Toggle>(Position, Size);

        harness.MoveTo(toggle.Rectangle.Center);

        Assert.IsTrue(toggle.IsHovered);
        Assert.IsEmpty(HighlightsUnderContentOf(toggle));
    }

    [TestMethod]
    public void AWindowsHeader_IsFilledWithItsTitleColor()
    {
        var harness = new ControlTestHarness();
        var window = harness.AddRoot<Window>(Position, Size, chrome: new ElementChromeOptions { ShowTitle = true, TitleColor = Color.Teal });

        Assert.AreEqual(Color.Teal, window.HeaderBackgroundColor);
    }
}
