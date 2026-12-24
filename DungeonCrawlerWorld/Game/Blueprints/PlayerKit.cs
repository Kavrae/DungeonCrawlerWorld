using Game.Content;
using Game.Tags;
using Engine.ECS.Systems;
using Engine.Tiles;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Actions;
using Game.Modules.Auras;
using Game.Modules.Actions.Activators;
using Game.Modules.Actions.Components;
using Game.Modules.Health;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.Mana.Components;
using Game.Modules.StatModifiers;
using Game.World;
using Microsoft.Xna.Framework;

namespace Game.Blueprints;

/// <summary>
/// Everything the player has that its race and class don't give it: its own name, '@'/Player-sprite
/// look and PlayerControlled movement, its starting actions, hotkey bindings, inventory and permanent
/// modifiers.
/// </summary>
/// <remarks>
/// The last part the Player blueprint includes (Human, then Tank, then this), so it runs after both and can
/// override what they merged -- the overrides-after-parts pattern any part layered on top of a race
/// and a class uses. Tank runs after Human for the same reason: it sees the body parts Human granted
/// and takes its Complex-health path rather than its own standalone Simple baseline (see Tank's own
/// doc comment). The player's CrawlerComponent is its spawn request's (Crawler), not this part's -- see
/// FloorBuilder.CreatePlayer; a crawler's number belongs to the run, not to what it is made of.
/// </remarks>
public static class PlayerKit
{
    public static readonly Guid Id = new("d9f6a1c4-8b2e-4f3a-9c1d-000000000101");
    public const string Name = "Player";

    private const ushort MagicMissileDamage = 5;

    private const ushort WandOfFireballStartingQuantity = 10;

    /// <summary>TEMPORARY -- see Build.</summary>
    private const float TestingStartingMana = 30;

    /// <summary>Charge count for the TEMPORARY Adjacent-targeting test wand below -- arbitrary, just needs to be a few shots' worth.</summary>
    private const ushort TestAdjacentWandCharges = 5;

    /// <summary>Matches the Expansion group's old fixed slot count -- nobody loses hotkey access just because Expansion now grows past 10. See HotkeyExpansionUnlockComponent's own doc comment.</summary>
    private const byte DefaultUnlockedExpansionSlots = 5;

    /// <summary>PermanentHybridBuffTest -- exercises a permanent modifier granting both a flat and a percentage bonus at once. See StatModifierComponent's own doc comment for why this never mutates SimpleHealthComponent/ActionInstanceComponent directly.</summary>
    private const float PermanentOutgoingDamageBonus = 2f;
    private const float PermanentMaximumHealthMultiplierBonus = 0.5f;

    private const string PlayerName = "Player1";
    private const string PlayerDescription = "This is you. What else did you expect?";

    /// <summary>Crawler's Light: 4 at the crawler, falling to 1 four tiles out, so a crawler with no torch sees four tiles around them.</summary>
    private const ushort CrawlersLightPower = 4;

    private const byte CrawlersLightSize = 4;

    public static readonly BlueprintDefinition Definition = new(Id, Name)
    {
        Build = Build,
        UsesActions = [BuiltInActionIds.Heal, BuiltInActionIds.MagicMissile, BuiltInActionIds.ToxicStrike, BuiltInActionIds.ToxicAura, BuiltInActionIds.Lantern, BuiltInActionIds.Fireball, BuiltInActionIds.LightningBolt, BuiltInActionIds.FireFan, BuiltInActionIds.WallOfFire, BuiltInActionIds.RingOfLava, BuiltInActionIds.BattleFury, BuiltInActionIds.Torch, BuiltInActionIds.Dodge, BuiltInActionIds.PowerAttack, BuiltInActionIds.QuickAttack, BuiltInActionIds.Ascend, BuiltInActionIds.Descend, BuiltInActionIds.SkySense, BuiltInActionIds.EarthSense, BuiltInActionIds.EarthMissile, BuiltInActionIds.Grow, BuiltInActionIds.Shrink],
        UsesItems = [BuiltInItemIds.WandOfFireball, BuiltInItemIds.HealthPotion, BuiltInItemIds.ManaPotion, BuiltInItemIds.HotkeyExpansionPotion, BuiltInItemIds.DamagePotion, BuiltInItemIds.ToxicPotion, BuiltInItemIds.ToxicIdol, BuiltInItemIds.DreadIdol, BuiltInItemIds.ScrollOfHealing, BuiltInItemIds.ScrollOfTorch, BuiltInItemIds.ImmunityTestPotion, BuiltInItemIds.ResistanceTestPotion, BuiltInItemIds.DraughtOfPlenty, BuiltInItemIds.DraughtOfThrift, BuiltInItemIds.DraughtOfVenom, BuiltInItemIds.DraughtOfRadiance, BuiltInItemIds.DraughtOfDampening],
        Auras = [new AuraGrant(BuiltInAuraIds.CrawlersLight, CrawlersLightPower, CrawlersLightSize)],
        Appearance = new() { Name = PlayerName, Description = PlayerDescription, Glyph = "@", GlyphColor = Color.White, SpriteId = BuiltInSpriteIds.Player },
    };

    /// <summary>TEMPORARY -- see TestComposedSpell.</summary>
    private static readonly Guid TestComposedSpellId = new("6b0e2f4c-91d3-4a7e-b5c8-3f1d9a2e7c40");

    private const ushort TestComposedSpellManaCost = 8;

    /// <summary>TEMPORARY: a spell made at runtime from an existing spell's effects -- Fireball's burst, thrown at once at one target -- to be held by a tome.</summary>
    private static ActionDefinition TestComposedSpell(ActionDefinition fireball) => fireball with
    {
        Id = TestComposedSpellId,
        Name = "Ember Lance",
        Activator = new SpellActivator(
            new TargetingSpec(TargetShape.SingleTarget, MaximumRange: 6, Path: TargetPath.Projectile, ProjectileHitCount: 1, AimLineOfSight: LineOfSightRule.Required),
            new ActionTiming(ActionTimingCategory.Immediate)),
        Description = "A thin spear of flame thrown at a single foe, searing it and leaving it burning.",
        Summary = "Fire damage to one target, inflicts Burning.",
        ActivationEffects = [new Effect([new ManaDrain(TestComposedSpellManaCost)])],
    };

    private static void Build(BlueprintContext context)
    {
        var componentManager = context.ComponentManager;
        var entityId = context.EntityId;

        ItemGrants.Grant(componentManager, entityId, context.Items.Get(BuiltInItemIds.WandOfFireball), quantity: WandOfFireballStartingQuantity);

        // TEMPORARY -- exercises an Override in a field other than charges: a single Wand of
        // Fireball with Adjacent targeting instead of the normal Circle, a stack of its own beside
        // the batch above. Remove once a real, player-driven way to change a non-charge field exists.
        var baseWand = context.Items.Get(BuiltInItemIds.WandOfFireball);
        var adjacentTargetingWand = baseWand with
        {
            Activator = ((WandActivator)baseWand.Activator!) with { Targeting = new TargetingSpec(TargetShape.Adjacent, MaximumRange: 0, Modes: TargetingModes.GroundOnly, Anchor: TargetAnchor.Caster), Charges = TestAdjacentWandCharges, MaxCharges = TestAdjacentWandCharges },
        };
        InventoryActions.AddItemWithOverride(componentManager, entityId, adjacentTargetingWand, quantity: 1);

        var actions = context.Actions;
        var magicMissileOverride = ActionOverrideEffects.OverrideFlatDamage(actions.Get(BuiltInActionIds.MagicMissile), GameTags.DamageEnergy, MagicMissileDamage);
        ActionGrantEffects.Grant(componentManager, actions, entityId, BuiltInActionIds.Heal, overrideDefinition: null);
        ActionGrantEffects.Grant(componentManager, actions, entityId, BuiltInActionIds.MagicMissile, overrideDefinition: magicMissileOverride);
        ActionGrantEffects.Grant(componentManager, actions, entityId, BuiltInActionIds.ToxicStrike, overrideDefinition: null);
        ActionGrantEffects.Grant(componentManager, actions, entityId, BuiltInActionIds.ToxicAura, overrideDefinition: null);
        ActionGrantEffects.Grant(componentManager, actions, entityId, BuiltInActionIds.Lantern, overrideDefinition: null);
        ActionGrantEffects.Grant(componentManager, actions, entityId, BuiltInActionIds.Fireball, overrideDefinition: null);
        ActionGrantEffects.Grant(componentManager, actions, entityId, BuiltInActionIds.LightningBolt, overrideDefinition: null);
        ActionGrantEffects.Grant(componentManager, actions, entityId, BuiltInActionIds.FireFan, overrideDefinition: null);
        ActionGrantEffects.Grant(componentManager, actions, entityId, BuiltInActionIds.WallOfFire, overrideDefinition: null);
        ActionGrantEffects.Grant(componentManager, actions, entityId, BuiltInActionIds.RingOfLava, overrideDefinition: null);
        ActionGrantEffects.Grant(componentManager, actions, entityId, BuiltInActionIds.BattleFury, overrideDefinition: null);
        ActionGrantEffects.Grant(componentManager, actions, entityId, BuiltInActionIds.Torch, overrideDefinition: null);
        ActionGrantEffects.Grant(componentManager, actions, entityId, BuiltInActionIds.Ascend, overrideDefinition: null);
        ActionGrantEffects.Grant(componentManager, actions, entityId, BuiltInActionIds.Descend, overrideDefinition: null);
        ActionGrantEffects.Grant(componentManager, actions, entityId, BuiltInActionIds.SkySense, overrideDefinition: null);
        ActionGrantEffects.Grant(componentManager, actions, entityId, BuiltInActionIds.EarthSense, overrideDefinition: null);
        ActionGrantEffects.Grant(componentManager, actions, entityId, BuiltInActionIds.EarthMissile, overrideDefinition: null);

        // TEMPORARY, for testing creatures that change size. Used from the Actions window: neither is bound to a slot.
        ActionGrantEffects.Grant(componentManager, actions, entityId, BuiltInActionIds.Grow, overrideDefinition: null);
        ActionGrantEffects.Grant(componentManager, actions, entityId, BuiltInActionIds.Shrink, overrideDefinition: null);

        // TEMPORARY, for testing spells (Fireball costs 15): 30 mana whatever Intelligence would give. Remove once mana is balanced.
        var mana = componentManager.GetPackedPool<ManaComponent>();
        mana.Remove(entityId);
        mana.Add(entityId, new ManaComponent(TestingStartingMana, TestingStartingMana));

        // F/Q/R are the defaults for Dodge/PowerAttack/QuickAttack (Combat Overhaul: Dodge,
        // TODO.md) -- hotkey slots are never dedicated, only defaulted when available, so this
        // simply replaces whatever a slot previously defaulted to. Base1 (Q) previously defaulted
        // to HealAction -- still granted to the player above, just no longer hotkey-bound by
        // default until a rebind UI exists.
        componentManager.Merge(entityId, new ActionHotkeyBindingComponent(HotkeySlot.Utility1, BuiltInActionIds.Dodge));
        componentManager.Merge(entityId, new ActionHotkeyBindingComponent(HotkeySlot.Base1, BuiltInActionIds.PowerAttack));
        componentManager.Merge(entityId, new ActionHotkeyBindingComponent(HotkeySlot.Base2, BuiltInActionIds.MagicMissile));
        componentManager.Merge(entityId, new ActionHotkeyBindingComponent(HotkeySlot.Base3, BuiltInActionIds.QuickAttack));

        if (DefaultAttacks.TryGetOfRace(context, out var defaultAttackId))
        {
            ActionGrantEffects.Grant(componentManager, actions, entityId, defaultAttackId, overrideDefinition: null);
            componentManager.Merge(entityId, new ActionHotkeyBindingComponent(HotkeySlot.DefaultAttack, defaultAttackId));
        }

        // TEMPORARY -- nothing lets the player bind an action to a slot yet, so Toxic Aura is bound here to be
        // usable at all. Slot 7 is a locked expansion slot until a Hotkey Expansion Potion unlocks it, like the
        // Toxic Idol's Slot 6. Remove once a rebind UI exists.
        componentManager.Merge(entityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot7, BuiltInActionIds.ToxicAura));

        // TEMPORARY, like Toxic Aura's binding above: Fireball takes the first slot nothing else is bound to (Slot8, locked until a
        // Hotkey Expansion Potion unlocks it). Remove once a rebind UI exists.
        componentManager.Merge(entityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot8, BuiltInActionIds.Fireball));

        // TEMPORARY, like the two above: the Lantern (test content for a toggle placing an aura anchor) on Slot9, unlocked by the fourth
        // Hotkey Expansion Potion. Remove with LanternAction.
        componentManager.Merge(entityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot9, BuiltInActionIds.Lantern));

        // TEMPORARY, like the three above: Lightning Bolt (Line) on Slot10, unlocked by the first Hotkey Expansion Potion, and Fire Fan
        // (Cone) on Slot11, unlocked by the second, for testing Line and Cone targeting. Remove once a rebind UI exists.
        componentManager.Merge(entityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot10, BuiltInActionIds.LightningBolt));
        componentManager.Merge(entityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot11, BuiltInActionIds.FireFan));

        // TEMPORARY, like the ones above: Wall of Fire (Wall) on Slot12 and Ring of Lava (Ring, a terrain change on each tile) on
        // Slot13, locked until Hotkey Expansion Potions unlock them, for testing the Wall and Ring shapes. Remove once a rebind UI exists.
        componentManager.Merge(entityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot12, BuiltInActionIds.WallOfFire));
        componentManager.Merge(entityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot13, BuiltInActionIds.RingOfLava));

        // TEMPORARY, like the ones above: Battle Fury (a self-targeted outgoing damage buff) on Slot14. Remove once a rebind UI exists.
        componentManager.Merge(entityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot14, BuiltInActionIds.BattleFury));

        // TEMPORARY, like the ones above: going up and down a map layer, sensing the ones above and below, and a missile between
        // Ground and Underground, for testing the layers. Remove once a rebind UI exists.
        componentManager.Merge(entityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot15, BuiltInActionIds.Ascend));
        componentManager.Merge(entityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot16, BuiltInActionIds.Descend));
        componentManager.Merge(entityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot17, BuiltInActionIds.SkySense));
        componentManager.Merge(entityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot18, BuiltInActionIds.EarthSense));
        componentManager.Merge(entityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot19, BuiltInActionIds.EarthMissile));

        componentManager.Merge(entityId, new MenuCommandHotkeyBindingComponent(HotkeySlot.Menu1, BuiltInMenuCommandIds.Health));
        componentManager.Merge(entityId, new MenuCommandHotkeyBindingComponent(HotkeySlot.Menu2, BuiltInMenuCommandIds.Actions));
        componentManager.Merge(entityId, new MenuCommandHotkeyBindingComponent(HotkeySlot.Menu3, BuiltInMenuCommandIds.Inventory));
        componentManager.Merge(entityId, new MenuCommandHotkeyBindingComponent(HotkeySlot.Menu4, BuiltInMenuCommandIds.AbilityScores));
        componentManager.Merge(entityId, new MenuCommandHotkeyBindingComponent(HotkeySlot.Menu5, BuiltInMenuCommandIds.SwitchTargetingMode));
        componentManager.Merge(entityId, new HotkeyExpansionUnlockComponent(unlockedSlotCount: DefaultUnlockedExpansionSlots));

        StartingCurrencyGrant.GrantFixedStartingGold(componentManager, entityId);

        // ItemHotkeyBindingComponent binds by StackInstanceId, not ItemDefinitionId (see its own
        // doc comment) -- AddItem's return value is the exact stack each of these starting grants
        // landed in, which is what gets bound below.
        var healthPotionStackId = InventoryActions.AddItem(componentManager, entityId, BuiltInItemIds.HealthPotion, quantity: 5);
        var manaPotionStackId = InventoryActions.AddItem(componentManager, entityId, BuiltInItemIds.ManaPotion, quantity: 5);
        var hotkeyExpansionPotionStackId = InventoryActions.AddItem(componentManager, entityId, BuiltInItemIds.HotkeyExpansionPotion, quantity: 4);
        var damagePotionStackId = InventoryActions.AddItem(componentManager, entityId, BuiltInItemIds.DamagePotion, quantity: 5);
        var toxicPotionStackId = InventoryActions.AddItem(componentManager, entityId, BuiltInItemIds.ToxicPotion, quantity: 5);
        var toxicIdolStackId = InventoryActions.AddItem(componentManager, entityId, BuiltInItemIds.ToxicIdol, quantity: 1);
        InventoryActions.AddItem(componentManager, entityId, BuiltInItemIds.DreadIdol, quantity: 3);
        InventoryActions.AddItem(componentManager, entityId, BuiltInItemIds.ScrollOfHealing, quantity: 5);
        InventoryActions.AddItem(componentManager, entityId, BuiltInItemIds.ScrollOfTorch, quantity: 5);
        InventoryActions.AddItem(componentManager, entityId, BuiltInItemIds.ImmunityTestPotion, quantity: 5);
        InventoryActions.AddItem(componentManager, entityId, BuiltInItemIds.ResistanceTestPotion, quantity: 5);
        InventoryActions.AddItem(componentManager, entityId, BuiltInItemIds.DraughtOfDampening, quantity: 5);
        InventoryActions.AddItem(componentManager, entityId, BuiltInItemIds.DraughtOfStillness, quantity: 5);

        // TEMPORARY test tomes: one of a spell the player already knows (refused, never used up), and two of a spell
        // composed here from Fireball's effects, which the player learns from the first. Remove once tomes drop as loot.
        var fireball = actions.Get(BuiltInActionIds.Fireball);
        Tomes.Grant(componentManager, entityId, fireball);
        Tomes.Grant(componentManager, entityId, TestComposedSpell(fireball), quantity: 2);

        // TEMPORARY test content for stat modifiers on every effect amount (ModifierTestPotions). Remove with them.
        foreach (var modifierTestPotionId in (Guid[])[BuiltInItemIds.DraughtOfPlenty, BuiltInItemIds.DraughtOfThrift, BuiltInItemIds.DraughtOfVenom, BuiltInItemIds.DraughtOfRadiance])
        {
            InventoryActions.AddItem(componentManager, entityId, modifierTestPotionId, quantity: 3);
        }

        componentManager.Merge(entityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot1, healthPotionStackId));
        componentManager.Merge(entityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot2, manaPotionStackId));
        componentManager.Merge(entityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot3, hotkeyExpansionPotionStackId));
        componentManager.Merge(entityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot4, damagePotionStackId));
        componentManager.Merge(entityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot5, toxicPotionStackId));
        componentManager.Merge(entityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot6, toxicIdolStackId));

        StatModifierEffects.Apply(componentManager, entityId, StatModifierTarget.OutgoingDamage, StatModifierOperation.Additive, StatModifierPolarity.Buff,
            canModify: true, magnitude: PermanentOutgoingDamageBonus, expiresAtFrame: FrameDeadline.Never, ActionSource.Admin);
        MaximumHealthShift.ApplyModifier(componentManager, context.Definitions, entityId, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff,
            canModify: true, magnitude: PermanentMaximumHealthMultiplierBonus, expiresAtFrame: FrameDeadline.Never, ActionSource.Admin);
    }
}
