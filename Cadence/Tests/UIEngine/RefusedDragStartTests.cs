using Microsoft.Xna.Framework;
using UIEngine.Input;
using UIEngine.UI;

namespace Cadence.Tests.UIEngine;

/// <summary>A press on something a drop handler refuses to let start a drag, through a real UiInputController.</summary>
[TestClass]
[DoNotParallelize]
public sealed class RefusedDragStartTests
{
    private sealed class Source : IContentDragSource
    {
        public bool TryBeginContentDrag(Point pressPosition, KeyModifiers modifiers, out ContentDragStart start)
        {
            start = new ContentDragStart("payload", Vector2.One);
            return true;
        }
    }

    private sealed class RefusingHandler : IContentDropHandler
    {
        public List<string> Heard { get; } = [];

        public bool AllowsDragStart(object payload) => false;

        public void OnDragStartRefused(object payload) => Heard.Add($"refused {payload}");

        public void OnDragStarted(object payload) => Heard.Add("started");

        public bool TryDrop(object payload, object? dropTarget, Point position) => false;
    }

    [TestMethod]
    public void IsAnnouncedOncePerPress_AndOnlyOnceThePressIsADrag()
    {
        var harness = new ControlTestHarness();
        var handler = new RefusingHandler();
        harness.Input.AddContentDropHandler(handler);
        var window = harness.AddRoot<Window>(new Vector2(100, 100), new Vector2(200, 200), static window => window.DragSource = new Source());
        var center = window.Rectangle.Center;

        harness.Click(center);
        harness.MoveTo(center + new Point(50, 0));
        Assert.IsEmpty(handler.Heard, "A click, and moving after it, is no attempt to drag.");

        harness.Hold(center);
        harness.MoveHeld(center + new Point(50, 0));
        harness.MoveHeld(center + new Point(60, 0));
        harness.Release();

        CollectionAssert.AreEqual(new[] { "refused payload" }, handler.Heard);
    }
}
