using Engine.Modules;
using Engine.Tiles;
using Game.Modules;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Inventory;

namespace Tests.GameTests.Modules.Actions;

/// <summary>A build refuses a potion that isn't thrown, has no range, or can't be thrown at its user's own tile.</summary>
[TestClass]
public sealed class PotionTargetingContentValidationTests
{
    private sealed class RegisteringModule(Action<GameModuleContext> configure) : IGameModule
    {
        public void RegisterComponents(ComponentRegistration registration)
        {
        }

        public void Configure(GameModuleContext context) => configure(context);

        public void RegisterBehavior(BehaviorRegistration<GameModuleContext> registration)
        {
        }
    }

    private static void BuildWith(ItemDefinition item) =>
        BuiltInTestModules.BuildModules([new RegisteringModule(context => context.Items.Register(item))]);

    private static ItemDefinition HealthPotionWith(Func<TargetingSpec, TargetingSpec> change)
    {
        var potion = TestContent.Item(BuiltInItemIds.HealthPotion);
        var activator = (PotionActivator)potion.Activator!;
        return potion with { Id = Guid.NewGuid(), Name = "Odd Draught", Activator = activator with { Targeting = change(activator.Targeting) } };
    }

    [TestMethod]
    public void EveryBuiltInPotion_IsLobbedFromNoMinimumRange()
    {
        BuildWith(HealthPotionWith(targeting => targeting));
    }

    [TestMethod]
    public void APotionThatNeverMarksItsUser_Builds_UnlessItIsTaggedTargetingSelf()
    {
        var drinkable = HealthPotionWith(targeting => targeting with { NeverMarksUser = true });

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => BuildWith(drinkable));

        Assert.Contains("Item 'Odd Draught'", exception.Message);
        Assert.Contains("tagged Targeting.Self", exception.Message);
        BuildWith(new ItemDefinition(Guid.NewGuid(), "Acid Flask", null, "a", default, Tags: [], Effects: drinkable.Effects, Activator: drinkable.Activator));
    }

    [TestMethod]
    public void APotionThatIsPlaced_ThrowsNamingTheItem()
    {
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => BuildWith(HealthPotionWith(targeting => targeting with { Path = TargetPath.Placed })));

        Assert.Contains("Item 'Odd Draught'", exception.Message);
        Assert.Contains("Lobbed", exception.Message);
    }

    [TestMethod]
    public void APotionWithAMinimumRange_CantReachItsUser_AndThrows()
    {
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => BuildWith(HealthPotionWith(targeting => targeting with { MinimumRange = 1 })));

        Assert.Contains("minimum range", exception.Message);
    }

    [TestMethod]
    public void APotionWithNoRange_CantBeThrownAtAnyoneElse_AndThrows()
    {
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => BuildWith(HealthPotionWith(targeting => targeting with { MaximumRange = 0 })));

        Assert.Contains("no range", exception.Message);
    }

    [TestMethod]
    public void APotionAnchoredOnItsUser_IsRefused()
    {
        var selfPotion = HealthPotionWith(_ => new TargetingSpec(TargetShape.Self, MaximumRange: 0, AreaSize: 0, Anchor: TargetAnchor.Caster));

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => BuildWith(selfPotion));

        Assert.Contains("Item 'Odd Draught'", exception.Message);
    }
}
