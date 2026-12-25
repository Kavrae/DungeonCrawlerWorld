using Game.World;
using Microsoft.Xna.Framework;
using Presentation.UI;
using Presentation.UI.AbilityScores;
using Presentation.UI.Actions;
using Presentation.UI.Content;
using Tests.UIEngine;
using UIEngine.Rendering;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;

namespace Tests.Presentation;

/// <summary>Which highlights each grid cell, currency row and ability score line shows for its state.</summary>
[TestClass]
[DoNotParallelize]
public sealed class GridCellHighlightsTests
{
    private static readonly Vector2 Size = new(60, 60);

    private static T Create<T>(Func<ElementServices, SpriteSheetService, T> create)
        where T : Element
    {
        var pool = new ElementPoolService();
        var sprites = new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver);
        pool.RegisterFactory(() => create(TestElementServices.For(pool), sprites));
        return pool.CreateElement<T>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { Size = Size, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true },
        });
    }

    private static ElementHighlight[] HighlightsOf(Element element)
    {
        var highlights = new List<ElementHighlight>();
        element.AddHighlightsUnderContent(highlights);
        element.AddHighlightsOverContent(highlights);
        return [.. highlights];
    }

    private static IEnumerable<InventoryItemStackCell> ItemCells() =>
    [
        Create(static (services, sprites) => new InventoryItemStackCell(services, sprites)),
        Create(static (services, sprites) => new ShopItemStackCell(services, sprites)),
        Create(static (services, sprites) => new TradeItemStackCell(services, sprites)),
    ];

    [TestMethod]
    public void AnItemCell_ShowsItsOpenMenuOverItsSelectionOverTheHover()
    {
        foreach (var cell in ItemCells())
        {
            Assert.IsEmpty(HighlightsOf(cell));

            cell.IsPointerOver = true;
            CollectionAssert.AreEqual(new[] { GridCellHighlights.Hovered }, HighlightsOf(cell), cell.GetType().Name);

            cell.IsSelected = true;
            CollectionAssert.AreEqual(new[] { GridCellHighlights.Selected }, HighlightsOf(cell), cell.GetType().Name);

            cell.IsContextMenuTarget = true;
            CollectionAssert.AreEqual(new[] { GridCellHighlights.ContextMenuTarget }, HighlightsOf(cell), cell.GetType().Name);
        }
    }

    [TestMethod]
    public void AComparableItemCell_GlowsOverItsOtherState()
    {
        foreach (var cell in ItemCells())
        {
            cell.CompareState = CellCompareState.Eligible;
            CollectionAssert.AreEqual(new[] { GridCellHighlights.CompareEligible }, HighlightsOf(cell), cell.GetType().Name);

            cell.IsSelected = true;
            CollectionAssert.AreEqual(new[] { GridCellHighlights.Selected, GridCellHighlights.CompareEligible }, HighlightsOf(cell), cell.GetType().Name);

            cell.CompareState = CellCompareState.Ineligible;
            CollectionAssert.AreEqual(new[] { GridCellHighlights.Selected }, HighlightsOf(cell), cell.GetType().Name);
        }
    }

    [TestMethod]
    public void AnActionCell_ShowsTheSameHighlightsAsAnItemCell()
    {
        var cell = Create(static (services, sprites) => new ActionCell(services, sprites));
        Assert.IsEmpty(HighlightsOf(cell));

        cell.IsPointerOver = true;
        CollectionAssert.AreEqual(new[] { GridCellHighlights.Hovered }, HighlightsOf(cell));

        cell.IsSelected = true;
        cell.CompareState = CellCompareState.Eligible;
        CollectionAssert.AreEqual(new[] { GridCellHighlights.Selected, GridCellHighlights.CompareEligible }, HighlightsOf(cell));

        cell.IsContextMenuTarget = true;
        CollectionAssert.AreEqual(new[] { GridCellHighlights.ContextMenuTarget, GridCellHighlights.CompareEligible }, HighlightsOf(cell));
    }

    [TestMethod]
    public void ACurrencyRow_IsHighlightedWhileHovered()
    {
        var row = Create(static (services, sprites) => new CurrencyElement(services, sprites));
        Assert.IsEmpty(HighlightsOf(row));

        row.IsPointerOver = true;

        CollectionAssert.AreEqual(new[] { GridCellHighlights.Hovered }, HighlightsOf(row));
    }

    [TestMethod]
    public void AnAbilityScoreModifier_IsHighlightedWhileHovered_AndTheBaseLineNeverIs()
    {
        var row = Create(static (services, _) => new AbilityScoreModifierRow(services));
        row.IsPointerOver = true;

        row.Configure(new ModifierDisplayLine("Base : 6", null, null), rowHeight: 20f);
        Assert.IsEmpty(HighlightsOf(row));

        row.Configure(new ModifierDisplayLine("Ring : +1", default(ActionSource), null), rowHeight: 20f);
        CollectionAssert.AreEqual(new[] { ElementHighlight.Fill(WindowPalette.HighlightColor) }, HighlightsOf(row));

        row.IsPointerOver = false;
        Assert.IsEmpty(HighlightsOf(row));
    }

    [TestMethod]
    public void AnAbilityScoreHeader_IsHighlightedWhileHovered()
    {
        var header = Create(static (services, _) => new AbilityScoreColumnHeader(services));
        Assert.IsEmpty(HighlightsOf(header));

        header.IsPointerOver = true;

        CollectionAssert.AreEqual(new[] { ElementHighlight.Fill(WindowPalette.HighlightColor) }, HighlightsOf(header));
    }
}
