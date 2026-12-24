using Game.Tags;
using Game.Modules.AbilityScores;
using Game.Modules.Actions;
using Game.Modules.Core.Components;
using Game.Modules.Health;
using Game.Modules.Health.Components;
using Game.Modules.Movement.Components;
using Microsoft.Xna.Framework;

namespace Game.Blueprints.Races;

/// <summary>A four-legged scavenger, and the one race that isn't upright: its head is level with its body.</summary>
/// <remarks>Spawned only from Admin Mode until Janitor Mobs exist (TODO.md "Janitor Mobs").</remarks>
public static class Rat
{
    public static readonly Guid Id = new("5b0c8f3e-2d41-4a7c-9e65-b1f7d0a3c284");
    public const string Name = "Rat";

    private const string Description = "Low to the ground, always hungry, and never far from something dead.";

    /// <summary>Half a goblin's: the least dangerous thing in the dungeon that still bites.</summary>
    private const ushort QuickAttackDamage = 5;

    /// <summary>Flat default for every NPC race, adjustable in a later balance pass -- see TODO.md's Stats entry.</summary>
    private const ushort DefaultAbilityScoreBaseValue = 5;

    public static readonly AppearanceFacet Appearance = new() { DisplayNames = [Name], Description = Description, Glyph = "r", GlyphColor = Color.SaddleBrown, SpriteId = AppearanceFacet.NoSprite };

    /// <summary>A rat's eleven body parts, Head, Torso and Internal Vital, summing to 60.</summary>
    /// <remarks>VerticalPosition: Head, Torso and Internal 2, Legs 1, Feet 0. The head is listed first, so it is the topmost of the three.</remarks>
    public static readonly BodyPartTemplate[] BodyParts =
    [
        new BodyPartTemplate("Head", BodyPartType.Head, 2, 10, IsVital: true),
        new BodyPartTemplate("Torso", BodyPartType.Torso, 2, 20, IsVital: true),
        new BodyPartTemplate("Internal", BodyPartType.Internal, 2, 10, IsVital: true),
        new BodyPartTemplate("Front Left Leg", BodyPartType.Leg, 1, 4, IsVital: false),
        new BodyPartTemplate("Front Right Leg", BodyPartType.Leg, 1, 4, IsVital: false),
        new BodyPartTemplate("Back Left Leg", BodyPartType.Leg, 1, 4, IsVital: false),
        new BodyPartTemplate("Back Right Leg", BodyPartType.Leg, 1, 4, IsVital: false),
        new BodyPartTemplate("Front Left Foot", BodyPartType.Foot, 0, 1, IsVital: false),
        new BodyPartTemplate("Front Right Foot", BodyPartType.Foot, 0, 1, IsVital: false),
        new BodyPartTemplate("Back Left Foot", BodyPartType.Foot, 0, 1, IsVital: false),
        new BodyPartTemplate("Back Right Foot", BodyPartType.Foot, 0, 1, IsVital: false),
    ];

    /// <summary>What every rat can do -- held on its race definition, not on each creature (see ActionGrant).</summary>
    public static readonly ActionGrant[] ActionGrants =
    [
        ActionGrant.Derived(BuiltInActionIds.QuickAttack, "Rat.QuickAttack", static action => ActionOverrideEffects.OverrideFlatDamage(action, GameTags.DamagePhysicalBlunt, QuickAttackDamage)),
        new(BuiltInActionIds.Dodge),
    ];

    public static readonly BlueprintDefinition Definition = new(Id, Name)
    {
        Build = Build,
        Appearance = Appearance,
        Race = new RaceFacet(BodyParts) { DefaultAttack = BuiltInActionIds.Claw },
        Actions = ActionGrants,
        Behaviors = StandardBehaviors.Grants
    };

    private static void Build(BlueprintContext context)
    {
        var componentManager = context.ComponentManager;
        var entityId = context.EntityId;

        componentManager.Merge(entityId, new MovementComponent(null, null));
        componentManager.Merge(entityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        AbilityScoreEffects.GrantDefaults(componentManager, entityId, DefaultAbilityScoreBaseValue);
    }
}
