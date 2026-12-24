using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.Math;
using Engine.Tiles;
using Game.Blueprints;
using Game.Modules.Core.Components;
using Game.Modules.Sight;
using Game.Spawning;
using Game.World;

namespace Game.Views;

/// <summary>What the player can tell of the map layers next to their own (LayerSenses), for everything outside Game.</summary>
public sealed class LayerSenseView(ComponentManager componentManager, IPlayerQuery playerQuery, LayerSenses senses, BlueprintRegistry creatures)
{
    private readonly LivingCreatures _livingCreatures = new(componentManager, creatures);
    private readonly DirectComponentPool<TransformComponent> _transforms = componentManager.GetDirectPool<TransformComponent>();

    /// <summary>The layer the player is on and their footprint there; false while there is no player on the map.</summary>
    public bool TryGetPlayerFootprint(out Vector3Int position, out Vector2Byte size)
    {
        if (playerQuery.PlayerEntityId >= 0 && _transforms.TryGetReadonly(playerQuery.PlayerEntityId, out var transform) && transform.Position.Z >= 0)
        {
            position = transform.Position;
            size = transform.Size;
            return true;
        }

        position = default;
        size = default;
        return false;
    }

    /// <summary>The sense by which the player can tell what is on layer from the layer they are on; null for their own layer and for one they can't sense.</summary>
    public LayerSense? SenseOf(int layer) =>
        TryGetPlayerFootprint(out var position, out _) && LayerSenses.SenseBetween(position.Z, layer) is { } sense && senses.Has(playerQuery.PlayerEntityId, sense) ? sense : null;

    /// <summary>Whether entityId stands on another layer than the player's; false for one with no position.</summary>
    public bool IsOnAnotherLayer(int entityId) =>
        TryGetPlayerFootprint(out var position, out _) && _transforms.TryGetReadonly(entityId, out var transform) && transform.Position.Z != position.Z;

    /// <summary>Whether the player senses entityId on a layer next to their own.</summary>
    public bool Senses(int entityId) => senses.Senses(playerQuery.PlayerEntityId, entityId);

    /// <summary>Whether entityId is a creature, one spawned from a blueprint with a race, and alive: what can be felt moving through the ground, as a chest, a pile and a corpse can't.</summary>
    public bool IsLivingCreature(int entityId) => _livingCreatures.Contains(entityId);

    /// <summary>Whether the tile at (x, y) of another layer is within reach of a sense from a footprint at position.</summary>
    public static bool IsInRange(Vector3Int position, Vector2Byte size, int x, int y) =>
        GridDistance.ChebyshevDistance(position, size, new Vector3Int(x, y, position.Z), new Vector2Byte(1, 1)) <= LayerSenses.RangeTiles;
}
