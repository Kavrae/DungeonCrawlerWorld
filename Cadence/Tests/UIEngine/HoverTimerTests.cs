using UIEngine.UI;

namespace Cadence.Tests.UIEngine;

[TestClass]
public sealed class HoverTimerTests
{
    private readonly record struct Row(int Index);

    [TestMethod]
    public void Update_WithAnEqualTarget_CountsEachUpdate()
    {
        var timer = new HoverTimer<Row?>();

        Assert.AreEqual(1, timer.Update(new Row(3)));
        Assert.AreEqual(2, timer.Update(new Row(3)));
        Assert.AreEqual(3, timer.Update(new Row(3)));
    }

    [TestMethod]
    public void Update_WithAnotherTarget_StartsOver()
    {
        var timer = new HoverTimer<Row?>();
        timer.Update(new Row(0));
        timer.Update(new Row(0));

        Assert.AreEqual(1, timer.Update(new Row(1)));
    }

    [TestMethod]
    public void Update_WithNoTarget_CountsNothing_AndTheNextHoverStartsOver()
    {
        var timer = new HoverTimer<string?>();
        timer.Update("target");
        timer.Update("target");

        Assert.AreEqual(0, timer.Update(null));
        Assert.AreEqual(0, timer.Update(null));
        Assert.AreEqual(1, timer.Update("target"));
    }

    [TestMethod]
    public void Reset_StartsTheSameTargetOver()
    {
        var timer = new HoverTimer<string?>();
        timer.Update("target");
        timer.Update("target");

        timer.Reset();

        Assert.AreEqual(1, timer.Update("target"));
    }
}
