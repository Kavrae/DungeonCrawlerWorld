using Microsoft.Xna.Framework;
using UIEngine.Geometry;
using UIEngine.UI;

namespace Presentation.UI.Trade;

/// <summary>Where a trade's three windows sit, side by side with their tops aligned: the player's inventory, the trade window, the shop.</summary>
/// <remarks>The trade window is as near the middle of the screen as leaves room for the other two at its sides. When the three don't fit across the screen, the trade window and the shop stay clear of each other and cover part of the inventory.</remarks>
public readonly record struct TradeWindowRow(Vector2 Inventory, Vector2 Trade, Vector2 Shop)
{
    public static TradeWindowRow Plan(Vector2 screenSize, Vector2 inventorySize, Vector2 tradeSize, Vector2 shopSize)
    {
        const float gap = WindowCascadePlacement.Gap;
        var centred = (screenSize - tradeSize) / 2f;
        var leftmost = inventorySize.X + gap;
        var rightmost = screenSize.X - shopSize.X - gap - tradeSize.X;
        var tradeX = MathF.Min(MathF.Max(centred.X, leftmost), rightmost);

        var trade = RectangleClamp.ClampInside(new Vector2(tradeX, centred.Y), tradeSize, screenSize);
        return new TradeWindowRow(
            RectangleClamp.ClampInside(new Vector2(trade.X - gap - inventorySize.X, trade.Y), inventorySize, screenSize),
            trade,
            RectangleClamp.ClampInside(new Vector2(trade.X + tradeSize.X + gap, trade.Y), shopSize, screenSize));
    }
}
