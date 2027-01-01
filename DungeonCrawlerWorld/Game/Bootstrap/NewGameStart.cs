using System.Runtime;
using Engine.Diagnostics;
using Engine.Math;
using Game.Floors;
using Game.Spawning;
using Game.Terrain;
using Game.World;

namespace Game.Bootstrap;

/// <summary>Starts a new game in a session just built with a floor: populates the floor, puts the player in it and enters it.</summary>
/// <remarks>
/// The order is part of what a seed gives (IMPLEMENTATION-NOTES "A session owns its floor; starting a new game"). Whatever must hear the player spawn subscribes
/// before Run; EcsContext.BeginSession stays the host's, after it. CentreWindowOn and ReserveWindowCapacity are apart
/// because a session that isn't started from nothing needs them too.
/// </remarks>
public static class NewGameStart
{
    private const int WindowNeighborhoods = 9;

    /// <summary>How many neighborhoods' worth of built creatures a walk settles at: the last two centres' plus the one being promoted.</summary>
    private const int PeakBuiltNeighborhoods = 3;

    private const double HeadroomMargin = 1.1;

    /// <summary>Runs every step of a new game's start, once per session.</summary>
    /// <param name="compactsHeap">Whether to hand back the memory population grew through, before the aura field grows its own: for a program about to be played, since the collection is forced and blocking.</param>
    /// <returns>The entities reserved for trades.</returns>
    /// <exception cref="InvalidOperationException">The session was built without a floor. Nothing is changed.</exception>
    public static ReservedEntityIds Run(GameSession gameSession, bool compactsHeap)
    {
        var floor = gameSession.Internals.Floor ?? throw new InvalidOperationException("A new game needs a session built with a floor.");
        var ecsContext = gameSession.EcsContext;
        var world = gameSession.World;
        var tierResolver = gameSession.Internals.ProcessingTierResolver;

        var playerEntityId = FloorBuilder.ReservePlayerEntity(ecsContext);
        var reservedEntityIds = FloorBuilder.ReserveTradeOfferEntities(ecsContext);

        // Set to where the player is aimed at spawning before population, so creatures are born with
        // their processing tier as their first component instead of being tiered and then migrated.
        // The player lands on the nearest free cell to this after population; ProcessingTierSystem's
        // first update treats any difference as an ordinary player move and walks the Local boundary.
        var playerSpawnOrigin = FloorBuilder.PlayerSpawnOrigin(gameSession.Catalogs.Areas);
        CentreWindowOn(gameSession, playerSpawnOrigin);

        IReadOnlyList<IReadOnlyList<TerrainAuraCell>> plannedAuraCells;
        using (EngineHooks.DiagnosticScope("Entity Population"))
        {
            plannedAuraCells = FloorBuilder.PopulateFloor(world, floor);
        }

        using (EngineHooks.DiagnosticScope("Player Spawn"))
        {
            FloorBuilder.CreatePlayer(world, ecsContext, floor.Records.WorldSeed, gameSession.Internals.Factory, gameSession.Catalogs.Definitions, gameSession.Views.EntityNaming, playerEntityId, playerSpawnOrigin, tierResolver);
            world.PlayerEntityId = playerEntityId;

            ecsContext.EventBus.Publish(new EnteredDungeonEvent());
            gameSession.Internals.FloorProgress.Enter(floor.Records.FloorNumber);
        }

        ReserveWindowCapacity(gameSession);
        if (compactsHeap)
        {
            CompactHeap();
        }

        // Built now, from the cells population's plans listed, rather than on the first frame or the
        // first draw. After the compaction, not before: built while population's garbage was still
        // held, the field's own growth raised the peak working set by about 210 MB.
        gameSession.Internals.AuraField.EnsureBuiltFrom(plannedAuraCells);

        return reservedEntityIds;
    }

    /// <summary>Sets the position tiers are worked out from, and on a map that streams, the neighborhood its window is centred on.</summary>
    /// <remarks>Before anything is spawned. A bounded map has no window unless its caller sets one.</remarks>
    public static void CentreWindowOn(GameSession gameSession, Vector3Int position)
    {
        var tierResolver = gameSession.Internals.ProcessingTierResolver;
        tierResolver.SetReferencePosition(position);
        if (!gameSession.World.Map.IsBounded)
        {
            tierResolver.SetWindowCenter(Neighborhoods.CellOf(position.X), Neighborhoods.CellOf(position.Y));
        }
    }

    /// <summary>Reserves room, on a map that streams, for the population it settles at, so no pool grows in the middle of a window shift.</summary>
    /// <remarks>
    /// The window holds its 9 neighborhoods plus a cache of recently dropped ones, so the population a
    /// session settles at is that much larger than the 9 it starts with. What only built creatures
    /// hold starts at the one simulated neighborhood and settles at about three: a creature stays
    /// built until its neighborhood unloads, and promotions wait for evictions' built creatures
    /// (ProcessingTierResolver.PromotionsHeld). Without this, each of the first shifts resized the
    /// largest pools mid-drain -- one 30-60 ms frame per shift.
    /// </remarks>
    public static void ReserveWindowCapacity(GameSession gameSession)
    {
        if (gameSession.World.Map.IsBounded)
        {
            return;
        }

        using (EngineHooks.DiagnosticScope("Window Headroom"))
        {
            var ecsContext = gameSession.EcsContext;
            var windowHeadroom = (WindowNeighborhoods + NeighborhoodStreamer.CacheSize) / (double)WindowNeighborhoods * HeadroomMargin;
            var builtHeadroom = PeakBuiltNeighborhoods * HeadroomMargin;
            ecsContext.EntityManager.ReserveCapacity((int)(ecsContext.EntityManager.LivingEntityCount * windowHeadroom));
            ecsContext.ComponentManager.ReserveHeadroom(componentType =>
                EntityFactory.SkeletonComponentTypes.Contains(componentType) ? windowHeadroom : builtHeadroom);
        }
    }

    /// <summary>Population grows every pool by doubling, and the GC keeps the heap it grew to long after the old arrays are garbage: one aggressive, compacting collection hands the rest back.</summary>
    private static void CompactHeap()
    {
        using (EngineHooks.DiagnosticScope("Heap Compaction"))
        {
            GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        }
    }
}
