using Workshop;

namespace Cadence.Tests.WorkshopTests.Shell;

[TestClass]
public sealed class WorkshopStatusLineTests
{
    private const string Building = "Building...";

    [TestMethod]
    public void AMessage_HoldsThenFadesThenClears()
    {
        var line = new WorkshopStatusLine();
        line.Show("Saved.");

        line.Update(WorkshopStatusLine.HoldTime / 2);
        Assert.AreEqual(1f, line.Opacity);

        line.Update(WorkshopStatusLine.HoldTime / 2 + WorkshopStatusLine.FadeTime / 2);
        Assert.AreEqual("Saved.", line.Text);
        Assert.AreEqual(0.5f, line.Opacity, 0.001f);

        line.Update(WorkshopStatusLine.FadeTime / 2);
        Assert.AreEqual(string.Empty, line.Text);
    }

    [TestMethod]
    public void ARunningJobsText_NeverFades_AndGoesWhenTheJobEnds()
    {
        var line = new WorkshopStatusLine();
        line.Show(Building);
        line.SetRunningJob(Building);

        for (var second = 0; second < 60; second++)
        {
            line.Update(TimeSpan.FromSeconds(1));
            Assert.AreEqual(Building, line.Text);
            Assert.AreEqual(1f, line.Opacity);
        }

        line.SetRunningJob(null);
        Assert.AreEqual(string.Empty, line.Text);
    }

    [TestMethod]
    public void AMessageDuringAJob_ShowsForItsHold_ThenTheJobsTextReturns()
    {
        var line = new WorkshopStatusLine();
        line.SetRunningJob(Building);
        line.Show("Saved.");

        line.Update(WorkshopStatusLine.HoldTime / 2);
        Assert.AreEqual("Saved.", line.Text);

        line.Update(WorkshopStatusLine.HoldTime / 2);
        Assert.AreEqual(Building, line.Text);
        Assert.AreEqual(1f, line.Opacity);
    }

    [TestMethod]
    public void AJobEndingWithinItsFirstSeconds_TakesItsTextWithIt_ButLeavesAnotherMessage()
    {
        var line = new WorkshopStatusLine();
        line.Show(Building);
        line.SetRunningJob(Building);
        line.SetRunningJob(null);
        Assert.AreEqual(string.Empty, line.Text);

        line.SetRunningJob(Building);
        line.Show("Saved.");
        line.SetRunningJob(null);
        Assert.AreEqual("Saved.", line.Text);
    }
}
