using Engine.Content;
using Game.Effects;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Auras;
using Game.Modules.Inventory;

namespace Game.Content;

/// <summary>Loads a by-id build's actions and items into its catalogs as they are needed: a record is decoded from the content, checked, and registered with its auras (and a scroll with its spell) the first time its Guid is asked for.</summary>
/// <remarks>
/// <para>
/// Each catalog has a loader of its own (CatalogTableLoader); this gives them what is the game's: the checks, and what a
/// record registers with it. A load the game knew it would need is decoded ahead -- on the worker planning a neighborhood
/// (Prefetch), and for the player's kit during startup -- and only registered on the main thread (Register); a lookup
/// that has to decode on the spot is a load that missed the plan, counted in MissedPlanLoads.
/// </para>
/// <para>
/// A record is checked as it is registered, by the per-record forms of the build's content checks (ContentChecks): one
/// from a save that fails is reported and left out, as a save's record that fails to decode is, and the lower layer's
/// record it overrode is loaded in its place; one from master or a mod can't fail here, since ModValidation's trial build
/// checked all of them whole, and throws if it does.
/// </para>
/// <para>
/// Registering is main-thread work, as every catalog write is; decoding (GameContent) is safe from any thread.
/// </para>
/// </remarks>
public sealed class ContentCatalogLoader
{
    private readonly Func<GameContent> _content;
    private readonly ActionCatalog _actions;
    private readonly AuraCatalog _auras;
    private readonly Lazy<ContentChecks> _checks;
    private readonly Action<ContentFailure> _reportFailure;
    private readonly CatalogTableLoader<ActionDefinition, DefinitionSummary> _actionLoader;
    private readonly CatalogTableLoader<ItemDefinition, DefinitionSummary> _itemLoader;

    /// <param name="content">The build's content, opened the first time it is asked for.</param>
    /// <param name="checks">The build's per-record checks, made the first time a record is checked -- after every module is configured.</param>
    /// <param name="reportFailure">Where a save's record that fails its checks is reported.</param>
    public ContentCatalogLoader(Func<GameContent> content, ActionCatalog actions, ItemCatalog items, AuraCatalog auras, Func<ContentChecks> checks, Action<ContentFailure> reportFailure)
    {
        _content = content;
        _actions = actions;
        _auras = auras;
        _checks = new Lazy<ContentChecks>(checks);
        _reportFailure = reportFailure;
        _actionLoader = new CatalogTableLoader<ActionDefinition, DefinitionSummary>(() => content().ActionTable, actions, action => _checks.Value.ProblemsOf(action), reportFailure, RegisterWhatItHolds);
        _itemLoader = new CatalogTableLoader<ItemDefinition, DefinitionSummary>(() => content().ItemTable, items, item => _checks.Value.ProblemsOf(item), reportFailure, RegisterWhatItHolds);
    }

    /// <summary>How many records had to be decoded on the spot, because nothing loaded them ahead: what a plan or the startup kit should have named.</summary>
    public long MissedPlanLoads => _actionLoader.MissedPlanLoads + _itemLoader.MissedPlanLoads;

    /// <summary>Starts serving the action catalog from the content (CatalogTableLoader.Serve).</summary>
    public void ServeActions() => _actionLoader.Serve();

    /// <summary>Starts serving the item catalog, as ServeActions.</summary>
    public void ServeItems() => _itemLoader.Serve();

    /// <summary>Decodes and checks every record a save layer wins -- auras first, then actions and items -- leaving out each one that fails for the lower layer's record it replaced, so the session's definitions are settled before anything uses one. Main thread, once every module is configured and before the build registers its auras.</summary>
    /// <remarks>
    /// A master or mod record was checked by ModValidation's trial builds; a save's never was, and would otherwise be found
    /// failing only when first used, mid-session. Auras go first, so an action or item naming a failed one decodes with
    /// the record left in its place; actions go before items for the same reason, so a scroll holds the spell the catalog
    /// does. The actions and items are registered (they are few); the auras are not, so a save's
    /// crafted auras take a catalog id only when something radiates them.
    /// </remarks>
    public void LoadSaveLayers()
    {
        var content = _content();
        foreach (var layer in content.Layers.Layers)
        {
            if (layer.Kind != ContentLayerKind.Save)
            {
                continue;
            }

            foreach (var auraId in content.AuraTable.RecordIdsIn(layer))
            {
                content.AuraTable.TryLoadChecked(auraId, _checks.Value.ProblemsOf, _reportFailure, out _);
            }

            PrefetchAndRegister(content.ActionTable.RecordIdsIn(layer), []);
            PrefetchAndRegister([], content.ItemTable.RecordIdsIn(layer));
        }
    }

    /// <summary>Decodes and registers every Core action the content holds, so a crawler asking for one never decodes it on the spot. Main thread, after LoadSaveLayers.</summary>
    /// <remarks>Every crawler has them whatever it is built from, so no blueprint's UsesActions names them and no plan prefetches them. They are few.</remarks>
    public void LoadCoreActions() => PrefetchAndRegister(_actions.CoreActionIds, []);

    /// <summary>Decodes actionIds and itemIds now, registering nothing. Safe from any thread.</summary>
    public void Prefetch(IEnumerable<Guid> actionIds, IEnumerable<Guid> itemIds)
    {
        var content = _content();
        content.ActionTable.Prefetch(actionIds);
        content.ItemTable.Prefetch(itemIds);
    }

    /// <summary>Registers each of actionIds and itemIds not yet in its catalog, decoding any that aren't yet. Main thread only.</summary>
    public void Register(IEnumerable<Guid> actionIds, IEnumerable<Guid> itemIds)
    {
        _actionLoader.Register(actionIds);
        _itemLoader.Register(itemIds);
    }

    private void PrefetchAndRegister(IReadOnlyList<Guid> actionIds, IReadOnlyList<Guid> itemIds)
    {
        Prefetch(actionIds, itemIds);
        Register(actionIds, itemIds);
    }

    private void RegisterWhatItHolds(ActionDefinition action) => EffectEntries.ForEach(action, RegisterAuras);

    private void RegisterWhatItHolds(ItemDefinition item)
    {
        EffectEntries.ForEach(item, RegisterAuras);
        if (item.Activator is ISpellHoldingActivator holder)
        {
            _actions.TryGet(holder.Spell.Id, out _);
        }
    }

    private void RegisterAuras(IEffectEntry entry)
    {
        foreach (var aura in entry.ReferencedAuras)
        {
            _auras.Register(aura);
        }
    }
}
