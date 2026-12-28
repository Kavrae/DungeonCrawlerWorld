using Game.Modules.Inventory;
using Game.Tags;
using Microsoft.Xna.Framework;

namespace Tests.GameTests.Modules.Inventory;

[TestClass]
public sealed class ItemRestrictionsTests
{
    private static readonly ItemDefinition Plain = new(Guid.NewGuid(), "Plain", null, "p", Color.White, Tags: [], Effects: []);

    [TestMethod]
    public void AnUntradableItem_NeverLeavesItsOwner_AndIsListedAsSo_ButCanBeBound()
    {
        var untradable = Plain with { CanTrade = false };

        Assert.IsFalse(ItemRestrictions.CanLeaveOwner(untradable));
        Assert.IsTrue(ItemRestrictions.CanBindToHotbar(untradable));
        CollectionAssert.AreEqual(new[] { ItemRestriction.Untradable }, ItemRestrictions.Of(untradable).ToArray());
    }

    [TestMethod]
    public void ALootboxItem_CanNeverBeBound_WhichIsNotListed()
    {
        var lootbox = Plain with { Tags = [GameTags.ItemLootbox] };

        Assert.IsFalse(ItemRestrictions.CanBindToHotbar(lootbox));
        Assert.IsTrue(ItemRestrictions.CanLeaveOwner(lootbox));
        Assert.IsEmpty(ItemRestrictions.Of(lootbox));
    }

    [TestMethod]
    public void AnyOtherItem_IsUnrestricted()
    {
        Assert.IsTrue(ItemRestrictions.CanLeaveOwner(Plain));
        Assert.IsTrue(ItemRestrictions.CanBindToHotbar(Plain));
        Assert.IsEmpty(ItemRestrictions.Of(Plain));
    }
}
