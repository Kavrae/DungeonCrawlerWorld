using Engine.Text;
using Microsoft.Xna.Framework;
using UIEngine.UI;

namespace Cadence.Tests.UIEngine;

/// <summary>Label: one line as wide as its text within what it is offered, cut with "..." past that, and measured once per change.</summary>
[TestClass]
[DoNotParallelize]
public sealed class LabelTests
{
    private const string LongText = "A name far too long to fit in the narrow row it was given";

    private static (ElementPoolService Pool, Window Row) CreateRow(float width)
    {
        var pool = TestElementPoolServiceFactory.Create(TestFonts.Shared);
        var row = pool.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Horizontal },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(50, 50), Size = new Vector2(width, 30), DisplayMode = ElementDisplayMode.Fixed },
        });
        row.ContentPadding = Vector2.Zero;
        row.Initialize();
        return (pool, row);
    }

    private static Label AddLabel(ElementPoolService pool, Window row, string text)
    {
        var label = pool.CreateElement<Label>(row, new ElementOptions { Text = new TextOptions { Text = text } });
        row.AddChild(label);
        return label;
    }

    [TestMethod]
    public void ALabelThatFits_IsAsWideAsItsText_OneLineTall_AndUncut()
    {
        var (pool, row) = CreateRow(400);
        var label = AddLabel(pool, row, "Short");

        var textWidth = TestFonts.Shared.GetTextMeasurer(label.Font).MeasureWidth("Short");
        Assert.AreEqual(new Vector2(MathF.Ceiling(textWidth), MathF.Ceiling(label.Font.LineHeight)), label.CurrentSize);
        Assert.AreSame(label.Text, label.ShownText);
        Assert.IsFalse(label.IsCut);
    }

    [TestMethod]
    [DataRow(true, DisplayName = "Asked for after it was laid out")]
    [DataRow(false, DisplayName = "Asked for before")]
    public void ACutLabel_ShowsItsWholeTextAsItsTooltip_WheneverItIsAskedTo(bool asksAfterLayout)
    {
        var (pool, row) = CreateRow(80);
        var label = pool.CreateElement<Label>(row, new ElementOptions { Text = new TextOptions { Text = FormattedText.Parse($"[b]{LongText}[/b]") } });
        label.ShowsFullTextWhenCut = !asksAfterLayout;
        row.AddChild(label);

        label.ShowsFullTextWhenCut = true;

        Assert.IsTrue(label.IsCut);
        Assert.AreEqual(FormattedText.Parse($"[b]{LongText}[/b]"), label.TooltipText, "The tooltip keeps the formatting.");
    }

    [TestMethod]
    public void ALabelNoLongerAskedToShowItsWholeText_HasNoTooltip()
    {
        var (pool, row) = CreateRow(80);
        var label = AddLabel(pool, row, LongText);
        label.ShowsFullTextWhenCut = true;

        label.ShowsFullTextWhenCut = false;

        Assert.IsNull(label.TooltipText);
    }

    [TestMethod]
    public void AnUncutLabel_AskedToShowItsWholeText_HasNoTooltip()
    {
        var (pool, row) = CreateRow(400);
        var label = AddLabel(pool, row, "Short");

        label.ShowsFullTextWhenCut = true;

        Assert.IsNull(label.TooltipText);
    }

    [TestMethod]
    public void MakingALabelBold_ResizesItToItsBoldText()
    {
        var (pool, row) = CreateRow(400);
        var label = AddLabel(pool, row, "Wider in bold");
        var regularWidth = label.CurrentSize.X;

        label.IsBold = true;

        var boldWidth = TestFonts.Shared.GetTextMeasurer(label.Font).MeasureWidth("Wider in bold", TextEmphasis.Bold);
        Assert.IsGreaterThan(regularWidth, label.CurrentSize.X);
        Assert.AreEqual(MathF.Ceiling(boldWidth), label.CurrentSize.X);
        Assert.IsFalse(label.IsCut);
    }

    [TestMethod]
    public void ALabelEndingInSlantedText_IsWideEnoughForItsLean_AndUncut()
    {
        var (pool, row) = CreateRow(400);
        var label = AddLabel(pool, row, string.Empty);

        label.SetText(FormattedText.Parse("a [i]leaning half[/i]"));

        var measurer = TestFonts.Shared.GetTextMeasurer(label.Font);
        var textWidth = measurer.MeasureWidth("a ") + measurer.MeasureWidth("leaning half", TextEmphasis.Italic);
        Assert.AreEqual(MathF.Ceiling(textWidth + measurer.MeasureOverhang(TextEmphasis.Italic)), label.CurrentSize.X);
        Assert.IsFalse(label.IsCut);
        Assert.AreEqual("a leaning half", label.Text);
    }

    [TestMethod]
    public void ANewColorAlone_ChangesWhatALabelShows()
    {
        var (pool, row) = CreateRow(400);
        var label = AddLabel(pool, row, "fire");
        var colored = FormattedText.Parse("[color=Fire]fire[/color]");

        label.SetText(colored);

        Assert.AreEqual(colored, label.FormattedText);
    }

    /// <summary>The ink of centred text is centred whatever faces it is in: what a dialog's bold default button needs.</summary>
    [TestMethod]
    [DataRow("Save", DisplayName = "Regular")]
    [DataRow("[b]Save[/b]", DisplayName = "Bold")]
    [DataRow("[i]Save[/i]", DisplayName = "Italic")]
    [DataRow("Sa[b]ve[/b] [i]all[/i]", DisplayName = "Mixed")]
    public void MeasureInkCenter_IsTheMiddleOfEverythingDrawn(string markup)
    {
        var measurer = TestFonts.Shared.GetTextMeasurer(TestFonts.Shared.GetFont(14));
        var textLayout = measurer.LayOut(FormattedText.Parse(markup), float.PositiveInfinity, TextLayoutMode.SingleLine);
        var segments = textLayout.Segments;

        var inkCenter = measurer.MeasureInkCenter(textLayout);

        var left = segments[0].X + measurer.GetFace(segments[0].Style.Emphasis).GetInkBounds(segments[0].Text).X;
        var right = segments[^1].X + measurer.GetFace(segments[^1].Style.Emphasis).GetInkBounds(segments[^1].Text).X2;
        Assert.AreEqual((left + right) / 2f, inkCenter.X, 0.01f);
    }

    /// <summary>Plain text is centred exactly where LabelRenderer centres it.</summary>
    [TestMethod]
    public void MeasureInkCenter_OfPlainText_IsItsFontsInkCenter()
    {
        var measurer = TestFonts.Shared.GetTextMeasurer(TestFonts.Shared.GetFont(14));

        foreach (var text in new[] { "Toggle", "X", "12 / 30" })
        {
            var textLayout = measurer.LayOut(text, float.PositiveInfinity, TextLayoutMode.SingleLine);

            Assert.AreEqual(measurer.GetInkCenterAtOrigin(text), measurer.MeasureInkCenter(textLayout), text);
        }
    }

    [TestMethod]
    public void ADialogsDefaultButton_IsBold_AndWideEnoughForIt()
    {
        var pool = TestElementPoolServiceFactory.Create(TestFonts.Shared);
        pool.RegisterFactory(() => new ModalDialog(TestElementServices.For(pool)));
        var dialog = ModalDialog.Show(pool, new UiLayerStack(), new Rectangle(0, 0, 1600, 900), new ModalDialogRequest(
            "Title",
            [new DialogButton("Replace every one of them", static () => { }), new DialogButton("Cancel", static () => { })],
            CancelButtonIndex: 1)
        {
            DefaultButtonIndex = 0,
        });

        var labels = dialog.ChildElements.OfType<Button>().Select(button => button.ChildElements.OfType<Label>().Single()).ToArray();

        Assert.IsTrue(labels[0].IsBold);
        Assert.IsFalse(labels[0].IsCut);
        Assert.IsFalse(labels[1].IsBold);
    }

    [TestMethod]
    public void ALabelWiderThanItsRow_IsCutToTheRowWithAnEllipsis()
    {
        var (pool, row) = CreateRow(80);
        var label = AddLabel(pool, row, LongText);

        Assert.AreEqual(80f, label.CurrentSize.X);
        Assert.IsTrue(label.IsCut);
        Assert.EndsWith("...", label.ShownText);
        Assert.IsLessThanOrEqualTo(80f, TestFonts.Shared.GetTextMeasurer(label.Font).MeasureWidth(label.ShownText));
    }

    [TestMethod]
    public void ALabelIsMeasuredOncePerChange_NotPerLayoutPassOrRead()
    {
        var (pool, row) = CreateRow(80);
        var label = AddLabel(pool, row, LongText);
        var shownBefore = label.ShownText;

        row.MeasureAndArrange();
        label.SetText(LongText);
        row.MeasureAndArrange();

        Assert.AreSame(shownBefore, label.ShownText, "Nothing changed, so the cut kept is the one made before.");

        label.SetText("Other");

        Assert.AreEqual("Other", label.ShownText);
        Assert.IsFalse(label.IsCut);
        Assert.IsLessThan(80f, label.CurrentSize.X, "A new text re-lays out the label at its own width.");
    }
}
