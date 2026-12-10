using Engine.Content;
using Builders.Actions;
using Builders.Editing;
using Game.Content;
using Game.Modules.Actions;
using Game.Modules.Auras;
using Game.Modules.Inventory;
using Builders.Auras;
using Builders.Items;
using Builders.MapAreas;
using Builders.Terrain;
using Game.Terrain;
using Game.Bootstrap;
using Game.World;
using Presentation.UI;
using Presentation.UI.Content;
using Presentation.UI.Details;
using Presentation.UI.Inventory;
using Presentation.UI.Targeting;
using UIEngine.Bootstrap;
using UIEngine.UI;
using Workshop;

namespace Builders;

/// <summary>The game's tabs and the editing side they share (ContentEditing), built together.</summary>
public sealed record BuilderTabSet(IReadOnlyList<IIdeTab> Tabs, ContentEditing Editing);

/// <summary>The game's IDE tabs, in strip order, and the element factories their windows need beyond the framework's own.</summary>
public static class BuilderTabs
{
    public static IReadOnlyList<string> Titles { get; } = [ItemsTab.TabTitle, ActionsTab.TabTitle, AurasTab.TabTitle, TerrainTab.TabTitle, MapTab.TabTitle];

    /// <summary>Registers the game's element factories with uiEngine's pool and builds every tab over workspace's session -- once per IDE run; each rebuilt session replaces the factories before any tab reopens on it (ContentEditing.Update), so no window built over an old one is handed out again.</summary>
    /// <param name="buildPreviewSession">Builds a game session over a map with the session's content and the given Drafts layer on top -- what the Map tab builds each preview with.</param>
    /// <param name="workspace">The tables the tabs edit, their undo log and the session they read.</param>
    public static BuilderTabSet Create(UiEngineContext uiEngine, Func<Map, ContentLayer?, GameSession> buildPreviewSession, ContentWorkspace workspace)
    {
        RegisterElementFactories(uiEngine, workspace.Session, new AreaPreviewCache(buildPreviewSession, workspace), replaces: false);
        var editing = new ContentEditing(workspace, session => RegisterElementFactories(uiEngine, session, new AreaPreviewCache(buildPreviewSession, workspace), replaces: true));

        var auras = new ContentEditingTable<AuraDefinition>(
            workspace,
            GameContent.AurasTable,
            AurasTab.TabTitle,
            workspace.Session.Content.Auras,
            aura => aura.Name,
            aura => workspace.Origins.ModOf(GameContent.AurasTable, aura.Id),
            aura => workspace.Checks.ProblemsOf(aura),
            placeholderJsonOf: AurasTab.PlaceholderJsonOf,
            capacity: AuraCatalog.Capacity,
            treeProblemsOf: record => AurasTab.TickPlacementProblemsOf(record, workspace.Types),
            newRecords: AurasTab.NewRecords);
        auras.EvaluateAll();
        var terrain = new ContentEditingTable<TerrainDefinition>(
            workspace,
            GameContent.TerrainTable,
            TerrainTab.TabTitle,
            workspace.Session.Content.Terrain.Select(static located => located.Value),
            terrain => terrain.Name,
            terrain => workspace.Origins.ModOf(GameContent.TerrainTable, terrain.Id),
            terrain => workspace.Checks.ProblemsOf(terrain),
            TerrainAppearance.Of,
            TerrainAppearance.Fields,
            TerrainTab.PlaceholderJsonOf,
            treeProblemsOf: record => TerrainTab.EntryTypeProblemsOf(record, workspace.Types),
            newRecords: TerrainTab.NewRecords);
        terrain.EvaluateAll();
        var actions = new ContentEditingTable<ActionDefinition>(
            workspace,
            GameContent.ActionsTable,
            ActionsTab.TabTitle,
            workspace.Session.Catalogs.ActionCatalog.Definitions,
            action => action.Name,
            action => workspace.Origins.ModOf(GameContent.ActionsTable, action.Id),
            action => workspace.Checks.ProblemsOf(action),
            ActivatableAppearance.Of,
            ActivatableAppearance.Fields,
            ActionsTab.PlaceholderJsonOf,
            newRecords: ActionsTab.NewRecords);
        var items = new ContentEditingTable<ItemDefinition>(
            workspace,
            GameContent.ItemsTable,
            ItemsTab.TabTitle,
            workspace.Session.Catalogs.ItemCatalog.Definitions,
            item => item.Name,
            item => workspace.Origins.ModOf(GameContent.ItemsTable, item.Id),
            item => workspace.Checks.ProblemsOf(item),
            ActivatableAppearance.Of,
            ActivatableAppearance.Fields,
            ItemsTab.PlaceholderJsonOf,
            newRecords: ItemsTab.NewRecords);
        actions.EvaluateAll();
        items.EvaluateAll();
        var inspectorSource = new GameInspectorSource(workspace, uiEngine.ElementPoolService, uiEngine.SpriteSheetService.Sprites);
        return new BuilderTabSet(
        [
            new ItemsTab(items, editing, inspectorSource, uiEngine.ElementPoolService),
            new ActionsTab(actions, editing, inspectorSource, uiEngine.ElementPoolService),
            new AurasTab(auras, editing, inspectorSource, uiEngine.ElementPoolService),
            new TerrainTab(terrain, editing, inspectorSource, uiEngine.ElementPoolService, uiEngine.SpriteSheetService),
            new MapTab(workspace),
        ], editing);
    }

    /// <summary>The game's factories, those whose windows read the session over session; replaces swaps only those, dropping what the old ones made.</summary>
    private static void RegisterElementFactories(UiEngineContext uiEngine, GameSession session, AreaPreviewCache previews, bool replaces)
    {
        var elementPool = uiEngine.ElementPoolService;
        var services = uiEngine.ElementServices;
        var catalogs = session.Catalogs;

        Register(elementPool, replaces, () => new ItemDetailsWindow(services, EffectTextNames.Of(catalogs), session.Views.ActionStateView, session.Views.ActivationPreviews, NoWorkshopPlayer.Instance));
        Register(elementPool, replaces, () => new ActionDetailsWindow(services, EffectTextNames.Of(catalogs, session.Views.ActionSourceNaming), session.Views.ActivationPreviews));
        Register(elementPool, replaces, () => new ComparisonWindow(services, EffectTextNames.Of(catalogs, session.Views.ActionSourceNaming)));
        Register(elementPool, replaces, () => new AuraDetailsWindow(services, EffectTextNames.Of(catalogs)));
        Register(elementPool, replaces, () => new TerrainDetailsWindow(services, uiEngine.SpriteSheetService, EffectTextNames.Of(catalogs)));
        Register(elementPool, replaces, () => new MapPreviewWindow(services, previews, catalogs));
        Register(elementPool, replaces, () => new MapDetailsWindow(services, catalogs));
        if (replaces)
        {
            return;
        }

        elementPool.RegisterFactory(() => new TargetSchematicElement(services));
        elementPool.RegisterFactory(() => new AreaMapView(services, uiEngine.SpriteSheetService));
        elementPool.RegisterFactory(() => new CellDetailsWindow(services));
        elementPool.RegisterFactory(() => new TerrainSampleElement(services, uiEngine.SpriteSheetService));
    }

    private static void Register<TElement>(ElementPoolService elementPool, bool replaces, Func<TElement> factory)
        where TElement : Element
    {
        if (replaces)
        {
            elementPool.ReplaceFactory(factory);
            return;
        }

        elementPool.RegisterFactory(factory);
    }
}
