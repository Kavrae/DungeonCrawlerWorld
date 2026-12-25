using Game.Modules.Actions;
using Game.Modules.Inventory;
using Game.Modules.ItemPiles;
using UIEngine.UI;

namespace Presentation.UI.Inventory;

/// <summary>One thing that can be done with a stack or one currency, or a part of it -- give, take, sell, buy, drop, add to a trade, split -- and the menu row every window offers it by.</summary>
/// <remarks>
/// For a stack of more than one the verb opens a submenu: all of it, as a plain drag or a double-click moves, half (rounded
/// down), one, or an amount the player is asked for. A stack of one has nothing to choose, so its verb moves it.
/// </remarks>
/// <param name="ItemName">What the stack holds, or the currency: the title of the window asking for an amount.</param>
/// <param name="Verb">What the menu calls it: "Give", "Add to trade".</param>
/// <param name="HeldQuantity">How many units are held.</param>
/// <param name="MostQuantity">How many of them could move now; 0 for none.</param>
/// <param name="Move">Moves an amount, checking it again as it does.</param>
public sealed record StackMove(string ItemName, string Verb, int HeldQuantity, int MostQuantity, Action<TransferAmount> Move)
{
    /// <summary>What the button that moves a chosen amount says; the verb unless a shorter word does.</summary>
    public string AcceptLabel { get; init; } = Verb;

    /// <summary>Why MostQuantity is less than the stack, as the end of a sentence: "no more room"; null when it needs no saying.</summary>
    public string? LimitReason { get; init; } = "no more room";

    /// <summary>Whether the whole stack is one of the amounts; not for a split, which leaves some behind.</summary>
    public bool OffersWhole { get; init; } = true;

    /// <summary>What an amount costs or earns in Gold, for a shop; null when nothing is paid. A move with a price is all or nothing: an amount beyond MostQuantity is refused, where any other moves what fits.</summary>
    public Func<int, int>? PriceOf { get; init; }

    /// <summary>Whether the whole stack can be asked for now: "All", a double-click.</summary>
    public bool CanMoveWhole => CanMove(HeldQuantity);

    /// <summary>Putting a stack down, armed as its own drag is (IPlayerItemDrops).</summary>
    public static StackMove Drop(IPlayerItemDrops playerItemDrops, string itemName, uint stackInstanceId, int heldQuantity, HotkeySlot? slot = null) =>
        new(itemName, "Drop", heldQuantity, playerItemDrops.CanArmDrop(ItemDrop.WholeStackOf(stackInstanceId)) ? heldQuantity : 0,
            amount => playerItemDrops.ArmDrop(ItemDrop.OfStack(stackInstanceId, amount), slot));

    /// <summary>The verb's row.</summary>
    public DropdownOption ToOption(IAmountPrompt amountPrompt)
    {
        if (HeldQuantity <= 1)
        {
            return new DropdownOption(Verb, null, CanMoveWhole, () => Move(TransferAmount.Whole));
        }

        var half = HeldQuantity / 2;
        DropdownOption[] whole = OffersWhole ? [AmountOption("All", HeldQuantity, TransferAmount.Whole)] : [];
        return DropdownOption.Opening(Verb,
            [
                .. whole,
                AmountOption($"Half ({half})", half, TransferAmount.Exactly(half)),
                AmountOption("One", 1, TransferAmount.Exactly(1)),
                new DropdownOption("Choose", null, MostQuantity > 0, () => Choose(amountPrompt)),
            ]) with { Enabled = MostQuantity > 0 };
    }

    /// <summary>Asks how many, up to MostQuantity, then moves them. Asks nothing when none could move.</summary>
    public void Choose(IAmountPrompt amountPrompt)
    {
        if (MostQuantity <= 0)
        {
            return;
        }

        amountPrompt.Ask(new NumberEntryRequest(ItemName, AcceptLabel, 1, MostQuantity)
        {
            Suffix = $"of {HeldQuantity}",
            Note = MostQuantity < HeldQuantity && LimitReason is not null ? $"At most {MostQuantity}: {LimitReason}" : null,
            DescriptionOf = PriceOf is { } priceOf ? quantity => $"Total: {priceOf(quantity)}G" : null,
        }, quantity => Move(TransferAmount.Exactly(quantity)));
    }

    private bool CanMove(int quantity) => MostQuantity > 0 && (PriceOf is null || quantity <= MostQuantity);

    private DropdownOption AmountOption(string label, int quantity, TransferAmount amount) =>
        new(PriceOf is { } priceOf ? $"{label} - {priceOf(quantity)}G" : label, null, CanMove(quantity), () => Move(amount));
}
