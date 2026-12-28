using Game.Modules.Actions;
using Game.Modules.Inventory;
using Game.Modules.ItemPiles;
using Presentation.UI.Inventory;
using UIEngine.UI;

namespace Tests.Presentation;

[TestClass]
public sealed class StackMoveTests
{
    private readonly List<TransferAmount> _moved = [];
    private readonly TestAmountPrompt _prompt = new();

    private StackMove Move(string verb, int held, int most) => new("Potion", verb, [held], most, _moved.Add);

    private StackMove MoveSeveral(string verb, params int[] held) => new($"{held.Length} stacks", verb, held, held.Max(), _moved.Add);

    private static string[] Labels(IEnumerable<DropdownOption> options) => options.Select(option => option.Label.Text).ToArray();

    [TestMethod]
    public void AStacksVerb_OpensAllHalfOneAndChoose()
    {
        var option = Move("Give", held: 21, most: 21).ToOption(_prompt);

        Assert.AreEqual("Give", option.Label.Text);
        CollectionAssert.AreEqual(new[] { "All", "Half (10)", "One", "Choose" }, Labels(option.Submenu!));

        option.Submenu![0].OnSelect();
        option.Submenu![1].OnSelect();
        option.Submenu![2].OnSelect();
        CollectionAssert.AreEqual(new[] { TransferAmount.Whole, TransferAmount.Half, TransferAmount.Exactly(1) }, _moved);
    }

    [TestMethod]
    public void ASplit_OffersNoAll_AndAsksWithNoNoteOnItsLimit()
    {
        var split = Move("Split", held: 20, most: 19) with { OffersWhole = false, LimitReason = null };
        split.Choose(_prompt);

        CollectionAssert.AreEqual(new[] { "Half (10)", "One", "Choose" }, Labels(split.ToOption(_prompt).Submenu!));
        Assert.AreEqual(19, _prompt.Requests.Single().Maximum);
        Assert.IsNull(_prompt.Requests.Single().Note);
    }

    [TestMethod]
    public void Choosing_WhenNoneCouldMove_AsksNothing()
    {
        Move("Give", held: 20, most: 0).Choose(_prompt);

        Assert.IsEmpty(_prompt.Requests);
    }

    [TestMethod]
    public void AStackOfOnesVerb_MovesIt()
    {
        var option = Move("Give", held: 1, most: 1).ToOption(_prompt);

        Assert.IsNull(option.Submenu);
        option.OnSelect();

        CollectionAssert.AreEqual(new[] { TransferAmount.Whole }, _moved);
    }

    [TestMethod]
    public void Choosing_AsksForTheItemByName_OutOfTheStack_WithAButtonNamedForTheAction()
    {
        (Move("Add to trade", held: 20, most: 20) with { AcceptLabel = "Trade" }).Choose(_prompt);
        Move("Sell", held: 20, most: 20).Choose(_prompt);

        var request = _prompt.Requests[0];
        Assert.AreEqual(("Potion", "Trade", "of 20"), (request.Title.Text, request.AcceptLabel.Text, request.Suffix!.Value.Text));
        Assert.IsNull(request.Note);
        Assert.AreEqual("Sell", _prompt.Requests[1].AcceptLabel.Text);
    }

    [TestMethod]
    public void Choosing_AsksUpToWhatCanMove_SayingWhy_AndMovesTheAnswer()
    {
        var move = Move("Give", held: 20, most: 6);
        move.Choose(_prompt);
        Assert.IsEmpty(_moved);

        _prompt.Answer = 4;
        move.Choose(_prompt);

        Assert.AreEqual((1, 6), (_prompt.Requests[0].Minimum, _prompt.Requests[0].Maximum));
        Assert.AreEqual("At most 6: no more room", _prompt.Requests[0].Note!.Value.Text);
        CollectionAssert.AreEqual(new[] { TransferAmount.Exactly(4) }, _moved);
    }

    [TestMethod]
    public void WhereOnlySomeFit_EveryRowMovesWhatFits_AndWhereNoneDo_TheVerbIsDisabled()
    {
        var some = Move("Give", held: 20, most: 6).ToOption(_prompt);
        Assert.IsTrue(some.Enabled);
        Assert.IsTrue(some.Submenu!.All(option => option.Enabled));

        Assert.IsFalse(Move("Give", held: 20, most: 0).ToOption(_prompt).Enabled);
        Assert.IsFalse(Move("Give", held: 1, most: 0).ToOption(_prompt).Enabled);
    }

    [TestMethod]
    public void AtAPrice_EachAmountShowsWhatItCosts_AndOneThatIsRefusedIsDisabled()
    {
        var option = (Move("Buy", held: 20, most: 6) with { PriceOf = static amount => amount.UnitsOf(20) * 5, RefusalOf = static amount => amount.UnitsOf(20) <= 6 ? null : "refused" }).ToOption(_prompt);
        var amounts = option.Submenu!;

        CollectionAssert.AreEqual(new[] { "All - 100G", "Half (10) - 50G", "One - 5G", "Choose" }, Labels(amounts));
        CollectionAssert.AreEqual(new[] { false, false, true, true }, amounts.Select(amount => amount.Enabled).ToArray());
        Assert.IsTrue(option.Enabled);

        amounts[3].OnSelect();
        Assert.AreEqual("Total: 15G", _prompt.Requests.Single().DescriptionOf!(3).Text);
    }

    [TestMethod]
    [DataRow("Give", 0, "Give 3 stacks")]
    [DataRow("Give", 1, "Give 3 stacks (1 hidden)")]
    [DataRow("Add to trade", 0, "Add 3 stacks to trade")]
    [DataRow("Remove from trade", 2, "Remove 3 stacks from trade (2 hidden)")]
    public void SeveralStacks_AreCountedInTheRow(string verb, int hidden, string expected) =>
        Assert.AreEqual(expected, (MoveSeveral(verb, 5, 2, 1) with { HiddenStackCount = hidden }).ToOption(_prompt).Label.Text);

    [TestMethod]
    public void SeveralStacks_OfferEachAmount_HalfBeingHalfOfEach()
    {
        var amounts = MoveSeveral("Give", 5, 3).ToOption(_prompt).Submenu!;

        CollectionAssert.AreEqual(new[] { "All", "Half (3)", "One", "Choose" }, Labels(amounts));
        amounts[1].OnSelect();
        CollectionAssert.AreEqual(new[] { TransferAmount.Half }, _moved);
    }

    [TestMethod]
    public void SeveralStacks_AreAskedForOnce_UpToTheLargest_SayingHowManyUnitsItComesTo()
    {
        _prompt.Answer = 3;
        (MoveSeveral("Sell", 5, 2) with { PriceOf = static amount => (amount.UnitsOf(5) + amount.UnitsOf(2)) * 4 }).Choose(_prompt);

        var request = _prompt.Requests.Single();
        Assert.AreEqual(("2 stacks", "of each", 5), (request.Title.Text, request.Suffix!.Value.Text, request.Maximum));
        Assert.AreEqual("5 units from 2 stacks. Total: 20G", request.DescriptionOf!(3).Text);
        CollectionAssert.AreEqual(new[] { TransferAmount.Exactly(3) }, _moved);
    }

    [TestMethod]
    public void SeveralSingleUnits_MoveAtOnce_WithTheirPriceOnTheRow()
    {
        var sale = MoveSeveral("Sell", 1, 1, 1) with { PriceOf = static amount => amount.UnitsOf(1) * 30 };
        var option = sale.ToOption(_prompt);

        Assert.AreEqual("Sell 3 stacks - 30G", option.Label.Text);
        Assert.IsNull(option.Submenu);
        Assert.IsFalse((sale with { RefusalOf = static _ => "refused" }).ToOption(_prompt).Enabled);
        option.OnSelect();
        CollectionAssert.AreEqual(new[] { TransferAmount.Whole }, _moved);
    }

    [TestMethod]
    public void ADropOfSeveral_ArmsThemTogether()
    {
        var drops = new TestPlayerItemDrops();
        var stacks = new ItemStackInstanceIds([9, 4]);

        StackMove.Drop(drops, "2 stacks", stacks, [5, 2]).ToOption(_prompt).Submenu![0].OnSelect();

        Assert.AreEqual(ItemDrop.OfStacks(stacks, TransferAmount.Whole), drops.ArmedDrops.Single().Drop);
    }

    [TestMethod]
    public void ADrop_ArmsTheAmount_FromTheSlotItCameFrom()
    {
        var drops = new TestPlayerItemDrops();
        _prompt.Answer = 7;

        StackMove.Drop(drops, "Potion", new ItemStackInstanceIds([9]), [20], HotkeySlot.Slot2).Choose(_prompt);

        Assert.AreEqual((ItemDrop.OfStack(9, TransferAmount.Exactly(7)), (HotkeySlot?)HotkeySlot.Slot2), drops.ArmedDrops.Single());
    }
}
