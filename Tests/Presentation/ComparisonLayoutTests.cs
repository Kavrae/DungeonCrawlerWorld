using Microsoft.Xna.Framework;
using Presentation.UI.Chrome;
using Presentation.UI.Details;

namespace Tests.Presentation;

/// <summary>Where a comparison puts the grid windows and the Comparison window (ComparisonLayout.Plan), with no windows built.</summary>
[TestClass]
public sealed class ComparisonLayoutTests
{
    private static readonly Vector2 Screen = new(1600, 900);
    private static readonly Rectangle Area = ComparisonChrome.UsableArea(Screen);
    private static readonly Vector2 GridWindow = new(613, ComparisonChrome.GridWindowHeight(ComparisonChrome.MinimumGridRows + 10));
    private const float ComparisonWidth = 613 * 2 + 16 + 16;

    /// <summary>The height that holds the Comparison window's budget under grid windows of gridRows rows, and no more.</summary>
    private static int HeightFor(int gridRows) => (int)MathF.Ceiling(ComparisonChrome.GridWindowHeight(gridRows) + ComparisonChrome.Gap + ComparisonChrome.HeightBudget);

    [TestMethod]
    public void OneGridWindow_IsCentredAlongTheTop_AndTheComparisonCentredBelowIt()
    {
        var plan = ComparisonLayout.Plan(Screen, Area, ComparisonWidth, [GridWindow]);

        var grid = plan.GridWindows[0]!.Value;
        Assert.AreEqual(Area.Top, grid.Top);
        Assert.AreEqual(Screen.X / 2f, grid.Center.X, 1f);
        Assert.AreEqual(grid.Bottom + ComparisonChrome.Gap, plan.ComparisonPosition.Y);
        Assert.AreEqual((Screen.X - ComparisonWidth) / 2f, plan.ComparisonPosition.X, 1f);
    }

    [TestMethod]
    public void TwoGridWindows_SitSideBySide_CentredTogether_AtTheSameHeight()
    {
        var plan = ComparisonLayout.Plan(Screen, Area, ComparisonWidth, [GridWindow, GridWindow]);

        var left = plan.GridWindows[0]!.Value;
        var right = plan.GridWindows[1]!.Value;
        Assert.AreEqual(left.Right + (int)ComparisonChrome.Gap, right.Left);
        Assert.AreEqual(left.Top, right.Top);
        Assert.AreEqual(left.Height, right.Height);
        Assert.AreEqual(Screen.X / 2f, (left.Left + right.Right) / 2f, 1f);
    }

    [TestMethod]
    public void WithRoomForTheMinimumRowsAndTheBudget_BothFit()
    {
        var area = new Rectangle(50, 20, 1500, HeightFor(ComparisonChrome.MinimumGridRows));
        var plan = ComparisonLayout.Plan(Screen, area, ComparisonWidth, [GridWindow]);

        Assert.AreEqual(ComparisonChrome.GridWindowHeight(ComparisonChrome.MinimumGridRows), plan.GridWindows[0]!.Value.Height, 1f);
        Assert.IsGreaterThanOrEqualTo(ComparisonChrome.HeightBudget, plan.ComparisonMaximumHeight);
        Assert.AreEqual(area.Bottom, plan.ComparisonPosition.Y + plan.ComparisonMaximumHeight, 1f);
    }

    [TestMethod]
    public void WithLessRoomThanThat_TheGridsKeepTheMinimumRows()
    {
        var area = new Rectangle(50, 20, 1500, HeightFor(ComparisonChrome.MinimumGridRows) - 100);
        var plan = ComparisonLayout.Plan(Screen, area, ComparisonWidth, [GridWindow]);

        Assert.AreEqual(ComparisonChrome.GridWindowHeight(ComparisonChrome.MinimumGridRows), plan.GridWindows[0]!.Value.Height, 1f);
    }

    [TestMethod]
    public void ATallerArea_GivesTheGridsMoreRows_InWholeRows()
    {
        const int rows = ComparisonChrome.MinimumGridRows + 2;
        var area = new Rectangle(50, 20, 1500, HeightFor(rows) + (int)(ComparisonChrome.GridRowHeight / 2));
        var plan = ComparisonLayout.Plan(Screen, area, ComparisonWidth, [GridWindow]);

        Assert.AreEqual(ComparisonChrome.GridWindowHeight(rows), plan.GridWindows[0]!.Value.Height, 1f);
    }

    [TestMethod]
    public void AGridWindowNeverGrows_PastItsOwnHeight()
    {
        var small = new Vector2(300, 200);
        var plan = ComparisonLayout.Plan(Screen, Area, ComparisonWidth, [small]);

        Assert.AreEqual(200, plan.GridWindows[0]!.Value.Height);
    }

    [TestMethod]
    public void AWindowTheRowHasNoRoomFor_IsLeftWhereItIs()
    {
        var plan = ComparisonLayout.Plan(Screen, Area, ComparisonWidth, [GridWindow, GridWindow, GridWindow]);

        Assert.IsNotNull(plan.GridWindows[0]);
        Assert.IsNotNull(plan.GridWindows[1]);
        Assert.IsNull(plan.GridWindows[2]);
    }

    [TestMethod]
    public void NothingIsPlacedOverTheHotbarOrTheSidebar()
    {
        var plan = ComparisonLayout.Plan(Screen, Area, ComparisonWidth, [GridWindow, GridWindow]);
        var sidebarRight = MenuSidebarChrome.Position.X + global::Presentation.UI.Content.HotbarContent.MenuSidebarSize.X;
        var hotbarTop = global::Presentation.UI.Content.HotbarContent.ComputeBottomCenteredPosition(global::Presentation.UI.Content.HotbarContent.MaximumSize, Screen).Y;

        foreach (var grid in plan.GridWindows)
        {
            Assert.IsGreaterThan(sidebarRight, (float)grid!.Value.Left);
            Assert.IsLessThanOrEqualTo(hotbarTop, (float)grid.Value.Bottom);
        }

        Assert.IsGreaterThan(sidebarRight, plan.ComparisonPosition.X);
        Assert.IsLessThanOrEqualTo(hotbarTop, plan.ComparisonPosition.Y + plan.ComparisonMaximumHeight);
    }

    [TestMethod]
    public void TheWidestWindowIsNarrowed_SoTheOthersFitBesideIt()
    {
        var inventory = new Vector2(ComparisonChrome.MinimumNarrowedGridWindowWidth + 200, 500);
        var trade = new Vector2(180, 500);
        var shop = new Vector2(467, 400);
        var area = new Rectangle(50, 20, (int)(inventory.X + trade.X + shop.X), 800);

        var plan = ComparisonLayout.Plan(new Vector2(area.Width + 100, 900), area, ComparisonWidth, [inventory, trade, shop]);

        Assert.IsLessThan((int)inventory.X, plan.GridWindows[0]!.Value.Width);
        Assert.AreEqual((int)trade.X, plan.GridWindows[1]!.Value.Width);
        Assert.AreEqual((int)shop.X, plan.GridWindows[2]!.Value.Width);
        Assert.IsGreaterThanOrEqualTo(area.Left, plan.GridWindows[0]!.Value.Left);
        Assert.IsLessThanOrEqualTo(area.Right, plan.GridWindows[2]!.Value.Right);
    }

    [TestMethod]
    public void WithNoGridWindows_TheComparisonStartsAtTheTop()
    {
        var plan = ComparisonLayout.Plan(Screen, Area, ComparisonWidth, []);

        Assert.AreEqual(Area.Top, plan.ComparisonPosition.Y);
    }

    [TestMethod]
    public void TheRequiredWindow_IsTakenFirst_ButTheRowKeepsTheGivenOrder()
    {
        var plan = ComparisonLayout.Plan(Screen, Area, ComparisonWidth, [GridWindow, GridWindow, GridWindow], requiredIndex: 2);

        Assert.IsNotNull(plan.GridWindows[0]);
        Assert.IsNull(plan.GridWindows[1]);
        Assert.IsNotNull(plan.GridWindows[2]);
        Assert.IsLessThan(plan.GridWindows[2]!.Value.Left, plan.GridWindows[0]!.Value.Left);
    }
}
