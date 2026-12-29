using Game.Modules.Actions;
using Game.Modules.Inventory;

namespace Game.Content;

/// <summary>The summary of a registered action or item, as the content's index gives one of a record it hasn't decoded.</summary>
internal static class DefinitionSummaries
{
    public static DefinitionSummary Of(ActionDefinition action) =>
        new(action.Id, action.Name, action.SpriteId, MapSpriteId: null, action.DeclaredTags, CanTrade: true, HasContents: false, IsCore: action.Core);

    public static DefinitionSummary Of(ItemDefinition item) =>
        new(item.Id, item.Name, item.SpriteId, item.MapSpriteId, item.DeclaredTags, item.CanTrade, item.Contents is not null, IsCore: false);
}
