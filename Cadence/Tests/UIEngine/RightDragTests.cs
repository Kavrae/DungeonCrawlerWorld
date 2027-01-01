using Microsoft.Xna.Framework;
using UIEngine.UI;

namespace Cadence.Tests.UIEngine;

[TestClass]
[DoNotParallelize]
public sealed class RightDragTests
{
    private sealed class RightDragElement(ElementServices services) : Element(services)
    {
        public int Drags { get; private set; }

        public int Ends { get; private set; }

        protected override void OnRightDragAction(Vector2 totalPixelDeltaSinceStart) => Drags++;

        protected override void OnRightDragEndAction() => Ends++;
    }

    private static (ControlTestHarness Harness, RightDragElement Element) BeginDrag()
    {
        var harness = new ControlTestHarness();
        harness.Pool.RegisterFactory(() => new RightDragElement(TestElementServices.For(harness.Pool, TestFonts.Shared)));
        var element = harness.AddRoot<RightDragElement>(new Vector2(0, 0), new Vector2(300, 200));
        harness.HoldRight(new Point(50, 50));
        harness.HoldRight(new Point(90, 50));
        return (harness, element);
    }

    [TestMethod]
    public void ARightDrag_IsGivenToTheElementItBeganOn_UntilItsRelease()
    {
        var (harness, element) = BeginDrag();
        var dragsBefore = element.Drags;

        harness.HoldRight(new Point(120, 50));
        harness.Release();

        Assert.IsGreaterThan(dragsBefore, element.Drags);
        Assert.AreEqual(1, element.Ends);
    }

    [TestMethod]
    public void AnElementClosedMidDrag_AndPooledAgain_IsNotDragged()
    {
        var (harness, element) = BeginDrag();
        harness.Layers.Remove(UiLayer.DynamicHud, element);
        harness.Pool.CloseElement(element);
        var reused = harness.AddRoot<RightDragElement>(new Vector2(0, 0), new Vector2(300, 200));
        Assert.AreSame(element, reused, "Precondition: the pool hands the same instance out again.");
        var dragsBefore = reused.Drags;

        harness.HoldRight(new Point(120, 50));
        harness.Release();

        Assert.AreEqual(dragsBefore, reused.Drags);
        Assert.AreEqual(0, reused.Ends);
    }
}
