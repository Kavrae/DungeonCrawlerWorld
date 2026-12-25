using Game.Modules.Core.Components;
using Game.World;

namespace Game.Effects.Entries;

/// <summary>Which way a LayerChange moves its target.</summary>
public enum LayerDirection : byte
{
    /// <summary>One MapLayer up: Underground to Ground, Ground to Flying.</summary>
    Up,

    /// <summary>One MapLayer down: Flying to Ground, Ground to Underground.</summary>
    Down,
}

/// <summary>Moves context.TargetEntityId one MapLayer up or down, keeping its X and Y.</summary>
/// <remarks>
/// Through EntityTeleporter, so tiers, auras and terrain contact follow the move, and a walk, an attack and a windup aimed
/// from the old layer end. Refused, before anything is spent, where there is no such layer (NoLayerThere) and where the
/// target's footprint doesn't fit on it, for a wall or another creature (NoRoomThere).
/// </remarks>
public sealed record LayerChange(LayerDirection Direction) : IEffectEntry
{
    public EffectBearing Bearing => EffectBearing.Neutral;

    public EffectRefusal CanApply(in EffectContext context, ref EffectReservations reservations)
    {
        if (!TryGetDestination(in context, out var destination))
        {
            return EffectRefusal.NoLayerThere;
        }

        return context.Services.Teleporter.CanTeleport(context.TargetEntityId, destination) ? EffectRefusal.None : EffectRefusal.NoRoomThere;
    }

    public EffectOutcome Apply(in EffectContext context) =>
        TryGetDestination(in context, out var destination) && context.Services.Teleporter.TryTeleport(context.TargetEntityId, destination)
            ? EffectOutcome.Applied
            : EffectOutcome.NoEffect;

    private bool TryGetDestination(in EffectContext context, out Engine.Math.Vector3Int destination)
    {
        destination = default;
        var world = context.Services.World;
        if (!context.Services.ComponentManager.GetDirectPool<TransformComponent>().TryGetReadonly(context.TargetEntityId, out var transform) || !world.IsOnMap(transform.Position))
        {
            return false;
        }

        destination = transform.Position with { Z = transform.Position.Z + (Direction == LayerDirection.Up ? 1 : -1) };
        return world.IsOnMap(destination);
    }
}
