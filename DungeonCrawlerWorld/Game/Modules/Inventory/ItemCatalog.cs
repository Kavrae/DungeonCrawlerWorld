using Engine.Modules;
using Game.Content;

namespace Game.Modules.Inventory;

/// <summary>Collects every ItemDefinition registered during IGameModule.Configure, keyed by Id.</summary>
/// <remarks>An id that isn't registered is offered to each definition source in turn (LoadingCatalog), so a definition created on demand (a loot box) can be looked up before anything in this session created it.</remarks>
/// <cleanupVersion>1</cleanupVersion>
public sealed class ItemCatalog() : LoadingCatalog<ItemDefinition, DefinitionSummary>(static definition => definition.Id, DefinitionSummaries.Of, static summary => summary.Id);
