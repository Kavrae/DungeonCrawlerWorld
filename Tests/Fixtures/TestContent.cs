using Engine.Bootstrap;
using Engine.Content;
using Game.Bootstrap;
using Game.Content;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Actions;
using Game.Modules.Auras;
using Game.Modules.Immunity;
using Game.Modules.Inventory;
using Game.Terrain;

namespace Tests.Fixtures;

/// <summary>The built-in actions, items, auras and immunities as the game loads them: the test master (TestMaster), read once through the built-in modules' codecs.</summary>
/// <remarks>The shipped content is never read here: it is retuned freely, and a test expecting its values would break each time (ShippedContentTests checks it). A built-in record code starts naming is added to the test master too. One instance per Guid for the whole run, as within a session.</remarks>
internal static class TestContent
{
    /// <summary>The test master, as the layer a build reads.</summary>
    public static ContentLayer MasterLayer { get; } = GameContent.MasterLayer(TestMaster.Directory);

    /// <summary>The test master alone: the layers every test build reads, as GameShell's are with no mods or save.</summary>
    public static ContentLayers Layers { get; } = new([MasterLayer]);

    private static readonly Lazy<GameContent> Master = new(() =>
    {
        var content = GameContent.Load(Layers, EcsBuilder.Declare(GameBootstrapper.BuiltInModules()).ContentTypes);
        content.ThrowIfFailed();
        return content;
    });

    /// <summary>Every aura the test master holds, in its order.</summary>
    public static IReadOnlyList<AuraDefinition> Auras => Master.Value.Auras;

    /// <summary>Every action the test master holds, in its order.</summary>
    public static IReadOnlyList<ActionDefinition> Actions => Master.Value.Actions;

    /// <summary>Every item the test master holds, in its order.</summary>
    public static IReadOnlyList<ItemDefinition> Items => Master.Value.Items;

    public static ActionDefinition Action(Guid actionId) =>
        Master.Value.Actions.FirstOrDefault(action => action.Id == actionId) ?? throw new InvalidOperationException($"The test master has no action {actionId}.");

    public static ItemDefinition Item(Guid itemId) =>
        Master.Value.Items.FirstOrDefault(item => item.Id == itemId) ?? throw new InvalidOperationException($"The test master has no item {itemId}.");

    /// <summary>Every built-in module's codecs: what a test writes a content line with.</summary>
    public static ContentTypeRegistry Types => LazyTypes.Value;

    private static readonly Lazy<ContentTypeRegistry> LazyTypes = new(() => EcsBuilder.Declare(GameBootstrapper.BuiltInModules()).ContentTypes);

    /// <summary>The test master with auras on top, in a mod layer of their own: for a test whose terrain or blueprint radiates an aura only it declares.</summary>
    public static ContentLayers WithAuras(params AuraDefinition[] auras) =>
        Layers.With(ContentLayer.FromText("Test auras", ContentLayerKind.Mod, new Dictionary<string, string>
        {
            [GameContent.AurasFileName] = string.Join('\n', [ContentTable.Header(GameContent.AurasTable), .. auras.Select(aura => ContentTable.WriteLine(aura, Types))]) + "\n",
        }));

    /// <summary>The built-in immunities, as a session's catalog holds them.</summary>
    public static ImmunityCatalog Immunities => LazyImmunities.Value;

    private static readonly Lazy<ImmunityCatalog> LazyImmunities = new(() => new ImmunityCatalog(Master.Value.Immunities.Select(record => record.Value)));

    public static AuraDefinition Aura(Guid auraId) =>
        Master.Value.Auras.FirstOrDefault(aura => aura.Id == auraId) ?? throw new InvalidOperationException($"The test master has no aura {auraId}.");

    /// <summary>The built-in terrain record terrainId names, as the test master holds it.</summary>
    public static TerrainDefinition Terrain(Guid terrainId) =>
        Master.Value.Terrain.FirstOrDefault(record => record.Value.Id == terrainId)?.Value ?? throw new InvalidOperationException($"The test master has no terrain {terrainId}.");

    /// <summary>A registry holding every built-in terrain, in table order, as TerrainModule fills a session's: the ids a build gives them.</summary>
    public static TerrainRegistry TerrainRegistry()
    {
        var registry = new TerrainRegistry();
        foreach (var record in Master.Value.Terrain)
        {
            registry.Register(record.Value);
        }

        return registry;
    }

    /// <summary>The test master with terrain on top, in a mod layer of their own: for a test whose build needs terrain only it declares.</summary>
    public static ContentLayers WithTerrain(params TerrainDefinition[] terrain) =>
        Layers.With(ContentLayer.FromText("Test terrain", ContentLayerKind.Mod, new Dictionary<string, string>
        {
            [GameContent.TerrainFileName] = string.Join('\n', [ContentTable.Header(GameContent.TerrainTable), .. terrain.Select(definition => ContentTable.WriteLine(definition, Types))]) + "\n",
        }));

    /// <summary>The test master with auras and terrain on top, in one mod layer: for a test whose terrain radiates an aura only it declares.</summary>
    public static ContentLayers WithContent(IReadOnlyList<AuraDefinition> auras, IReadOnlyList<TerrainDefinition> terrain) =>
        Layers.With(ContentLayer.FromText("Test content", ContentLayerKind.Mod, new Dictionary<string, string>
        {
            [GameContent.AurasFileName] = string.Join('\n', [ContentTable.Header(GameContent.AurasTable), .. auras.Select(aura => ContentTable.WriteLine(aura, Types))]) + "\n",
            [GameContent.TerrainFileName] = string.Join('\n', [ContentTable.Header(GameContent.TerrainTable), .. terrain.Select(definition => ContentTable.WriteLine(definition, Types))]) + "\n",
        }));

    /// <summary>The mana an action's activation effects drain -- what a spell costs.</summary>
    public static ushort ManaCostOf(Guid actionId)
    {
        var total = 0;
        EffectEntries.ForEach(Action(actionId).ActivationEffects, entry =>
        {
            if (entry is ManaDrain drain)
            {
                total += drain.Amount;
            }
        });

        return (ushort)total;
    }
}
