using Microsoft.Xna.Framework;
using UIEngine.Input;
using UIEngine.UI;

namespace Cadence.Tests.UIEngine;

/// <summary>A click, press or double-click on an element's border is one on the point just inside it.</summary>
[TestClass]
[DoNotParallelize]
public sealed class ElementBorderClickTests
{
    private const int BorderPixels = 2;
    private static readonly Vector2 Position = new(100, 100);
    private static readonly Vector2 Size = new(120, 60);

    private sealed class PositionRecorder(ElementServices services) : Element(services)
    {
        public List<Point> Positions { get; } = [];

        private bool Record(Point position)
        {
            Positions.Add(position);
            return true;
        }

        protected override bool OnContentClickAction(Point mousePosition) => Record(mousePosition);

        protected override bool OnContentPressAction(Point mousePosition, KeyModifiers modifiers) => Record(mousePosition);

        protected override bool OnContentDoubleClickAction(Point mousePosition) => Record(mousePosition);
    }

    private static PositionRecorder AddRecorder(ControlTestHarness harness, bool showBorder = true)
    {
        harness.Pool.RegisterFactory(() => new PositionRecorder(TestElementServices.For(harness.Pool)));
        return harness.AddRoot<PositionRecorder>(Position, Size, chrome: new ElementChromeOptions { ShowBorder = showBorder, BorderSize = new Vector2(BorderPixels) });
    }

    [TestMethod]
    public void APositionOnTheBorder_IsMovedToTheNearestPointInside()
    {
        var element = AddRecorder(new ControlTestHarness());
        var outer = element.Rectangle;
        var topLeft = outer.Location;
        var bottomRight = new Point(outer.Right - 1, outer.Bottom - 1);

        Assert.IsTrue(element.HandleClick(topLeft));
        Assert.IsTrue(element.HandlePress(bottomRight, KeyModifiers.None));
        Assert.IsTrue(element.HandleDoubleClick(new Point(outer.Center.X, outer.Top)));

        CollectionAssert.AreEqual(
            new[]
            {
                new Point(outer.Left + BorderPixels, outer.Top + BorderPixels),
                new Point(outer.Right - 1 - BorderPixels, outer.Bottom - 1 - BorderPixels),
                new Point(outer.Center.X, outer.Top + BorderPixels),
            },
            element.Positions);
    }

    [TestMethod]
    public void APositionInsideTheBorder_OrOutsideTheElement_IsLeftAsItIs()
    {
        var element = AddRecorder(new ControlTestHarness());
        var center = element.Rectangle.Center;

        Assert.IsTrue(element.HandleClick(center));
        Assert.IsFalse(element.HandleClick(new Point(element.Rectangle.Left - 1, center.Y)));
        Assert.IsFalse(element.HandleClick(new Point(element.Rectangle.Right, center.Y)));

        CollectionAssert.AreEqual(new[] { center }, element.Positions);
    }

    [TestMethod]
    public void AnElementWithNoBorder_TakesItsEdgePixelsAsTheyAre()
    {
        var element = AddRecorder(new ControlTestHarness(), showBorder: false);

        Assert.IsTrue(element.HandleClick(element.Rectangle.Location));

        CollectionAssert.AreEqual(new[] { element.Rectangle.Location }, element.Positions);
    }

    [TestMethod]
    public void AButton_IsClickedByItsBorder()
    {
        var harness = new ControlTestHarness();
        var button = harness.AddRoot<Button>(Position, Size);
        var clicks = 0;
        button.Clicked += _ => clicks++;

        harness.Click(button.Rectangle.Location);
        harness.Click(new Point(button.Rectangle.Right - 1, button.Rectangle.Bottom - 1));

        Assert.AreEqual(2, clicks);
    }

    [TestMethod]
    public void AListsLastRow_IsSelectedByTheBorderBelowIt()
    {
        var harness = new ControlTestHarness();
        ListViewRow[] rows = [.. Enumerable.Range(0, 3).Select(static index => new ListViewRow([$"Row {index}"]))];
        var list = harness.AddRoot<ListView>(Position, new Vector2(200, ListView.HeaderHeight + ListView.RowHeight * rows.Length + 2), created =>
        {
            created.ContentPadding = Vector2.Zero;
            created.SetColumns([new ListViewColumn("Name", 120)], showIconColumn: false);
            created.SetRows(rows);
        });

        harness.Click(new Point(list.Rectangle.Center.X, list.Rectangle.Bottom - 1));

        Assert.AreSame(rows[^1], list.SelectedRow);
    }

    [TestMethod]
    public void AResizableWindowsEdge_StillResizes()
    {
        var harness = new ControlTestHarness();
        var window = harness.AddRoot<Window>(Position, Size, chrome: new ElementChromeOptions { ShowBorder = true, CanUserResize = true });

        Assert.AreEqual(ElementDragInteractionKind.Resize, window.TryHitTestInteraction(window.Rectangle.Location).Kind);
    }
}
