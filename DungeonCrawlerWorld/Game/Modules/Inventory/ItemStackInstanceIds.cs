using System.Collections;

namespace Game.Modules.Inventory;

/// <summary>Several stacks of one inventory, by StackInstanceId, in the order they are to be moved.</summary>
/// <remarks>Never changes, holds each stack once, and is equal to another naming the same stacks in the same order, so whatever carries one can be compared by value.</remarks>
public sealed class ItemStackInstanceIds(IEnumerable<uint> stackInstanceIds) : IReadOnlyList<uint>, IEquatable<ItemStackInstanceIds>
{
    private readonly uint[] _stackInstanceIds = [.. stackInstanceIds.Distinct()];

    public int Count => _stackInstanceIds.Length;

    public uint this[int index] => _stackInstanceIds[index];

    public bool Equals(ItemStackInstanceIds? other) => other is not null && _stackInstanceIds.AsSpan().SequenceEqual(other._stackInstanceIds);

    public override bool Equals(object? obj) => Equals(obj as ItemStackInstanceIds);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var stackInstanceId in _stackInstanceIds)
        {
            hash.Add(stackInstanceId);
        }

        return hash.ToHashCode();
    }

    public IEnumerator<uint> GetEnumerator() => ((IEnumerable<uint>)_stackInstanceIds).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
