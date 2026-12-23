using Game.Content;
using Game.Tags;
using Engine.ECS.Systems;
using Game.Blueprints.NPCs;
using Game.Modules.AbilityScores;
using Game.Modules.Actions;
using Game.Modules.Core.Components;
using Game.Modules.Health;
using Game.Modules.Health.Components;
using Game.Modules.Mana.Components;
using Game.Modules.Movement.Components;
using Game.Modules.StatModifiers;
using Game.World;
using Microsoft.Xna.Framework;

namespace Game.Blueprints.Races;

/// <summary>Small, green and smart.</summary>
public static class Goblin
{
    public static readonly Guid Id = new("1aa7b1c2-0b54-4745-b616-8aaff734a7d6");
    public const string Name = "Goblin";

    private static readonly string[] PersonalNameOptions = ["TestName1", "TestName2"];

    private const string Description = "Small, green and smart. What Goblins lack in physical strength they make up in pure spunk.";

    private static readonly string[] DisplayNames = DisplayNameCache.BuildDisplayNames(PersonalNameOptions, Name);

    public static readonly AppearanceFacet Appearance = new() { DisplayNames = DisplayNames, Description = Description, Glyph = "g", GlyphColor = Color.DarkGreen, SpriteId = BuiltInSpriteIds.Goblin };

    /// <summary>A goblin's eleven body parts, Head, Torso and Internal Vital, summing to 390.</summary>
    /// <remarks>
    /// Every Vital part holds more than any one hit short of a crit deals (Power Attack's 44, plus the strongest Strength
    /// bonus a Human rolls, plus Battle Fury's half again: about 83), so no single hit short of a crit kills a goblin from full
    /// health, and a hurt one lives to choose whether to flee. Arm and Leg each split off a Hand and Foot; Internal is
    /// Poison's own always-hit target. Not a final balance pass. VerticalPosition: Head 5, Torso/Internal 4, Arm 3, Hand 2,
    /// Leg 1, Foot 0.
    /// </remarks>
    public static readonly BodyPartTemplate[] BodyParts =
    [
        new BodyPartTemplate("Head", BodyPartType.Head, 5, 90, IsVital: true),
        new BodyPartTemplate("Torso", BodyPartType.Torso, 4, 100, IsVital: true),
        new BodyPartTemplate("Internal", BodyPartType.Internal, 4, 90, IsVital: true),
        new BodyPartTemplate("Left Arm", BodyPartType.Arm, 3, 15, IsVital: false),
        new BodyPartTemplate("Right Arm", BodyPartType.Arm, 3, 15, IsVital: false),
        new BodyPartTemplate("Left Hand", BodyPartType.Hand, 2, 5, IsVital: false),
        new BodyPartTemplate("Right Hand", BodyPartType.Hand, 2, 5, IsVital: false),
        new BodyPartTemplate("Left Leg", BodyPartType.Leg, 1, 25, IsVital: false),
        new BodyPartTemplate("Right Leg", BodyPartType.Leg, 1, 25, IsVital: false),
        new BodyPartTemplate("Left Foot", BodyPartType.Foot, 0, 10, IsVital: false),
        new BodyPartTemplate("Right Foot", BodyPartType.Foot, 0, 10, IsVital: false),
    ];

    /// <summary>Flat default for every NPC race, adjustable in a later balance pass -- see TODO.md's Stats entry.</summary>
    private const ushort DefaultAbilityScoreBaseValue = 5;

    /// <summary>Hardcoded stopgap until the Additive/Multiplicative bonuses system exists -- see TODO.md.</summary>
    private const ushort QuickAttackDamage = 10;

    /// <summary>Roughly double QuickAttackDamage, matching PowerAttackAction's own catalog ratio (18-22 -> 36-44) -- see TODO.md's Combat Overhaul: Dodge.</summary>
    private const ushort PowerAttackDamage = 20;

    /// <summary>Permanent racial toughness -- reduces all damage this goblin takes by 1, regardless of source (melee, ranged, status effects, contact hazards -- see HealthDamage.Apply, the single chokepoint IncomingDamage is consumed at).</summary>
    private const float DamageReductionAmount = -1f;

    /// <summary>Exactly one Heal (2 mana), then regeneration earns the next. Written by the race, so the pool sized from Intelligence that a mana-draining grant would otherwise give isn't.</summary>
    private const float MaximumMana = 2;

    /// <summary>What every creature of this race can do -- held on its race definition, not on each creature (see ActionGrant). Dodge has no override: it rolls its catalog definition unchanged.</summary>
    /// <remarks>Each override is made from the session's own definition and shared by every creature of this race (ActionGrant.Derived): an ActionDefinition is never changed in place, only replaced, and building it per creature was most of what a creature allocated.</remarks>
    public static readonly ActionGrant[] ActionGrants =
    [
        ActionGrant.Derived(BuiltInActionIds.QuickAttack, "Goblin.QuickAttack", static action => ActionOverrideEffects.OverrideFlatDamage(action, GameTags.DamagePhysicalBlunt, QuickAttackDamage)),
        ActionGrant.Derived(BuiltInActionIds.PowerAttack, "Goblin.PowerAttack", static action => ActionOverrideEffects.OverrideFlatDamage(action, GameTags.DamagePhysicalBlunt, PowerAttackDamage)),
        new(BuiltInActionIds.Dodge),
        new(BuiltInActionIds.Heal),
    ];

    public static readonly BlueprintDefinition Definition = new(Id, Name)
    {
        Build = Build,
        UsesItems = NPCs.TemporaryNpcLootGrant.AllCoreItemIds,
        Appearance = Appearance,
        Race = new RaceFacet(BodyParts) { DefaultAttack = BuiltInActionIds.Claw },
        Actions = ActionGrants,
        Behaviors = StandardBehaviors.GoblinGrants
    };

    private static void Build(BlueprintContext context)
    {
        var componentManager = context.ComponentManager;
        var entityId = context.EntityId;

        componentManager.Merge(entityId, new MovementComponent(null, null));
        componentManager.Merge(entityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));


        TemporaryNpcLootGrant.GrantRandomStartingLoot(componentManager, entityId, context.Rolls, context.Items);
        StartingCurrencyGrant.GrantRandomStartingGoldAndCredits(componentManager, entityId, context.Rolls);

        AbilityScoreEffects.GrantDefaults(componentManager, entityId, DefaultAbilityScoreBaseValue);
        componentManager.Merge(entityId, new ManaComponent(MaximumMana, MaximumMana));

        StatModifierEffects.Apply(componentManager, entityId, StatModifierTarget.IncomingDamage, StatModifierOperation.Additive, StatModifierPolarity.Buff,
            canModify: true, magnitude: DamageReductionAmount, expiresAtFrame: FrameDeadline.Never, ActionSource.Admin);
    }
}
