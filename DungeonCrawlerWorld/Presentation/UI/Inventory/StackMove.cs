using Game.Modules.Actions;
using Game.Modules.Inventory;
using Game.Modules.ItemPiles;
using UIEngine.UI;
using UIEngine.UI.Content;

namespace Presentation.UI.Inventory;

/// <summary>One thing that can be done with a stack, with several stacks at once or with one currency, or a part of it -- give, take, sell, buy, drop, add to a trade, split -- and the menu row every window offers it by.</summary>
/// <remarks>
/// For a stack of more than one the verb opens a submenu: all of it, as a plain drag or a double-click moves, half (rounded
/// down), one, or an amount the player is asked for. A stack of one has nothing to choose, so its verb moves it. With several
/// stacks an amount is taken from each on its own, up to what it holds (TransferAmount), and the player is asked once.
/// </remarks>
/// <param name="ItemName">What the stack holds, the currency, or how many stacks there are: the title of the window asking for an amount.</param>
/// <param name="Verb">What the menu calls it for one stack: "Give", "Add to trade".</param>
/// <param name="HeldQuantities">How many units each stack holds.</param>
/// <param name="MostQuantity">The most units that could be asked for from each stack now; 0 when nothing could move.</param>
/// <param name="Move">Moves an amount, checking it again as it does.</param>
public sealed record StackMove(string ItemName, string Verb, IReadOnlyList<int> HeldQuantities, int MostQuantity, Action<TransferAmount> Move)
{
    /// <summary>The verb for a move from the player's inventory into the one open beside it.</summary>
    public const string GiveText = "Give";

    /// <summary>The verb for a move from the inventory open beside the player's into theirs.</summary>
    public const string TakeText = "Take";

    /// <summary>What the button that moves a chosen amount says; the verb unless a shorter word does.</summary>
    public string AcceptLabel { get; init; } = Verb;

    /// <summary>Why MostQuantity is less than the largest stack, as the end of a sentence: "no more room"; null when it needs no saying.</summary>
    public string? LimitReason { get; init; } = "no more room";

    /// <summary>Whether the whole stack is one of the amounts; not for a split, which leaves some behind.</summary>
    public bool OffersWhole { get; init; } = true;

    /// <summary>How many of the stacks a tab or search hides, said in the menu row.</summary>
    public int HiddenStackCount { get; init; }

    /// <summary>What an amount costs or earns in Gold, for a shop; null when nothing is paid.</summary>
    public Func<TransferAmount, int>? PriceOf { get; init; }

    /// <summary>Why exactly an amount can't move now, or null when it can, for a move that is all or nothing (a shop's); null itself for one that moves what fits.</summary>
    public Func<TransferAmount, string?>? RefusalOf { get; init; }

    /// <summary>Why nothing can move while MostQuantity is 0 (DropRefusalText).</summary>
    public string NothingMovesReason { get; init; } = DropRefusalText.NoRoom;

    /// <summary>A move that is never allowed, and why.</summary>
    public static StackMove Refused(string reason) => new(string.Empty, string.Empty, [], 0, static _ => { }) { NothingMovesReason = reason };

    private bool IsOfSeveralStacks => HeldQuantities.Count > 1;

    private int LargestQuantity => HeldQuantities.Count == 0 ? 0 : HeldQuantities.Max();

    /// <summary>Whether the whole stack can be asked for now: "All", a double-click.</summary>
    public bool CanMoveWhole => CanMove(TransferAmount.Whole);

    /// <summary>The menu row's words: the verb, naming how many stacks when there are several -- "Give 4 stacks", "Add 4 stacks to trade (1 hidden)".</summary>
    public string Label => LabelFor(Verb, HeldQuantities.Count, HiddenStackCount);

    /// <summary>Label's words for any menu row acting on stackCount stacks, hiddenStackCount of them hidden.</summary>
    public static string LabelFor(string verb, int stackCount, int hiddenStackCount)
    {
        if (stackCount <= 1)
        {
            return verb;
        }

        var firstWordLength = verb.IndexOf(' ') is var space and >= 0 ? space : verb.Length;
        var hidden = hiddenStackCount > 0 ? $" ({hiddenStackCount} hidden)" : string.Empty;
        return $"{verb[..firstWordLength]} {stackCount} stacks{verb[firstWordLength..]}{hidden}";
    }

    /// <summary>Putting stacks down together, armed as a stack's own drag is (IPlayerItemDrops).</summary>
    public static StackMove Drop(IPlayerItemDrops playerItemDrops, string itemName, ItemStackInstanceIds stackInstanceIds, IReadOnlyList<int> heldQuantities, HotkeySlot? slot = null) =>
        new(itemName, DropCursorText.DropText, heldQuantities, playerItemDrops.CanArmDrop(ItemDrop.OfStacks(stackInstanceIds, TransferAmount.Whole)) ? heldQuantities.Max() : 0,
            amount => playerItemDrops.ArmDrop(ItemDrop.OfStacks(stackInstanceIds, amount), slot));

    /// <summary>The verb's row.</summary>
    public DropdownOption ToOption(IAmountPrompt amountPrompt)
    {
        if (LargestQuantity <= 1)
        {
            return IsOfSeveralStacks
                ? AmountOption(Label, TransferAmount.Whole)
                : new DropdownOption(Label, null, CanMoveWhole, () => Move(TransferAmount.Whole));
        }

        DropdownOption[] whole = OffersWhole ? [AmountOption("All", TransferAmount.Whole)] : [];
        return DropdownOption.Opening(Label,
            [
                .. whole,
                AmountOption($"Half ({UnitsOf(TransferAmount.Half)})", TransferAmount.Half),
                AmountOption("One", TransferAmount.Exactly(1)),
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
            Suffix = IsOfSeveralStacks ? "of each" : $"of {LargestQuantity}",
            Note = MostQuantity < LargestQuantity && LimitReason is not null ? $"At most {MostQuantity}: {LimitReason}" : null,
            DescriptionOf = PriceOf is not null || IsOfSeveralStacks ? quantity => DescriptionOf(TransferAmount.Exactly(quantity)) : null,
        }, quantity => Move(TransferAmount.Exactly(quantity)));
    }

    private string DescriptionOf(TransferAmount amount)
    {
        var units = IsOfSeveralStacks ? $"{UnitsOf(amount)} units from {HeldQuantities.Count} stacks" : null;
        var total = PriceOf is { } priceOf ? $"Total: {priceOf(amount)}G" : null;
        return units is not null && total is not null ? $"{units}. {total}" : units ?? total ?? string.Empty;
    }

    private int UnitsOf(TransferAmount amount) => HeldQuantities.Sum(amount.UnitsOf);

    /// <summary>Whether amount can be asked for now.</summary>
    public bool CanMove(TransferAmount amount) => WhyNot(amount) is null;

    /// <summary>Why amount can't be asked for now (DropRefusalText); null when it can.</summary>
    public string? WhyNot(TransferAmount amount) => RefusalOf?.Invoke(amount) ?? WhyNothingMoves;

    /// <summary>Why no amount can be asked for now; null when some can.</summary>
    public string? WhyNothingMoves => MostQuantity > 0 ? null : NothingMovesReason;

    private DropdownOption AmountOption(string label, TransferAmount amount) =>
        new(PriceOf is { } priceOf ? $"{label} - {priceOf(amount)}G" : label, null, CanMove(amount), () => Move(amount));
}
