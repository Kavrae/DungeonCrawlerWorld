using Game.World;

namespace Game.Floors;

/// <summary>The floor a session is built to stream: what decides its neighborhoods, and how fast they load.</summary>
/// <remarks>Given to GameBootstrapper.Build, which makes the BuiltFloor from it. A session built without one streams nothing: a tool's, or a test's of something else.</remarks>
/// <param name="Records">The floor's neighborhood records, seeded with the session's seed: fresh ones for a new game.</param>
public sealed record SessionFloor(NeighborhoodRecords Records)
{
    /// <summary>Units of work the streamer spends per frame.</summary>
    public int StreamingBudgetPerFrame { get; init; } = NeighborhoodStreamer.DefaultBudgetPerFrame;

    /// <summary>How many of the streamer's updates after a load is queued it may start.</summary>
    public int StreamingStartDelayFrames { get; init; } = NeighborhoodStreamer.DefaultStartDelayFrames;
}
