using Microsoft.Xna.Framework;
using UIEngine.UI;

namespace Cadence.Tests.UIEngine;

[TestClass]
[DoNotParallelize]
public sealed class LayoutBatchTests
{
    private const float RowHeight = 20f;

    private sealed class ArrangeCountingElement(ElementServices services)
        : Element(services)
    {
        public int ArrangeCount { get; set; }

        protected override void RecalculateHeaderExtras()
        {
            ArrangeCount++;
            base.RecalculateHeaderExtras();
        }
    }

    private static ElementPoolService CreatePool()
    {
        var pool = TestElementPoolServiceFactory.Create(TestFonts.Shared);
        pool.RegisterFactory(() => new ArrangeCountingElement(TestElementServices.For(pool)));
        return pool;
    }

    private static Window CreateColumn(ElementPoolService pool, ElementDisplayMode displayMode = ElementDisplayMode.Fixed)
    {
        var column = pool.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
            Layout = new ElementLayoutOptions { Size = new Vector2(200, 100), DisplayMode = displayMode },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserScrollVertical = displayMode == ElementDisplayMode.Fixed },
        });
        column.Initialize();
        return column;
    }

    private static List<ArrangeCountingElement> AddRows(ElementPoolService pool, Window column, int rowCount)
    {
        var rows = new List<ArrangeCountingElement>();
        for (var index = 0; index < rowCount; index++)
        {
            var row = pool.CreateElement<ArrangeCountingElement>(column, new ElementOptions
            {
                Layout = new ElementLayoutOptions { Size = new Vector2(150, RowHeight + index % 3), DisplayMode = ElementDisplayMode.Fixed },
                Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false },
            });
            column.AddChild(row);
            rows.Add(row);
        }

        return rows;
    }

    private static void ResizeRows(List<ArrangeCountingElement> rows)
    {
        foreach (var row in rows)
        {
            row.SetFixedSize(new Vector2(120, row.CurrentSize.Y + 1));
        }
    }

    [TestMethod]
    [DataRow(ElementDisplayMode.Fixed)]
    [DataRow(ElementDisplayMode.WrapContent)]
    public void ABatch_EndsWhereTheSameCallsWithoutOneDo(ElementDisplayMode displayMode)
    {
        var pool = CreatePool();
        var unbatched = CreateColumn(pool, displayMode);
        var batched = CreateColumn(pool, displayMode);

        var unbatchedRows = AddRows(pool, unbatched, 20);
        ResizeRows(unbatchedRows);
        unbatched.RemoveChild(unbatchedRows[4]);

        List<ArrangeCountingElement> batchedRows;
        using (batched.BeginLayoutBatch())
        {
            batchedRows = AddRows(pool, batched, 20);
        }

        using (batched.BeginLayoutBatch())
        {
            ResizeRows(batchedRows);
            batched.RemoveChild(batchedRows[4]);
        }

        CollectionAssert.AreEqual(unbatched.ChildElements.Select(row => row.AbsolutePosition).ToArray(), batched.ChildElements.Select(row => row.AbsolutePosition).ToArray());
        Assert.AreEqual(unbatched.CurrentSize, batched.CurrentSize);
        Assert.AreEqual(unbatched.ContentSize, batched.ContentSize);
        Assert.AreEqual(unbatched.MaxScrollOffset, batched.MaxScrollOffset);
        Assert.AreEqual(unbatched.ShowVerticalScrollbar, batched.ShowVerticalScrollbar);
    }

    [TestMethod]
    public void AddingAndResizingInABatch_ArrangesEachRowAFixedNumberOfTimes_HoweverManyThereAre()
    {
        var pool = CreatePool();

        int MostArrangesOfOneRow(int rowCount)
        {
            var column = CreateColumn(pool);
            List<ArrangeCountingElement> rows;
            using (column.BeginLayoutBatch())
            {
                rows = AddRows(pool, column, rowCount);
            }

            using (column.BeginLayoutBatch())
            {
                ResizeRows(rows);
            }

            return rows.Max(static row => row.ArrangeCount);
        }

        Assert.AreEqual(MostArrangesOfOneRow(10), MostArrangesOfOneRow(200));
    }

    [TestMethod]
    public void NestedBatches_LayOutOnlyWhenTheOutermostEnds()
    {
        var pool = CreatePool();
        var column = CreateColumn(pool);
        List<ArrangeCountingElement> rows;

        using (column.BeginLayoutBatch())
        {
            using (column.BeginLayoutBatch())
            {
                rows = AddRows(pool, column, 20);
            }

            Assert.AreEqual(Vector2.Zero, column.MaxScrollOffset);
        }

        Assert.IsGreaterThan(0f, column.MaxScrollOffset.Y);
        Assert.AreEqual(rows[0].CurrentSize.Y, rows[1].RelativePosition.Y);
    }

    [TestMethod]
    public void ClearingAndRefillingAScrolledColumnInABatch_StartsItFromTheTop()
    {
        var pool = CreatePool();
        var column = CreateColumn(pool);
        AddRows(pool, column, 20);
        column.ScrollBy(new Vector2(0, 60));
        Assert.AreEqual(60f, column.ScrollOffset.Y);

        using (column.BeginLayoutBatch())
        {
            pool.CloseAllChildren(column);
            AddRows(pool, column, 20);
        }

        Assert.AreEqual(0f, column.ScrollOffset.Y);
        Assert.AreEqual(column.ContentAbsolutePosition, column.ChildElements[0].AbsolutePosition);
    }
}
