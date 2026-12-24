using Engine.ECS.Components.Stores;
using Engine.Math;
using Game.Blueprints;
using Game.Modules.Core;
using Game.Modules.Core.Components;

namespace Game.World;

/// <summary>Grows and shrinks entities for a while, one tile each way, and gives them their own size back.</summary>
/// <remarks>
/// An entity has one size change at a time (SizeChangeComponent): the same change again only lasts longer, and the opposite
/// one ends it. A size stays from 1 to ResolvedBlueprint.MaximumFootprintTiles tiles each way, each counted
/// alone, so a 2x3 entity grows to 3x3. Tiny is the size below 1x1: a 1x1 entity shrinks to it, sharing its tile, and a Tiny
/// one, which can't shrink, grows out of it at the footprint it has.
/// </remarks>
public sealed class SizeChanges(EntityResizer resizer, DirectComponentPool<TransformComponent> transforms, MultiComponentPool<NonBlockingComponent> nonBlocking, PackedComponentPool<SizeChangeComponent> changes)
{
    /// <summary>Changes entityId's size until expiresAtFrame, or ends or extends the change it has; false when nothing changed, for want of room or because it is as large or small as it can be.</summary>
    public bool TryChange(int entityId, SizeChangeDirection direction, uint expiresAtFrame)
    {
        if (changes.TryGetReadonly(entityId, out var current))
        {
            if (current.Direction != direction)
            {
                return TryEnd(entityId);
            }

            using var change = changes.Write(entityId);
            change.Value.ExpiresAtFrame = System.Math.Max(current.ExpiresAtFrame, expiresAtFrame);
            return true;
        }

        if (!transforms.TryGetReadonly(entityId, out var transform))
        {
            return false;
        }

        var isTiny = IsTiny(entityId);
        var (size, changesTiny) = Changed(transform.Size, isTiny, direction);
        if ((size == transform.Size && !changesTiny) || !TryTake(entityId, size, isTiny != changesTiny, everyTinySource: true))
        {
            return false;
        }

        changes.Add(entityId, ChangeOf(transform.Size, size, direction, changesTiny, expiresAtFrame));
        return true;
    }

    /// <summary>The size entityId has without its size change.</summary>
    public Vector2Byte OwnSizeOf(int entityId)
    {
        var size = transforms.GetReadonly(entityId).Size;
        return changes.TryGetReadonly(entityId, out var change)
            ? new Vector2Byte((byte)(size.X - change.AddedColumns), (byte)(size.Y - change.AddedRows))
            : size;
    }

    /// <summary>Makes ownSize the size entityId has without its size change, which stays on top of it; false, changing nothing, when there is no room.</summary>
    public bool TrySetOwnSize(int entityId, Vector2Byte ownSize)
    {
        if (!changes.TryGetReadonly(entityId, out var change))
        {
            return resizer.TryResize(entityId, ownSize);
        }

        var isOwnTiny = change.ChangesTiny ? change.Direction == SizeChangeDirection.Grow : IsTiny(entityId);
        var (size, changesTiny) = Changed(ownSize, isOwnTiny, change.Direction);
        if (!TryTake(entityId, size, isOwnTiny != changesTiny, everyTinySource: change.Direction == SizeChangeDirection.Grow))
        {
            return false;
        }

        changes.Remove(entityId);
        changes.Add(entityId, ChangeOf(ownSize, size, change.Direction, changesTiny, change.ExpiresAtFrame));
        return true;
    }

    /// <summary>Gives entityId size, Tiny or not; false, changing nothing, when there is no room.</summary>
    private bool TryTake(int entityId, Vector2Byte size, bool isTiny, bool everyTinySource)
    {
        var wasTiny = IsTiny(entityId);
        if (wasTiny && !isTiny && !resizer.TryEndTiny(entityId, everyTinySource))
        {
            return false;
        }

        if (!resizer.TryResize(entityId, size))
        {
            if (wasTiny && !isTiny)
            {
                resizer.MakeTiny(entityId);
            }

            return false;
        }

        if (isTiny && !wasTiny)
        {
            resizer.MakeTiny(entityId);
        }

        return true;
    }

    /// <summary>Gives entityId its own size back, leaving its SizeChangeComponent for the caller to remove; false when there is no room.</summary>
    internal bool TryRestoreSize(int entityId)
    {
        if (!changes.TryGetReadonly(entityId, out var change) || !change.ChangesTiny)
        {
            return resizer.TryResize(entityId, OwnSizeOf(entityId));
        }

        if (change.Direction == SizeChangeDirection.Shrink)
        {
            return resizer.TryEndTiny(entityId, everySource: false);
        }

        resizer.MakeTiny(entityId);
        return true;
    }

    private bool IsTiny(int entityId) => (NonBlockingQueries.CombinedKind(nonBlocking, entityId) & NonBlockingKind.Tiny) != 0;

    private bool TryEnd(int entityId)
    {
        if (!TryRestoreSize(entityId))
        {
            return false;
        }

        changes.Remove(entityId);
        return true;
    }

    /// <summary>What an entity of size, Tiny or not, changes to: another footprint, or the same one with being Tiny changed.</summary>
    private static (Vector2Byte Size, bool ChangesTiny) Changed(Vector2Byte size, bool isTiny, SizeChangeDirection direction)
    {
        if (isTiny)
        {
            return (size, direction == SizeChangeDirection.Grow);
        }

        var changed = new Vector2Byte(Changed(size.X, direction), Changed(size.Y, direction));
        return (changed, direction == SizeChangeDirection.Shrink && changed == size);
    }

    private static byte Changed(byte tiles, SizeChangeDirection direction) =>
        (byte)System.Math.Clamp(tiles + (direction == SizeChangeDirection.Grow ? 1 : -1), 1, ResolvedBlueprint.MaximumFootprintTiles);

    private static SizeChangeComponent ChangeOf(Vector2Byte ownSize, Vector2Byte size, SizeChangeDirection direction, bool changesTiny, uint expiresAtFrame) =>
        new(direction, (sbyte)(size.X - ownSize.X), (sbyte)(size.Y - ownSize.Y), changesTiny, expiresAtFrame);
}
