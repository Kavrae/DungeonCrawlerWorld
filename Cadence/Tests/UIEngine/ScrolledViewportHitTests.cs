using Microsoft.Xna.Framework;
using UIEngine.Input;
using UIEngine.UI;

namespace Cadence.Tests.UIEngine;

/// <summary>A scrolled element's children are hit only inside its viewport, where they are drawn.</summary>
[TestClass]
[DoNotParallelize]
public sealed class ScrolledViewportHitTests
{
    private const int RowHeight = 20;

    /// <summary>Five whole rows and half of the sixth.</summary>
    private const int ScrolledBy = 110;

    private static (Window Column, List<TextWindow> Rows) AddScrolledColumn(ControlTestHarness harness, bool canUserMove = false, bool canUserResize = false)
    {
        var column = harness.Pool.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(100, 100), Size = new Vector2(200, 160), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = true, TitleText = "Details", CanUserScrollVertical = true, CanUserMove = canUserMove, CanUserResize = canUserResize },
        });
        column.Initialize();
        harness.Layers.Add(UiLayer.DynamicHud, column);

        var rows = AddRows(harness, column);
        column.ScrollBy(new Vector2(0, ScrolledBy));
        return (column, rows);
    }

    private static List<TextWindow> AddRows(ControlTestHarness harness, Window parent)
    {
        List<TextWindow> rows = [];
        for (var index = 0; index < 20; index++)
        {
            var row = harness.Pool.CreateElement<TextWindow>(parent, new ElementOptions
            {
                Layout = new ElementLayoutOptions { Size = new Vector2(120, RowHeight), MaximumSize = new Vector2(120, 10_000), DisplayMode = ElementDisplayMode.Fixed },
                Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false },
                Text = new TextOptions { Text = $"Row {index}" },
            });
            parent.AddChild(row);
            rows.Add(row);
        }

        return rows;
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OutsideTheViewport_TheWindowIsHit_NeverARowScrolledThere(bool canUserMove)
    {
        var (column, rows) = AddScrolledColumn(new ControlTestHarness(), canUserMove);
        var viewport = column.ContentRectangle;
        var x = viewport.Left + 20;
        Assert.IsTrue(rows.Exists(row => row.Rectangle.Contains(x, column.Rectangle.Top)), "A hidden row lies behind the title bar.");
        Assert.IsTrue(rows.Exists(row => row.Rectangle.Contains(x, viewport.Bottom)), "A hidden row lies behind the bottom edge.");

        for (var y = column.Rectangle.Top; y < column.Rectangle.Bottom; y++)
        {
            if (y < viewport.Top || y >= viewport.Bottom)
            {
                Assert.AreSame(column, column.TryHitTestInteraction(new Point(x, y)).Element, $"At {y}, with the viewport {viewport}.");
            }
        }
    }

    [TestMethod]
    public void ARowPartlyScrolledOut_IsHitOnlyWhereItShows()
    {
        var (column, rows) = AddScrolledColumn(new ControlTestHarness());
        var viewport = column.ContentRectangle;
        var firstShown = rows.Single(row => row.Rectangle.Top < viewport.Top && row.Rectangle.Bottom > viewport.Top);
        var x = viewport.Left + 20;

        Assert.AreSame(firstShown, column.TryHitTestInteraction(new Point(x, viewport.Top)).Element);
        Assert.AreSame(column, column.TryHitTestInteraction(new Point(x, viewport.Top - 1)).Element);

        var lastShown = rows.Single(row => row.Rectangle.Contains(x, viewport.Bottom - 1));
        Assert.AreSame(lastShown, column.TryHitTestInteraction(new Point(x, viewport.Bottom - 1)).Element);
    }

    [TestMethod]
    public void ClickingTheTitleBarOverAHiddenRow_NeitherHoversNorClicksIt()
    {
        var harness = new ControlTestHarness();
        var (column, rows) = AddScrolledColumn(harness);
        var clicks = 0;
        foreach (var row in rows)
        {
            row.Clicked += _ => clicks++;
        }

        harness.Click(new Point(column.ContentRectangle.Left + 20, column.Rectangle.Top + 8));
        Assert.AreEqual(0, clicks);
        Assert.IsTrue(column.IsPointerOver);
        Assert.IsFalse(rows.Exists(static row => row.IsPointerOver));

        harness.Click(new Point(column.ContentRectangle.Left + 20, column.ContentRectangle.Center.Y));
        Assert.AreEqual(1, clicks, "A row that shows still takes its click.");
    }

    [TestMethod]
    public void ANestedScroller_IsClippedByItsOwnViewportAndItsParents()
    {
        var harness = new ControlTestHarness();
        var outer = harness.AddRoot<Window>(new Vector2(100, 100), new Vector2(300, 200), chrome: new ElementChromeOptions { ShowBorder = true, ShowTitle = false, CanUserScrollVertical = true });
        var inner = harness.Pool.CreateElement<Window>(outer, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0, 120), Size = new Vector2(200, 160), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = true, TitleText = "Inner", CanUserScrollVertical = true },
        });
        outer.AddChild(inner);
        var rows = AddRows(harness, inner);
        inner.ScrollBy(new Vector2(0, ScrolledBy));
        var x = inner.ContentRectangle.Left + 20;

        Assert.AreSame(inner, outer.TryHitTestInteraction(new Point(x, inner.Rectangle.Top + 8)).Element, "The inner title bar.");
        Assert.IsGreaterThan(outer.ContentRectangle.Bottom, inner.ContentRectangle.Bottom, "The inner viewport reaches past the outer one.");
        Assert.AreSame(outer, outer.TryHitTestInteraction(new Point(x, outer.ContentRectangle.Bottom)).Element, "Below the outer viewport.");
        Assert.Contains(outer.TryHitTestInteraction(new Point(x, outer.ContentRectangle.Bottom - 1)).Element, rows, "The last line both show.");
    }

    [TestMethod]
    public void TheScrollbarAndTheResizeEdge_AreHitAsBefore()
    {
        var (column, _) = AddScrolledColumn(new ControlTestHarness(), canUserResize: true);

        var thumb = column.TryHitTestInteraction(column.VerticalScrollbarThumbRectangle.Center);
        Assert.AreEqual(ScrollbarPart.VerticalThumb, thumb.ScrollbarPart);
        Assert.AreSame(column, thumb.Element);

        var bottomEdge = column.TryHitTestInteraction(new Point(column.Rectangle.Center.X, column.Rectangle.Bottom - 1));
        Assert.AreEqual(ElementDragInteractionKind.Resize, bottomEdge.Kind);
        Assert.AreSame(column, bottomEdge.Element);
    }
}
