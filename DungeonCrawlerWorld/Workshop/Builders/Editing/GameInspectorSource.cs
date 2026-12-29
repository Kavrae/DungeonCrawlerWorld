using System.Text.Json;
using System.Text.Json.Nodes;
using Engine.Content;
using Engine.Text;
using Game.Content;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Auras;
using Game.Modules.Inventory;
using Microsoft.Xna.Framework;
using UIEngine.Rendering;
using UIEngine.UI;
using Workshop.Editing;

namespace Builders.Editing;

/// <summary>
/// What the game adds to the Workshop's generated inspectors: records to pick by name -- sprites among them, from the loaded manifest --, the tags an activator implies under the declared ones, and an icon drawn among the rows over a definition's
/// appearance (sprite, glyph and colour).
/// </summary>
public sealed class GameInspectorSource(ContentWorkspace workspace, ElementPoolService elementPool) : IContentInspectorSource
{
    private const string SpriteKey = ActivatableContent.SpriteKey;
    private const string GlyphKey = ActivatableContent.GlyphKey;
    private const string GlyphColorKey = ActivatableContent.GlyphColorKey;
    private const string TagsKey = ActivatableContent.TagsKey;
    private const string ActivatorKey = ActivatableContent.ActivatorKey;
    private const string ActivationEffectsKey = ActivatableContent.ActivationEffectsKey;
    private const string HeldSpellKey = ActivatableContent.HeldSpellKey;
    private const string PotionMemberName = "Potion";
    private const float IconSize = 32f;
    private const float IconGap = 8f;

    private static readonly HashSet<string> ActivatableTypeNames = new(StringComparer.Ordinal) { nameof(ActionDefinition), nameof(Game.Modules.Inventory.ItemDefinition) };

    private static readonly HashSet<string> SpellHoldingTypeNames = new(StringComparer.Ordinal) { nameof(ScrollActivator), nameof(WandActivator) };

    private static readonly HashSet<string> AppearanceTypeNames = new(StringComparer.Ordinal) { nameof(ActionDefinition), nameof(Game.Modules.Inventory.ItemDefinition), nameof(Game.Terrain.TerrainDefinition) };

    /// <summary>"New..." on a reference to a held table that makes new records, refused while it is at its limit; a scroll's or wand's spell starts as a spell.</summary>
    public ContentInspectorNewOffer? NewRecordOffer(ContentSchema schema, ContentField field) =>
        field.ReferencedTable is { } tableName && workspace.TableNamed(tableName) is { NewRecords: { } newRecords } table
            ? new ContentInspectorNewOffer(
                newRecords.MadeOnItsTab
                    ? $"Opens the {table.TabTitle} tab to make a new {newRecords.SingularName} there, as its New does; the first made is named here."
                    : $"Make a new {newRecords.SingularName} and name it here, in one step. It is listed on the {table.TabTitle} tab.",
                workspace.NewReferencedRefusal(tableName) is { } refusal ? $"Can't make a new {newRecords.SingularName}: {refusal}" : null,
                IsHeldSpell(schema, field) ? Builders.Actions.ActionsTab.NewSpellFields : null)
            : null;

    public int NewRecordOffersVersion => workspace.TablesVersion;

    /// <summary>"Select..." on a reference to the Sprites table, a sprite being chosen by looking at it, and on a scroll's or wand's spell, chosen by reading what it does; each on its own tab.</summary>
    public FormattedText? SelectRecordOffer(ContentSchema schema, ContentField field)
    {
        if (field.ReferencedTable is not { } tableName || workspace.TableNamed(tableName) is not { } table)
        {
            return null;
        }

        if (tableName == GameContent.SpritesTable)
        {
            return SelectOffer(table, "sprite", "a sprite with edits");
        }

        return IsHeldSpell(schema, field) ? SelectOffer(table, "spell", "a spell that isn't a toggle") : (FormattedText?)null;
    }

    private static FormattedText SelectOffer(IContentEditingTable table, string chosen, string selectable) =>
        FormattedText.Parse($"Opens the {FormattedText.EscapeMarkup(table.TabTitle)} tab to choose a {chosen}.\n\n[b]Select[/b] {selectable}\n[b]Cancel[/b] to return unselected");

    private static bool IsHeldSpell(ContentSchema schema, ContentField field) =>
        SpellHoldingTypeNames.Contains(schema.TypeName) && field.Key == HeldSpellKey;

    /// <summary>A held table's published, enabled records but recordId; for a table not held, every record but it.</summary>
    public IReadOnlyList<ContentReferenceChoice> ReplacementChoices(string tableName, Guid recordId) =>
        workspace.TableNamed(tableName) is { } table
            ? table.ReplacementChoices(recordId)
            : [.. ReferenceChoices(tableName).Where(choice => choice.Id != recordId)];

    public IReadOnlyList<ContentReferenceChoice> ReferenceChoices(string tableName)
    {
        if (workspace.TableNamed(tableName) is { } table)
        {
            return table.ReferenceChoices;
        }

        return SessionContentTables.Named(tableName) is { } sessionTable
            ? [.. sessionTable.Records(workspace.Session).OrderBy(choice => choice.Label, StringComparer.OrdinalIgnoreCase)]
            : [];
    }

    public bool Offers(ContentInspectorPlace place, string choice) => GameChoiceRules.Offers(place, choice, workspace.Types);

    /// <summary>A scroll's or wand's spell must be one it can cast, as the actions are edited now; one that doesn't resolve, or doesn't decode, is refused nothing.</summary>
    public string? ReferenceRefusal(ContentInspectorPlace place, Guid id) =>
        IsHeldSpell(place.Schema, place.Field) && !IsUndecodedAction(id) && workspace.TryResolve<ActionDefinition>(id, out var spell)
            ? ActivatableContentRules.HeldSpellRefusal(spell, isWand: place.Schema.TypeName == nameof(WandActivator))
            : null;

    private bool IsUndecodedAction(Guid id) =>
        workspace.TableNamed(GameContent.ActionsTable) is { } actions && actions.FailsToDecode(ContentReplacements.Follow(actions, id));

    public IReadOnlyList<string>? TextChoices(ContentSchema schema, ContentField field) => null;

    /// <summary>
    /// Under an action's or item's Tags, the tags its activator implies; under its Activation effects, what they cost as
    /// declared ("Costs 2 mana"); under a scroll's or wand's Spell, what using it casts ("Casts Heal as it is: Self, Immediate,
    /// without its 2 mana"). Each read from the record as it last decoded.
    /// </summary>
    public string? NoteFor(ContentSchema schema, ContentField field, EditableContentRecord record)
    {
        if (workspace.TableNamed(record.TableName)?.DefinitionOf(record.Id) is not ActivatableDefinition definition)
        {
            return null;
        }

        if (ActivatableTypeNames.Contains(schema.TypeName))
        {
            return field.Key switch
            {
                TagsKey => ImpliedTagsOf(definition) is { Count: > 0 } implied ? $"Implied by the activator and damage: {string.Join(", ", implied)}" : null,
                ActivationEffectsKey => CostText(ActivationCosts.Declared(definition)) is { } cost ? $"Costs {cost}" : null,
                _ => null,
            };
        }

        return IsHeldSpell(schema, field) && definition.ActivatorOrNone is ISpellHoldingActivator holder
            ? CastsText(holder)
            : null;
    }

    /// <summary>"Casts Heal as it is: Self, Immediate, without its 2 mana" -- the spell's shape and timing, and the cost a scroll waives; a wand's says what is its own instead of the spell's timing.</summary>
    private static string CastsText(ISpellHoldingActivator holder)
    {
        var spell = holder.Spell;
        var waived = CostText(ActivationCosts.Declared(spell)) is { } cost ? $", without its {cost}" : string.Empty;
        return holder is WandActivator
            ? $"Casts {spell.Name}: {spell.Activator.Targeting.Shape}{waived}. The timing is the wand's own, and Intelligence doesn't scale it"
            : $"Casts {spell.Name} as it is: {spell.Activator.Targeting.Shape}, {spell.Activator.Timing.Category}{waived}";
    }

    /// <summary>"2 mana", "1 health", "2 mana and 1 health" -- amounts as declared, never rounded; null for nothing.</summary>
    private static string? CostText(ActivationCostTotals totals)
    {
        if (totals.IsFree)
        {
            return null;
        }

        var parts = new List<string>(2);
        if (totals.Mana > 0)
        {
            parts.Add($"{totals.Mana:0.##} mana");
        }

        if (totals.Health > 0)
        {
            parts.Add($"{totals.Health:0.##} health");
        }

        return string.Join(" and ", parts);
    }

    private static IReadOnlyList<string> ImpliedTagsOf(ActivatableDefinition definition)
    {
        var names = new List<string>();
        foreach (var tag in definition.Tags)
        {
            if (!definition.DeclaredTags.HasExact(tag))
            {
                names.Add(tag.Name);
            }
        }

        names.Sort(StringComparer.Ordinal);
        return names;
    }

    /// <summary>Each field above those it limits: an action's or item's tags, then its activator (and an item's map sprite below its sprite); a targeting's path, shape, then anchor; an entry's body part target mode, then its body part.</summary>
    public IReadOnlyList<ContentField> FieldsInDisplayOrder(ContentSchema schema) => schema.TypeName switch
    {
        nameof(TargetingSpec) => WithFirst(schema.Fields, TargetingKeys.Path, TargetingKeys.Shape, TargetingKeys.Anchor),
        nameof(DirectDamage) or nameof(DirectHeal) => WithAfter(schema.Fields, BodyPartTargetingContent.Key, BodyPartTargetingContent.ModeKey),
        nameof(ItemDefinition) => WithAfter(WithAfter(schema.Fields, ActivatorKey, TagsKey), ItemContent.MapSpriteKey, SpriteKey),
        _ when ActivatableTypeNames.Contains(schema.TypeName) => WithAfter(schema.Fields, ActivatorKey, TagsKey),
        _ => schema.Fields,
    };

    private static IReadOnlyList<ContentField> WithFirst(IReadOnlyList<ContentField> fields, params string[] keys) =>
        [.. keys.Select(key => fields.Single(field => field.Key == key)), .. fields.Where(field => !keys.Contains(field.Key))];

    /// <summary>fields with key's right after leaderKey's.</summary>
    private static IReadOnlyList<ContentField> WithAfter(IReadOnlyList<ContentField> fields, string key, string leaderKey)
    {
        var moved = fields.Single(field => field.Key == key);
        return [.. fields.Where(field => field.Key != key).SelectMany(field => field.Key == leaderKey ? new[] { field, moved } : [field])];
    }

    /// <summary>An aura's light extension only while it emits light.</summary>
    public bool IsFieldShown(ContentSchema schema, ContentField field, JsonElement json) =>
        schema.TypeName != nameof(AuraDefinition) || field.Key != AuraContentCodecs.LightExtensionKey ||
        (json.TryGetProperty(AuraContentCodecs.EmitsLightKey, out var emitsLight) && emitsLight.ValueKind == JsonValueKind.True);

    public IReadOnlySet<string> UnreadKeys(EditableContentRecord record, ContentPath objectPath, ContentSchema schema, JsonElement json) =>
        GameChoiceRules.UnreadKeysOf(record, objectPath, schema, json, workspace.Types, workspace.Checks);

    /// <summary>An element of a list of effects is a group ("Group 0"): entries applied together, which later content gives conditions of their own (on a critical hit, on a hit landing).</summary>
    public string ElementTitle(ContentField field, int index, string? typeName) =>
        field.ValueType == typeof(Game.Effects.Effect) ? $"Group {index}"
        : typeName is null ? $"[{index}]" : $"[{index}] {typeName}";

    /// <summary>Changing an action's or item's activator asks first: it changes how the thing is used, and the settings the new activator has no field for go.</summary>
    public string? TypeChangeConfirmation(ContentSchema schema, ContentField field) =>
        field.Key == ActivatorKey && ActivatableTypeNames.Contains(schema.TypeName)
            ? "Changing the activator changes how this is used. Settings the new activator has no field for are dropped (targeting and timing are kept where it has them; a potion starts thrown). Undo puts them back. Change it?"
            : null;

    /// <summary>A Potion activator, newly chosen, starts thrown (ActivatablePlaceholder.ThrownPotionStart), as every potion must be.</summary>
    public JsonObject? MemberStart(ContentSchema schema, ContentField field, string memberName) =>
        field.Key == ActivatorKey && ActivatableTypeNames.Contains(schema.TypeName) && memberName == PotionMemberName
            ? ActivatablePlaceholder.ThrownPotionStart()
            : null;

    public ContentInspectorDecoration? DecorationFor(ContentSchema schema) =>
        AppearanceTypeNames.Contains(schema.TypeName)
            ? new ContentInspectorDecoration("Appearance", SpriteKey, IconSize, FillAppearancePreview)
            : null;

    /// <summary>The icon the record's sprite, glyph and glyph colour draw, and beside it an item's map sprite, when it has one.</summary>
    private void FillAppearancePreview(Window host, JsonElement json, float width)
    {
        var glyph = json.TryGetProperty(GlyphKey, out var glyphJson) && glyphJson.ValueKind == JsonValueKind.String ? glyphJson.GetString()! : string.Empty;
        var color = json.TryGetProperty(GlyphColorKey, out var colorJson) && colorJson.TryGetUInt32(out var packed) ? ContentColors.Unpack(packed) : Color.White;
        AddPreviewIcon(host, SpriteOf(json, SpriteKey), glyph, color, 0f);
        if (SpriteOf(json, ItemContent.MapSpriteKey) is { } mapSpriteId)
        {
            AddPreviewIcon(host, mapSpriteId, glyph, color, IconSize + IconGap);
        }
    }

    private static Guid? SpriteOf(JsonElement json, string key) =>
        json.TryGetProperty(key, out var sprite) && sprite.ValueKind == JsonValueKind.String && ContentGuid.TryParse(sprite.GetString()!, out var spriteId) ? spriteId : null;

    private void AddPreviewIcon(Window host, Guid? spriteId, string glyph, Color color, float left)
    {
        var iconSize = new Vector2(IconSize, IconSize);
        var icon = elementPool.CreateElement<IconElement>(host, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(left, 0f), Size = iconSize, DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
        });
        icon.Configure(spriteId, glyph, color, iconSize);
        host.AddChild(icon);
    }
}
