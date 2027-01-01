using Workshop.Editing;

namespace Cadence.Tests.WorkshopTests.Editing;

[TestClass]
public sealed class ContentFieldLabelsTests
{
    [TestMethod]
    public void AHintsNoneSentence_GoesOnALineOfItsOwn_AfterAnEmptyLine_LedByABoldNone()
    {
        var hint = ContentFieldLabels.HintText("The pixel column that stands on the footprint. None: the cell's centre")!.Value;

        Assert.AreEqual("The pixel column that stands on the footprint.\n\nNone: the cell's centre", hint.Text);
        Assert.AreNotEqual(hint, (Engine.Text.FormattedText)hint.Text, "\"None:\" is bold.");
    }

    [TestMethod]
    public void AHintThatIsOnlyItsNone_IsThatLine_AndOneWithNoNoneSentence_IsItself()
    {
        Assert.AreEqual("None: the entity's own", ContentFieldLabels.HintText("None: the entity's own")!.Value.Text);
        Assert.AreEqual("Says nothing about none: here", ContentFieldLabels.HintText("Says nothing about none: here")!.Value.Text);
        Assert.IsNull(ContentFieldLabels.HintText(null));
    }
}
