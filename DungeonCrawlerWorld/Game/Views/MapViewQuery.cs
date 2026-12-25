using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Engine.Math;
using Engine.Tiles;
using Game.Spawning;
using Game.Modules.Actions;
using Game.Modules.Actions.Components;
using Game.Modules.Containers;
using Game.Modules.Containers.Components;
using Game.Modules.Core;
using Game.Modules.Core.Components;
using Game.World;
using Game.Modules.Currency.Components;
using Game.Modules.Death.Components;
using Game.Modules.Health;
using Game.Modules.Health.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.ItemPiles;
using Game.Modules.ItemPiles.Components;
using Game.Modules.Shops.Components;
using Game.Modules.Sight;
using Game.Modules.StatModifiers.Components;
using Game.Terrain;
using Game.Blueprints;

namespace Game.Views;

/// <summary>The live <see cref="IMapViewQuery"/> over World and the component pools.</summary>
/// <remarks>
// Pools are resolved once at construction; every answer is a direct read of them per call.
/// </remarks>
public sealed class MapViewQuery : IMapViewQuery
{
    private readonly World.World _world;
    private readonly TerrainRegistry _terrain;
    private readonly DirectComponentPool<TransformComponent> _transforms;
    private readonly PackedComponentPool<GlyphComponent> _glyphs;
    private readonly PackedComponentPool<SpriteComponent> _sprites;
    private readonly EntityNaming _naming;
    private readonly MultiComponentPool<NonBlockingComponent> _nonBlocking;
    private readonly PackedComponentPool<SimpleHealthComponent> _health;
    private readonly EntityBodyParts _bodyParts;
    private readonly MultiComponentPool<StatModifierComponent> _statModifiers;
    private readonly PackedComponentPool<DeadComponent> _dead;
    private readonly MultiComponentPool<InventoryItemStackComponent> _inventoryStacks;
    private readonly PackedComponentPool<LootedComponent> _looted;
    private readonly PackedComponentPool<CurrencyComponent> _currencies;
    private readonly PackedComponentPool<ContainerComponent> _containers;
    private readonly PackedComponentPool<ShopComponent> _shops;
    private readonly PackedComponentPool<ItemPileComponent> _itemPiles;
    private readonly ItemPileContents _pileContents;
    private readonly PackedComponentPool<ActionLockComponent> _actionLocks;
    private readonly PackedComponentPool<PendingWindupComponent> _pendingWindups;
    private readonly PackedComponentPool<DodgingComponent> _dodging;
    private readonly BlueprintRegistry _creatures;
    private readonly DirectComponentPool<SpawnRecordComponent> _spawnRecords;
    private readonly SimulationClock _simulationClock;
    private readonly ContainerAccess _containerAccess;
    private readonly DropReceivers _dropReceivers;
    private readonly AttackTargets _attackTargets;

    /// <param name="creatures">The blueprint definitions, for drawing and naming every entity that holds no visual or name of its own -- which is nearly all of them, built or skeleton.</param>
    /// <param name="items">The items a pile of only one of them is drawn and named as.</param>
    /// <param name="simulationClock">The current simulation frame, which a windup's progress is measured against.</param>
    /// <param name="sight">Who sees whom, for which container on a tile takes the player's drop (DropReceivers): the player's sight in a game.</param>
    public MapViewQuery(World.World world, ComponentManager componentManager, TerrainRegistry terrain, BlueprintRegistry creatures, ItemCatalog items, SimulationClock simulationClock, IEntitySight sight)
    {
        _simulationClock = simulationClock;
        _world = world;
        _terrain = terrain;
        _transforms = componentManager.GetDirectPool<TransformComponent>();
        _glyphs = componentManager.GetPackedPool<GlyphComponent>();
        _sprites = componentManager.GetPackedPool<SpriteComponent>();
        _naming = EntityNaming.For(componentManager, creatures, items);
        _nonBlocking = componentManager.GetMultiPool<NonBlockingComponent>();
        _health = componentManager.GetPackedPool<SimpleHealthComponent>();
        _bodyParts = EntityBodyParts.For(componentManager, creatures);
        _statModifiers = componentManager.GetMultiPool<StatModifierComponent>();
        _dead = componentManager.GetPackedPool<DeadComponent>();
        _inventoryStacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        _looted = componentManager.GetPackedPool<LootedComponent>();
        _currencies = componentManager.GetPackedPool<CurrencyComponent>();
        _containers = componentManager.GetPackedPool<ContainerComponent>();
        _shops = componentManager.GetPackedPool<ShopComponent>();
        _itemPiles = componentManager.GetPackedPool<ItemPileComponent>();
        _pileContents = new ItemPileContents(componentManager, items);
        _actionLocks = componentManager.GetPackedPool<ActionLockComponent>();
        _pendingWindups = componentManager.GetPackedPool<PendingWindupComponent>();
        _dodging = componentManager.GetPackedPool<DodgingComponent>();
        _creatures = creatures;
        _spawnRecords = componentManager.GetDirectPool<SpawnRecordComponent>();
        _containerAccess = new ContainerAccess(componentManager, world.EntityKeys, simulationClock);
        _dropReceivers = new DropReceivers(componentManager, sight);
        _attackTargets = new AttackTargets(componentManager, creatures, world.EntityKeys, simulationClock);
    }

    public MapBounds Bounds => _world.Map.Bounds;

    public int PlayerEntityId => _world.PlayerEntityId;

    public bool IsOnMap(Vector3Int position) => _world.IsOnMap(position);

    public int GetBlockingEntityId(Vector3Int position) => _world.Map.GetBlockingEntityId(position);

    public ReadOnlySpan<int> GetOccupants(Vector3Int position) => _world.Map.GetOccupantEntityIdSpanAt(position);

    public OccupiedCellScan GetOccupiedCellsIn(int minX, int minY, int maxXExclusive, int maxYExclusive, int mapLayer) =>
        _world.Map.GetOccupiedCellsIn(minX, minY, maxXExclusive, maxYExclusive, mapLayer);

    public OccupiedColumnScan GetOccupiedColumnsIn(int minX, int minY, int maxXExclusive, int maxYExclusive, byte layerMask) =>
        _world.Map.GetOccupiedColumnsIn(minX, minY, maxXExclusive, maxYExclusive, layerMask);

    public TerrainRegistry Terrain => _terrain;

    public void CopyCells(int minX, int minY, int width, int height, int mapLayer, World.MapCellBuffer cells) =>
        _world.Map.CopyCells(minX, minY, width, height, mapLayer, cells);

    public bool TryGetTerrain(int x, int y, int layer, out TerrainView terrain) =>
        TryGetView(_world.GetTerrainAt(new Vector3Int(x, y, layer)), _world.GetTerrainSeedAt(new Vector3Int(x, y, layer)), out terrain);

    public bool TryGetStructure(int x, int y, int layer, out TerrainView structure) =>
        TryGetView(_world.GetStructureAt(new Vector3Int(x, y, layer)), _world.GetStructureSeedAt(new Vector3Int(x, y, layer)), out structure);

    private bool TryGetView(TerrainCell cell, uint seed, out TerrainView view)
    {
        if (cell.IsEmpty || !_terrain.TryGet(cell.TypeId, out var definition))
        {
            view = default;
            return false;
        }

        view = new TerrainView(definition.Name, definition.Description, new TerrainVisualView(definition.SpriteId, seed, definition.Glyph, definition.GlyphColor));
        return true;
    }

    /// <remarks>An entity's own SpriteComponent or GlyphComponent -- a per-instance override -- wins over its blueprint's appearance. The glyph pool is only read when there is no sprite: every skipped read is a scattered access into an entity-indexed array on the per-tile draw path. The blueprint path carries the glyph beside the sprite name (a reader draws the glyph when the manifest has no such sprite), so a reader that only shows glyphs still gets one. A blueprint with an opened sprite draws as it once the entity has been opened; the looted pool is read only for such a blueprint, and what an entity holds only for one that shows the only item it holds.</remarks>
    public bool TryGetVisual(int entityId, out EntityVisualView visual)
    {
        var isDead = _dead.Has(entityId);

        if (_sprites.TryGetReadonly(entityId, out var sprite))
        {
            visual = new EntityVisualView(sprite.SpriteId, sprite.Seed, string.Empty, default, isDead);
            return true;
        }

        if (_glyphs.TryGetReadonly(entityId, out var glyph))
        {
            visual = new EntityVisualView(null, 0, glyph.Glyph, glyph.GlyphColor, isDead);
            return true;
        }

        if (TryGetBlueprintAppearance(entityId, out var record, out var appearance) && (appearance.SpriteId is not null || appearance.Glyph.Length > 0))
        {
            if (appearance.ShowsOnlyItemHeld && _pileContents.TryGetOnlyItem(entityId, out var item))
            {
                visual = new EntityVisualView(item.SpriteId, 0, item.Glyph, item.GlyphColor, isDead, IsItem: true);
                return true;
            }

            var spriteId = appearance.OpenedSpriteId is { } openedSpriteId && _looted.Has(entityId) ? openedSpriteId : appearance.SpriteId;
            visual = new EntityVisualView(spriteId, record.Seed, appearance.Glyph, appearance.GlyphColor, isDead);
            return true;
        }

        visual = default;
        return false;
    }

    public bool TryGetOccupant(int entityId, out OccupantView occupant)
    {
        if (!_transforms.TryGetReadonly(entityId, out var transform))
        {
            occupant = default;
            return false;
        }

        occupant = new OccupantView(transform.Position, transform.Size, NonBlockingQueries.CombinedKind(_nonBlocking, entityId), _dead.Has(entityId));
        return true;
    }

    /// <remarks>The loot bag is only resolved for a container or a corpse, the two things that ever show one -- every live creature carries inventory stacks, and counting them for each visible occupant every frame would be wasted work. Either one shows it while it holds anything to loot: a stack, or any Gold or Credits. A shop is a container only so its destruction wipes its stock; standing, it trades rather than being looted, so it shows a bag only once destroyed, as a corpse does. A standing container drawn open shows none: the open picture is what says it was opened. Once destroyed it shows the grey bag, as a corpse does. An item pile never shows one: what lies there already says there is something to take.</remarks>
    public EntityStatusView GetStatus(int entityId)
    {
        var isContainer = _containers.Has(entityId) && !_shops.Has(entityId);
        var lootBag = (isContainer || _dead.Has(entityId)) && !_itemPiles.Has(entityId) && HoldsLoot(entityId)
            ? !_looted.Has(entityId) ? LootBagState.Unlooted : !_dead.Has(entityId) && IsDrawnOpen(entityId) ? LootBagState.None : LootBagState.Looted
            : LootBagState.None;

        return new EntityStatusView(GetHealthBarFraction(entityId), isContainer, lootBag, _dodging.Has(entityId));
    }

    /// <summary>Whether entityId, already opened, is drawn as its blueprint's opened sprite: it has one, and no visual of its own in its place.</summary>
    private bool IsDrawnOpen(int entityId) =>
        !_sprites.Has(entityId) && !_glyphs.Has(entityId) &&
        TryGetBlueprintAppearance(entityId, out _, out var appearance) && appearance.OpenedSpriteId is not null;

    private bool HoldsLoot(int entityId) =>
        _inventoryStacks.Has(entityId) ||
        (_currencies.TryGetReadonly(entityId, out var currency) && (currency.Gold > 0 || currency.Credits > 0));

    /// <summary>Current over modifier-effective maximum, or null when the bar is hidden: no health at all, a non-positive maximum, or already full.</summary>
    private float? GetHealthBarFraction(int entityId)
    {
        if (!HealthQueries.TryGetTotals(_health, _bodyParts, _statModifiers, entityId, out var current, out var maximum) || maximum <= 0)
        {
            return null;
        }

        return current >= maximum ? null : current / maximum;
    }

    public bool TryGetChargingAction(int entityId, out ChargingActionView action)
    {
        if (!_pendingWindups.TryGetReadonly(entityId, out var pending))
        {
            action = default;
            return false;
        }

        var definition = pending.Definition;
        action = new ChargingActionView(definition.SpriteId, definition.Glyph, definition.GlyphColor);
        return true;
    }

    /// <remarks>The windup's length is the lock's CurrentLockTotalFrames, set on the same frame ReadyAtFrame was copied from the lock's deadline.</remarks>
    public float GetChargeFraction(int entityId)
    {
        if (!_pendingWindups.TryGetReadonly(entityId, out var pending) ||
            !_actionLocks.TryGetReadonly(entityId, out var actionLock) ||
            actionLock.CurrentLockTotalFrames == 0)
        {
            return 0f;
        }

        var remainingFrames = FrameDeadline.Remaining(pending.ReadyAtFrame, _simulationClock.CurrentFrame);
        return Math.Clamp(1f - (float)remainingFrames / actionLock.CurrentLockTotalFrames, 0f, 1f);
    }

    public EntityInteractionView GetInteraction(int entityId) => new(
        ResolveName(entityId),
        _containerAccess.WindowKindOf(entityId),
        _containerAccess.GetRefusal(_world.PlayerEntityId, entityId),
        _containers.Has(entityId),
        HoldsLoot(entityId),
        _attackTargets.CanBeAttacked(_world.PlayerEntityId, entityId));

    public bool HasBeenOpened(int entityId) => _looted.Has(entityId);

    public DropReceiverKind FindDropReceiverAt(Vector3Int tile, out int receiverEntityId) =>
        _dropReceivers.FindAt(_world.PlayerEntityId, _world, tile, out receiverEntityId);

    private string ResolveName(int entityId) => _naming.NameOf(entityId);

    /// <summary>An entity with a spawn record and no visual of its own -- which is every entity not given one -- draws as its blueprint's appearance for its seed, built or not.</summary>
    private bool TryGetBlueprintAppearance(int entityId, out SpawnRecordComponent record, out EntityAppearance appearance)
    {
        if (_spawnRecords.TryGetReadonly(entityId, out record) && _creatures.TryGetAppearance(record.BlueprintId, out appearance))
        {
            return true;
        }

        record = default;
        appearance = null!;
        return false;
    }
}
