using Game.Blueprints;
using Game.Modules.Actions;
using Game.Modules.Inventory;
using Game.Modules.Lootboxes;
using Game.Terrain;

namespace Game.Views;

/// <summary>A sprite some content declares, by Guid, and the first thing found declaring it, for a message that says where to look.</summary>
public readonly record struct DeclaredSpriteId(Guid SpriteId, string DeclaredBy);

/// <summary>Every sprite the session's content declares: blueprints, terrain, actions, items and loot box types.</summary>
/// <remarks>
/// Game only names sprites; whether the manifest loaded each one is Presentation's to check (and a missing one draws its glyph).
/// Read from the catalogs when asked, so content registered after the build is included, and actions and items from their
/// summaries (every one the content holds, loaded or not), in Guid order. A blueprint's AppearanceFacet.NoSprite is a deliberate
/// "glyph only", not a sprite, and is left out.
/// </remarks>
public sealed class ContentSpriteIds(BlueprintRegistry blueprints, TerrainRegistry terrain, ActionCatalog actions, ItemCatalog items, LootboxCatalog lootboxes)
{
    /// <summary>Each declared sprite once, with the first thing found declaring it.</summary>
    public IReadOnlyList<DeclaredSpriteId> Collect()
    {
        var declared = new List<DeclaredSpriteId>();
        var seen = new HashSet<Guid>();

        void Add(Guid? spriteId, string declaredBy)
        {
            if (spriteId is { } id && id != AppearanceFacet.NoSprite && seen.Add(id))
            {
                declared.Add(new DeclaredSpriteId(id, declaredBy));
            }
        }

        for (ushort id = 1; id <= blueprints.Count; id++)
        {
            if (blueprints.TryGet(id, out var definition))
            {
                Add(definition.Appearance?.SpriteId, $"blueprint {definition.Name}");
                Add(definition.Appearance?.OpenedSpriteId, $"blueprint {definition.Name}, opened");
            }
        }

        for (ushort id = 1; id <= terrain.Count; id++)
        {
            if (terrain.TryGet(id, out var definition))
            {
                Add(definition.SpriteId, $"terrain '{definition.Name}' ({definition.Id})");
            }
        }

        foreach (var action in actions.Summaries)
        {
            Add(action.SpriteId, $"action {action.Name}");
        }

        foreach (var item in items.Summaries)
        {
            Add(item.SpriteId, $"item {item.Name}");
            Add(item.MapSpriteId, $"item {item.Name}, on the ground");
        }

        foreach (var lootboxType in lootboxes.Definitions)
        {
            Add(lootboxType.ShownSpriteId, $"loot box type {lootboxType.Name}");
        }

        return declared;
    }
}
