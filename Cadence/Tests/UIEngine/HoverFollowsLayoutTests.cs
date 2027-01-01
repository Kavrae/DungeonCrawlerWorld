using Microsoft.Xna.Framework;
using UIEngine.UI;

namespace Cadence.Tests.UIEngine;

/// <summary>With the mouse still, the hover moves to whatever a layout change puts under it.</summary>
[TestClass]
[DoNotParallelize]
public sealed class HoverFollowsLayoutTests
{
    private const int RowHeight = 20;

    private static (Window Column, List<TextWindow> Rows) AddColumn(ControlTestHarness harness)
    {
        var column = harness.Pool.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(100, 100), Size = new Vector2(200, 160), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = false, CanUserScrollVertical = true },
        });
        column.Initialize();
        harness.Layers.Add(UiLayer.DynamicHud, column);

        List<TextWindow> rows = [];
        for (var index = 0; index < 20; index++)
        {
            var row = harness.Pool.CreateElement<TextWindow>(column, new ElementOptions
            {
                Layout = new ElementLayoutOptions { Size = new Vector2(120, RowHeight), MaximumSize = new Vector2(120, 10_000), DisplayMode = ElementDisplayMode.Fixed },
                Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false },
                Text = new TextOptions { Text = $"Row {index}" },
            });
            column.AddChild(row);
            rows.Add(row);
        }

        return (column, rows);
    }

    private static int HoveredIndex(List<TextWindow> rows) => rows.IndexOf(rows.Single(static row => row.IsPointerOver));

    [TestMethod]
    public void ARowAboveGrowing_MovesTheHoverToTheRowNowThere()
    {
        var harness = new ControlTestHarness();
        var (_, rows) = AddColumn(harness);
        harness.MoveTo(rows[4].Rectangle.Center);
        Assert.AreEqual(4, HoveredIndex(rows));

        rows[0].SetSize(new Vector2(120, RowHeight * 3));
        harness.Frame();

        Assert.AreEqual(2, HoveredIndex(rows));
    }

    [TestMethod]
    public void ScrollingFromCode_MovesTheHoverToTheRowNowThere()
    {
        var harness = new ControlTestHarness();
        var (column, rows) = AddColumn(harness);
        harness.MoveTo(rows[1].Rectangle.Center);

        column.ScrollBy(new Vector2(0, RowHeight * 5));
        harness.Frame();

        Assert.AreEqual(6, HoveredIndex(rows));
    }

    [TestMethod]
    public void AWindowMovedFromCode_IsHoveredOnlyWhereItNowIs()
    {
        var harness = new ControlTestHarness();
        var (column, rows) = AddColumn(harness);
        harness.MoveTo(rows[3].Rectangle.Center);

        column.SetRelativePosition(column.RelativePosition + new Vector2(0, RowHeight));
        harness.Frame();
        Assert.AreEqual(2, HoveredIndex(rows));

        column.SetRelativePosition(new Vector2(800, 800));
        harness.Frame();
        Assert.IsFalse(column.IsPointerOver);
        Assert.IsFalse(rows.Exists(static row => row.IsPointerOver));
    }

    [TestMethod]
    public void ALayoutPassThatMovesNothing_OrAHiddenElement_LeavesTheTreeVersion()
    {
        var harness = new ControlTestHarness();
        var (column, rows) = AddColumn(harness);
        var hidden = harness.AddRoot<Window>(new Vector2(500, 500), new Vector2(50, 50));
        hidden.IsVisible = false;
        var version = Element.TreeVersion;

        rows[2].SetSize(new Vector2(120, RowHeight));
        column.SetBounds(column.RelativePosition, column.CurrentSize);
        hidden.SetRelativePosition(new Vector2(600, 600));
        Assert.AreEqual(version, Element.TreeVersion);

        rows[2].SetSize(new Vector2(120, RowHeight + 1));
        Assert.AreNotEqual(version, Element.TreeVersion);
    }
}
