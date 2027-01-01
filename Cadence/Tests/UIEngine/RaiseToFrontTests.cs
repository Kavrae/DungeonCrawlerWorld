using Microsoft.Xna.Framework;
using UIEngine.UI;

namespace Cadence.Tests.UIEngine;

/// <summary>A press raises the windows around what it hits that the user can move or resize. Nothing else changes its place in its parent, which is the order Tab walks and the order a tiled parent lays out in.</summary>
[TestClass]
[DoNotParallelize]
public sealed class RaiseToFrontTests
{
    private static readonly Vector2 RowSize = new(200, 24);

    private static (Window List, List<TextWindow> Rows) BuildList(ControlTestHarness harness, ChildElementTileMode tileMode, bool canUserMove = false, bool canUserResize = false)
    {
        var list = harness.Pool.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = tileMode },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(50, 50), Size = new Vector2(220, 200), MaximumSize = ControlTestHarness.ScreenSize, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false },
        });
        list.Initialize();
        harness.Layers.Add(UiLayer.DynamicHud, list);

        var rows = new List<TextWindow>();
        for (var index = 0; index < 3; index++)
        {
            var row = harness.Pool.CreateElement<TextWindow>(list, new ElementOptions
            {
                Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0, index * RowSize.Y), Size = RowSize, MinimumSize = RowSize, MaximumSize = RowSize, DisplayMode = ElementDisplayMode.Fixed },
                Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false, CanUserMove = canUserMove, CanUserResize = canUserResize },
                Text = new TextOptions { Text = $"Row {index}" },
            });
            list.AddChild(row);
            rows.Add(row);
        }

        return (list, rows);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void PressingARowOfAVerticalList_KeepsItWhereItIs_WhenTheListIsArrangedAgain(bool canUserMove)
    {
        var harness = new ControlTestHarness();
        var (list, rows) = BuildList(harness, ChildElementTileMode.Vertical, canUserMove);

        harness.Click(rows[0]);
        list.SetSize(new Vector2(220, 210));

        CollectionAssert.AreEqual(rows, list.ChildElements.ToList());
        Assert.IsLessThan(rows[1].RelativePosition.Y, rows[0].RelativePosition.Y);
    }

    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public void PressingAFloatingChildTheUserCanMoveOrResize_RaisesItToTheFront(bool canUserMove, bool canUserResize)
    {
        var harness = new ControlTestHarness();
        var (list, rows) = BuildList(harness, ChildElementTileMode.Floating, canUserMove, canUserResize);

        harness.Click(rows[0]);

        Assert.AreSame(rows[0], list.ChildElements[^1]);
    }

    [TestMethod]
    public void PressingAFixedFloatingChild_KeepsItWhereItIs()
    {
        var harness = new ControlTestHarness();
        var (list, rows) = BuildList(harness, ChildElementTileMode.Floating);

        harness.Click(rows[0]);

        CollectionAssert.AreEqual(rows, list.ChildElements.ToList());
    }

    [TestMethod]
    public void PressingInsideAMovableChild_RaisesTheMovableChild()
    {
        var harness = new ControlTestHarness();
        var parent = harness.AddRoot<Window>(new Vector2(50, 50), new Vector2(400, 300));
        var movable = CreateChild(harness, parent, Vector2.Zero, canUserMove: true);
        CreateChild(harness, parent, new Vector2(0, 150), canUserMove: true);
        var inside = CreateChild(harness, movable, Vector2.Zero, canUserMove: false);

        harness.Click(inside);

        Assert.AreSame(movable, parent.ChildElements[^1]);
    }

    private static Window CreateChild(ControlTestHarness harness, Window parent, Vector2 position, bool canUserMove)
    {
        var child = harness.Pool.CreateElement<Window>(parent, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = position, Size = new Vector2(100, 100), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserMove = canUserMove },
        });
        parent.AddChild(child);
        return child;
    }
}
