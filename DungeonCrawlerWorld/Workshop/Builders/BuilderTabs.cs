using Engine.Content;
using Builders.Actions;
using Builders.Editing;
using Game.Content;
using Game.Modules.Actions;
using Game.Modules.Auras;
using Game.Modules.Inventory;
using Builders.Auras;
using Builders.Browsing;
using Builders.Items;
using Builders.MapAreas;
using Builders.Sprites;
using Builders.Terrain;
using Game.Terrain;
using Game.Bootstrap;
using Game.World;
using Presentation.MapRendering;
using Presentation.UI;
using Presentation.UI.Details;
using Presentation.UI.Inventory;
using Presentation.UI.Targeting;
using UIEngine.Bootstrap;
using UIEngine.UI;
using SpriteFormat;
using Workshop.Editing;
using Workshop;
using Workshop.Sprites;

namespace Builders;

/// <summary>The game's tabs and the editing side they share (ContentEditing), built together.</summary>
public sealed record BuilderTabSet(IReadOnlyList<IIdeTab> Tabs, ContentEditing Editing);

/// <summary>The game's IDE tabs, in strip order, and the element factories their windows need beyond the framework's own.</summary>
public static class BuilderTabs
{
    public static IReadOnlyList<string> Titles { get; } = [ItemsTab.TabTitle, ActionsTab.TabTitle, AurasTab.TabTitle, TerrainTab.TabTitle, MapTab.TabTitle, SpritesTab.TabTitle, SheetsTab.TabTitle];

    /// <summary>Registers the game's element factories with uiEngine's pool and builds every tab over workspace's session -- once per IDE run; each rebuilt session replaces the factories before any tab reopens on it (ContentEditing.Update), so no window built over an old one is handed out again.</summary>
    /// <param name="buildPreviewSession">Builds a game session over a map with the session's content and the given Drafts layer on top -- what the Map tab builds each preview with.</param>
    /// <param name="workspace">The tables the tabs edit, their undo log and the session they read.</param>
    /// <param name="spritesheetsDirectory">The spritesheets folder, relative to the exe's output directory, as the host gave UiEngineBootstrapper.</param>
    public static BuilderTabSet Create(UiEngineContext uiEngine, Func<Map, ContentLayer?, GameSession> buildPreviewSession, ContentWorkspace workspace, string spritesheetsDirectory)
    {
        var spritesheetFiles = new SpritesheetFiles(Path.Combine(AppContext.BaseDirectory, spritesheetsDirectory));
        var (sessionSheets, sheetModOf) = LayeredRecordsOf<SpriteSheetRecord>(workspace, GameContent.SheetsFileName, GameContent.SheetsTable, static sheet => sheet.Id);
        var sheetsTable = new ContentEditingTable<SpriteSheetRecord>(
            workspace,
            GameContent.SheetsTable,
            SheetsTab.TabTitle,
            sessionSheets,
            static sheet => sheet.DisplayName,
            sheetModOf,
            static _ => [],
            placeholderJsonOf: SheetsTab.PlaceholderJsonOf,
            newRecords: SheetsTab.NewRecords,
            crossRecordProblemsOf: sheets => SheetsTab.CrossRecordProblemsOf(sheets, spritesheetFiles),
            offersCascade: false);
        sheetsTable.EvaluateAll();
        var heldSheets = new HeldSheets(sheetsTable);
        var drawer = new SpriteCellDrawer(uiEngine.SpriteSheetService, () => heldSheets.Current, spritesheetFiles.Exists, GameMapView.Projection, GameMapView.DefaultTileScale);
        SpritesTab.RegisterElementFactories(uiEngine.ElementPoolService, uiEngine.ElementServices, drawer);
        ContentEditingTable<SpriteManifestEntry>? spritesTable = null;
        Func<Guid, int> spritesDrawingFrom = sheetId => spritesTable?.Documents.Count(document => document.LastGood.Cells.Concat(document.LastGood.Top?.Cells ?? []).Any(cell => cell?.SheetId == sheetId)) ?? 0;
        Func<SpriteSheetRecord, float> gameScaleOf = sheet => SpriteGameScale.Of(spritesTable?.Documents.Select(static document => document.LastGood) ?? [], sheet, drawer.GameTileWidth);
        RegisterElementFactories(uiEngine, workspace.Session, new AreaPreviewCache(buildPreviewSession, workspace), drawer, replaces: false);
        var editing = new ContentEditing(workspace, session => RegisterElementFactories(uiEngine, session, new AreaPreviewCache(buildPreviewSession, workspace), drawer, replaces: true));

        var (sessionSprites, spriteModOf) = LayeredRecordsOf<SpriteManifestEntry>(workspace, GameContent.SpritesFileName, GameContent.SpritesTable, static entry => entry.Id);
        var sprites = new ContentEditingTable<SpriteManifestEntry>(
            workspace,
            GameContent.SpritesTable,
            SpritesTab.TabTitle,
            sessionSprites,
            static entry => entry.Name,
            spriteModOf,
            entry => SpriteRecordProblems.ChecksOf(entry, heldSheets.Current, drawer.PlacementRules),
            placeholderJsonOf: SpritesTab.PlaceholderJsonOf,
            newRecords: SpritesTab.NewRecords,
            crossRecordProblemsOf: entries => SpriteRecordProblems.Of(entries, heldSheets.Current, drawer.PlacementRules, spritesheetFiles.ProblemOf, spritesheetFiles.SizeOf, id => spritesTable?.IsDisabled(id) == true),
            offersCascade: false);
        spritesTable = sprites;
        editing.AddSaveCheck(new SheetGridChanges(sheetsTable, sprites));
        sprites.EvaluateAll();
        var heldSprites = new HeldSprites(sprites, heldSheets, uiEngine.SpriteSheetService, drawer.PlacementRules);
        heldSprites.Update();
        editing.RunEachUpdate(() =>
        {
            if (spritesheetFiles.TakeChanged())
            {
                drawer.FilesChanged();
                workspace.RefreshCrossRecordProblems();
            }
        });
        editing.RunEachUpdate(heldSprites.Update);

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
            treeProblemsOf: record => ActivatableRecordRules.ProblemsOf(record, workspace.Types),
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
            treeProblemsOf: record => ActivatableRecordRules.ProblemsOf(record, workspace.Types),
            newRecords: ItemsTab.NewRecords);
        actions.EvaluateAll();
        items.EvaluateAll();
        var inspectorSource = new GameInspectorSource(workspace, uiEngine.ElementPoolService);
        var spriteInspectorSource = new SpriteInspectorSource(inspectorSource, uiEngine.ElementPoolService, drawer);
        var spritesTab = new SpritesTab(sprites, editing, spriteInspectorSource, uiEngine.ElementPoolService, drawer);
        spriteInspectorSource.Picking = spritesTab;
        return new BuilderTabSet(
        [
            new ItemsTab(items, editing, inspectorSource, uiEngine.ElementPoolService),
            new ActionsTab(actions, editing, inspectorSource, uiEngine.ElementPoolService),
            new AurasTab(auras, editing, inspectorSource, uiEngine.ElementPoolService),
            new TerrainTab(terrain, editing, inspectorSource, uiEngine.ElementPoolService, uiEngine.SpriteSheetService),
            new MapTab(workspace),
            new SheetsTab(sheetsTable, editing, new SheetInspectorSource(inspectorSource, uiEngine.ElementPoolService, drawer, gameScaleOf), uiEngine.ElementPoolService, drawer, spritesheetFiles, spritesDrawingFrom, gameScaleOf),
            spritesTab,
        ], editing);
    }

    /// <summary>
    /// A presentation table (Sprites, Sheets) as the session's layers hold it -- each Guid's winning record, read with the
    /// Workshop's types, since no game module decodes it -- and the mod each came from, as the game tables are opened: a mod's
    /// record listed read-only, a master one editable. A line that fails to decode is left out here: master's the table opens from
    /// its file, undecoded, and a mod's is named in the Error List (ContentSession.LoadProblems).
    /// </summary>
    private static (IReadOnlyList<T> Records, Func<T, string?> ModOf) LayeredRecordsOf<T>(ContentWorkspace workspace, string fileName, string tableName, Func<T, Guid> idOf)
        where T : class
    {
        var layered = workspace.Session.Content.Layers.ReadTable<T>(fileName, tableName, workspace.Types, NoContentReferences.Instance, []);
        var modsById = new Dictionary<Guid, string>();
        foreach (var record in layered.Records)
        {
            if (ContentOrigins.ModOf(record.Layer) is { } mod)
            {
                modsById[record.Id] = mod;
            }
        }

        return ([.. layered.Records.Select(static record => record.Value)], record => modsById.GetValueOrDefault(idOf(record)));
    }

    /// <summary>The game's factories, those whose windows read the session over session; replaces swaps only those, dropping what the old ones made.</summary>
    private static void RegisterElementFactories(UiEngineContext uiEngine, GameSession session, AreaPreviewCache previews, SpriteCellDrawer drawer, bool replaces)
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
        Register(elementPool, replaces, () => new SpriteDetailsWindow(services, drawer, EffectTextNames.Of(catalogs)));
        if (replaces)
        {
            return;
        }

        elementPool.RegisterFactory(() => new TargetSchematicElement(services));
        elementPool.RegisterFactory(() => new RarityFrameElement(services, uiEngine.SpriteSheetService));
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
