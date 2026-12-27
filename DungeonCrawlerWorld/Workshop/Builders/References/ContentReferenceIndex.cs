using Engine.Content;
using Game.Bootstrap;
using Game.Effects;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Auras;

namespace Builders.References;

/// <summary>The kinds of content a reference can come from or point at.</summary>
public enum ContentRecordKind : byte
{
    Action,
    Item,
    Aura,
    Terrain,
    Blueprint,
    Area,
    AreaPalette,
    AreaPlacement,
    Immunity,

    /// <summary>A sprite of the Sprites table, which only code names here (content names one through its "sp" field, which the editing tables read).</summary>
    Sprite,

    /// <summary>Code that names content by Guid: world generation, Admin Mode's commands, the Map tab's previews.</summary>
    Code,
}

/// <summary>What a reference means, read from the side that holds it.</summary>
public enum ContentReferenceKind : byte
{
    /// <summary>A scroll casts an action.</summary>
    CastsSpell,

    /// <summary>An effect entry names an aura -- an aura source granted by an action or item, or one aura's effects naming another.</summary>
    GrantsAura,

    /// <summary>Terrain or a blueprint radiates an aura of its own.</summary>
    RadiatesAura,

    /// <summary>An area or palette lays a terrain as a floor or a wall, or an effect entry lays one (TerrainChange).</summary>
    UsesTerrain,

    /// <summary>An area or palette spawns a blueprint -- a placement, a symbol's spawn, a choice or a fallback.</summary>
    PlacesBlueprint,

    /// <summary>An area takes symbols from a palette.</summary>
    UsesPalette,

    /// <summary>A fixed placement puts an area in the world.</summary>
    PlacesArea,

    /// <summary>A blueprint's build gives, stocks or rolls from an item, or grants an action -- named in code (UsesItems, UsesActions), so nothing but code can change it.</summary>
    BuildsWith,

    /// <summary>A blueprint gives every entity built from it an action as the catalog has it (its Actions grants) -- in code.</summary>
    GrantsAction,

    /// <summary>A blueprint gives every entity built from it its own version of an action, derived from the catalog's (ActionGrant.Derived: a race's Quick Attack with its own damage) -- in code.</summary>
    DerivesAction,

    /// <summary>A race names it as the default attack the player starts with (RaceFacet.DefaultAttack) -- in code.</summary>
    DefaultAttack,

    /// <summary>Code lays a terrain, named by its Guid (TestMapBuilder.TerrainUsed, StructureAdminCommands.TerrainUsed, AreaPreviewBuild.TerrainUsed).</summary>
    LaysTerrainInCode,

    /// <summary>Code draws a sprite, named by its Guid (BuiltInSpriteIds.UsedByBlueprints, UsedByLootboxes, UsedByTomes; PresentationSpriteIds.UsedByTheInterface).</summary>
    DrawsSpriteInCode,
}

/// <summary>One record of the session's content: what kind, its Guid, and its name.</summary>
public readonly record struct ContentRecord(ContentRecordKind Kind, Guid Id, string Name);

/// <summary>From names To, in the way Kind says.</summary>
public readonly record struct ContentReference(ContentRecord From, ContentRecord To, ContentReferenceKind Kind);

/// <summary>Every reference between the session's actions, items, auras, terrain and blueprints, asked from either end.</summary>
/// <remarks>
/// Built once from a GameSession's catalogs. Effect entries are walked with EffectEntries, the walk Game's own content
/// checks use, so every entry that names an aura (IEffectEntry.ReferencedAuras) is found wherever it is held. A scroll's
/// spell is the one its activator holds (ISpellHoldingActivator.Spell). Aura identity is the aura's Guid -- two sources of one aura name the same record.
/// </remarks>
public sealed class ContentReferenceIndex
{
    private readonly Dictionary<(ContentRecordKind, Guid), List<ContentReference>> _usesByRecord = [];
    private readonly Dictionary<(ContentRecordKind, Guid), List<ContentReference>> _usedByByRecord = [];

    public ContentReferenceIndex(GameCatalogs catalogs)
    {
        foreach (var action in catalogs.ActionCatalog.Definitions)
        {
            AddActivatableReferences(new ContentRecord(ContentRecordKind.Action, action.Id, action.Name), action, catalogs);
        }

        foreach (var item in catalogs.ItemCatalog.Definitions)
        {
            AddActivatableReferences(new ContentRecord(ContentRecordKind.Item, item.Id, item.Name), item, catalogs);
        }

        for (var auraId = 0; auraId < catalogs.Auras.Count; auraId++)
        {
            var aura = catalogs.Auras.Get((byte)auraId);
            var from = AuraRecord(aura);
            EffectEntries.ForEach(aura.Effects, entry => AddEntryReferences(from, entry, catalogs));
        }

        var terrain = catalogs.Terrain;
        for (var terrainTypeId = 1; terrainTypeId <= terrain.Count; terrainTypeId++)
        {
            if (!terrain.TryGet((ushort)terrainTypeId, out var terrainDefinition))
            {
                continue;
            }

            var from = new ContentRecord(ContentRecordKind.Terrain, terrainDefinition.Id, terrainDefinition.Name);
            foreach (var grant in terrainDefinition.Auras)
            {
                Add(new ContentReference(from, AuraRecord(grant.Aura), ContentReferenceKind.RadiatesAura));
            }

            var radiated = terrainDefinition.Auras;
            EffectEntries.ForEach(terrainDefinition.Effects, entry =>
            {
                if (!radiated.Any(grant => ReferenceEquals(grant, entry)))
                {
                    AddEntryReferences(from, entry, catalogs);
                }
            });
        }

        var blueprints = catalogs.Definitions;
        for (var blueprintId = 1; blueprintId <= blueprints.Count; blueprintId++)
        {
            if (!blueprints.TryGet((ushort)blueprintId, out var blueprint))
            {
                continue;
            }

            var from = new ContentRecord(ContentRecordKind.Blueprint, blueprint.Id, blueprint.Name);
            foreach (var auraGrant in blueprint.Auras)
            {
                Add(new ContentReference(from, AuraRecord(catalogs.Auras, auraGrant.AuraId), ContentReferenceKind.RadiatesAura));
            }

            foreach (var itemId in blueprint.UsesItems)
            {
                var name = catalogs.ItemCatalog.TryGet(itemId, out var item) ? item.Name : itemId.ToString();
                Add(new ContentReference(from, new ContentRecord(ContentRecordKind.Item, itemId, name), ContentReferenceKind.BuildsWith));
            }

            foreach (var actionId in blueprint.UsesActions)
            {
                Add(new ContentReference(from, ActionRecord(catalogs, actionId), ContentReferenceKind.BuildsWith));
            }

            if (blueprint.Race?.DefaultAttack is { } defaultAttackId)
            {
                Add(new ContentReference(from, ActionRecord(catalogs, defaultAttackId), ContentReferenceKind.DefaultAttack));
            }

            foreach (var grant in blueprint.Actions)
            {
                Add(new ContentReference(from, ActionRecord(catalogs, grant.ActionId), grant.DeriveOverride is null ? ContentReferenceKind.GrantsAction : ContentReferenceKind.DerivesAction));
            }
        }

        AddAreaReferences(catalogs);
        AddCodeTerrainReferences(WorldGenerationRecord, Game.TestMapBuilder.TerrainUsed, catalogs);
        AddCodeTerrainReferences(AdminCommandsRecord, Game.Admin.StructureAdminCommands.TerrainUsed, catalogs);
        AddCodeTerrainReferences(MapPreviewsRecord, Builders.MapAreas.AreaPreviewBuild.TerrainUsed, catalogs);
        AddCodeSpriteReferences(BlueprintsCodeRecord, Game.Content.BuiltInSpriteIds.UsedByBlueprints);
        AddCodeSpriteReferences(LootboxesCodeRecord, Game.Content.BuiltInSpriteIds.UsedByLootboxes);
        AddCodeSpriteReferences(TomesCodeRecord, Game.Content.BuiltInSpriteIds.UsedByTomes);
        AddCodeSpriteReferences(InterfaceCodeRecord, Presentation.Rendering.PresentationSpriteIds.UsedByTheInterface);
    }

    /// <summary>What the record names, in the order found.</summary>
    public IReadOnlyList<ContentReference> Uses(ContentRecordKind kind, Guid id) =>
        _usesByRecord.TryGetValue((kind, id), out var references) ? references : [];

    /// <summary>What names the record, in the order found.</summary>
    public IReadOnlyList<ContentReference> UsedBy(ContentRecordKind kind, Guid id) =>
        _usedByByRecord.TryGetValue((kind, id), out var references) ? references : [];

    private static readonly ContentRecord WorldGenerationRecord = new(ContentRecordKind.Code, new Guid("6f1d2c8a-3b4e-4d5f-9a6b-7c8d9e0f1001"), "World generation");

    private static readonly ContentRecord AdminCommandsRecord = new(ContentRecordKind.Code, new Guid("6f1d2c8a-3b4e-4d5f-9a6b-7c8d9e0f1002"), "Admin Mode commands");

    private static readonly ContentRecord MapPreviewsRecord = new(ContentRecordKind.Code, new Guid("6f1d2c8a-3b4e-4d5f-9a6b-7c8d9e0f1003"), "Map tab previews");

    private static readonly ContentRecord BlueprintsCodeRecord = new(ContentRecordKind.Code, new Guid("6f1d2c8a-3b4e-4d5f-9a6b-7c8d9e0f1004"), "Blueprints (code)");

    private static readonly ContentRecord LootboxesCodeRecord = new(ContentRecordKind.Code, new Guid("6f1d2c8a-3b4e-4d5f-9a6b-7c8d9e0f1005"), "Loot boxes (code)");

    private static readonly ContentRecord InterfaceCodeRecord = new(ContentRecordKind.Code, new Guid("6f1d2c8a-3b4e-4d5f-9a6b-7c8d9e0f1006"), "Interface (code)");

    private static readonly ContentRecord TomesCodeRecord = new(ContentRecordKind.Code, new Guid("6f1d2c8a-3b4e-4d5f-9a6b-7c8d9e0f1007"), "Tomes (code)");

    private static ContentRecord AuraRecord(AuraDefinition aura) => new(ContentRecordKind.Aura, aura.Id, aura.Name);

    /// <summary>The record of the action actionId names; its name is the catalog's, or its Guid when no layer holds it.</summary>
    private static ContentRecord ActionRecord(GameCatalogs catalogs, Guid actionId) =>
        new(ContentRecordKind.Action, actionId, catalogs.ActionCatalog.TryGet(actionId, out var action) ? action.Name : actionId.ToString());

    /// <summary>The record of the aura auraId names; its name is the catalog's, or its Guid when a build left it out.</summary>
    private static ContentRecord AuraRecord(Game.Modules.Auras.AuraCatalog auras, Guid auraId) =>
        auras.TryGetId(auraId, out var id) ? AuraRecord(auras.Get(id)) : new ContentRecord(ContentRecordKind.Aura, auraId, auraId.ToString());

    /// <summary>What each palette and area lays and spawns, the palettes each area takes symbols from, and the area each fixed placement places.</summary>
    private void AddAreaReferences(GameCatalogs catalogs)
    {
        var areas = catalogs.Areas;
        foreach (var palette in areas.Palettes.Definitions)
        {
            AddLegendReferences(new ContentRecord(ContentRecordKind.AreaPalette, palette.Id, palette.Name), palette.Legend, catalogs);
        }

        foreach (var area in areas.Areas.Definitions)
        {
            var from = new ContentRecord(ContentRecordKind.Area, area.Id, area.Name);
            foreach (var paletteId in area.Palettes)
            {
                if (areas.FindPalette(paletteId) is { } palette)
                {
                    Add(new ContentReference(from, new ContentRecord(ContentRecordKind.AreaPalette, palette.Id, palette.Name), ContentReferenceKind.UsesPalette));
                }
            }

            AddLegendReferences(from, area.Legend, catalogs);
            foreach (var placement in area.Entities)
            {
                AddBlueprintReference(from, placement.Blueprint, catalogs);
                if (placement.Fallback is { } fallback)
                {
                    AddBlueprintReference(from, fallback, catalogs);
                }
            }
        }

        foreach (var placement in areas.Placements.Definitions)
        {
            if (areas.Areas.TryGet(placement.Area, out var area))
            {
                var from = new ContentRecord(ContentRecordKind.AreaPlacement, placement.Id, Builders.MapAreas.MapContentRecord.PlacementName(placement, areas));
                Add(new ContentReference(from, new ContentRecord(ContentRecordKind.Area, area.Id, area.Name), ContentReferenceKind.PlacesArea));
            }
        }
    }

    private void AddLegendReferences(ContentRecord from, IReadOnlyList<Game.Areas.AreaCell> legend, GameCatalogs catalogs)
    {
        foreach (var cell in legend)
        {
            AddTerrainReference(from, cell.Terrain, catalogs);
            AddTerrainReference(from, cell.Structure, catalogs);
            foreach (var spawn in cell.SpawnList)
            {
                if (spawn.Blueprint is { } blueprint)
                {
                    AddBlueprintReference(from, blueprint, catalogs);
                }

                foreach (var choice in spawn.OneOfList)
                {
                    AddBlueprintReference(from, choice.Blueprint, catalogs);
                }
            }
        }
    }

    private void AddTerrainReference(ContentRecord from, Guid? terrainId, GameCatalogs catalogs)
    {
        if (terrainId is { } id)
        {
            Add(new ContentReference(from, TerrainRecord(catalogs, id), ContentReferenceKind.UsesTerrain));
        }
    }

    /// <summary>The record of the terrain terrainId names; its name is its own record's, or its Guid when the session holds no record of its own under it (left out, or disabled and redirected).</summary>
    private static ContentRecord TerrainRecord(GameCatalogs catalogs, Guid terrainId) =>
        new(ContentRecordKind.Terrain, terrainId, catalogs.Terrain.TryGet(terrainId, out var terrain) && terrain.Id == terrainId ? terrain.Name : ContentGuid.Format(terrainId));

    private void AddBlueprintReference(ContentRecord from, Guid blueprintId, GameCatalogs catalogs)
    {
        if (catalogs.Definitions.TryGetId(blueprintId, out var id))
        {
            Add(new ContentReference(from, new ContentRecord(ContentRecordKind.Blueprint, blueprintId, catalogs.Definitions.Get(id).Name), ContentReferenceKind.PlacesBlueprint));
        }
    }

    private void AddActivatableReferences(ContentRecord from, ActivatableDefinition definition, GameCatalogs catalogs)
    {
        if (ActivatorOf(definition) is ISpellHoldingActivator holder)
        {
            Add(new ContentReference(from, new ContentRecord(ContentRecordKind.Action, holder.Spell.Id, holder.Spell.Name), ContentReferenceKind.CastsSpell));
        }

        EffectEntries.ForEach(definition, entry => AddEntryReferences(from, entry, catalogs));
    }

    private static IActionActivator? ActivatorOf(ActivatableDefinition definition) => definition switch
    {
        ActionDefinition action => action.Activator,
        Game.Modules.Inventory.ItemDefinition item => item.Activator,
        _ => null,
    };

    /// <summary>The auras entry grants and the terrain it lays.</summary>
    private void AddEntryReferences(ContentRecord from, IEffectEntry entry, GameCatalogs catalogs)
    {
        foreach (var aura in entry.ReferencedAuras)
        {
            Add(new ContentReference(from, AuraRecord(aura), ContentReferenceKind.GrantsAura));
        }

        foreach (var terrainId in entry.ReferencedTerrain)
        {
            Add(new ContentReference(from, TerrainRecord(catalogs, terrainId), ContentReferenceKind.UsesTerrain));
        }
    }

    private void AddCodeTerrainReferences(ContentRecord from, IReadOnlyList<Guid> terrainIds, GameCatalogs catalogs)
    {
        foreach (var terrainId in terrainIds)
        {
            Add(new ContentReference(from, TerrainRecord(catalogs, terrainId), ContentReferenceKind.LaysTerrainInCode));
        }
    }

    private void AddCodeSpriteReferences(ContentRecord from, IReadOnlyList<Guid> spriteIds)
    {
        foreach (var spriteId in spriteIds)
        {
            Add(new ContentReference(from, new ContentRecord(ContentRecordKind.Sprite, spriteId, ContentGuid.Format(spriteId)), ContentReferenceKind.DrawsSpriteInCode));
        }
    }

    /// <summary>Records the reference once, however many entries repeat it.</summary>
    private void Add(ContentReference reference)
    {
        var uses = ListFor(_usesByRecord, reference.From);
        if (uses.Contains(reference))
        {
            return;
        }

        uses.Add(reference);
        ListFor(_usedByByRecord, reference.To).Add(reference);
    }

    private static List<ContentReference> ListFor(Dictionary<(ContentRecordKind, Guid), List<ContentReference>> referencesByRecord, ContentRecord record)
    {
        var key = (record.Kind, record.Id);
        if (!referencesByRecord.TryGetValue(key, out var references))
        {
            references = [];
            referencesByRecord[key] = references;
        }

        return references;
    }
}
