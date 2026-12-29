using Game.Modules.Inventory;
using Microsoft.Xna.Framework;
using Presentation.UI.Inventory;
using UIEngine.Input;
using UIEngine.UI;
using UIEngine.UI.Content;

namespace Tests.Presentation;

/// <summary>Hovering an item cell names it above the cursor at once, then opens Item Details after DetailsDelayFrames -- unless something keeps the open popup where it is.</summary>
[TestClass]
[DoNotParallelize]
public sealed class ItemHoverDetailsTests
{
    private static readonly ItemHoverTarget Potion = new(1, 7, new ItemDefinition(Guid.NewGuid(), "Test Potion", null, "p", Color.Green, Tags: [], Effects: []));

    private sealed class RecordingPopup : IItemDetailsPopup
    {
        public bool Opens { get; set; } = true;

        public bool OpensFor(in ItemHoverTarget target) => Opens;

        public ItemHoverTarget? Shown { get; private set; }

        public bool IsShowing(in ItemHoverTarget target) => Shown is { } shown && shown.IsSameCellAs(target);

        public void OpenAtCursor(in ItemHoverTarget target, IItemShopPricingSource shopPricing) => Shown = target;

        public void Close() => Shown = null;

        public void Compare(int entityId, uint stackInstanceId, IItemShopPricingSource shopPricing)
        {
        }

        public bool Previews { get; set; }

        public ItemHoverTarget? Previewed { get; private set; }

        public ItemHoverTarget? Chosen { get; private set; }

        public int EndPreviewCount { get; private set; }

        public bool TryPreview(in ItemHoverTarget target, IItemShopPricingSource shopPricing)
        {
            if (!Previews)
            {
                return false;
            }

            Previewed = target;
            return true;
        }

        public void EndPreview()
        {
            Previewed = null;
            EndPreviewCount++;
        }

        public void Choose(in ItemHoverTarget target, IItemShopPricingSource shopPricing) => Chosen = target;
    }

    private sealed class NoShopPricing : IItemShopPricingSource
    {
        public IReadOnlyList<TooltipRow>? ShopPricingRowsFor(in ItemHoverTarget target) => null;

        public (int Buy, int Sell)? ReferencePricesFor(in ItemHoverTarget target) => null;
    }

    private static (ItemHoverDetails Hover, CursorTextContent Label, RecordingPopup Popup) Build()
    {
        var label = new CursorTextContent(new PointerState(), TestFonts.Shared);
        var popup = new RecordingPopup();
        return (new ItemHoverDetails(label) { Popup = popup }, label, popup);
    }

    [TestMethod]
    public void BeforeTheDelay_NamesTheItemAndOpensNothing()
    {
        var (hover, label, popup) = Build();

        hover.Hover(this, Potion, HoverDelays.FramesFor(HoverActionDelay.Delayed) - 1, new NoShopPricing());

        Assert.AreEqual("Test Potion", label.ShownLabelText);
        Assert.IsNull(popup.Shown);
    }

    [TestMethod]
    public void AtTheDelay_OpensItemDetailsAndHidesTheName()
    {
        var (hover, label, popup) = Build();

        hover.Hover(this, Potion, HoverDelays.FramesFor(HoverActionDelay.Delayed), new NoShopPricing());

        Assert.AreEqual(Potion, popup.Shown);
        Assert.AreEqual(string.Empty, label.ShownLabelText);
    }

    [TestMethod]
    public void WithNoDelay_OpensOnTheFirstUpdate_ButNeverDuringADrag()
    {
        HoverDelays.SetDelayedSeconds(0);
        try
        {
            var (hover, _, popup) = Build();
            hover.IsDragHeld = true;
            hover.Hover(this, Potion, 1, new NoShopPricing());
            hover.Hover(this, Potion, 2, new NoShopPricing());
            Assert.IsNull(popup.Shown);

            hover.IsDragHeld = false;
            hover.Hover(this, Potion, 3, new NoShopPricing());
            Assert.AreEqual(Potion, popup.Shown);
        }
        finally
        {
            HoverDelays.SetDelayedSeconds(HoverDelays.DefaultDelayedSeconds);
        }
    }

    [TestMethod]
    public void WhenThePopupWontOpenForTheItem_OnlyNamesIt()
    {
        var (hover, label, popup) = Build();
        popup.Opens = false;

        hover.Hover(this, Potion, HoverDelays.FramesFor(HoverActionDelay.Delayed) * 2, new NoShopPricing());

        Assert.IsNull(popup.Shown);
        Assert.AreEqual("Test Potion", label.ShownLabelText);
    }

    [TestMethod]
    public void ClosedWhileTheCellIsStillHovered_StaysClosedUntilTheHoverEnds()
    {
        var (hover, _, popup) = Build();
        hover.Hover(this, Potion, HoverDelays.FramesFor(HoverActionDelay.Delayed), new NoShopPricing());
        popup.Close();

        hover.Hover(this, Potion, HoverDelays.FramesFor(HoverActionDelay.Delayed) + 1, new NoShopPricing());
        Assert.IsNull(popup.Shown, "Escape closed it with the pointer still on the cell.");

        hover.EndHover(this);
        hover.Hover(this, Potion, HoverDelays.FramesFor(HoverActionDelay.Delayed), new NoShopPricing());
        Assert.AreEqual(Potion, popup.Shown);
    }

    [TestMethod]
    public void WhileHeldBack_OnlyNamesTheItem()
    {
        var (hover, label, popup) = Build();
        hover.IsDragHeld = true;

        hover.Hover(this, Potion, HoverDelays.FramesFor(HoverActionDelay.Delayed) * 2, new NoShopPricing());

        Assert.IsNull(popup.Shown);
        Assert.AreEqual("Test Potion", label.ShownLabelText);
    }

    [TestMethod]
    public void ADragEndingAsItsAmountIsAsked_StillHoldsThePopupBack()
    {
        var (hover, _, popup) = Build();
        hover.IsDragHeld = true;
        hover.IsAmountAsked = true;
        hover.IsDragHeld = false;

        hover.Hover(this, Potion, HoverDelays.FramesFor(HoverActionDelay.Delayed) * 2, new NoShopPricing());

        Assert.IsNull(popup.Shown);
    }

    [TestMethod]
    public void AHoverThatOutlastsTheHoldingBack_WaitsTheWholeDelayAfterIt()
    {
        var (hover, _, popup) = Build();
        hover.IsDragHeld = true;
        hover.Hover(this, Potion, HoverDelays.FramesFor(HoverActionDelay.Delayed) * 2, new NoShopPricing());
        hover.IsDragHeld = false;

        hover.Hover(this, Potion, HoverDelays.FramesFor(HoverActionDelay.Delayed) * 3 - 1, new NoShopPricing());
        Assert.IsNull(popup.Shown, "Released with the pointer already past the delay on the cell.");

        hover.Hover(this, Potion, HoverDelays.FramesFor(HoverActionDelay.Delayed) * 3, new NoShopPricing());
        Assert.AreEqual(Potion, popup.Shown);
    }

    [TestMethod]
    public void AHoverThatStartsOverAfterTheHoldingBack_CountsFromItsOwnStart()
    {
        var (hover, _, popup) = Build();
        hover.IsDragHeld = true;
        hover.Hover(this, Potion, HoverDelays.FramesFor(HoverActionDelay.Delayed) * 2, new NoShopPricing());
        hover.IsDragHeld = false;
        hover.EndHover(this);

        hover.Hover(this, Potion, HoverDelays.FramesFor(HoverActionDelay.Delayed), new NoShopPricing());

        Assert.AreEqual(Potion, popup.Shown);
    }

    [TestMethod]
    public void AnotherOwnersEndOfHover_LeavesTheNameShown()
    {
        var (hover, label, _) = Build();
        hover.Hover(this, Potion, 1, new NoShopPricing());

        hover.EndHover(new object());

        Assert.AreEqual("Test Potion", label.ShownLabelText);
    }

    [TestMethod]
    public void WhilePreviewing_AHoverShowsTheItemAtOnce_WithNoName()
    {
        var (hover, label, popup) = Build();
        popup.Previews = true;

        hover.Hover(this, Potion, 1, new NoShopPricing());

        Assert.AreEqual(Potion, popup.Previewed);
        Assert.IsNull(popup.Shown, "Nothing opens in place of the preview.");
        Assert.AreEqual(string.Empty, label.ShownLabelText);
    }

    [TestMethod]
    public void APreview_EndsOnlyWhenTheGridThatStartedItHoversNothing()
    {
        var (hover, _, popup) = Build();
        popup.Previews = true;
        var otherGrid = new object();

        hover.Hover(this, Potion, 1, new NoShopPricing());
        hover.EndHover(otherGrid);
        Assert.AreEqual(0, popup.EndPreviewCount, "Another grid hovering nothing, as every grid reports each update, leaves it.");

        hover.EndHover(this);
        Assert.AreEqual(1, popup.EndPreviewCount);

        hover.EndHover(this);
        Assert.AreEqual(1, popup.EndPreviewCount, "Ended once.");
    }

    [TestMethod]
    public void AClick_GoesToThePopupToChoose()
    {
        var (hover, _, popup) = Build();

        hover.Choose(Potion, new NoShopPricing());

        Assert.AreEqual(Potion, popup.Chosen);
    }
}
