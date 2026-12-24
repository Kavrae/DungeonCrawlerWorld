using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.Math;
using Engine.Tiles;
using Game.Modules.Core.Components;
using Game.Modules.Sight.Components;

namespace Game.Modules.Sight;

/// <summary>The one rule for what an entity can tell of the map layer next to its own: whether it can sense a layer, how far, and whether it senses a creature there.</summary>
/// <remarks>
/// <para>
/// PLAN-map-layer-interaction.md, Decision 1. Sky Sense joins Ground and Flying and Earth Sense joins Ground and
/// Underground, each both ways; Underground and Flying never sense each other. A sense reaches as far as the player sees
/// on their own layer (RangeTiles), measured between footprints, and height adds nothing.
/// </para>
/// <para>
/// Earth Sense feels through walls and darkness. Sky Sense looks: Ground and Flying share one sight
/// (PlayerSight.SightLayerOf), so the player senses there only what stands on a tile they see (IEntitySight, which never
/// limits an NPC).
/// </para>
/// </remarks>
public sealed class LayerSenses(MultiComponentPool<LayerSenseComponent> senses, DirectComponentPool<TransformComponent> transforms, IEntitySight sight)
{
    /// <summary>How far a sense reaches, in tiles of Chebyshev distance between footprints.</summary>
    public const int RangeTiles = PlayerSight.RadiusTiles;

    /// <summary>The sense that joins two layers, or null for one layer and itself and for two that nothing joins.</summary>
    public static LayerSense? SenseBetween(int layer, int otherLayer) => (Math.Min(layer, otherLayer), Math.Max(layer, otherLayer)) switch
    {
        ((int)MapLayer.UnderGround, (int)MapLayer.Ground) => LayerSense.Earth,
        ((int)MapLayer.Ground, (int)MapLayer.Flying) => LayerSense.Sky,
        _ => null,
    };

    /// <summary>Whether entityId, from the layer it is on, can sense layer: another layer that a sense it has joins to its own.</summary>
    public bool CanSense(int entityId, int layer) =>
        transforms.TryGetReadonly(entityId, out var transform) && SenseBetween(transform.Position.Z, layer) is { } sense && Has(entityId, sense);

    /// <summary>Whether entityId has sense, wherever it is.</summary>
    public bool Has(int entityId, LayerSense sense)
    {
        for (var denseIndex = senses.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = senses.GetNextDenseIndex(denseIndex))
        {
            if (senses.GetReadonlyByDenseIndex(denseIndex).Sense == sense)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether entityId senses otherEntityId: on a layer it can sense, in range, and, by Sky Sense, on a tile it sees.</summary>
    public bool Senses(int entityId, int otherEntityId)
    {
        if (!transforms.TryGetReadonly(entityId, out var transform) ||
            !transforms.TryGetReadonly(otherEntityId, out var other) ||
            SenseBetween(transform.Position.Z, other.Position.Z) is not { } sense ||
            !Has(entityId, sense) ||
            GridDistance.ChebyshevDistance(transform.Position, transform.Size, other.Position, other.Size) > RangeTiles)
        {
            return false;
        }

        return sense == LayerSense.Earth || sight.Sees(entityId, otherEntityId);
    }

    /// <summary>Whether entityId feels tile by Earth Sense, through walls and darkness: on the layer it joins to its own, in range.</summary>
    public bool Feels(int entityId, Vector3Int tile) =>
        transforms.TryGetReadonly(entityId, out var transform) &&
        SenseBetween(transform.Position.Z, tile.Z) == LayerSense.Earth &&
        Has(entityId, LayerSense.Earth) &&
        GridDistance.ChebyshevDistance(transform.Position, transform.Size, tile, new Vector2Byte(1, 1)) <= RangeTiles;

    /// <summary>Gives entityId sense under heldGrantKey, its toggle's key or LayerSenseComponent.NoHeldGrantKey for one that lasts for good, which is never held twice.</summary>
    public static void Grant(MultiComponentPool<LayerSenseComponent> senses, int entityId, LayerSense sense, uint heldGrantKey)
    {
        if (heldGrantKey == LayerSenseComponent.NoHeldGrantKey && senses.TryGetFirst(entityId, new LayerSenseMatcher(sense, heldGrantKey), out _))
        {
            return;
        }

        senses.Add(entityId, new LayerSenseComponent(sense, heldGrantKey));
    }

    /// <summary>Takes back the sense entityId's toggle heldGrantKey holds; any other instance of it stays.</summary>
    public static void RevokeHeld(MultiComponentPool<LayerSenseComponent> senses, int entityId, LayerSense sense, uint heldGrantKey) =>
        senses.RemoveFirst(entityId, new LayerSenseMatcher(sense, heldGrantKey));

    private readonly struct LayerSenseMatcher(LayerSense sense, uint heldGrantKey) : IComponentMatcher<LayerSenseComponent>
    {
        public bool Matches(in LayerSenseComponent held) => held.Sense == sense && held.HeldGrantKey == heldGrantKey;
    }
}
