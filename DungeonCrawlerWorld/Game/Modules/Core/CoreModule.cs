using Engine.Content;
using Engine.Math;
using Engine.Modules;
using Engine.Tags;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Core.Components;
using Game.Modules.Core.Systems;
using Game.Tags;
using Microsoft.Xna.Framework;

namespace Game.Modules.Core;

/// <summary>Shared components reused across other modules: Transform, DisplayText, Glyph, Sprite, Background, ActionLock.</summary>
/// <cleanupVersion>1</cleanupVersion>
public sealed class CoreModule : IGameModule
{
    public static readonly Guid ModuleId = new("d9f6a1c4-8b2e-4f3a-9c1d-000000000001");

    public Guid Id => ModuleId;

    /// <summary>Declares every built-in activation tag with the roots it owns, and the Activation, Item category, Action category, Ability score and Damage type domains over them.</summary>
    /// <remarks>Declared here, on a module every build has, rather than by each module that uses a tag: a tag shared between modules would otherwise make one require the other, and content every build decodes names them (GameTags).</remarks>
    public void DeclareTags(GameplayTagDeclarations tags)
    {
        foreach (var (root, description, extensible) in GameTags.Roots)
        {
            tags.DeclareRoot(root, description, extensible, pluralDisplayName: GameTags.PluralDisplayNames.GetValueOrDefault(root));
        }

        foreach (var (tag, description) in GameTags.Tags)
        {
            tags.Declare(tag, description, pluralDisplayName: GameTags.PluralDisplayNames.GetValueOrDefault(tag));
        }

        tags.DeclareDomain(GameTagDomains.Activation, "What a use of something is, and what a condition on one names.", extensible: true, [.. GameTags.Roots.Select(root => root.Root)]);
        tags.DeclareDomain(GameTagDomains.ItemCategory, "The categories an item falls in.", extensible: false, [GameTags.Item]);
        tags.DeclareDomain(GameTagDomains.ActionCategory, "The categories an action falls in.", extensible: false, [GameTags.Action, GameTags.Spell]);
        tags.DeclareDomain(GameTagDomains.AbilityScore, "The ability score a use scales with.", extensible: false, [GameTags.StatsAbilityScore]);
        tags.DeclareDomain(GameTagDomains.DamageType, "The type of one portion of a hit.", extensible: true, GameTags.DamageTypes);
    }

    /// <summary>Nothing to configure -- kept because IGameModule requires it, and because Core is still a game module by every other measure.</summary>
    public void Configure(GameModuleContext context)
    {
    }

    /// <summary>Registers the content codecs for the serialized types this module owns.</summary>
    public void DeclareContentTypes(ContentTypeDeclarations contentTypes)
    {
        contentTypes.ContentVersion = 5;
        EffectContentCodecs.Register(contentTypes);
        EffectEntryCodecs.Register(contentTypes);
        Immunity.ImmunityContentCodecs.Register(contentTypes);
        contentTypes.RegisterValue(new Content.ContentRedirectCodec());
        Content.GameTextColorNames.Declare(contentTypes);
    }

    /// <summary>Registers core components with their appropriate component pools.</summary>
    /// <remarks>For each component type, defines the merge action for combining two of those components.</remarks>
    /// <param name="componentManager"></param>
    public void RegisterComponents(ComponentRegistration registration)
    {
        var componentManager = registration.ComponentManager;

        // Rare: an entity is named and drawn by its blueprint's appearance (see EntityNaming and
        // EntityAppearance), so only one that differs from it -- a destroyed container -- holds any
        // of the three below.
        componentManager.RegisterPackedPool<DisplayTextComponent>(static (ref existing, incoming) =>
        {
            existing.Name = existing.Name + " " + incoming.Name;
            existing.Description = existing.Description + Environment.NewLine + incoming.Description;
        }, initialCapacity: 64);

        componentManager.RegisterPackedPool<GlyphComponent>(static (ref existing, incoming) =>
        {
            existing.GlyphColor = Color.Lerp(existing.GlyphColor, incoming.GlyphColor, 0.5f);
        }, initialCapacity: 64);

        componentManager.RegisterPackedPool<SpriteComponent>(static (ref existing, incoming) => { }, initialCapacity: 64);

        // Rough estimate of potential non-blocking entity population.
        componentManager.RegisterMultiPool<NonBlockingComponent>(initialCapacity: 40_000);

        // The player's toggles and the few races that sense another layer by nature.
        componentManager.RegisterMultiPool<Sight.Components.LayerSenseComponent>(initialCapacity: 64);

        // Always very rare -- start small, grow on demand.
        componentManager.RegisterMultiPool<ForceBlockingComponent>(initialCapacity: 16);

        componentManager.RegisterPackedPool<SizeChangeComponent>(static (ref existing, incoming) => existing = incoming, initialCapacity: 16);

        componentManager.RegisterDirectPool<TransformComponent>(static (ref existing, incoming) =>
        {
            existing.Size = new Vector2Byte(
                (byte)((existing.Size.X + incoming.Size.X) / 2),
                (byte)((existing.Size.Y + incoming.Size.Y) / 2));
        });

        componentManager.RegisterPackedPool<ActionLockComponent>(static (ref existing, incoming) =>
        {
            existing.CurrentLockTotalFrames = MathUtility.ClampUShort(((existing.CurrentLockTotalFrames + incoming.CurrentLockTotalFrames) / 2), 0, ushort.MaxValue);

            // The later deadline wins rather than averaging: averaging two absolute frames would
            // invent a moment neither part asked for, and a merge must never shorten a lock that
            // is already running.
            existing.UnlockedAtFrame = System.Math.Max(existing.UnlockedAtFrame, incoming.UnlockedAtFrame);
        });
    }

    public void RegisterBehavior(BehaviorRegistration<GameModuleContext> registration)
    {
        var context = registration.Context;
        registration.SystemManager.Register(new SizeChangeExpirySystem(
            registration.ComponentManager.GetPackedPool<SizeChangeComponent>(),
            context.EntityFactory.SizeChanges,
            context.SimulationScope));
    }
}