using Engine.Text;
using Microsoft.Xna.Framework;
using UIEngine.UI;
using UIEngine.UI.Chrome;
using UIEngine.UI.Fields;

namespace Cadence.Tests.UIEngine;

[TestClass]
[DoNotParallelize]
public sealed class TooltipIndicatorTests
{
    private static readonly FormattedText SlantedText = FormattedText.Parse("a [i]half[/i]");

    [TestMethod]
    public void AnElement_ShowsNoIndicator_UnlessItOptsIn()
    {
        var harness = new ControlTestHarness();

        var button = harness.AddRoot<Button>(new Vector2(100, 100), new Vector2(80, 24), configure: button => button.TooltipText = "Inventory");

        Assert.IsFalse(button.ShowsTooltipIndicator);
    }

    [TestMethod]
    public void AnElementReusedFromThePool_DropsTheIndicatorItsLastUseOptedInto()
    {
        var harness = new ControlTestHarness();
        var first = harness.Pool.CreateElement<Button>(null, new ElementOptions());
        first.ShowsTooltipIndicator = true;
        harness.Pool.CloseElement(first);

        var reused = harness.Pool.CreateElement<Button>(null, new ElementOptions());

        Assert.AreSame(first, reused);
        Assert.IsFalse(reused.ShowsTooltipIndicator);
    }

    [TestMethod]
    public void AMenuRow_ShowsTheIndicator_SoAnOptionWithATooltipIsMarked()
    {
        var harness = new ControlTestHarness();

        harness.Dropdowns.OpenAt(new Vector2(300, 200), [new DropdownOption("Paste", "Ctrl+V", Enabled: false, () => { }) { TooltipText = "Nothing to paste" }, new DropdownOption("Copy", null, Enabled: true, () => { })]);

        var rows = harness.Dropdowns.Menu.OptionRows;
        Assert.IsTrue(rows[0]!.ShowsTooltipIndicator);
        Assert.AreEqual("Nothing to paste", rows[0]!.TooltipText);
        Assert.IsNull(rows[1]!.TooltipText);
    }

    [TestMethod]
    public void AMenuRowsText_EndsWhereItsLabelsTextEnds_NotAtTheRowsEdge()
    {
        var harness = new ControlTestHarness();

        harness.Dropdowns.OpenAt(new Vector2(300, 200), [new DropdownOption("A much longer option", null, Enabled: true, () => { }), new DropdownOption("Cut", null, Enabled: true, () => { }) { TooltipText = "Removes it" }]);

        var row = harness.Dropdowns.Menu.OptionRows[1]!;
        var label = row.ChildElements.OfType<Label>().Single();
        var textEnd = row.TextEndPosition!.Value;
        Assert.AreEqual(label.TextEndPosition!.Value, textEnd);
        Assert.AreEqual(label.ContentAbsolutePosition.X + TestFonts.Shared.GetTextMeasurer(label.Font).MeasureWidth("Cut"), textEnd.X, 0.5f);
        Assert.IsLessThan(row.Rectangle.Right - 20, textEnd.X);
    }

    [TestMethod]
    public void AWrappedTextWindowsText_EndsAtItsLastLine()
    {
        var harness = new ControlTestHarness();
        var text = harness.AddRoot<TextWindow>(new Vector2(100, 100), new Vector2(120, 200), configure: window =>
        {
            window.OriginalText = "Grants a size 3 Light aura with strength 8 for 11s";
            window.UpdateTextLayout();
        });

        var textEnd = text.TextEndPosition!.Value;

        Assert.IsGreaterThan(1, text.TextLayout.LineCount);
        Assert.IsGreaterThan(text.ContentAbsolutePosition.Y + text.ContentFont.LineHeight, textEnd.Y);
        Assert.IsLessThan(text.Rectangle.Right, textEnd.X);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "From the left")]
    [DataRow(true, DisplayName = "Centred")]
    public void ASlantedLabelsText_EndsPastItsLean(bool isCentered)
    {
        var harness = new ControlTestHarness();
        var label = harness.AddRoot<Label>(new Vector2(100, 100), new Vector2(200, 24), label =>
        {
            label.IsCentered = isCentered;
            label.SetText(SlantedText);
        });
        var measurer = TestFonts.Shared.GetTextMeasurer(label.Font);
        var textLayout = measurer.LayOut(SlantedText, float.PositiveInfinity, TextLayoutMode.SingleLine);
        var textLeft = isCentered ? label.ContentSize.X / 2f - measurer.MeasureInkCenter(textLayout).X : 0f;

        var textEnd = label.TextEndPosition!.Value.X - label.ContentDrawOrigin.X;

        Assert.IsGreaterThan(textLayout.Width, textLayout.DrawnWidth, "Precondition: the text leans past its width.");
        Assert.AreEqual(textLeft + textLayout.DrawnWidth, textEnd, 0.01f);
    }

    [TestMethod]
    public void ASlantedTextWindowsText_EndsPastItsLastLinesLean()
    {
        var harness = new ControlTestHarness();
        var text = harness.AddRoot<TextWindow>(new Vector2(100, 100), new Vector2(200, 100), window => window.FormattedText = FormattedText.Parse("A much longer first line\n[i]half[/i]"));
        var lastLine = text.TextLayout.Lines[^1];

        var textEnd = text.TextEndPosition!.Value.X - text.ContentDrawOrigin.X;

        Assert.IsGreaterThan(0f, lastLine.Overhang, "Precondition: the last line leans past its width.");
        Assert.AreEqual(WindowChrome.ControlTextInset + lastLine.Width + lastLine.Overhang, textEnd, 0.01f);
    }

    [TestMethod]
    public void AFieldRowsSlantedLabel_EndsPastItsLean_AndItsRevertButtonIsClearOfIt()
    {
        var harness = new ControlTestHarness();
        harness.Pool.RegisterFactory(() => new FieldRow(TestElementServices.For(harness.Pool, TestFonts.Shared)));
        var row = harness.AddRoot<FieldRow>(new Vector2(100, 100), new Vector2(600, FieldRow.RowHeight), row =>
            row.Configure(new FieldEditorDescription(SlantedText, FieldValueKind.ReadOnlyText) { IsLabelOnly = true }, FieldValue.OfText(string.Empty)));
        var measurer = TestFonts.Shared.GetTextMeasurer(TestFonts.Shared.GetFont(FontChrome.DefaultFontSize));

        var textEnd = row.TextEndPosition!.Value.X - row.ContentDrawOrigin.X;

        Assert.AreEqual(FieldSectionHeader.TextInset + measurer.MeasureLineWidth(SlantedText), textEnd, 0.01f);
        Assert.IsGreaterThan(textEnd, row.RevertButton.RelativePosition.X);
    }

    [TestMethod]
    public void AnElementWithNoText_HasNoTextEnd_SoItsIndicatorTakesTheCorner()
    {
        var harness = new ControlTestHarness();

        var window = harness.AddRoot<Window>(new Vector2(100, 100), new Vector2(80, 24));

        Assert.IsNull(window.TextEndPosition);
    }

    [TestMethod]
    public void AFieldRowAndASectionHeader_ShowTheIndicator()
    {
        var harness = new ControlTestHarness();
        harness.Pool.RegisterFactory(() => new FieldRow(TestElementServices.For(harness.Pool)));
        harness.Pool.RegisterFactory(() => new FieldSectionHeader(TestElementServices.For(harness.Pool)));

        var row = harness.Pool.CreateElement<FieldRow>(null, new ElementOptions());
        var header = harness.Pool.CreateElement<FieldSectionHeader>(null, new ElementOptions());
        header.Configure("Effects", depth: 0, isCollapsible: true, isExpanded: true, buttonLabels: [], hint: "What using it does");

        Assert.IsTrue(row.ShowsTooltipIndicator);
        Assert.IsTrue(header.ShowsTooltipIndicator);
        Assert.AreEqual("What using it does", header.TooltipText);
    }

    /// <summary>The mark is drawn after the label, so the label leaves it room: a label cut to its column ends early enough that the mark stops before the control starts.</summary>
    [TestMethod]
    [DataRow(FieldValueKind.Number)]
    [DataRow(FieldValueKind.Text)]
    [DataRow(FieldValueKind.Boolean)]
    public void AFieldRowsCutLabel_LeavesItsTooltipMarkClearOfTheControl(FieldValueKind kind)
    {
        var harness = new ControlTestHarness();
        harness.Pool.RegisterFactory(() => new FieldRow(TestElementServices.For(harness.Pool)));
        var row = harness.Pool.CreateElement<FieldRow>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { Size = new Vector2(600, FieldRow.RowHeight), DisplayMode = ElementDisplayMode.Fixed },
        });
        row.Configure(new FieldEditorDescription("Percent of maximum health restored, before any modifier", kind), FieldValue.OfText("0.2"));

        var labelEnd = row.TextEndPosition!.Value.X - row.ContentDrawOrigin.X;

        StringAssert.EndsWith(row.DrawnLabel, "...", "Precondition: the label is cut, so its mark shows.");
        Assert.IsLessThanOrEqualTo(FieldRow.LabelColumnWidth, labelEnd + WindowChrome.TooltipIndicatorGap + WindowChrome.TooltipIndicatorSize);
    }
}
