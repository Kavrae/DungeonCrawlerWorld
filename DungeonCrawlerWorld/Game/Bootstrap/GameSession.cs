using Engine.ECS.Context;
using Engine.ECS.Systems;
using Engine.Modules;
using Engine.Settings;
using Game.Spawning;
using Game.World;

namespace Game.Bootstrap;

/// <summary>Everything a built game session offers the code outside Game: its ECS, World, catalogs, views and machinery.</summary>
/// <remarks>
/// Built once from the session's GameBuildPass, taking every member from its GameModuleContext by name, so a new
/// service is one property here rather than a positional field threaded through every bundle. The GameModuleContext
/// itself stays the modules' build-phase API and is not exposed.
/// </remarks>
public sealed class GameSession
{
    private readonly Modules.GameModuleContext _context;

    public GameSession(GameBuildPassResult buildPass, IReadOnlyList<ModuleFailure> moduleFailures, SpawnRecordRebuilder spawnRecordRebuilder, EntityTeleporter teleporter, Content.ContentStore? contentStore = null)
    {
        var context = buildPass.Context;
        _context = context;

        EcsContext = buildPass.EcsContext;
        World = buildPass.World;
        Catalogs = new GameCatalogs(context);
        SimulationClock = context.SimulationClock;
        var playerWalk = Modules.Actions.PlayerWalk.For(buildPass.World, context);
        Views = new GameViews(buildPass.World, context, buildPass.LocalTierRoster, playerWalk);
        Commands = new GameCommands(buildPass.World, context, playerWalk);
        Internals = new GameSessionInternals(buildPass.Factory, spawnRecordRebuilder, teleporter, context.ProcessingTierResolver, buildPass.LocalTierRoster, context.MovedEntities, context.AuraField, context.UniqueEntities, context.ContentCatalogLoader, context.PlayerSight, new Modules.Sight.LightPreview(context.Light, buildPass.World), context.ClassGrants, context.FloorProgress, context.ClassAdvancement, buildPass.Floor);
        ModuleFailures = moduleFailures;
        Settings = buildPass.Declarations.Settings;
        SettingsOverrides = buildPass.Declarations.SettingsOverrides;
        SettingsFailures = buildPass.Declarations.SettingsFailures;
        ContentStore = contentStore;
        Content = context.Content;
        ContentChecks = new Content.ContentChecks(context.GameplayTags, context.ContentTypes.TextColorNames, context.Auras, context.Terrain, context.StatusEffectAppliers, context.Immunities, spriteExists: context.Content.HasSprite);
    }

    /// <summary>The checks a definition is put through one at a time against this session -- what an editor asks of a record it changes.</summary>
    public Content.ContentChecks ContentChecks { get; }

    public EcsContext EcsContext { get; }

    public World.World World { get; }

    public GameCatalogs Catalogs { get; }

    /// <summary>The simulation's "now" -- the clock the session's SystemManager advances.</summary>
    public SimulationClock SimulationClock { get; }

    /// <summary>How long the session has been simulated: paused time isn't counted.</summary>
    public TimeSpan TimePlayed => TimeSpan.FromSeconds((double)SimulationClock.CurrentFrame / GameFrameRate.FramesPerSecond);

    public GameViews Views { get; }

    public GameCommands Commands { get; }

    public GameSessionInternals Internals { get; }

    /// <summary>Every mod DLL or type that failed to load or validate.</summary>
    public IReadOnlyList<ModuleFailure> ModuleFailures { get; }

    /// <summary>Every setting the session's modules declared, resolved.</summary>
    public SettingValues Settings { get; }

    /// <summary>Where the session creates and overrides definitions: its save's; null for a session with no save.</summary>
    public Content.ContentStore? ContentStore { get; }

    /// <summary>The content the session was built from, across its layers, and where each record came from.</summary>
    public Content.GameContent Content { get; }

    /// <summary>What the session's content left out, and why: every failing record of a build made with collectsContentFailures, and otherwise a save's failing records, which never stop a game.</summary>
    public IReadOnlyList<Engine.Content.ContentFailure> ContentFailures => _context.ContentFailures;

    /// <summary>The override each setting that has one took, and the layer it came from.</summary>
    public IReadOnlyList<AppliedSettingOverride> SettingsOverrides { get; }

    /// <summary>Every setting override that was rejected.</summary>
    public IReadOnlyList<SettingsFailure> SettingsFailures { get; }
}
