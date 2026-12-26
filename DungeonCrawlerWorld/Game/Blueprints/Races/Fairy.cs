using Game.Tags;
using Engine.Utilities;
using Game.Blueprints.NPCs;
using Game.Modules.AbilityScores;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Core.Components;
using Game.Modules.Health;
using Game.Modules.Health.Components;
using Game.Modules.Mana.Components;
using Game.Modules.Movement.Components;
using Game.Modules.Sight;
using Game.Modules.Sight.Components;
using Microsoft.Xna.Framework;

namespace Game.Blueprints.Races;

/// <summary>Their magic is stored in their wings.</summary>
public static class Fairy
{
    public static readonly Guid Id = new("c22f6339-0a56-4528-b818-10052a831dc5");
    public const string Name = "Fairy";

    private static readonly string[] PersonalNameOptions = ["Fairy1", "Fairy2"];

    private const string Description = "TODO fairy description. Their magic is stored in their wings.";

    private static readonly string[] DisplayNames = DisplayNameCache.BuildDisplayNames(PersonalNameOptions, Name);

    public static readonly AppearanceFacet Appearance = new() { DisplayNames = DisplayNames, Description = Description, Glyph = "f", GlyphColor = Color.DeepPink, SpriteId = AppearanceFacet.NoSprite };

    /// <summary>A fairy's thirteen body parts, Head, Torso and Internal Vital, summing to 100.</summary>
    /// <remarks>
    /// The one race with wings: while either works, injured legs don't slow it (BodyPartEffectsSystem). VerticalPosition:
    /// Head 5, Torso/Internal/Wings 4, Arms 3, Hands 2, Legs 1, Feet 0.
    /// </remarks>
    public static readonly BodyPartTemplate[] BodyParts =
    [
        new BodyPartTemplate("Head", BodyPartType.Head, 5, 14, IsVital: true),
        new BodyPartTemplate("Torso", BodyPartType.Torso, 4, 20, IsVital: true),
        new BodyPartTemplate("Internal", BodyPartType.Internal, 4, 10, IsVital: true),
        new BodyPartTemplate("Left Wing", BodyPartType.Wing, 4, 10, IsVital: false),
        new BodyPartTemplate("Right Wing", BodyPartType.Wing, 4, 10, IsVital: false),
        new BodyPartTemplate("Left Arm", BodyPartType.Arm, 3, 5, IsVital: false),
        new BodyPartTemplate("Right Arm", BodyPartType.Arm, 3, 5, IsVital: false),
        new BodyPartTemplate("Left Hand", BodyPartType.Hand, 2, 3, IsVital: false),
        new BodyPartTemplate("Right Hand", BodyPartType.Hand, 2, 3, IsVital: false),
        new BodyPartTemplate("Left Leg", BodyPartType.Leg, 1, 7, IsVital: false),
        new BodyPartTemplate("Right Leg", BodyPartType.Leg, 1, 7, IsVital: false),
        new BodyPartTemplate("Left Foot", BodyPartType.Foot, 0, 3, IsVital: false),
        new BodyPartTemplate("Right Foot", BodyPartType.Foot, 0, 3, IsVital: false),
    ];

    /// <summary>Hardcoded stopgap until the Additive/Multiplicative bonuses system exists -- see TODO.md.</summary>
    private const ushort QuickAttackDamage = 3;

    /// <summary>Roughly double QuickAttackDamage, matching PowerAttackAction's own catalog ratio -- see TODO.md's Combat Overhaul: Dodge.</summary>
    private const ushort PowerAttackDamage = 6;

    /// <summary>Flat default for every NPC race, adjustable in a later balance pass -- see TODO.md's Stats entry.</summary>
    private const ushort DefaultAbilityScoreBaseValue = 5;

    private const int MagicMissileRange = 8;

    private const ushort MagicMissileDamage = 8;

    private static readonly ushort MagicMissileWindupFrames = GameTiming.FramesForSeconds(1f);

    /// <summary>Enough mana for three Magic Missiles and one Heal, regenerating, so a Fairy runs dry and waits like a caster.</summary>
    private const float MaximumMana = 17;

    /// <summary>What every creature of this race can do -- held on its race definition, not on each creature (see ActionGrant). Dodge has no override: it rolls its catalog definition unchanged.</summary>
    /// <remarks>
    /// Each override is made from the session's own definition and shared by every creature of this race (ActionGrant.Derived):
    /// an ActionDefinition is never changed in place, only replaced, and building it per creature was most of what a creature
    /// allocated. Magic Missile is TEMPORARY: the first NPC ranged attack, to see targeting modes in play -- wound up for a
    /// second, over a shorter range, for less damage. The catalog spell, and the player's, stay Immediate with range 20.
    /// </remarks>
    public static readonly ActionGrant[] ActionGrants =
    [
        ActionGrant.Derived(BuiltInActionIds.QuickAttack, "Fairy.QuickAttack", static action => ActionOverrideEffects.OverrideFlatDamage(action, GameTags.DamagePhysicalBlunt, QuickAttackDamage)),
        ActionGrant.Derived(BuiltInActionIds.PowerAttack, "Fairy.PowerAttack", static action => ActionOverrideEffects.OverrideFlatDamage(action, GameTags.DamagePhysicalBlunt, PowerAttackDamage)),
        new(BuiltInActionIds.Dodge),
        new(BuiltInActionIds.Heal),
        ActionGrant.Derived(BuiltInActionIds.MagicMissile, "Fairy.MagicMissile", BuildMagicMissileOverride),
    ];

    private static ActionDefinition BuildMagicMissileOverride(ActionDefinition magicMissile)
    {
        var catalogSpell = ActionOverrideEffects.OverrideFlatDamage(magicMissile, GameTags.DamageEnergy, MagicMissileDamage);
        var spell = (SpellActivator)catalogSpell.Activator;
        return catalogSpell with
        {
            Activator = spell with
            {
                Targeting = spell.Targeting with { MaximumRange = MagicMissileRange },
                Timing = new ActionTiming(ActionTimingCategory.Delayed, ActionLockFrames: MagicMissileWindupFrames, CooldownFrames: null),
            },
        };
    }

    public static readonly BlueprintDefinition Definition = new(Id, Name)
    {
        Build = Build,
        UsesItems = NPCs.TemporaryNpcLootGrant.AllCoreItemIds,
        Appearance = Appearance,
        Race = new RaceFacet(BodyParts) { DefaultAttack = BuiltInActionIds.Spark },
        Actions = ActionGrants,
        Behaviors = StandardBehaviors.Grants,
        Layer = MapLayer.Flying
    };

    private static void Build(BlueprintContext context)
    {
        var componentManager = context.ComponentManager;
        var entityId = context.EntityId;

        componentManager.Merge(entityId, new MovementComponent(null, null));
        componentManager.Merge(entityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        componentManager.Merge(entityId, new ManaComponent(MaximumMana, MaximumMana));
        componentManager.Merge(entityId, new LayerSenseComponent(LayerSense.Sky));

        TemporaryNpcLootGrant.GrantRandomStartingLoot(componentManager, entityId, context.Rolls, context.Items);
        StartingCurrencyGrant.GrantRandomStartingGoldAndCredits(componentManager, entityId, context.Rolls);

        AbilityScoreEffects.GrantDefaults(componentManager, entityId, DefaultAbilityScoreBaseValue);
    }
}
