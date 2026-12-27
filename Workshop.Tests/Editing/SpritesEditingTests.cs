using System.Text.Json.Nodes;
using Builders.Editing;
using Builders.Sprites;
using Builders.Terrain;
using DungeonCrawlerWorld.Workshop;
using Engine.Content;
using Game.Bootstrap;
using Game.Content;
using Game.Terrain;
using Microsoft.Xna.Framework;
using SpriteFormat;
using UIEngine.Rendering;
using Workshop.Editing;
using Workshop.Sprites;
using UIEngine.TileMaps;

namespace Workshop.Tests.Editing;

/// <summary>Every sprite as the Sprites tab holds it: opened from master, checked by the rules the game loads sprites by, named apart, used by content and code, disabled with no Cascade, and drawn as held.</summary>
[TestClass]
public sealed class SpritesEditingTests
{
    private static readonly Lazy<GameSession> Session = new(() => ContentSession.Build(ContentSession.ValidateMods(Path.Combine(AppContext.BaseDirectory, "NoMods"), WorkshopTestContent.Master, []), WorkshopTestContent.Master, [], TextWriter.Null));

    private static string MasterSpritesPath => TestMaster.PathOf(GameContent.SpritesFileName);

    /// <summary>The Sprites table, built first as the Workshop builds it, then the Terrain table, which names sprites.</summary>
    private static (ContentWorkspace Workspace, ContentEditingTable<SpriteManifestEntry> Sprites, ContentEditingTable<TerrainDefinition> Terrain) Open() => OpenWithSheets().Tables;

    /// <summary>The Sheets table, built first as the Workshop builds it, then the Sprites table over the sheets it holds, then the Terrain table, which names sprites.</summary>
    private static (HeldSheets Sheets, (ContentWorkspace Workspace, ContentEditingTable<SpriteManifestEntry> Sprites, ContentEditingTable<TerrainDefinition> Terrain) Tables) OpenWithSheets()
    {
        var session = Session.Value;
        var workspace = new ContentWorkspace(session);
        var sheetsTable = new ContentEditingTable<SpriteSheetRecord>(workspace, GameContent.SheetsTable, SheetsTab.TabTitle, SpriteSheets.Load(TestMaster.PathOf(GameContent.SheetsFileName)).All, static sheet => sheet.Path, static _ => null, static _ => [], placeholderJsonOf: SheetsTab.PlaceholderJsonOf, newRecords: SheetsTab.NewRecords, offersCascade: false);
        sheetsTable.EvaluateAll();
        var heldSheets = new HeldSheets(sheetsTable);
        ContentEditingTable<SpriteManifestEntry>? spritesTable = null;
        var sprites = new ContentEditingTable<SpriteManifestEntry>(
            workspace,
            GameContent.SpritesTable,
            SpritesTab.TabTitle,
            SpriteManifest.Load(MasterSpritesPath, global::Presentation.MapRendering.GameMapView.PlacementRules).Entries,
            static entry => entry.Name,
            static _ => null,
            entry => SpriteRecordProblems.ChecksOf(entry, heldSheets.Current, global::Presentation.MapRendering.GameMapView.PlacementRules),
            placeholderJsonOf: SpritesTab.PlaceholderJsonOf,
            newRecords: SpritesTab.NewRecords,
            crossRecordProblemsOf: entries => SpriteRecordProblems.Of(entries, heldSheets.Current, global::Presentation.MapRendering.GameMapView.PlacementRules, static _ => null, static _ => null, id => spritesTable?.IsDisabled(id) == true),
            offersCascade: false);
        spritesTable = sprites;
        sprites.EvaluateAll();
        var terrain = new ContentEditingTable<TerrainDefinition>(workspace, GameContent.TerrainTable, TerrainTab.TabTitle, session.Content.Terrain.Select(static located => located.Value), definition => definition.Name, _ => null, definition => workspace.Checks.ProblemsOf(definition), TerrainAppearance.Of, TerrainAppearance.Fields, TerrainTab.PlaceholderJsonOf, newRecords: TerrainTab.NewRecords);
        terrain.EvaluateAll();
        return (heldSheets, (workspace, sprites, terrain));
    }

    private static ContentRecordDocument<T> Named<T>(ContentEditingTable<T> table, string name)
        where T : class =>
        table.Documents.Single(document => table.NameOf(document.Id) == name);

    private static void SetField<T>(ContentEditingTable<T> table, ContentWorkspace workspace, ContentRecordDocument<T> document, string key, JsonNode value)
        where T : class
    {
        var schema = workspace.Types.GetValueCodec(typeof(T)).Schema;
        table.Apply(document, new ContentInspectorEdit($"Change {key}", record => record.SetField(ContentPath.Root, schema, key, value), key, ChangesShape: true));
    }

    [TestMethod]
    public void EverySprite_OpensAsAMasterRecord_WritesBackToItsOwnLine_AndHasNoError()
    {
        var (workspace, sprites, _) = Open();
        var master = File.ReadAllLines(MasterSpritesPath).Skip(1)
            .Where(line => line.Length > 0)
            .ToDictionary(line => ContentTable.TryReadId(line, out var id) ? id : Guid.Empty);

        Assert.HasCount(master.Count, sprites.Documents);
        foreach (var document in sprites.Documents)
        {
            Assert.IsTrue(document.IsInMaster, document.Original.Name);
            Assert.AreEqual(master[document.Id], ContentTable.WriteLine(document.LastGood, workspace.Types), document.Original.Name);
            Assert.IsFalse(document.HasErrors, $"{document.Original.Name}: {string.Join("; ", document.CheckProblems)}");
        }
    }

    [TestMethod]
    public void TheWorkspacesTypes_AreTheSessionsAndTheSpritesTables_LeavingTheSessionsAsTheyWere()
    {
        var (workspace, _, _) = Open();

        Assert.IsTrue(workspace.Types.TryGetValueCodec(typeof(SpriteManifestEntry), out _));
        Assert.IsTrue(workspace.Types.TryGetValueCodec(typeof(TerrainDefinition), out _));
        Assert.IsFalse(workspace.Session.Catalogs.ContentTypes.TryGetValueCodec(typeof(SpriteManifestEntry), out _));
    }

    [TestMethod]
    public void ASpriteTheGameWouldLeaveOut_IsAnError_WithTheGamesReason_AndStaysOutOfMaster()
    {
        var (sheets, (workspace, sprites, _)) = OpenWithSheets();
        var potion = Named(sprites, "Default Potion");

        SetField(sprites, workspace, potion, SpriteContentCodecs.PixelsPerTileKey, JsonValue.Create(2));

        Assert.IsTrue(potion.HasErrors);
        Assert.AreEqual(SpriteManifestValidation.FindProblem(potion.LastGood, sheets.Current, global::Presentation.MapRendering.GameMapView.PlacementRules), potion.CheckProblems.Single());
        Assert.Contains("reach", potion.CheckProblems.Single());
        Assert.IsTrue(sprites.SaveEntries(null, publishing: true).Single(entry => entry.Id == potion.Id).HasErrors);
    }

    [TestMethod]
    public void TwoSpritesWithOneName_AreEachAnErrorAtTheirName_UntilOneIsRenamed()
    {
        var (workspace, sprites, _) = Open();
        var dirt = Named(sprites, "Stone Crypt Floor Broken");
        var grass = Named(sprites, "Stone Crypt Floor Moss");

        SetField(sprites, workspace, dirt, SpriteContentCodecs.NameKey, JsonValue.Create("Stone Crypt Floor Moss"));

        Assert.IsTrue(dirt.HasErrors);
        Assert.IsTrue(grass.HasErrors);
        Assert.AreEqual(SpriteContentCodecs.NameKey, dirt.FieldProblems.Single(problem => !problem.IsWarning).Path.Text);

        SetField(sprites, workspace, dirt, SpriteContentCodecs.NameKey, JsonValue.Create("Packed dirt"));

        Assert.IsFalse(dirt.HasErrors);
        Assert.IsFalse(grass.HasErrors);
    }

    [TestMethod]
    public void ANewSprite_IsOptionsWithNoCells_KeptADraftUntilItHoldsOne()
    {
        var (_, sprites, _) = Open();

        var json = sprites.NewRecordJson(out var id, out var name);
        var created = sprites.CreateNew(json, $"New sprite {name}");

        Assert.IsNotNull(created);
        Assert.AreEqual("New sprite", name);
        Assert.AreEqual(SpriteEntryKind.Options, SpritePartEdits.KindOf(created.LastGood));
        Assert.IsTrue(created.HasErrors);
        Assert.Contains("no cells", created.CheckProblems.Single());
        Assert.IsFalse(created.IsInMaster);
        Assert.AreEqual(id, created.Id);
    }

    [TestMethod]
    public void ASpriteTerrainNames_IsUsedByIt_AndOneABlueprintDrawsIsUsedByCode_WhichRefusesDelete()
    {
        var (workspace, sprites, terrain) = Open();
        var grassSprite = Named(terrain, "Grass").LastGood.SpriteId!.Value;

        var grassUsers = workspace.UsedByOf(GameContent.SpritesTable, grassSprite);
        Assert.IsTrue(grassUsers.Any(user => user.Name == "Grass"), string.Join(", ", grassUsers.Select(user => user.Name)));

        var playerUsers = workspace.UsedByOf(GameContent.SpritesTable, BuiltInSpriteIds.Player);
        Assert.IsTrue(playerUsers.Any(user => user.Name == "Blueprints (code)"), string.Join(", ", playerUsers.Select(user => user.Name)));
        Assert.IsNotNull(workspace.DeleteRefusal(sprites, BuiltInSpriteIds.Player));
        Assert.IsTrue(workspace.UsedByOf(GameContent.SpritesTable, Presentation.Rendering.PresentationSpriteIds.Inventory).Any(user => user.Name == "Interface (code)"));
        Assert.IsTrue(workspace.UsedByOf(GameContent.SpritesTable, BuiltInSpriteIds.Lootbox).Any(user => user.Name == "Loot boxes (code)"));
        Assert.IsTrue(workspace.UsedByOf(GameContent.SpritesTable, BuiltInSpriteIds.Tome).Any(user => user.Name == "Tomes (code)"));
    }

    [TestMethod]
    public void DisablingASprite_NeverCascades_AndItsReplacementIsWhatTheHeldManifestDraws()
    {
        var (sheets, (workspace, sprites, _)) = OpenWithSheets();
        var grass = Named(sprites, "Stone Crypt Floor Moss");
        var dirt = Named(sprites, "Stone Crypt Floor Broken");

        Assert.IsFalse(sprites.OffersCascade);
        Assert.IsNotNull(workspace.DisableWithCascade(sprites, grass.Id, out _));
        Assert.IsNull(workspace.Disable(sprites, grass.Id, dirt.Id));

        var resolver = new SpriteManifestResolver(HeldSprites.ManifestOf(sprites, sheets.Current, global::Presentation.MapRendering.GameMapView.PlacementRules));
        Assert.IsTrue(resolver.TryGetFirst(grass.Id, out var drawn));
        Assert.IsTrue(resolver.TryGetFirst(dirt.Id, out var dirtDrawn));
        Assert.AreEqual(dirtDrawn.SourceRectangle, drawn.SourceRectangle);
    }

    [TestMethod]
    public void ASpriteDisabledWithNoReplacement_IsMissingToWhatNamesIt_AsTheGameFindsIt()
    {
        var (workspace, sprites, terrain) = Open();
        var grassTerrain = Named(terrain, "Grass");
        var spriteId = grassTerrain.LastGood.SpriteId!.Value;
        Assert.IsEmpty(workspace.Checks.ProblemsOf(grassTerrain.LastGood));

        Assert.IsNull(workspace.Disable(sprites, spriteId, null));

        Assert.IsTrue(workspace.Checks.ProblemsOf(grassTerrain.LastGood).Any(problem => problem.Contains(ContentGuid.Format(spriteId))));
    }

    [TestMethod]
    public void ASpriteDisabledWithAReplacement_IsHeldThroughIt()
    {
        var (workspace, sprites, terrain) = Open();
        var grassTerrain = Named(terrain, "Grass");
        var spriteId = grassTerrain.LastGood.SpriteId!.Value;

        Assert.IsNull(workspace.Disable(sprites, spriteId, Named(sprites, "Stone Crypt Floor Broken").Id));

        Assert.IsEmpty(workspace.Checks.ProblemsOf(grassTerrain.LastGood));
    }

    [TestMethod]
    public void ADisabledSprite_SharesItsNameWithAnEnabledOne_WithoutAnError()
    {
        var (workspace, sprites, _) = Open();
        var grass = Named(sprites, "Stone Crypt Floor Moss");
        var dirt = Named(sprites, "Stone Crypt Floor Broken");

        Assert.IsNull(workspace.Disable(sprites, grass.Id, dirt.Id));
        SetField(sprites, workspace, dirt, SpriteContentCodecs.NameKey, JsonValue.Create("Stone Crypt Floor Moss"));

        Assert.IsFalse(dirt.FieldProblems.Any(problem => !problem.IsWarning && problem.Path.Text == SpriteContentCodecs.NameKey));
        Assert.IsFalse(grass.FieldProblems.Any(problem => !problem.IsWarning && problem.Path.Text == SpriteContentCodecs.NameKey));
    }

    [TestMethod]
    public void TheHeldManifest_FollowsAnEditBeforeItIsSaved_AndLeavesOutWhatTheGameWould()
    {
        var (sheets, (workspace, sprites, _)) = OpenWithSheets();
        var grass = Named(sprites, "Stone Crypt Floor Moss");
        var potion = Named(sprites, "Default Potion");

        SetField(sprites, workspace, grass, SpriteContentCodecs.PixelsPerTileKey, JsonValue.Create(200));
        SetField(sprites, workspace, potion, SpriteContentCodecs.PixelsPerTileKey, JsonValue.Create(2));

        var manifest = HeldSprites.ManifestOf(sprites, sheets.Current, global::Presentation.MapRendering.GameMapView.PlacementRules);
        Assert.IsTrue(manifest.TryGetEntry(grass.Id, out var heldGrass));
        Assert.AreEqual(200, heldGrass.PixelsPerTile);
        Assert.IsFalse(manifest.TryGetEntry(potion.Id, out _));
    }

    [TestMethod]
    public void RenamingASprite_ChangesNothingThatNamesIt()
    {
        var (workspace, sprites, terrain) = Open();
        var grassTerrain = Named(terrain, "Grass");
        var spriteId = grassTerrain.LastGood.SpriteId!.Value;
        var terrainJson = grassTerrain.Record.Json;

        SetField(sprites, workspace, sprites.Find(spriteId)!, SpriteContentCodecs.NameKey, JsonValue.Create("Meadow"));

        Assert.AreEqual(terrainJson, grassTerrain.Record.Json);
        Assert.IsFalse(grassTerrain.HasErrors);
        Assert.AreEqual("Meadow", workspace.NameOf(GameContent.SpritesTable, spriteId));
        Assert.IsTrue(workspace.Exists(GameContent.SpritesTable, spriteId));
    }

    [TestMethod]
    public void AddingACell_IsUndoneByOneUndo_AndRedoneByOneRedo()
    {
        var (workspace, sprites, _) = Open();
        var editing = new ContentEditing(workspace);
        var abilityScore = Named(sprites, "AbilityScore");
        var before = abilityScore.Record.Json;
        var schema = workspace.Types.GetValueCodec(typeof(SpriteManifestEntry)).Schema;

        sprites.Apply(abilityScore, new ContentInspectorEdit("Add to Cells", record => record.InsertElement(ContentPath.Root, schema, SpriteContentCodecs.CellsKey, -1, new JsonObject()), null, ChangesShape: true));
        var added = abilityScore.Record.Json;
        Assert.AreNotEqual(before, added);

        editing.Undo(null);
        Assert.AreEqual(before, abilityScore.Record.Json);

        editing.Redo(null);
        Assert.AreEqual(added, abilityScore.Record.Json);
    }

    [TestMethod]
    public void ASheetsCellSize_IsWhatEverySpriteOnItIsCutBy_AndUndoingTheChangePutsThemBack()
    {
        var (sheets, (workspace, sprites, _)) = OpenWithSheets();
        var grass = Named(sprites, "Stone Crypt Floor Moss");
        var cell = grass.LastGood.Cells.OfType<SpriteManifestCell>().First();
        var sheet = sheets.Table.Documents.Single(document => document.Id == cell.SheetId);
        Assert.IsTrue(new SpriteManifestResolver(HeldSprites.ManifestOf(sprites, sheets.Current, global::Presentation.MapRendering.GameMapView.PlacementRules)).TryGetFirst(grass.Id, out var before));

        SetField(sheets.Table, workspace, sheet, SpriteContentCodecs.CellWidthKey, JsonValue.Create(32));
        SetField(sheets.Table, workspace, sheet, SpriteContentCodecs.CellHeightKey, JsonValue.Create(32));

        Assert.AreEqual(32, sheets.Current.SheetOf(cell)!.CellWidth);
        Assert.IsTrue(new SpriteManifestResolver(HeldSprites.ManifestOf(sprites, sheets.Current, global::Presentation.MapRendering.GameMapView.PlacementRules)).TryGetFirst(grass.Id, out var resized));
        Assert.AreEqual(new Rectangle(cell.Column * 32, cell.Row * 32, cell.EffectiveColumnSpan * 32, cell.EffectiveRowSpan * 32), resized.SourceRectangle);

        workspace.Undo();
        workspace.Undo();

        Assert.IsTrue(new SpriteManifestResolver(HeldSprites.ManifestOf(sprites, sheets.Current, global::Presentation.MapRendering.GameMapView.PlacementRules)).TryGetFirst(grass.Id, out var undone));
        Assert.AreEqual(before.SourceRectangle, undone.SourceRectangle);
    }

    [TestMethod]
    public void ASheetASpriteDrawsFrom_RefusesDelete_NamingWhatDraws_AndNoSheetIsEverDisabled()
    {
        var (sheets, (workspace, sprites, _)) = OpenWithSheets();
        var cell = Named(sprites, "Stone Crypt Floor Moss").LastGood.Cells.OfType<SpriteManifestCell>().First();

        StringAssert.Contains(workspace.DeleteRefusal(sheets.Table, cell.SheetId), "see Used By");
        Assert.IsNotNull(workspace.DisableRefusal(sheets.Table, cell.SheetId));
        Assert.IsTrue(workspace.RecordsNaming(GameContent.SheetsTable, cell.SheetId).Any(dependent => dependent.Id == Named(sprites, "Stone Crypt Floor Moss").Id));
    }

    [TestMethod]
    public void FilesChosenForNewSheets_AreTheOnesUnderTheFolderNotYetSheets_EachOnce_AndTheRestAreNamed()
    {
        var folder = Path.Combine(Path.GetTempPath(), "SheetsChosen" + Guid.NewGuid().ToString("N"));
        using var files = new SpritesheetFiles(folder);
        var chosen = new[]
        {
            Path.Combine(folder, "walls", "stone.png"),
            Path.Combine(folder, "held.png"),
            Path.Combine(Path.GetTempPath(), "elsewhere.png"),
            Path.Combine(folder, "walls", "stone.png"),
            Path.Combine(folder, "floor.png"),
            Path.Combine(folder, "Held.PNG"),
            Path.Combine(folder, "gone.png"),
        };

        var (paths, refusals) = SheetsTab.PlanNewSheets(chosen, files, ["held.png"], ["gone.png"]);

        CollectionAssert.AreEqual(new[] { "walls/stone.png", "floor.png" }, paths.ToArray());
        Assert.HasCount(5, refusals);
        StringAssert.Contains(refusals[0], "held.png");
        StringAssert.Contains(refusals[1], "elsewhere.png isn't under Spritesheets");
        StringAssert.Contains(refusals[2], "walls/stone.png is a sheet already");
        StringAssert.Contains(refusals[3], "Held.PNG is a sheet already", "A path is one sheet however its case is spelled, as the file system reads it.");
        StringAssert.Contains(refusals[4], "gone.png is a deleted sheet's: Restore it", "Master holds a deleted sheet until its deletion is published, so a second for its file would be two for one.");
    }

    [TestMethod]
    public async Task ASheetsFile_IsAnErrorAtItsPath_WhileMissing_NotAPng_OrOutsideTheFolder_AndIsReadAgainOnceTheFolderChanges()
    {
        var folder = Path.Combine(Path.GetTempPath(), "SheetFiles" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var files = new SpritesheetFiles(folder);
            File.WriteAllBytes(Path.Combine(folder, "text.png"), "not an image"u8.ToArray());
            var missing = TestSpriteSheets.Sheet("later.png");
            var notPng = TestSpriteSheets.Sheet("text.png");
            var outside = TestSpriteSheets.Sheet("../outside.png");
            var problemsOf = SheetsTab.CrossRecordProblemsOf([missing, notPng, outside], files);

            foreach (var sheet in new[] { missing, notPng, outside })
            {
                var problem = Assert.ContainsSingle(problemsOf(sheet));
                Assert.IsFalse(problem.IsWarning, $"{sheet.Path}: a sheet the game can't draw stays in Drafts.");
                Assert.AreEqual(SpriteContentCodecs.SheetPathKey, problem.Path.Text);
            }

            File.WriteAllBytes(Path.Combine(folder, "later.png"), PngHeader(48, 32));
            await TestWait.UntilAsync(files.TakeChanged, "the folder's watcher noting the new file");

            Assert.IsNull(files.ProblemOf(missing.Path));
            Assert.AreEqual((48, 32), files.SizeOf(missing.Path));
            Assert.IsEmpty(SheetsTab.CrossRecordProblemsOf([missing], files)(missing));
        }
        finally
        {
            TestDirectory.TryDelete(folder);
        }
    }

    [TestMethod]
    public void ASpriteCellOnASheetThatCantBeDrawn_IsAnErrorAtTheCell()
    {
        var sheets = TestSpriteSheets.Of("gone.png");
        var entry = new SpriteManifestEntry("Gone", [TestSpriteSheets.Cell("gone.png", 0, 0)]) { Id = SpriteManifestEntry.IdFor("Gone") };

        var problem = Assert.ContainsSingle(SpriteRecordProblems.Of([entry], sheets, global::Presentation.MapRendering.GameMapView.PlacementRules, static path => $"{path} isn't in the spritesheets folder.", static _ => null)(entry));

        Assert.IsFalse(problem.IsWarning);
        StringAssert.Contains(problem.Message, "gone.png isn't in the spritesheets folder");
    }

    [TestMethod]
    public void SeveralNewSheets_AreMadeAsOneStep_ThatOneUndoTakesAway()
    {
        var (sheets, (workspace, _, _)) = OpenWithSheets();
        var before = sheets.Table.Documents.Count;
        var jsons = new[] { "chosen/a.png", "chosen/b.png" }
            .Select(path => sheets.Table.NewRecordJson(out _, out _, _ => new JsonObject { [SpriteContentCodecs.SheetPathKey] = path }))
            .ToList();

        var made = sheets.Table.CreateNew(jsons, "New sheets (2)");

        Assert.HasCount(2, made);
        Assert.HasCount(before + 2, sheets.Table.Documents);
        workspace.Undo();
        Assert.HasCount(before, sheets.Table.Documents);
    }

    [TestMethod]
    public void ChangingOneSetsChance_SharesTheRestAmongTheOthersInProportion_AddingUpToAHundred()
    {
        CollectionAssert.AreEqual(new[] { 53, 27, 20 }, SpriteInspectorSource.Rebalanced([50, 25, 25], 2, 20));
        CollectionAssert.AreEqual(new[] { 70, 24, 6 }, SpriteInspectorSource.Rebalanced([50, 40, 10], 0, 70));
        CollectionAssert.AreEqual(new[] { 50, 50 }, SpriteInspectorSource.Rebalanced([0, 0], 0, 50));
        Assert.AreEqual(100, SpriteInspectorSource.Rebalanced([33, 33, 34], 1, 7).Sum());
    }

    [TestMethod]
    public void DeletingASet_SharesItsChanceAmongTheSetsLeftInProportion()
    {
        CollectionAssert.AreEqual(new[] { 60, 40 }, SpriteInspectorSource.WithoutSet([30, 50, 20], 1));
        CollectionAssert.AreEqual(new[] { 100 }, SpriteInspectorSource.WithoutSet([70, 30], 1));
        CollectionAssert.AreEqual(new[] { 50, 50 }, SpriteInspectorSource.WithoutSet([0, 100, 0], 1));
    }

    [TestMethod]
    public void ASetsChance_IsItsOwnWithOnePerSet_ElseAnEqualShare()
    {
        var part = new SpriteManifestPart([], VariantWeights: [70, 30]);
        CollectionAssert.AreEqual(new[] { 70, 30 }, Workshop.Sprites.SpriteCellPicker.ChancesOf(part, 2));
        CollectionAssert.AreEqual(new[] { 34, 33, 33 }, Workshop.Sprites.SpriteCellPicker.ChancesOf(part, 3));
    }

    [TestMethod]
    public void AGesture_IsOneStepWrittenThroughTheCodec_ThatOneUndoTakesBackExactly()
    {
        var (workspace, sprites, _) = Open();
        var document = sprites.Documents.First(document => SpritePartEdits.KindOf(document.LastGood) == Workshop.Sprites.SpriteEntryKind.Options && document.LastGood.Cells.Count > 0 && document.LastGood.Sizes.Count == 0);
        var before = document.Record.Json;
        var cellCount = document.LastGood.Cells.Count;
        var sheetId = document.LastGood.Cells[0]!.SheetId;

        var result = SpritesTab.ApplyEdit(sprites, workspace.Types, document, entry => SpritePartEdits.Place(entry, 0, null, new SpriteManifestCell(sheetId, 63, 63)));

        Assert.IsFalse(result.IsRefused, result.Description);
        Assert.HasCount(cellCount + 1, document.LastGood.Cells);
        workspace.Undo();
        Assert.AreEqual(before, document.Record.Json);
    }

    [TestMethod]
    public void ARefusedGesture_ChangesNothing()
    {
        var (workspace, sprites, _) = Open();
        var document = sprites.Documents.First(document => SpritePartEdits.KindOf(document.LastGood) == Workshop.Sprites.SpriteEntryKind.Options && document.LastGood.Cells.Count > 0 && document.LastGood.Sizes.Count == 0);
        var before = document.Record.Json;

        var result = SpritesTab.ApplyEdit(sprites, workspace.Types, document, entry => SpritePartEdits.Place(entry, 0, null, entry.Cells[0]!));

        Assert.IsTrue(result.IsRefused);
        Assert.AreEqual(before, document.Record.Json);
    }

    [TestMethod]
    public void Select_PointsTheReferenceAsOneStep_ThatOneUndoTakesBack_AndTheSpriteStaysAsItWas()
    {
        var (workspace, sprites, terrain) = Open();
        var floor = terrain.Documents.First(document => document.Record.Json.Contains("\"sp\":", StringComparison.Ordinal));
        var before = terrain.JsonOf(floor.Id);
        var chosen = sprites.Documents.First(document => !before.Contains(ContentGuid.Format(document.Id), StringComparison.Ordinal)).Id;
        var spritesBefore = sprites.JsonOf(chosen);
        var schema = workspace.Types.GetValueCodec(typeof(TerrainDefinition)).Schema;

        var refusal = workspace.SelectReferenced(terrain, floor.Id, sprites, chosen, record => record.SetField(ContentPath.Root, schema, "sp", JsonValue.Create(ContentGuid.Format(chosen))), "sp");

        Assert.IsNull(refusal);
        StringAssert.Contains(terrain.JsonOf(floor.Id), $"\"sp\":\"{ContentGuid.Format(chosen)}\"");
        Assert.AreEqual(spritesBefore, sprites.JsonOf(chosen));
        workspace.Undo();
        Assert.AreEqual(before, terrain.JsonOf(floor.Id));
    }

    [TestMethod]
    public void Select_IsRefused_ForADeletedSprite_SayingWhy_AndChangesNothing()
    {
        var (workspace, sprites, terrain) = Open();
        var floor = terrain.Documents.First(document => document.Record.Json.Contains("\"sp\":", StringComparison.Ordinal));
        var before = terrain.JsonOf(floor.Id);
        var unused = sprites.Documents.First(document => workspace.DeleteRefusal(sprites, document.Id) is null).Id;
        sprites.Delete(unused, "Delete");
        var schema = workspace.Types.GetValueCodec(typeof(TerrainDefinition)).Schema;

        var refusal = workspace.SelectReferenced(terrain, floor.Id, sprites, unused, record => record.SetField(ContentPath.Root, schema, "sp", JsonValue.Create(ContentGuid.Format(unused))), "sp");

        StringAssert.Contains(refusal, "deleted");
        Assert.AreEqual(before, terrain.JsonOf(floor.Id));
    }

    [TestMethod]
    public void ATerrainSelectingASpriteMadeHere_AndNotYetPublished_HasNoMissingSpriteProblem()
    {
        var (workspace, sprites, terrain) = Open();
        var floor = terrain.Documents.First(document => document.Record.Json.Contains("\"sp\":", StringComparison.Ordinal));
        var json = sprites.NewRecordJson(out var made, out var name);
        sprites.CreateNew(json, $"New sprite {name}");
        var schema = workspace.Types.GetValueCodec(typeof(TerrainDefinition)).Schema;

        Assert.IsNull(workspace.SelectReferenced(terrain, floor.Id, sprites, made, record => record.SetField(ContentPath.Root, schema, "sp", JsonValue.Create(ContentGuid.Format(made))), "sp"));

        var document = terrain.Documents.Single(candidate => candidate.Id == floor.Id);
        Assert.IsFalse(document.CheckProblems.Any(problem => problem.Contains("no content layer", StringComparison.Ordinal)), string.Join("; ", document.CheckProblems));
    }

    [TestMethod]
    public void ThePlayerSheet_IsCutFrom8PixelsIn_SoThePlayerIsOneCellWideAndTwoTall_OnItsFigure()
    {
        var (sheets, (_, sprites, _)) = OpenWithSheets();
        var player = sprites.Documents.Single(document => document.Id == BuiltInSpriteIds.Player);
        var cell = player.LastGood.Cells.Single()!;
        var sheet = sheets.Current.SheetOf(cell)!;

        Assert.AreEqual(8, sheet.MarginX);
        Assert.AreEqual(0, sheet.MarginY);
        Assert.AreEqual(new SpriteSourceRectangle(24, 16, 16, 32), cell.SourceRectangleOn(sheet));
        Assert.IsFalse(player.HasErrors, string.Join("; ", player.CheckProblems));
    }

    [TestMethod]
    public void ASheetsFile_CutShortBeforeItsSize_IsAnError_AndHasNoSize()
    {
        var folder = Path.Combine(Path.GetTempPath(), "SheetFiles" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllBytes(Path.Combine(folder, "short.png"), PngHeader(48, 32)[..12]);
            using var files = new SpritesheetFiles(folder);

            StringAssert.Contains(files.ProblemOf("short.png"), "cut short");
            Assert.IsNull(files.SizeOf("short.png"));
        }
        finally
        {
            TestDirectory.TryDelete(folder);
        }
    }

    [TestMethod]
    public void ASizesCellPastItsSheetsImage_IsAnErrorAtItsColumn()
    {
        var sheets = TestSpriteSheets.Of(TestSpriteSheets.Sheet("large.png", 32, 32), TestSpriteSheets.Sheet("small.png"));
        var entry = new SpriteManifestEntry("Icon", [TestSpriteSheets.Cell("large.png", 0, 0)])
        {
            Id = SpriteManifestEntry.IdFor("Icon"),
            Sizes = [new SpriteManifestSize(16, TestSpriteSheets.Cell("small.png", 2, 0))],
        };

        var problem = Assert.ContainsSingle(SpriteRecordProblems.Of([entry], sheets, global::Presentation.MapRendering.GameMapView.PlacementRules, static _ => null, static _ => (32, 32))(entry));

        Assert.AreEqual("sz[0].c.x", problem.Path.Text);
        StringAssert.Contains(problem.Message, "lies outside small.png");
    }

    [TestMethod]
    public void ASpriteCellPastItsSheetsImage_IsAnErrorAtItsColumn_SpansAndSpacingIncluded()
    {
        var sheet = TestSpriteSheets.Sheet("small.png") with { SpacingX = 2 };
        var sheets = TestSpriteSheets.Of(sheet);
        var inside = TestSpriteSheets.Cell("small.png", 2, 1);
        var spanningPast = TestSpriteSheets.Cell("small.png", 2, 0, ColumnSpan: 2);
        var belowIt = TestSpriteSheets.Cell("small.png", 0, 2);
        var size = (Width: 3 * 16 + 2 * 2, Height: 2 * 16);
        var entry = new SpriteManifestEntry("Small", [inside, spanningPast, belowIt]) { Id = SpriteManifestEntry.IdFor("Small") };

        var problems = SpriteRecordProblems.Of([entry], sheets, global::Presentation.MapRendering.GameMapView.PlacementRules, static _ => null, _ => size)(entry).Where(static problem => !problem.IsWarning).ToList();

        Assert.HasCount(2, problems);
        Assert.AreEqual("c[1].x", problems[0].Path.Text);
        StringAssert.Contains(problems[0].Message, "Cell (2, 0), 2 x 1 cells, lies outside small.png: its grid is 3 columns x 2 rows (52 x 32 pixels)");
        Assert.AreEqual("c[2].x", problems[1].Path.Text);
        Assert.IsNull(SpriteRecordProblems.OutsideProblemOf(inside, sheet, size));
    }

    [TestMethod]
    [DataRow(SpriteLinks.North | SpriteLinks.East, "a wall joins it to the north and east; none to the south or west")]
    [DataRow(0, "no wall joins it on any side it reads (north, east, south or west)")]
    [DataRow(SpriteLinks.North | SpriteLinks.East | SpriteLinks.South | SpriteLinks.West, "a wall joins it on every side it reads (north, east, south and west)")]
    public void ACardinalSlotsTooltip_NamesTheNeighboursItIsDrawnFor_JoinedAndOpen(int mask, string expected) =>
        Assert.AreEqual(expected, SpriteCellPicker.NeighboursOf(SpriteLinkLayout.Cardinal, mask));

    [TestMethod]
    public void AFacesSlotTooltip_NamesOnlyEastAndWest() =>
        Assert.AreEqual("a wall joins it to the east; none to the west", SpriteCellPicker.NeighboursOf(SpriteLinkLayout.Horizontal, SpriteLinks.HorizontalEast));

    [TestMethod]
    public void NeighboursOf_NamesWhereEachEdgesPieceStands()
    {
        for (var slot = 0; slot < SpriteLinkLayout.Edges.SlotCount; slot++)
        {
            StringAssert.Contains(SpriteCellPicker.NeighboursOf(SpriteLinkLayout.Edges, slot), slot < SpriteLinks.EdgePillarTall ? "side" : "corner");
        }
    }

    [TestMethod]
    public void AnEmptyLinkedSlot_DrawsItsSetsFallbackInItsPlace_UnlessItIsTheFallbackOrTheFallbackIsEmpty()
    {
        var layout = SpriteLinkLayout.Horizontal;
        var piece = TestSpriteSheets.Cell("walls.png", 0, 0);
        var cells = new SpriteManifestCell?[layout.SlotCount * 2];
        cells[layout.FallbackMask] = piece;
        var emptySlot = layout.FallbackMask == 0 ? 1 : 0;

        Assert.AreSame(piece, SpriteCellPicker.FallbackFor(cells, layout, emptySlot));
        Assert.IsNull(SpriteCellPicker.FallbackFor(cells, layout, layout.FallbackMask), "The fallback slot stands in for others, never for itself.");
        Assert.IsNull(SpriteCellPicker.FallbackFor(cells, layout, layout.SlotCount + emptySlot), "The second set's fallback is empty.");

        var view = SpriteEntryView.Of(new SpriteManifestEntry("Face", [.. cells], Linking: SpriteLinking.Horizontal) { Id = SpriteManifestEntry.IdFor("Face") }, TestSpriteSheets.Of("walls.png"), static _ => true, global::Presentation.MapRendering.GameMapView.PlacementRules);
        StringAssert.Contains(SpriteCellPicker.TooltipOf(view, new SpriteCellSelection(0, emptySlot), null, TestSpriteSheets.Of("walls.png")).Text, "in its place, shown faintly here");
    }

    private static byte[] PngHeader(int width, int height)
    {
        var header = new byte[24];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R' }.CopyTo(header, 0);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(16), width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(20), height);
        return header;
    }
}
