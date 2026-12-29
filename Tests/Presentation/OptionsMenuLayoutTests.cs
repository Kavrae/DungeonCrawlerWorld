using Microsoft.Xna.Framework;
using Presentation.UI.Chrome;
using Presentation.UI.Options;

namespace Tests.Presentation;

[TestClass]
public sealed class OptionsMenuLayoutTests
{
    private static readonly Vector2 ScreenSize = new(1600, 900);
    private static readonly Vector2 MenuSize = new(260, 330);

    [TestMethod]
    public void AWindowThatFitsBesideTheCentredMenu_LeavesItThere()
    {
        var centre = OptionsMenuLayout.Centre(ScreenSize, MenuSize);

        var plan = OptionsMenuLayout.Plan(ScreenSize, centre, MenuSize, new Vector2(560, 400));

        Assert.AreEqual(new Vector2(670, 285), centre);
        Assert.AreEqual(centre, plan.MenuPosition);
        Assert.AreEqual(new Vector2(670 + 260 + OptionsMenuChrome.WindowGap, 250), plan.WindowPosition);
    }

    [TestMethod]
    [DataRow(720, 540)]
    [DataRow(817, 455)]
    [DataRow(968, 455)]
    public void AWiderWindow_MovesTheMenuLeftJustFarEnough(int width, int height)
    {
        var windowSize = new Vector2(width, height);
        var plan = OptionsMenuLayout.Plan(ScreenSize, OptionsMenuLayout.Centre(ScreenSize, MenuSize), MenuSize, windowSize);

        Assert.AreEqual(ScreenSize.X - OptionsMenuChrome.ScreenMargin, plan.WindowPosition.X + width);
        Assert.AreEqual(plan.WindowPosition.X - OptionsMenuChrome.WindowGap, plan.MenuPosition.X + MenuSize.X);
        Assert.IsGreaterThanOrEqualTo(OptionsMenuChrome.ScreenMargin, plan.MenuPosition.X);
        Assert.AreEqual(ScreenSize.Y / 2f, plan.WindowPosition.Y + height / 2f, 1f);
    }

    [TestMethod]
    public void AMenuAlreadyMovedLeft_StaysThereForANarrowerWindow()
    {
        var moved = OptionsMenuLayout.Plan(ScreenSize, OptionsMenuLayout.Centre(ScreenSize, MenuSize), MenuSize, new Vector2(968, 455)).MenuPosition;

        var plan = OptionsMenuLayout.Plan(ScreenSize, moved, MenuSize, new Vector2(560, 400));

        Assert.AreEqual(moved, plan.MenuPosition);
        Assert.AreEqual(moved.X + MenuSize.X + OptionsMenuChrome.WindowGap, plan.WindowPosition.X);
    }

    [TestMethod]
    public void AScreenTooNarrowForBoth_KeepsBothOnIt()
    {
        var screenSize = new Vector2(1000, 400);
        var windowSize = new Vector2(968, 455);

        var plan = OptionsMenuLayout.Plan(screenSize, OptionsMenuLayout.Centre(screenSize, MenuSize), MenuSize, windowSize);

        Assert.AreEqual(OptionsMenuChrome.ScreenMargin, plan.MenuPosition.X);
        Assert.AreEqual(new Vector2(screenSize.X - windowSize.X, 0), plan.WindowPosition);
    }
}
