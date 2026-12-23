using Game.Tags;
using Game.Blueprints.NPCs;
using Game.Modules.AbilityScores;
using Game.Modules.Actions;
using Game.Modules.Core.Components;
using Game.Modules.Movement.Components;
using Game.Modules.Health;
using Game.Modules.Immunity;
using Microsoft.Xna.Framework;

namespace Game.Blueprints.Races;

/// <summary>A test fixture race for immunities: simple health, and permanently immune to Physical, Fire and Poison -- no physical form to strike -- so only Magic, Energy, Lightning and Blast hurt it.</summary>
public static class Ghost
{
    public static readonly Guid Id = new("7e6d6a3a-6b8f-4f0a-9f2a-7c9b1e6f2a3d");
    public const string Name = "Ghost";

    private static readonly string[] PersonalNameOptions = ["Ghost1", "Ghost2"];

    private const string Description = "A wandering spirit with no physical form: weapons, fire and poison pass through it, but magic and raw energy still hurt it.";

    private const ushort MaximumHealth = 50;

    private static readonly string[] DisplayNames = DisplayNameCache.BuildDisplayNames(PersonalNameOptions, Name);

    /// <summary>Hardcoded stopgap until the Additive/Multiplicative bonuses system exists -- see TODO.md.</summary>
    private const ushort QuickAttackDamage = 5;

    /// <summary>Roughly double QuickAttackDamage, matching PowerAttackAction's own catalog ratio -- see TODO.md's Combat Overhaul: Dodge.</summary>
    private const ushort PowerAttackDamage = 10;

    /// <summary>Flat default for every NPC race, adjustable in a later balance pass -- see TODO.md's Stats entry.</summary>
    private const ushort DefaultAbilityScoreBaseValue = 5;

    /// <summary>ᗣ (U+15A3, Canadian Aboriginal Syllabics). Requires Symbola-Emoji.ttf loaded as a fallback font (see FontService)</summary>
    private const string Glyph = "G";

    public static readonly AppearanceFacet Appearance = new() { DisplayNames = DisplayNames, Description = Description, Glyph = Glyph, GlyphColor = Color.Blue, SpriteId = AppearanceFacet.NoSprite };

    /// <summary>What every creature of this race can do -- held on its race definition, not on each creature (see ActionGrant). Dodge has no override: it rolls its catalog definition unchanged.</summary>
    /// <remarks>Each override is made from the session's own definition and shared by every creature of this race (ActionGrant.Derived): an ActionDefinition is never changed in place, only replaced, and building it per creature was most of what a creature allocated.</remarks>
    public static readonly ActionGrant[] ActionGrants =
    [
        ActionGrant.Derived(BuiltInActionIds.QuickAttack, "Ghost.QuickAttack", static action => ActionOverrideEffects.OverrideFlatDamage(action, GameTags.DamagePhysicalBlunt, QuickAttackDamage)),
        ActionGrant.Derived(BuiltInActionIds.PowerAttack, "Ghost.PowerAttack", static action => ActionOverrideEffects.OverrideFlatDamage(action, GameTags.DamagePhysicalBlunt, PowerAttackDamage)),
        new(BuiltInActionIds.Dodge),
    ];

    public static readonly BlueprintDefinition Definition = new(Id, Name)
    {
        Build = Build,
        UsesItems = NPCs.TemporaryNpcLootGrant.AllCoreItemIds,
        Appearance = Appearance,
        Race = new RaceFacet { DefaultAttack = BuiltInActionIds.ChillingTouch },
        NonBlocking = NonBlockingKind.Phasing,
        Immunities = [BuiltInImmunityIds.Physical, BuiltInImmunityIds.Fire, BuiltInImmunityIds.Toxic],
        Actions = ActionGrants,
        Behaviors = StandardBehaviors.Grants,
        Layer = MapLayer.UnderGround
    };

    private static void Build(BlueprintContext context)
    {
        var componentManager = context.ComponentManager;
        var entityId = context.EntityId;

        MaximumHealthShift.MergeBaseMaximum(componentManager, entityId, MaximumHealth);
        componentManager.Merge(entityId, new MovementComponent(null, null));
        componentManager.Merge(entityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        TemporaryNpcLootGrant.GrantRandomStartingLoot(componentManager, entityId, context.Rolls, context.Items);

        AbilityScoreEffects.GrantDefaults(componentManager, entityId, DefaultAbilityScoreBaseValue);
    }
}
