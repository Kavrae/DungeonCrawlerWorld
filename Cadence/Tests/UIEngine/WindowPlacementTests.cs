using System.Globalization;
using Microsoft.Xna.Framework;
using UIEngine.UI;

namespace Cadence.Tests.UIEngine;

/// <summary>A window's saved place as text.</summary>
[TestClass]
public sealed class WindowPlacementTests
{
    private static readonly CultureInfo CultureWithCommaDecimals = CultureInfo.GetCultureInfo("de-DE");

    private static IEnumerable<object[]> Placements =>
    [
        [new WindowPlacement(new Point(300, 150), null), "300,150"],
        [new WindowPlacement(null, new Point(1100, 600)), "1100x600"],
        [new WindowPlacement(new Point(-5, 0), new Point(1100, 600)), "-5,0 1100x600"],
    ];

    [TestMethod]
    [DynamicData(nameof(Placements))]
    public void APlacement_IsWrittenAndReadBack_WhateverTheCulture(WindowPlacement placement, string text)
    {
        Assert.AreEqual(text, placement.ToString());
        Assert.AreEqual(text, Convert.ToString(placement, CultureWithCommaDecimals));
        Assert.AreEqual(placement, WindowPlacement.Parse(text, CultureWithCommaDecimals));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("300")]
    [DataRow("300,")]
    [DataRow("3.5,2")]
    [DataRow("0x600")]
    [DataRow("-100x600")]
    [DataRow("300,150 0x600")]
    [DataRow("1100x600 300,150")]
    [DataRow("300,150 300,150")]
    [DataRow("300,150 1100x600 1")]
    [DataRow("99999999999,1")]
    public void AnythingElse_IsRejected(string? text)
    {
        Assert.IsFalse(WindowPlacement.TryParse(text, CultureInfo.InvariantCulture, out var placement));
        Assert.AreEqual(default, placement);
    }

    [TestMethod]
    public void With_TakesOnlyWhatChanged_InWholePixels()
    {
        var moved = default(WindowPlacement).With(PlacementChange.Position, new Vector2(10.6f, 20.2f), new Vector2(300, 200));
        Assert.AreEqual(new WindowPlacement(new Point(11, 20), null), moved);

        var resizedToo = moved.With(PlacementChange.Size, new Vector2(99, 99), new Vector2(300, 200));
        Assert.AreEqual(new WindowPlacement(new Point(11, 20), new Point(300, 200)), resizedToo);
    }
}
