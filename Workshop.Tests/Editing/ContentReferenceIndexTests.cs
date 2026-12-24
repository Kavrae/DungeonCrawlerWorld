using Builders.References;
using DungeonCrawlerWorld.Workshop;
using Game.Bootstrap;
using Game.Effects;
using Game.Modules.Actions.Activators;

namespace Workshop.Tests.Editing;

[TestClass]
public sealed class ContentReferenceIndexTests
{
    private static readonly Lazy<GameSession> Session = new(() => ContentSession.Build(ContentSession.ValidateMods(Path.Combine(AppContext.BaseDirectory, "NoMods"), WorkshopTestContent.Master, []), WorkshopTestContent.Master, [], TextWriter.Null));
    private static readonly Lazy<ContentReferenceIndex> Index = new(() => new ContentReferenceIndex(Session.Value.Catalogs));

    private static GameCatalogs Catalogs => Session.Value.Catalogs;

    [TestMethod]
    public void QuickAttack_IsUsedByEveryRaceGrantingIt_TheDerivedOnesAsDerived()
    {
        var usedBy = Index.Value.UsedBy(ContentRecordKind.Action, Game.Modules.Actions.BuiltInActionIds.QuickAttack);

        ContentReferenceKind? KindFrom(string blueprintName) =>
            usedBy.Where(reference => reference.From.Kind == ContentRecordKind.Blueprint && reference.From.Name.StartsWith(blueprintName, StringComparison.Ordinal) && reference.Kind != ContentReferenceKind.BuildsWith)
                .Select(reference => (ContentReferenceKind?)reference.Kind)
                .FirstOrDefault();

        Assert.AreEqual(ContentReferenceKind.GrantsAction, KindFrom("Human"));
        Assert.AreEqual(ContentReferenceKind.DerivesAction, KindFrom("Goblin"));
        Assert.AreEqual(ContentReferenceKind.DerivesAction, KindFrom("Fairy"));
        Assert.AreEqual(ContentReferenceKind.DerivesAction, KindFrom("Ghost"));
        Assert.AreEqual(ContentReferenceKind.DerivesAction, KindFrom("Rat"));
        Assert.IsTrue(usedBy.Any(reference => reference.Kind == ContentReferenceKind.BuildsWith), "PlayerKit still builds with it.");
        var punchUsedBy = Index.Value.UsedBy(ContentRecordKind.Action, Game.Modules.Actions.BuiltInActionIds.Punch);
        Assert.IsTrue(punchUsedBy.Any(reference => reference.Kind == ContentReferenceKind.DefaultAttack && reference.From.Name == "Human"));
        Assert.AreEqual("derives its own from it, in code", ContentLinks.UsedByText(ContentReferenceKind.DerivesAction));
    }

    [TestMethod]
    public void EveryScroll_UsesItsSpell_AndTheSpellIsUsedByIt()
    {
        var scrolls = Catalogs.ItemCatalog.Definitions.Where(item => item.Activator is ScrollActivator).ToList();
        Assert.IsNotEmpty(scrolls);

        foreach (var scroll in scrolls)
        {
            var spellId = ((ScrollActivator)scroll.Activator!).Spell.Id;

            var uses = Index.Value.Uses(ContentRecordKind.Item, scroll.Id);
            Assert.IsTrue(uses.Any(reference => reference.Kind == ContentReferenceKind.CastsSpell && reference.To.Kind == ContentRecordKind.Action && reference.To.Id == spellId), $"{scroll.Name} doesn't use its spell.");

            var usedBy = Index.Value.UsedBy(ContentRecordKind.Action, spellId);
            Assert.IsTrue(usedBy.Any(reference => reference.From.Kind == ContentRecordKind.Item && reference.From.Id == scroll.Id), $"{scroll.Name}'s spell isn't used by it.");
        }
    }

    [TestMethod]
    public void EveryAuraAnActionOrItemNames_IsGrantedByIt()
    {
        var checkedAny = false;
        foreach (var definition in Catalogs.ActionCatalog.Definitions.Cast<Game.Modules.Actions.ActivatableDefinition>().Concat(Catalogs.ItemCatalog.Definitions))
        {
            var kind = definition is Game.Modules.Actions.ActionDefinition ? ContentRecordKind.Action : ContentRecordKind.Item;
            var namedAuraIds = new HashSet<Guid>();
            EffectEntries.ForEach(definition, entry =>
            {
                foreach (var aura in entry.ReferencedAuras)
                {
                    namedAuraIds.Add(aura.Id);
                }
            });

            foreach (var auraId in namedAuraIds)
            {
                checkedAny = true;
                Assert.IsTrue(Index.Value.Uses(kind, definition.Id).Any(reference => reference.Kind == ContentReferenceKind.GrantsAura && reference.To.Id == auraId), $"{definition.Name} doesn't grant an aura it names.");
                Assert.IsTrue(Index.Value.UsedBy(ContentRecordKind.Aura, auraId).Any(reference => reference.From.Id == definition.Id), $"An aura {definition.Name} names isn't granted by it.");
            }
        }

        Assert.IsTrue(checkedAny, "No built-in action or item names an aura.");
    }

    [TestMethod]
    public void EveryTerrainAura_IsRadiatedByItsTerrain()
    {
        var terrain = Catalogs.Terrain;
        var checkedAny = false;
        for (var typeId = 1; typeId <= terrain.Count; typeId++)
        {
            if (!terrain.TryGet((ushort)typeId, out var definition))
            {
                continue;
            }

            foreach (var grant in definition.Auras)
            {
                checkedAny = true;
                Assert.IsTrue(Index.Value.UsedBy(ContentRecordKind.Aura, grant.Aura.Id).Any(reference =>
                    reference.From.Kind == ContentRecordKind.Terrain && reference.From.Id == definition.Id && reference.Kind == ContentReferenceKind.RadiatesAura), $"{definition.Name} doesn't radiate its aura.");
            }
        }

        Assert.IsTrue(checkedAny, "No built-in terrain radiates an aura.");
    }

    [TestMethod]
    public void EveryBlueprintAura_IsRadiatedByItsBlueprint()
    {
        var blueprints = Catalogs.Definitions;
        var checkedAny = false;
        for (var blueprintId = 1; blueprintId <= blueprints.Count; blueprintId++)
        {
            if (!blueprints.TryGet((ushort)blueprintId, out var blueprint))
            {
                continue;
            }

            foreach (var grant in blueprint.Auras)
            {
                checkedAny = true;
                Assert.IsTrue(Index.Value.Uses(ContentRecordKind.Blueprint, blueprint.Id).Any(reference => reference.To.Id == grant.AuraId && reference.Kind == ContentReferenceKind.RadiatesAura), $"{blueprint.Name} doesn't radiate its aura.");
            }
        }

        Assert.IsTrue(checkedAny, "No built-in blueprint radiates an aura.");
    }

    [TestMethod]
    public void UsesAndUsedBy_AreTheSameReferencesFromEitherEnd_WithNoDuplicates()
    {
        var everyUse = new List<ContentReference>();
        foreach (var action in Catalogs.ActionCatalog.Definitions)
        {
            everyUse.AddRange(Index.Value.Uses(ContentRecordKind.Action, action.Id));
        }

        foreach (var item in Catalogs.ItemCatalog.Definitions)
        {
            everyUse.AddRange(Index.Value.Uses(ContentRecordKind.Item, item.Id));
        }

        CollectionAssert.AllItemsAreUnique(everyUse);
        foreach (var reference in everyUse)
        {
            CollectionAssert.Contains(Index.Value.UsedBy(reference.To.Kind, reference.To.Id).ToList(), reference);
        }
    }

    [TestMethod]
    public void RingOfLava_LaysLava_AndLavaIsUsedByIt_AndByWorldGeneration_InCode()
    {
        var ringOfLava = Catalogs.ActionCatalog.Definitions.Single(action => action.Name == "Ring of Lava");
        var lava = new ContentRecord(ContentRecordKind.Terrain, Game.Terrain.BuiltInTerrainIds.Lava, "Lava");

        Assert.Contains(new ContentReference(new ContentRecord(ContentRecordKind.Action, ringOfLava.Id, ringOfLava.Name), lava, ContentReferenceKind.UsesTerrain), Index.Value.Uses(ContentRecordKind.Action, ringOfLava.Id));
        var usedBy = Index.Value.UsedBy(ContentRecordKind.Terrain, lava.Id);
        Assert.IsTrue(usedBy.Any(reference => reference.From.Id == ringOfLava.Id && reference.Kind == ContentReferenceKind.UsesTerrain), string.Join(", ", usedBy.Select(reference => reference.From.Name)));
        Assert.IsTrue(usedBy.Any(reference => reference.From is { Kind: ContentRecordKind.Code, Name: "World generation" } && reference.Kind == ContentReferenceKind.LaysTerrainInCode), string.Join(", ", usedBy.Select(reference => reference.From.Name)));
        Assert.AreEqual("lays it, in code", ContentLinks.UsedByText(ContentReferenceKind.LaysTerrainInCode));
    }

    [TestMethod]
    public void HolyGround_IsUsedByTheStartingArea_AndStoneWallByItsPalette_AndTheAdminCommands()
    {
        var holyGroundUsers = Index.Value.UsedBy(ContentRecordKind.Terrain, Game.Terrain.BuiltInTerrainIds.HolyGround);
        Assert.IsTrue(holyGroundUsers.Any(reference => reference.From is { Kind: ContentRecordKind.Area, Name: "Starting area" }), string.Join(", ", holyGroundUsers.Select(reference => reference.From.Name)));

        var stoneWallUsers = Index.Value.UsedBy(ContentRecordKind.Terrain, Game.Terrain.BuiltInTerrainIds.StoneWall);
        Assert.IsTrue(stoneWallUsers.Any(reference => reference.From is { Kind: ContentRecordKind.AreaPalette, Name: "Core" }), string.Join(", ", stoneWallUsers.Select(reference => reference.From.Name)));
        Assert.IsTrue(stoneWallUsers.Any(reference => reference.From is { Kind: ContentRecordKind.Code, Name: "Admin Mode commands" }), string.Join(", ", stoneWallUsers.Select(reference => reference.From.Name)));
    }

    [TestMethod]
    public void TheMapTabsPreviews_DeclareEveryBuiltInTerrainTheyLay_AndAreListedAsItsUsers()
    {
        var source = File.ReadAllText(Path.Combine(TestRepository.Root, "DungeonCrawlerWorld", "Workshop", "Builders", "MapAreas", "AreaPreviewBuild.cs"));
        var named = System.Text.RegularExpressions.Regex.Matches(source, @"\bBuiltInTerrainIds\.(\w+)").Select(match => (Guid)typeof(Game.Terrain.BuiltInTerrainIds).GetField(match.Groups[1].Value)!.GetValue(null)!).ToHashSet();

        CollectionAssert.AreEquivalent(named.ToList(), Builders.MapAreas.AreaPreviewBuild.TerrainUsed.ToList());
        foreach (var terrainId in named)
        {
            Assert.IsTrue(Index.Value.UsedBy(ContentRecordKind.Terrain, terrainId).Any(reference => reference.From is { Kind: ContentRecordKind.Code, Name: "Map tab previews" }));
        }
    }

    [TestMethod]
    public void ARecordNothingNames_HasNoUsedBy()
    {
        Assert.IsEmpty(Index.Value.UsedBy(ContentRecordKind.Action, Guid.NewGuid()));
        Assert.IsEmpty(Index.Value.Uses(ContentRecordKind.Item, Guid.NewGuid()));
    }
}
