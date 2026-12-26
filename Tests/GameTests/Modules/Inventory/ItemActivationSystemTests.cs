using Engine.ECS.Components;
using Engine.ECS.Entities;
using Game.Effects;
using Game.Effects.Entries;
using Engine.Events;
using Engine.Math;
using Engine.Tiles;
using Game.Modules.AbilityScores;
using Game.Modules.AbilityScores.Components;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Actions.Components;
using Game.Modules.Actions.Effects;
using Game.Modules.Core.Components;
using Game.Modules.Death.Components;
using Game.Modules.Health.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.Inventory.Systems;
using Game.Modules.Mana.Components;
using Game.Modules.Poison;
using Game.Modules.Poison.Components;
using Game.Modules.ProcessingTier;
using Game.Modules.ProcessingTier.Components;
using Game.Modules.StatusEffects;
using Game.Tags;
using Game.World;
using Microsoft.Xna.Framework;

namespace Tests.GameTests.Modules.Inventory;

[TestClass]
public sealed class ItemActivationSystemTests
{
    private const int CasterEntityId = 1;
    private const int TargetEntityId = 2;
    private static readonly Guid PotionId = Guid.NewGuid();
    private static readonly Guid ManaPotionId = Guid.NewGuid();
    private static readonly Guid HotkeyExpansionPotionId = Guid.NewGuid();
    private static readonly Guid NonConsumableId = Guid.NewGuid();
    private static readonly Guid WandId = Guid.NewGuid();
    private static readonly Vector3Int TargetTile = new(5, 5, 0);

    /// <summary>Mirrors PoisonModule.Configure's own registration -- the real path StatusEffectQueries reads through.</summary>
    private static StatusEffectDisplayRegistry CreateStatusEffectDisplays(ComponentManager componentManager)
    {
        var displays = new StatusEffectDisplayRegistry();
        displays.Register(new TimerBasedStatusEffectDisplay<PoisonTimerComponent>(StatusEffectType.Poison, PoisonEffects.MaxStacks, componentManager.GetPackedPool<PoisonTimerComponent>(),
            (poison, now) => TimedStatusEffectStacks.RemainingFrames(poison, now, PoisonEffects.TickIntervalFrames)));
        return displays;
    }

    /// <summary>Mirrors PoisonModule.Configure's own registration -- the abuse poison is a StatusEffectGrant, so it reaches Poison through the registry.</summary>
    private static StatusEffectApplierRegistry CreatePoisonAppliers(ComponentManager componentManager, EventBus eventBus)
    {
        var appliers = new StatusEffectApplierRegistry();
        appliers.Register(new TimerBasedStatusEffectApplier<PoisonTimerComponent>(StatusEffectType.Poison, componentManager.GetPackedPool<PoisonTimerComponent>(), PoisonEffects.MaxStacks, takesDuration: true,
            (entityId, count, source, now, announcesRefusal, immunityAlreadyChecked, durationTicks) => PoisonEffects.ApplyStacks(componentManager, entityId, count, source, durationTicks, now, eventBus, TestPlayerQuery.NoPlayer, announcesRefusal, immunityAlreadyChecked)));
        return appliers;
    }

    /// <summary>Catalog placeholder only -- Charges/MaxCharges always come from the specific Override each test's own AddItemWithOverride call constructs, mirroring how WandGrantEffects.Grant never grants the bare catalog entry directly. DirectDamage only (no StatusEffectGrant) -- only Poison's applier is wired in this fixture (for the abuse poison), and these tests are about charge/peel/repoint mechanics, not status effects, which DirectDamage/HealthOf already exercises well enough on its own.</summary>
    private static ItemDefinition CreateWandDefinition(ushort charges, ushort maxCharges) =>
        new(WandId, "Test Wand", null, "w", Color.OrangeRed, Tags: [], Effects: [],
            Activator: TestActivatables.Wand(WandSpell, new ActionTiming(ActionTimingCategory.Immediate, 60, null), charges, maxCharges));

    private static readonly ActionDefinition WandSpell = TestActivatables.Spell(new TargetingSpec(TargetShape.Circle, MaximumRange: 3, AreaSize: 1), effects: [new Effect([new DirectDamage(GameTags.DamagePhysical, 10, 10)])]);

    private sealed class FakeMapQuery : IMapQuery
    {
        private readonly Dictionary<(int, int, int), int> _occupantByPosition = [];

        public MapBounds Bounds { get; } = new(0, 0, 100, 100, 1);
        public bool IsOnMap(Vector3Int position) => true;
        public bool IsBlocking(int entityId) => true;

        public void SetOccupant(Vector3Int position, int entityId) => _occupantByPosition[(position.X, position.Y, position.Z)] = entityId;

        public int GetEntityIdAt(Vector3Int position) =>
            _occupantByPosition.TryGetValue((position.X, position.Y, position.Z), out var id) ? id : -1;

        public IReadOnlyList<int> GetOccupantEntityIdsAt(Vector3Int position) =>
            GetEntityIdAt(position) is var entityId && entityId != -1 ? [entityId] : [];

        public ReadOnlySpan<int> GetOccupantEntityIdSpanAt(Vector3Int position) =>
            GetEntityIdAt(position) is var entityId && entityId != -1 ? new[] { entityId } : [];
    }

    /// <param name="withProcessingTiers">Also registers ProcessingTierComponent and gives the system its ProcessingTierQuery, as InventoryModule does.</param>
    /// <param name="casterIsPlayer">Makes the caster the player, for effects only the player takes (a hotkey expansion).</param>
    private static (ItemActivationSystem System, ComponentManager ComponentManager, FakeMapQuery MapQuery, EventBus EventBus) Build(bool withProcessingTiers = false, bool casterIsPlayer = false)
    {
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 10));
        TestTransforms.Set(componentManager, CasterEntityId, new TransformComponent(new Vector3Int(1, 1, 0), new Vector2Byte(1, 1)));
        if (withProcessingTiers)
        {
        }


        var itemCatalog = new ItemCatalog();
        var splashTargeting = new TargetingSpec(TargetShape.Circle, MaximumRange: 3, AreaSize: 1);
        itemCatalog.Register(new ItemDefinition(
            PotionId, "Test Potion", null, "p", Color.Green, Tags: [],
            Effects: [new Effect([new DirectHeal(0.5f)])],
            Activator: new PotionActivator(splashTargeting, new ActionTiming(ActionTimingCategory.Immediate, 60, null))));
        itemCatalog.Register(new ItemDefinition(
            ManaPotionId, "Test Mana Potion", null, "m", Color.Blue, Tags: [],
            Effects: [new Effect([new DirectManaRestore(1f)])],
            Activator: new PotionActivator(splashTargeting, new ActionTiming(ActionTimingCategory.Immediate, 60, null))));
        itemCatalog.Register(new ItemDefinition(
            HotkeyExpansionPotionId, "Test Hotkey Expansion Potion", null, "k", Color.Orange, Tags: [],
            Effects: [new Effect([new HotkeyExpansionGrant(5)])],
            Activator: new PotionActivator(new TargetingSpec(TargetShape.Self, MaximumRange: 0, AreaSize: 0, Anchor: TargetAnchor.Caster), new ActionTiming(ActionTimingCategory.Immediate, 60, null))));
        itemCatalog.Register(new ItemDefinition(NonConsumableId, "Test Hammer", null, "h", Color.Gray, Tags: [], Effects: []));
        itemCatalog.Register(CreateWandDefinition(charges: 0, maxCharges: 0)); // Placeholder -- never granted directly, see CreateWandDefinition's own doc comment.

        var mapQuery = new FakeMapQuery();
        var eventBus = new EventBus();
        var mathUtility = new MathUtility();

        var system = TestSystems.ItemActivationSystem(
            componentManager.GetPackedPool<PendingItemActivationComponent>(),
            componentManager.GetPackedPool<ActionLockComponent>(),
            componentManager.GetPackedPool<PotionCooldownComponent>(),
            componentManager.GetPackedPool<SimpleHealthComponent>(),
            itemCatalog,
            new ActionCatalog(),
            mapQuery,
            eventBus,
            mathUtility,
            componentManager,
            KeysIssuedThrough(TargetEntityId),
            statModifiers: null,
            deadEntities: componentManager.GetPackedPool<DeadComponent>(),
            mana: componentManager.GetPackedPool<ManaComponent>(),
            hotkeyExpansionUnlocks: componentManager.GetPackedPool<HotkeyExpansionUnlockComponent>(),
            abilityScores: null,
            statusEffectAppliers: CreatePoisonAppliers(componentManager, eventBus),
            playerQuery: casterIsPlayer ? new TestPlayerQuery(CasterEntityId) : null,
            auraSources: null,
            itemHotkeyBindings: componentManager.GetMultiPool<ItemHotkeyBindingComponent>(),
            bodyParts: BodyPartTestWorld.PartsOf(componentManager),
            processingTiers: withProcessingTiers ? new ProcessingTierQuery(componentManager.GetDirectPool<ProcessingTierComponent>()) : null,
            dodgingEntities: componentManager.GetPackedPool<DodgingComponent>());

        return (system, componentManager, mapQuery, eventBus);
    }

    /// <summary>Same wiring as Build, plus an AbilityScoresComponent pool -- for tests exercising Constitution's effect on the potion cooldown duration.</summary>
    private static (ItemActivationSystem System, ComponentManager ComponentManager, FakeMapQuery MapQuery, EventBus EventBus) BuildWithAbilityScores()
    {
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 10));
        TestTransforms.Set(componentManager, CasterEntityId, new TransformComponent(new Vector3Int(1, 1, 0), new Vector2Byte(1, 1)));

        var itemCatalog = new ItemCatalog();
        var splashTargeting = new TargetingSpec(TargetShape.Circle, MaximumRange: 3, AreaSize: 1);
        itemCatalog.Register(new ItemDefinition(
            PotionId, "Test Potion", null, "p", Color.Green, Tags: [],
            Effects: [new Effect([new DirectHeal(0.5f)])],
            Activator: new PotionActivator(splashTargeting, new ActionTiming(ActionTimingCategory.Immediate, 60, null))));

        var mapQuery = new FakeMapQuery();
        var eventBus = new EventBus();
        var mathUtility = new MathUtility();

        var system = TestSystems.ItemActivationSystem(
            componentManager.GetPackedPool<PendingItemActivationComponent>(),
            componentManager.GetPackedPool<ActionLockComponent>(),
            componentManager.GetPackedPool<PotionCooldownComponent>(),
            componentManager.GetPackedPool<SimpleHealthComponent>(),
            itemCatalog,
            new ActionCatalog(),
            mapQuery,
            eventBus,
            mathUtility,
            componentManager,
            new EntityKeys(),
            statModifiers: null,
            componentManager.GetPackedPool<DeadComponent>(),
            componentManager.GetPackedPool<ManaComponent>(),
            componentManager.GetPackedPool<HotkeyExpansionUnlockComponent>(),
            componentManager.GetPackedPool<AbilityScoresComponent>());

        return (system, componentManager, mapQuery, eventBus);
    }

    private static float HealthOf(ComponentManager componentManager, int entityId) =>
        componentManager.GetPackedPool<SimpleHealthComponent>().TryGetReadonly(entityId, out var health) ? health.CurrentHealth : -1f;

    private static float ManaOf(ComponentManager componentManager, int entityId) =>
        componentManager.GetPackedPool<ManaComponent>().TryGetReadonly(entityId, out var mana) ? mana.CurrentMana : -1f;

    private static int StackQuantity(ComponentManager componentManager, int entityId, Guid itemDefinitionId) =>
        InventoryQueries.TryGetStack(componentManager.GetMultiPool<InventoryItemStackComponent>(), entityId, itemDefinitionId, out var stack) ? stack.Quantity : -1;

    private static uint GrantWandAndGetStackInstanceId(ComponentManager componentManager, int entityId, ushort charges, ushort maxCharges) =>
        InventoryActions.AddItemWithOverride(componentManager, entityId, CreateWandDefinition(charges, maxCharges), quantity: 1);

    /// <summary>Grants one Test Potion timed by category, as a stack with its own Override.</summary>
    private static uint GrantPotionTimed(ComponentManager componentManager, ActionTimingCategory category) =>
        InventoryActions.AddItemWithOverride(componentManager, CasterEntityId, new ItemDefinition(
            PotionId, "Test Potion", null, "p", Color.Green, Tags: [],
            Effects: [new Effect([new DirectHeal(0.5f)])],
            Activator: new PotionActivator(new TargetingSpec(TargetShape.Circle, MaximumRange: 3, AreaSize: 1), new ActionTiming(category, 60, null))), quantity: 1);

    [TestMethod]
    public void Potion_FreeCast_IgnoresTheActionLock_AndLeavesItAsItWas()
    {
        var (system, componentManager, mapQuery, _) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        var stackInstanceId = GrantPotionTimed(componentManager, ActionTimingCategory.FreeCast);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 30, unlockedAtFrame: 30));

        system.Update(default, 0);

        Assert.AreEqual(70, HealthOf(componentManager, TargetEntityId));
        Assert.AreEqual(30u, componentManager.GetPackedPool<ActionLockComponent>().GetReadonly(CasterEntityId).UnlockedAtFrame);
    }

    [TestMethod]
    public void Potion_Delayed_IsSpentWhenItsWindupStarts_AndLandsWhenItResolves()
    {
        var (system, componentManager, mapQuery, _) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        var stackInstanceId = GrantPotionTimed(componentManager, ActionTimingCategory.Delayed);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        Assert.AreEqual(20, HealthOf(componentManager, TargetEntityId));
        Assert.IsFalse(InventoryQueries.TryFindByStackInstanceId(componentManager.GetMultiPool<InventoryItemStackComponent>(), CasterEntityId, stackInstanceId, out _), "The last potion is spent as the windup starts.");
        Assert.IsTrue(componentManager.GetPackedPool<PendingWindupComponent>().TryGetReadonly(CasterEntityId, out var windup));
        Assert.AreEqual(60u, windup.ReadyAtFrame);
        Assert.AreEqual(PotionId, windup.Definition.Id);

        system.Resolve(CasterEntityId, in windup, now: 60);

        Assert.AreEqual(70, HealthOf(componentManager, TargetEntityId));
    }

    [TestMethod]
    public void Potion_Use_PublishesOneActivationUsedEventForTheItem()
    {
        var (system, componentManager, mapQuery, eventBus) = Build();
        var used = new List<ActivationUsedEvent>();
        eventBus.Subscribe<ActivationUsedEvent>(used.Add);
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        var stackInstanceId = InventoryActions.AddItem(componentManager, CasterEntityId, PotionId, quantity: 1);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        Assert.HasCount(1, used);
        Assert.AreEqual((CasterEntityId, ActivatableKind.Item, PotionId), (used[0].EntityId, used[0].Kind, used[0].DefinitionId));
    }

    /// <summary>Grants one Test Potion carrying tags, as a stack with its own Override.</summary>
    private static uint GrantPotionTagged(ComponentManager componentManager, Engine.Tags.GameplayTagSet tags) =>
        InventoryActions.AddItemWithOverride(componentManager, CasterEntityId, new ItemDefinition(
            PotionId, "Test Potion", null, "p", Color.Green, Tags: tags,
            Effects: [new Effect([new DirectHeal(0.5f)])],
            Activator: new PotionActivator(new TargetingSpec(TargetShape.Circle, MaximumRange: 3, AreaSize: 1), new ActionTiming(ActionTimingCategory.Immediate, 60, null))), quantity: 1);

    [TestMethod]
    public void DodgeablePotion_ThrownAtADodgingTarget_IsDodged_AndStartsNoCooldown()
    {
        var (system, componentManager, mapQuery, _) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        componentManager.GetPackedPool<DodgingComponent>().Add(TargetEntityId, new DodgingComponent(expiresAtFrame: 30));
        var stackInstanceId = GrantPotionTagged(componentManager, [GameTags.TraitDodgeable]);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        Assert.AreEqual(20, HealthOf(componentManager, TargetEntityId));
        Assert.IsFalse(componentManager.GetPackedPool<PotionCooldownComponent>().Has(TargetEntityId));
    }

    [TestMethod]
    public void UndodgeablePotion_ThrownAtADodgingTarget_Lands()
    {
        var (system, componentManager, mapQuery, _) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        componentManager.GetPackedPool<DodgingComponent>().Add(TargetEntityId, new DodgingComponent(expiresAtFrame: 30));
        var stackInstanceId = GrantPotionTagged(componentManager, []);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        Assert.AreEqual(70, HealthOf(componentManager, TargetEntityId));
    }

    [TestMethod]
    public void StaggeringPotion_StaggersTheTargetItLands_On()
    {
        var (system, componentManager, mapQuery, eventBus) = Build();
        var staggered = new List<int>();
        eventBus.Subscribe<EntityInterruptedEvent>(staggeredEvent => staggered.Add(staggeredEvent.EntityId));
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        var stackInstanceId = GrantPotionTagged(componentManager, [GameTags.TraitStaggering]);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        CollectionAssert.AreEqual(new[] { TargetEntityId }, staggered);
    }

    [TestMethod]
    public void Potion_ThrownAtACorpseWithHealth_LandsAndStartsItsCooldown()
    {
        var (system, componentManager, mapQuery, _) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 0, baseMaximumHealth: 100));
        componentManager.GetPackedPool<DeadComponent>().Add(TargetEntityId, new DeadComponent(KilledBy: ActionSource.Admin, DiedAtFrame: 0));
        var stackInstanceId = InventoryActions.AddItem(componentManager, CasterEntityId, PotionId, quantity: 1);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        Assert.IsTrue(componentManager.GetPackedPool<PotionCooldownComponent>().Has(TargetEntityId), "A corpse is reached, as an action reaches one.");
        Assert.AreEqual(-1, StackQuantity(componentManager, CasterEntityId, PotionId));
    }

    [TestMethod]
    public void Request_FromADeadEntity_IsDropped()
    {
        var (system, componentManager, _, _) = Build();
        var stackInstanceId = InventoryActions.AddItem(componentManager, CasterEntityId, PotionId, quantity: 1);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.GetPackedPool<DeadComponent>().Add(CasterEntityId, new DeadComponent(KilledBy: ActionSource.Admin, DiedAtFrame: 0));

        system.Update(default, 0);

        Assert.IsFalse(componentManager.GetPackedPool<PendingItemActivationComponent>().Has(CasterEntityId));
        Assert.AreEqual(1, StackQuantity(componentManager, CasterEntityId, PotionId));
    }

    [TestMethod]
    public void Potion_TargetOccupantAtTargetTile_HealsByHealFractionOfItsOwnMaxHealth()
    {
        var (system, componentManager, mapQuery, _) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        var stackInstanceId = InventoryActions.AddItem(componentManager, CasterEntityId, PotionId, quantity: 1);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        Assert.AreEqual(70, HealthOf(componentManager, TargetEntityId));
    }

    [TestMethod]
    public void Potion_AreaCoveringSeveralCellsOfOneTarget_HealsItOnce()
    {
        var (system, componentManager, mapQuery, _) = Build();
        var secondTile = new Vector3Int(TargetTile.X + 1, TargetTile.Y, TargetTile.Z);
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        mapQuery.SetOccupant(secondTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        var stackInstanceId = InventoryActions.AddItem(componentManager, CasterEntityId, PotionId, quantity: 1);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile, areaSize: 1)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        Assert.AreEqual(70, HealthOf(componentManager, TargetEntityId));
    }

    /// <summary>A Complex target (a body plan, no SimpleHealthComponent) must not be rejected by PotionTargetRule's presence gate -- proves ItemActivationSystem actually lands the effect instead of silently no-oping.</summary>
    [TestMethod]
    public void Potion_ComplexTargetWithBodyPartsAndNoSimpleHealth_HealsByHealFractionOfItsOwnMaxHealth()
    {
        var (system, componentManager, mapQuery, _) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        var bodyPartWorld = BodyPartTestWorld.WithParts(componentManager, TargetEntityId, ("Head", BodyPartType.Head, 40, 40, true), ("Torso", BodyPartType.Torso, 40, 160, true));
        var stackInstanceId = InventoryActions.AddItem(componentManager, CasterEntityId, PotionId, quantity: 1);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        Assert.IsFalse(componentManager.GetPackedPool<SimpleHealthComponent>().Has(TargetEntityId), "Sanity check: the target is Complex-only, no SimpleHealthComponent at all.");
        var totalCurrent = 0f;
        foreach (var part in bodyPartWorld.BodyParts.Parts(TargetEntityId))
        {
            totalCurrent += part.CurrentHealth;
        }

        // DirectHeal(0.5f) computes one total against the entity's overall max (Head 40 + Torso
        // 160 = 200), 0.5*200 = 100, split evenly across the 2 parts = 50 each
        // (ComplexHealthHeal.ApplyToAllParts) -- Head: 40 + 50 = 90, clamped to its own max of 40
        // -> stays 40. Torso: 40 + 50 = 90, under its max of 160 -> 90. Total: 40 + 90 = 130.
        Assert.AreEqual(130f, totalCurrent);
        var cooldown = componentManager.GetPackedPool<PotionCooldownComponent>().GetReadonly(TargetEntityId);
        Assert.AreEqual(PotionCooldownEffects.DurationFrames, PotionCooldownEffects.FramesRemaining(cooldown, now: 0), "The potion must still land -- cooldown resets the same as a Simple target's would.");
    }

    /// <summary>Nothing targets across the simulated/frozen seam: a potion landing on a frozen creature's tile leaves it untouched -- no heal, no cooldown -- and never reads its pools, which an unbuilt skeleton doesn't hold.</summary>
    [TestMethod]
    public void Potion_FrozenOccupantAtTargetTile_IsNotTargeted()
    {
        var (system, componentManager, mapQuery, _) = Build(withProcessingTiers: true);
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new ProcessingTierComponent(ProcessingTierLevel.Borough));
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        var stackInstanceId = InventoryActions.AddItem(componentManager, CasterEntityId, PotionId, quantity: 1);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        Assert.AreEqual(20, HealthOf(componentManager, TargetEntityId));
        Assert.IsFalse(componentManager.GetPackedPool<PotionCooldownComponent>().Has(TargetEntityId));
    }

    [TestMethod]
    public void ManaPotion_TargetOccupantAtTargetTile_FullyRestoresMana()
    {
        var (system, componentManager, mapQuery, _) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        componentManager.Merge(TargetEntityId, new ManaComponent(currentMana: 3, baseMaximumMana: 10));
        var stackInstanceId = InventoryActions.AddItem(componentManager, CasterEntityId, ManaPotionId, quantity: 1);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        Assert.AreEqual(10, ManaOf(componentManager, TargetEntityId), "ManaFraction 1f -- a full restore regardless of starting mana.");
        Assert.AreEqual(20, HealthOf(componentManager, TargetEntityId), "No DirectHeal on the Mana Potion -- health must be untouched.");
    }

    /// <summary>An entity with Health but no ManaComponent (never gained a mana-costing action) is still a legitimate potion target -- the potion is consumed and the target's cooldown still resets, it just has nothing to restore.</summary>
    [TestMethod]
    public void ManaPotion_TargetHasNoManaComponent_StillConsumesPotionAndSetsCooldownButRestoresNothing()
    {
        var (system, componentManager, mapQuery, _) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        var stackInstanceId = InventoryActions.AddItem(componentManager, CasterEntityId, ManaPotionId, quantity: 1);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        Assert.IsFalse(componentManager.GetPackedPool<ManaComponent>().Has(TargetEntityId));
        Assert.AreEqual(-1, StackQuantity(componentManager, CasterEntityId, ManaPotionId), "The single potion was consumed -- StackQuantity's -1 sentinel means no stack found at all, per InventoryActions.RemoveOneUnit's own doc comment.");
        var cooldown = componentManager.GetPackedPool<PotionCooldownComponent>().GetReadonly(TargetEntityId);
        Assert.AreEqual(PotionCooldownEffects.DurationFrames, PotionCooldownEffects.FramesRemaining(cooldown, now: 0));
    }

    [TestMethod]
    public void Potion_Activation_DecrementsInventoryStackAndSetsActionLock()
    {
        var (system, componentManager, mapQuery, _) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        var stackInstanceId = InventoryActions.AddItem(componentManager, CasterEntityId, PotionId, quantity: 3);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        Assert.AreEqual(2, StackQuantity(componentManager, CasterEntityId, PotionId));
        Assert.AreEqual(60u, componentManager.GetPackedPool<ActionLockComponent>().GetReadonly(CasterEntityId).UnlockedAtFrame);
        Assert.IsFalse(componentManager.GetPackedPool<PendingItemActivationComponent>().Has(CasterEntityId));
    }

    /// <summary>The cooldown belongs to whoever the potion actually landed on -- TargetEntityId here, not the CasterEntityId who threw it. See ItemActivationSystem's own doc comment.</summary>
    [TestMethod]
    public void Potion_Activation_ResetsTargetsPotionCooldownToFull_NotCasters()
    {
        var (system, componentManager, mapQuery, _) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        var stackInstanceId = InventoryActions.AddItem(componentManager, CasterEntityId, PotionId, quantity: 1);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        var cooldown = componentManager.GetPackedPool<PotionCooldownComponent>().GetReadonly(TargetEntityId);
        Assert.AreEqual(PotionCooldownEffects.DurationFrames, PotionCooldownEffects.FramesRemaining(cooldown, now: 0));
        Assert.AreEqual(PotionCooldownEffects.DurationFrames, cooldown.TotalFrames);
        Assert.IsFalse(componentManager.GetPackedPool<PotionCooldownComponent>().Has(CasterEntityId), "Throwing at another entity must not touch the thrower's own cooldown.");
    }

    [TestMethod]
    public void Potion_ThrownAtSelf_ResetsCastersOwnCooldown()
    {
        var (system, componentManager, mapQuery, _) = Build();
        var selfTile = new Vector3Int(9, 9, 0);
        mapQuery.SetOccupant(selfTile, CasterEntityId);
        componentManager.Merge(CasterEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        var stackInstanceId = InventoryActions.AddItem(componentManager, CasterEntityId, PotionId, quantity: 1);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(selfTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        var cooldown = componentManager.GetPackedPool<PotionCooldownComponent>().GetReadonly(CasterEntityId);
        Assert.AreEqual(PotionCooldownEffects.DurationFrames, PotionCooldownEffects.FramesRemaining(cooldown, now: 0));
    }

    [TestMethod]
    public void Potion_TargetHasHighConstitution_ResetsCooldownToScaledDuration()
    {
        var (system, componentManager, mapQuery, _) = BuildWithAbilityScores();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        componentManager.GetPackedPool<AbilityScoresComponent>().Add(TargetEntityId, AbilityScoreTestPools.Score(AbilityScoreType.Constitution, baseValue: 300, total: 300));
        var stackInstanceId = InventoryActions.AddItem(componentManager, CasterEntityId, PotionId, quantity: 1);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        var cooldown = componentManager.GetPackedPool<PotionCooldownComponent>().GetReadonly(TargetEntityId);
        Assert.AreEqual(PotionCooldownEffects.MinDurationFrames, PotionCooldownEffects.FramesRemaining(cooldown, now: 0));
        Assert.AreEqual(PotionCooldownEffects.MinDurationFrames, cooldown.TotalFrames);
    }

    [TestMethod]
    public void Potion_CooldownStillActiveOnTarget_GrantsTargetAPoisonStackAndPublishesAbusedEventForTarget()
    {
        var (system, componentManager, mapQuery, eventBus) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        var stackInstanceId = InventoryActions.AddItem(componentManager, CasterEntityId, PotionId, quantity: 1);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        componentManager.GetPackedPool<PotionCooldownComponent>().Add(TargetEntityId, new PotionCooldownComponent(totalFrames: 1200, expiresAtFrame: 500));

        PotionCooldownAbusedEvent? published = null;
        eventBus.Subscribe<PotionCooldownAbusedEvent>(e => published = e);

        system.Update(default, 0);

        var displays = CreateStatusEffectDisplays(componentManager);
        Assert.AreEqual(1, StatusEffectQueries.CountStacks(displays, TargetEntityId, StatusEffectType.Poison));
        Assert.AreEqual(0, StatusEffectQueries.CountStacks(displays, CasterEntityId, StatusEffectType.Poison));
        Assert.IsNotNull(published);
        Assert.AreEqual(TargetEntityId, published!.EntityId);
    }

    /// <summary>Keys for every entity id up to lastEntityId, so entity id N has key N + 1 (TestSources.KeyOf).</summary>
    private static EntityKeys KeysIssuedThrough(int lastEntityId)
    {
        var entityKeys = new EntityKeys();
        for (var entityId = 0; entityId <= lastEntityId; entityId++)
        {
            entityKeys.Issue(entityId);
        }

        return entityKeys;
    }

    [TestMethod]
    public void Potion_ThrownOntoATargetStillOnCooldown_CreditsTheAbusePoisonToTheThrower()
    {
        var (system, componentManager, mapQuery, _) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        var stackInstanceId = InventoryActions.AddItem(componentManager, CasterEntityId, PotionId, quantity: 1);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        componentManager.GetPackedPool<PotionCooldownComponent>().Add(TargetEntityId, new PotionCooldownComponent(totalFrames: 1200, expiresAtFrame: 500));

        system.Update(default, 0);

        Assert.AreEqual(TestSources.KeyOf(CasterEntityId), componentManager.GetPackedPool<PoisonTimerComponent>().GetReadonly(TargetEntityId).Source.Key);
    }

    [TestMethod]
    public void Potion_CooldownNotActive_DoesNotGrantPoisonOrPublishAbusedEvent()
    {
        var (system, componentManager, mapQuery, eventBus) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        var stackInstanceId = InventoryActions.AddItem(componentManager, CasterEntityId, PotionId, quantity: 1);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        var published = false;
        eventBus.Subscribe<PotionCooldownAbusedEvent>(_ => published = true);

        system.Update(default, 0);

        Assert.AreEqual(0, StatusEffectQueries.CountStacks(CreateStatusEffectDisplays(componentManager), TargetEntityId, StatusEffectType.Poison));
        Assert.IsFalse(published);
    }

    [TestMethod]
    public void ItemNotInCasterInventory_DoesNothing()
    {
        var (system, componentManager, mapQuery, _) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId: 1, TestSelections.At(TargetTile)));

        system.Update(default, 0);

        Assert.AreEqual(20, HealthOf(componentManager, TargetEntityId));
        Assert.IsFalse(componentManager.GetPackedPool<PendingItemActivationComponent>().Has(CasterEntityId));
    }

    [TestMethod]
    public void ItemWithNoActivator_DoesNothingButStillConsumesTheRequest()
    {
        var (system, componentManager, _, _) = Build();
        var stackInstanceId = InventoryActions.AddItem(componentManager, CasterEntityId, NonConsumableId, quantity: 1);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));

        system.Update(default, 0);

        Assert.AreEqual(1, StackQuantity(componentManager, CasterEntityId, NonConsumableId));
        Assert.IsFalse(componentManager.GetPackedPool<ActionLockComponent>().Has(CasterEntityId));
    }

    [TestMethod]
    public void ActionLockAlreadyBlocked_DoesNothing()
    {
        var (system, componentManager, mapQuery, _) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        var stackInstanceId = InventoryActions.AddItem(componentManager, CasterEntityId, PotionId, quantity: 1);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 30, unlockedAtFrame: 30));

        system.Update(default, 0);

        Assert.AreEqual(20, HealthOf(componentManager, TargetEntityId));
        Assert.AreEqual(1, StackQuantity(componentManager, CasterEntityId, PotionId));
    }

    [TestMethod]
    public void CasterIsDead_DoesNothing()
    {
        var (system, componentManager, mapQuery, _) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        var stackInstanceId = InventoryActions.AddItem(componentManager, CasterEntityId, PotionId, quantity: 1);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.GetPackedPool<DeadComponent>().Add(CasterEntityId, new DeadComponent(KilledBy: ActionSource.Admin, DiedAtFrame: 0));

        system.Update(default, 0);

        Assert.AreEqual(20, HealthOf(componentManager, TargetEntityId));
        Assert.AreEqual(1, StackQuantity(componentManager, CasterEntityId, PotionId));
    }

    [TestMethod]
    public void HotkeyExpansionPotion_SelfShaped_GrantsTheCasterFiveMoreUnlockedSlotsWhereverAimed()
    {
        var (system, componentManager, mapQuery, _) = Build(casterIsPlayer: true);
        mapQuery.SetOccupant(new Vector3Int(1, 1, 0), CasterEntityId);
        componentManager.Merge(CasterEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        componentManager.GetPackedPool<HotkeyExpansionUnlockComponent>().Add(CasterEntityId, new HotkeyExpansionUnlockComponent(unlockedSlotCount: 10));
        var stackInstanceId = InventoryActions.AddItem(componentManager, CasterEntityId, HotkeyExpansionPotionId, quantity: 1);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        Assert.AreEqual((short)15, componentManager.GetPackedPool<HotkeyExpansionUnlockComponent>().GetReadonly(CasterEntityId).UnlockedSlotCount);
    }

    [TestMethod]
    public void HotkeyExpansionPotion_WouldExceedCap_ClampsToMaxUnlockedSlots()
    {
        var (system, componentManager, mapQuery, _) = Build(casterIsPlayer: true);
        mapQuery.SetOccupant(new Vector3Int(1, 1, 0), CasterEntityId);
        componentManager.Merge(CasterEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        componentManager.GetPackedPool<HotkeyExpansionUnlockComponent>().Add(CasterEntityId, new HotkeyExpansionUnlockComponent(unlockedSlotCount: 18));
        var stackInstanceId = InventoryActions.AddItem(componentManager, CasterEntityId, HotkeyExpansionPotionId, quantity: 1);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        Assert.AreEqual(HotkeyExpansion.MaxUnlockedSlots, componentManager.GetPackedPool<HotkeyExpansionUnlockComponent>().GetReadonly(CasterEntityId).UnlockedSlotCount);
    }

    private static ActionDefinition RuntimeSpell() => new(
        Guid.NewGuid(), "Ember Lance", null, "e", Color.OrangeRed, Tags: [],
        Effects: [new Effect([new DirectDamage(GameTags.DamagePhysical, 4, 6)])],
        Activator: new SpellActivator(new TargetingSpec(TargetShape.SingleTarget, MaximumRange: 6), new ActionTiming(ActionTimingCategory.Immediate)),
        Description: "A spear of flame.");

    private static bool Knows(ComponentManager componentManager, int entityId, Guid spellId) =>
        componentManager.GetMultiPool<ActionInstanceComponent>().CountMatching(entityId, new ActionIdMatcher(spellId)) > 0;

    private readonly struct ActionIdMatcher(Guid actionId) : IComponentMatcher<ActionInstanceComponent>
    {
        public bool Matches(in ActionInstanceComponent instance) => instance.ActionId == actionId;
    }

    [TestMethod]
    public void Tome_ReadByItsHolder_TeachesItsSpell_AndIsUsedUp()
    {
        var (system, componentManager, mapQuery, _) = Build();
        mapQuery.SetOccupant(new Vector3Int(1, 1, 0), CasterEntityId);
        var spell = RuntimeSpell();
        var stackInstanceId = Tomes.Grant(componentManager, CasterEntityId, spell);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        Assert.IsTrue(Knows(componentManager, CasterEntityId, spell.Id));
        Assert.AreEqual(0, componentManager.GetMultiPool<InventoryItemStackComponent>().CountForEntity(CasterEntityId));
        Assert.IsGreaterThan(0u, componentManager.GetPackedPool<ActionLockComponent>().GetReadonly(CasterEntityId).UnlockedAtFrame);
    }

    [TestMethod]
    public void Tome_OfASpellItsHolderKnows_IsRefused_AndNotUsedUp()
    {
        var (system, componentManager, mapQuery, _) = Build();
        mapQuery.SetOccupant(new Vector3Int(1, 1, 0), CasterEntityId);
        var spell = RuntimeSpell();
        ActionGrantEffects.Grant(componentManager, new ActionCatalog(), CasterEntityId, spell.Id, spell);
        var stackInstanceId = Tomes.Grant(componentManager, CasterEntityId, spell, quantity: 2);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        Assert.AreEqual(2, StackQuantity(componentManager, CasterEntityId, Tomes.ItemIdFor(spell.Id)));
        Assert.AreEqual(0u, componentManager.GetPackedPool<ActionLockComponent>().GetReadonly(CasterEntityId).UnlockedAtFrame);
        Assert.AreEqual(1, componentManager.GetMultiPool<ActionInstanceComponent>().CountMatching(CasterEntityId, new ActionIdMatcher(spell.Id)));
    }

    [TestMethod]
    public void Wand_ChargesRemaining_AppliesDamageAndMovesToAStackWithOneFewerCharge()
    {
        var (system, componentManager, mapQuery, _) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        var originalStackInstanceId = GrantWandAndGetStackInstanceId(componentManager, CasterEntityId, charges: 3, maxCharges: 3);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(originalStackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        DamageAssert.HealthAfterDamage(startingHealth: 20, expectedNormalDamage: 10, HealthOf(componentManager, TargetEntityId));
        Assert.AreEqual(60u, componentManager.GetPackedPool<ActionLockComponent>().GetReadonly(CasterEntityId).UnlockedAtFrame);
        Assert.IsFalse(componentManager.GetPackedPool<PendingItemActivationComponent>().Has(CasterEntityId));

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        Assert.IsFalse(InventoryQueries.TryFindByStackInstanceId(stacks, CasterEntityId, originalStackInstanceId, out _), "The original single-unit stack must be gone entirely once its one unit has moved, not left behind at Quantity: 0.");
        Assert.AreEqual(1, stacks.CountForEntity(CasterEntityId), "Exactly one stack -- the fired wand's -- should exist for the caster afterward.");
        Assert.IsTrue(InventoryQueries.TryGetStack(stacks, CasterEntityId, WandId, out var peeledStack));
        Assert.IsNotNull(peeledStack.Override);
        var wandActivator = (WandActivator)peeledStack.Override!.Activator!;
        Assert.AreEqual((ushort)2, wandActivator.Charges);
        Assert.AreEqual((ushort)3, wandActivator.MaxCharges);
    }

    [TestMethod]
    public void Wand_OverrideInstanceSharedWithAnotherHolder_OnlyTheFiringHoldersChargesChange()
    {
        const int otherHolderEntityId = 3;
        var (system, componentManager, mapQuery, _) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        var sharedDefinition = CreateWandDefinition(charges: 3, maxCharges: 3);
        InventoryActions.AddItemWithOverride(componentManager, CasterEntityId, sharedDefinition, quantity: 1);
        InventoryActions.AddItemWithOverride(componentManager, otherHolderEntityId, sharedDefinition, quantity: 1);
        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        Assert.IsTrue(InventoryQueries.TryGetStack(stacks, CasterEntityId, WandId, out var casterStack));
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(casterStack.StackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        Assert.IsTrue(InventoryQueries.TryGetStack(stacks, CasterEntityId, WandId, out var firedStack));
        Assert.AreEqual((ushort)2, ((WandActivator)firedStack.Override!.Activator!).Charges);
        Assert.IsTrue(InventoryQueries.TryGetStack(stacks, otherHolderEntityId, WandId, out var otherStack));
        Assert.AreSame(sharedDefinition, otherStack.Override);
        Assert.AreEqual((ushort)3, ((WandActivator)otherStack.Override!.Activator!).Charges);
        Assert.AreEqual((ushort)3, ((WandActivator)sharedDefinition.Activator!).Charges);
    }

    [TestMethod]
    public void Wand_HotkeySlotBoundToTheOriginalStack_IsRepointedToWhereverTheChargeLanded()
    {
        var (system, componentManager, mapQuery, _) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        var originalStackInstanceId = GrantWandAndGetStackInstanceId(componentManager, CasterEntityId, charges: 3, maxCharges: 3);
        var bindings = componentManager.GetMultiPool<ItemHotkeyBindingComponent>();
        bindings.Add(CasterEntityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot1, originalStackInstanceId));
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(originalStackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        Assert.IsTrue(ItemHotkeyBindingQueries.TryGet(bindings, CasterEntityId, HotkeySlot.Slot1, out var boundStackInstanceId));
        Assert.AreNotEqual(originalStackInstanceId, boundStackInstanceId, "The binding must follow the charge to wherever it actually landed, not stay pointed at the now-gone original stack.");
        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(componentManager.GetMultiPool<InventoryItemStackComponent>(), CasterEntityId, boundStackInstanceId, out _));
    }

    [TestMethod]
    public void Wand_LastChargeConsumed_DestroysTheStackWithoutLeavingAZeroChargeHusk()
    {
        var (system, componentManager, mapQuery, _) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        var stackInstanceId = GrantWandAndGetStackInstanceId(componentManager, CasterEntityId, charges: 1, maxCharges: 3);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        DamageAssert.HealthAfterDamage(startingHealth: 20, expectedNormalDamage: 10, HealthOf(componentManager, TargetEntityId), "The last charge still fires its effect.");
        Assert.AreEqual(0, componentManager.GetMultiPool<InventoryItemStackComponent>().CountForEntity(CasterEntityId), "The wand must be destroyed outright, not left behind as a permanent Charges: 0 stack.");
    }

    [TestMethod]
    public void Wand_NoChargesRemaining_DoesNothing()
    {
        var (system, componentManager, mapQuery, _) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        var stackInstanceId = GrantWandAndGetStackInstanceId(componentManager, CasterEntityId, charges: 0, maxCharges: 3);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        Assert.AreEqual(20, HealthOf(componentManager, TargetEntityId));
        Assert.IsFalse(componentManager.GetPackedPool<ActionLockComponent>().TryGetReadonly(CasterEntityId, out var actionLock) && actionLock.CurrentLockTotalFrames > 0);
        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(componentManager.GetMultiPool<InventoryItemStackComponent>(), CasterEntityId, stackInstanceId, out _), "An empty wand is inert, not consumed -- it stays exactly as it was.");
    }

    [TestMethod]
    public void Wand_ActionLockAlreadyBlocked_DoesNothing()
    {
        var (system, componentManager, mapQuery, _) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        var stackInstanceId = GrantWandAndGetStackInstanceId(componentManager, CasterEntityId, charges: 3, maxCharges: 3);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 30, unlockedAtFrame: 30));

        system.Update(default, 0);

        Assert.AreEqual(20, HealthOf(componentManager, TargetEntityId));
        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(componentManager.GetMultiPool<InventoryItemStackComponent>(), CasterEntityId, stackInstanceId, out var stackAfter));
        Assert.AreEqual((ushort)3, ((WandActivator)stackAfter.Override!.Activator!).Charges, "Blocked entirely by the shared ActionLock -- must never even spend a charge.");
    }

    [TestMethod]
    public void Wand_WhileItsUserIsDisabledFromSpells_IsRefused_AndSpendsNoCharge()
    {
        var (system, componentManager, mapQuery, _) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(currentHealth: 20, baseMaximumHealth: 100));
        DisabledActivations.Grant(componentManager.GetMultiPool<DisabledActivationComponent>(), CasterEntityId, Engine.Tags.GameplayTagQuery.Any([GameTags.Spell]), expiresAtFrame: 200);
        var stackInstanceId = GrantWandAndGetStackInstanceId(componentManager, CasterEntityId, charges: 3, maxCharges: 3);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        Assert.AreEqual(20, HealthOf(componentManager, TargetEntityId));
        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(componentManager.GetMultiPool<InventoryItemStackComponent>(), CasterEntityId, stackInstanceId, out var stack));
        Assert.AreEqual((ushort)3, ((WandActivator)stack.Override!.Activator!).Charges);
    }

    [TestMethod]
    public void Wand_Fired_RecordsNoMasteryOfItsSpell()
    {
        var (system, componentManager, _, _) = Build();
        var stackInstanceId = GrantWandAndGetStackInstanceId(componentManager, CasterEntityId, charges: 3, maxCharges: 3);
        componentManager.Merge(CasterEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(TargetTile)));
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        system.Update(default, 0);

        Assert.IsFalse(InventoryQueries.TryFindByStackInstanceId(componentManager.GetMultiPool<InventoryItemStackComponent>(), CasterEntityId, stackInstanceId, out _), "Precondition: the wand was fired.");
        Assert.AreEqual(0, componentManager.GetMultiPool<ScrollMasteryComponent>().CountForEntity(CasterEntityId));
    }
}
