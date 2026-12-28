using Engine.ECS.Components;
using Engine.Tiles;
using Game.Modules.Actions;
using Game.Modules.Core.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Microsoft.Xna.Framework;
using Presentation.UI;

namespace Tests.Presentation;

/// <summary>An item's wedge follows the rule an action's does: its own cooldown while it runs, otherwise the shared lock.</summary>
[TestClass]
public sealed class ActionSlotFillTests
{
    private const int EntityId = 1;

    private static ItemDefinition Item(ushort? cooldownFrames) => new(Guid.NewGuid(), "Test Wand", null, "w", Color.White, Tags: [], Effects: [])
    {
        Activator = TestActivatables.Wand(
            TestActivatables.Spell(new TargetingSpec(TargetShape.Self, MaximumRange: 0, Anchor: TargetAnchor.Caster)),
            new ActionTiming(ActionTimingCategory.Immediate, ActionLockFrames: 30, CooldownFrames: cooldownFrames)),
    };

    private static float FillOf(ItemDefinition item, uint cooldownReadyAtFrame)
    {
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(4, 4));
        componentManager.Merge(EntityId, new ActionLockComponent(currentLockTotalFrames: 40, unlockedAtFrame: 110));
        var stack = new InventoryItemStackComponent(item.Id, quantity: 1, item, cooldownReadyAtFrame);
        return ActionSlotFill.Of(TestActionStateViews.Over(componentManager), EntityId, item, in stack, now: 100);
    }

    [TestMethod]
    public void AnItemCoolingDown_ShowsItsOwnCooldown() => Assert.AreEqual(0.5f, FillOf(Item(cooldownFrames: 60), cooldownReadyAtFrame: 130));

    [TestMethod]
    public void AnItemReadyToUse_ShowsTheLock() => Assert.AreEqual(0.25f, FillOf(Item(cooldownFrames: 60), cooldownReadyAtFrame: 0));

    [TestMethod]
    public void LockFraction_IsThePartStillToRun()
    {
        Assert.AreEqual(0.25f, ActionSlotFill.LockFraction(new ActionLockComponent(currentLockTotalFrames: 40, unlockedAtFrame: 110), now: 100));
        Assert.AreEqual(0f, ActionSlotFill.LockFraction(new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0), now: 100));
    }
}
