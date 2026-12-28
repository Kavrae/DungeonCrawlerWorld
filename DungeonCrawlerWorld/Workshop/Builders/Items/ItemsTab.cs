using Builders.Browsing;
using Builders.Editing;
using Game.Modules.Actions;
using Game.Modules.Inventory;
using Game.Tags;
using Presentation.UI;
using Presentation.UI.Details;
using Presentation.UI.Inventory;
using System.Text.Json.Nodes;
using UIEngine.UI;
using UIEngine.UI.Filtering;
using Workshop.Editing;

namespace Builders.Items;

/// <summary>The Items tab: every item the Workshop holds, grouped by how it's used, edited in the inspector and shown in Item Details as it reads now (ContentEditingTab).</summary>
/// <remarks>Item Details shows a definition with no stack behind it (ItemDetailsWindow.NoStackInstanceId) and no player (NoWorkshopPlayer), so it has no blocker and no Compare, and every value is the definition's own.</remarks>
public sealed class ItemsTab(ContentEditingTable<ItemDefinition> table, ContentEditing editing, IContentInspectorSource inspectorSource, ElementPoolService elementPool)
    : ContentEditingTab<ItemDefinition, ItemDetailsWindow>(table, editing, inspectorSource, elementPool)
{
    public const string TabTitle = "Items";

    private const string ItemNameKey = ActivatableContent.NameKey;
    private const string GlyphKey = ActivatableContent.GlyphKey;

    public override string Title => TabTitle;

    protected override string SearchGhostText => "Search items";

    protected override string PreviewTitle => "Item Details";

    protected override string SingularName => NewRecords.SingularName;

    protected override string NameKey => NewRecords.NameKey;

    /// <summary>A new item: a name and the placeholder glyph.</summary>
    public static ContentNewRecords NewRecords { get; } = new("item", ItemNameKey, static name => new JsonObject { [ItemNameKey] = name, [GlyphKey] = ActivatablePlaceholder.Glyph });

    protected override IReadOnlyList<RecordBrowserSection<ItemDefinition>> SectionsOf(IEnumerable<ItemDefinition> definitions, string search) =>
        ItemBrowserSections.Build(definitions, search, Workspace.Session.Catalogs.GameplayTags);

    /// <summary>Type: the browser's own headings (ItemBrowserSections.HeadingOf), any of them; then Tags, all of them.</summary>
    protected override IReadOnlyList<ListFilterGroup<ContentRecordDocument<ItemDefinition>>> TableFilterGroups =>
    [
        RecordFilterGroups.OneOf<ContentRecordDocument<ItemDefinition>>("type", "Type", ItemBrowserSections.HeadingsInOrder, static document => ItemBrowserSections.HeadingOf(document.LastGood)),
        RecordFilterGroups.Tags<ContentRecordDocument<ItemDefinition>>(Workspace.Types, GameTagDomains.Activation, static document => document.LastGood.Tags),
    ];

    protected override RecordRowAppearance LookOf(ItemDefinition item) => new(item.Name, item.SpriteId, item.Glyph, item.GlyphColor);

    protected override void ShowDefinition(ItemDetailsWindow preview, ItemDefinition item, float contentWidth) =>
        preview.Configure(NoWorkshopPlayer.NoPlayerEntityId, ItemDetailsWindow.NoStackInstanceId, item, contentWidth);

    /// <summary>Item Details' content for item, with no stack and no player, for a column of Compare Previews.</summary>
    protected override IDetailsContent DetailsContentOf(ItemDefinition item)
    {
        var session = Workspace.Session;
        var content = new ItemDetailsContent(ElementServices, EffectTextNames.Of(session.Catalogs), session.Views.ActionStateView, session.Views.ActivationPreviews, NoWorkshopPlayer.Instance);
        content.Configure(NoWorkshopPlayer.NoPlayerEntityId, ItemDetailsWindow.NoStackInstanceId, item, shopPricing: null);
        return content;
    }

    /// <summary>A record standing in for one that doesn't decode: its own name and glyph when it has them as text.</summary>
    public static string PlaceholderJsonOf(EditableContentRecord record) => ActivatablePlaceholder.JsonOf(record, "Item", withActivator: false);
}
