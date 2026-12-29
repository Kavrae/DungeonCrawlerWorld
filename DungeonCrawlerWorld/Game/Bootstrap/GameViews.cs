using Game.Modules;
using Game.Modules.Actions;
using Game.Modules.Health;
using Game.Modules.ProcessingTier;
using Game.Spawning;
using Game.Views;

namespace Game.Bootstrap;

/// <summary>The read-only views over a game session's state that everything outside Game reads it through.</summary>
public sealed class GameViews
{
    public GameViews(World.World world, GameModuleContext context, LocalTierRoster localTierRoster, IPlayerWalkView playerWalk)
    {
        PlayerWalk = playerWalk;
        var componentManager = context.ComponentManager;

        MapView = new MapViewQuery(world, componentManager, context.Terrain, context.Definitions, context.Items, context.SimulationClock, context.PlayerSight);
        EntityBodyParts = EntityBodyParts.For(componentManager, context.Definitions);
        EntityActions = EntityActions.For(componentManager, context.Actions, context.Definitions);
        EntityNaming = context.EntityNaming;
        InventoryView = new InventoryView(componentManager, context.Items, context.PlayerQuery);
        ShopView = new ShopView(componentManager);
        CurrencyView = new CurrencyView(componentManager);
        HotkeyBindingView = new HotkeyBindingView(componentManager);
        HealthView = new HealthView(componentManager, EntityBodyParts, context.Immunities);
        StatModifierView = new StatModifierView(componentManager);
        AbilityScoreView = new AbilityScoreView(componentManager);
        ActionStateView = new ActionStateView(componentManager, EntityActions, context.Items, localTierRoster, context.EffectServices, context.Toggles, context.SimulationClock);
        TargetingView = new TargetingView(context.TargetResolution, context.PlayerAimResolution);
        TransformView = new TransformView(componentManager);
        EntityStepView = new EntityStepView(componentManager, context.MovedEntities, context.SimulationClock);
        AuraView = new AuraView(context.AuraField, context.AuraPulses, context.Auras, context.PlayerQuery, context.EffectServices.DamageImmunities);
        SightView = new SightView(context.PlayerSight, context.Light);
        LayerSenseView = new LayerSenseView(componentManager, context.PlayerQuery, context.LayerSenses, context.Definitions);
        ProcessingTierView = new ProcessingTierView(context.ProcessingTierResolver, world);
        ActionSourceNaming = new ActionSourceNaming(context.Terrain, context.Auras, context.EntityKeys);
        NpcDecisions = new NpcDecisionView(componentManager, context.NpcDecisions, context.PlayerQuery, context.SimulationClock);
        ComponentInspection = new ComponentInspectionView(componentManager, context.Definitions, Game.ComponentProperties.GameComponentPropertyMeanings.For(context));
        ContentSpriteIds = new ContentSpriteIds(context.Definitions, context.Terrain, context.Actions, context.Items, context.Lootboxes);
        ActivationPreviews = new ActivationPreviews(context.EffectServices, context.SimulationClock);
    }

    public IMapViewQuery MapView { get; }

    /// <summary>The player's walk: where it goes and the steps still to take. PlayerCommands starts and stops it.</summary>
    public IPlayerWalkView PlayerWalk { get; }

    /// <summary>Every sprite the content declares, for Presentation to check against the manifest it loaded.</summary>
    public ContentSpriteIds ContentSpriteIds { get; }

    public EntityBodyParts EntityBodyParts { get; }

    public EntityActions EntityActions { get; }

    public EntityNaming EntityNaming { get; }

    public InventoryView InventoryView { get; }

    public ShopView ShopView { get; }

    public CurrencyView CurrencyView { get; }

    public HotkeyBindingView HotkeyBindingView { get; }

    public HealthView HealthView { get; }

    public StatModifierView StatModifierView { get; }

    public AbilityScoreView AbilityScoreView { get; }

    public ActionStateView ActionStateView { get; }

    /// <summary>What an action's, item's or aura's amounts would be when used, each with the steps from its base.</summary>
    public ActivationPreviews ActivationPreviews { get; }

    /// <summary>Targeting selections, previews and windup landings, all through the resolution activations use.</summary>
    public TargetingView TargetingView { get; }

    public TransformView TransformView { get; }

    /// <summary>The last simulated frame's moves and how long each mover waits before its next step.</summary>
    public EntityStepView EntityStepView { get; }

    /// <summary>Where auras reach on the map and how strongly.</summary>
    public AuraView AuraView { get; }

    /// <summary>What the player can see now and has seen this session.</summary>
    public SightView SightView { get; }

    /// <summary>What the player can tell of the map layers next to their own.</summary>
    public LayerSenseView LayerSenseView { get; }

    /// <summary>Where the processing tiers start and end on the map.</summary>
    public ProcessingTierView ProcessingTierView { get; }

    /// <summary>The name shown for what caused an effect: an entity, a terrain, an aura.</summary>
    public ActionSourceNaming ActionSourceNaming { get; }

    /// <summary>What an inspected NPC decides with and what it last decided, for the Admin Mode inspection readout.</summary>
    public NpcDecisionView NpcDecisions { get; }

    /// <summary>Admin inspection of an entity's components through their property tables, as named rows.</summary>
    public ComponentInspectionView ComponentInspection { get; }
}
