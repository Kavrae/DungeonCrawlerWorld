using Game.World;

namespace Game.Floors;

/// <summary>What a session populates and streams its floor with, made by its build from a SessionFloor.</summary>
/// <remarks>Population and the streamer share the records and the builder, so a neighborhood's visits are counted in one place.</remarks>
/// <param name="Streamer">Already registered to run first in the frame; a second one on the same session would answer every window shift too.</param>
public sealed record BuiltFloor(NeighborhoodRecords Records, TestMapBuilder MapBuilder, NeighborhoodStreamer Streamer);
