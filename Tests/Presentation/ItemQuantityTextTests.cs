using Microsoft.Xna.Framework;
using Presentation.Rendering;
using Presentation.UI.Content;
using UIEngine.UI;

namespace Tests.Presentation;

/// <summary>The one size and place a stack's count is drawn at, whatever holds it.</summary>
[TestClass]
[DoNotParallelize]
public sealed class ItemQuantityTextTests
{
    [TestMethod]
    public void TheWidestCount_FitsAnInventoryCell_AndAHotbarSlot()
    {
        var font = ItemIconRenderer.QuantityFontFor(TestFonts.Shared, InventoryGridContent.CellSize);

        Assert.IsLessThanOrEqualTo(InventoryGridContent.CellSize.X, font.MeasureString("0000").X);
        Assert.IsLessThan(HotbarContent.SlotSize.X, font.MeasureString("0000").X);
    }

    [TestMethod]
    public void ACountsFont_IsLargerThanAKeyLabels()
    {
        var font = ItemIconRenderer.QuantityFontFor(TestFonts.Shared, InventoryGridContent.CellSize);

        Assert.IsGreaterThan(HotkeyKeyLabel.FontFrom(TestFonts.Shared).LineHeight, font.LineHeight);
    }

    [TestMethod]
    public void ACount_LinesUpWithTheKeyAtTheLeft_AndClearsAGlowFadingInwardFromTheBottom()
    {
        var content = new Rectangle(2, 2, 36, 36);
        var textSize = new Vector2(18, 12);

        var shadow = ItemIconRenderer.BottomAlignedPosition(textSize, new Vector2(content.X, content.Y), new Vector2(content.Width, content.Height), alignRight: false);
        var digits = shadow + ItemIconRenderer.QuantityShadowOffset;

        Assert.AreEqual(HotkeyKeyLabel.Padding.X, digits.X - content.X);
        Assert.AreEqual(GlowRenderer.FadeRingCount, content.Bottom - (digits.Y + textSize.Y));
    }

    [TestMethod]
    public void ACountTooWideForThatInset_MovesLeft_ToStayInsideTheCell()
    {
        var position = ItemIconRenderer.BottomAlignedPosition(new Vector2(34, 12), Vector2.Zero, new Vector2(36, 36), alignRight: false);

        Assert.AreEqual(2f, position.X);
    }
}
