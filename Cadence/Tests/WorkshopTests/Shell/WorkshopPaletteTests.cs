using Microsoft.Xna.Framework;
using Workshop.Palettes;

namespace Cadence.Tests.WorkshopTests.Shell;

[TestClass]
public sealed class WorkshopPaletteTests
{
    [TestMethod]
    public void SelectedRowHandle_StandsOutFromEveryHeadingAndItsGrip()
    {
        Assert.IsGreaterThanOrEqualTo(3.0, ContrastBetween(WorkshopPalette.SelectedRowHandle, WorkshopColors.Header));
        Assert.IsGreaterThanOrEqualTo(3.0, ContrastBetween(WorkshopPalette.SelectedRowHandle, WorkshopPalette.SelectedRowHeading));
        Assert.IsGreaterThanOrEqualTo(3.0, ContrastBetween(WorkshopPalette.SelectedRowHandle, WorkshopPalette.SelectedRowHandleGrip));
    }

    [TestMethod]
    public void SelectedRowHeading_KeepsItsTextReadable()
    {
        Assert.IsGreaterThanOrEqualTo(4.5, ContrastBetween(WorkshopPalette.SelectedRowHeading, WorkshopColors.Text));
        Assert.IsGreaterThanOrEqualTo(4.5, ContrastBetween(WorkshopPalette.SelectedRowHeading, WorkshopColors.Error));
        Assert.IsGreaterThanOrEqualTo(4.5, ContrastBetween(WorkshopPalette.SelectedRowHeading, WorkshopColors.Warning));
    }

    private static double ContrastBetween(Color first, Color second)
    {
        var (firstLuminance, secondLuminance) = (LuminanceOf(first), LuminanceOf(second));
        return (Math.Max(firstLuminance, secondLuminance) + 0.05) / (Math.Min(firstLuminance, secondLuminance) + 0.05);
    }

    private static double LuminanceOf(Color color) => 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);

    private static double Linear(byte channel)
    {
        var value = channel / 255.0;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }
}
