using System.Diagnostics.CodeAnalysis;
using Engine.Math;
using Game.World;

namespace Game.Floors;

/// <summary>The records of the neighborhoods unloading now, for what keeps something of theirs in them as their entities are destroyed.</summary>
/// <remarks>An unload is spread over frames, so several can be under way at once.</remarks>
public sealed class UnloadingNeighborhoodRecords
{
    private readonly Dictionary<(int CellX, int CellY), NeighborhoodRecord> _records = [];

    /// <summary>Whether no neighborhood is unloading, which every entity destroyed otherwise answers first.</summary>
    public bool IsEmpty => _records.Count == 0;

    public void Begin(NeighborhoodUnloadingEvent unloading) => _records[(unloading.CellX, unloading.CellY)] = unloading.Record;

    public void End(NeighborhoodUnloadedEvent unloaded) => _records.Remove((unloaded.CellX, unloaded.CellY));

    /// <summary>The record of the unloading neighborhood position is in; false when that neighborhood isn't unloading.</summary>
    public bool TryGetRecordAt(Vector3Int position, [MaybeNullWhen(false)] out NeighborhoodRecord record) =>
        _records.TryGetValue((Neighborhoods.CellOf(position.X), Neighborhoods.CellOf(position.Y)), out record);
}
