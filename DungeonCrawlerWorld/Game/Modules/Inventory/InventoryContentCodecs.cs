using Engine.Content;
using Game.Content;
using Game.Effects;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;

namespace Game.Modules.Inventory;

/// <summary>The fields only an ItemDefinition has that are named outside its codec.</summary>
public static class ItemContent
{
    /// <summary>What an item is drawn as on the ground (ItemDefinition.MapSpriteId).</summary>
    public const string MapSpriteKey = "msp";
}

/// <summary>Codecs for ItemDefinition and SetItemContents; registered by InventoryModule.</summary>
internal static class InventoryContentCodecs
{
    public const string ItemsTable = "Items";

    public static void Register(ContentTypeDeclarations contentTypes)
    {
        contentTypes.RegisterValue(new ItemDefinitionCodec());
        contentTypes.RegisterValue(new ItemContentsEntryCodec());
        contentTypes.RegisterPolymorphic<IItemContents, SetItemContents>("Set", new SetItemContentsCodec());
    }

    private sealed class ItemDefinitionCodec : ContentCodec<ItemDefinition>
    {
        public override ContentSchema Schema { get; } = new(nameof(ItemDefinition),
        [
            .. ActivatableContent.LeadingFields,
            ContentField.Reference(ItemContent.MapSpriteKey, "Map sprite (on the ground; none: the sprite)", GameContent.SpritesTable),
            ContentField.Polymorphic<IActionActivator>(ActivatableContent.ActivatorKey, "Activator"),
            ContentField.Integer("gv", "Gold value", 0),
            ContentField.OptionalInteger("ms", "Maximum shop stock (none: the default)", 0),
            ContentField.Polymorphic<IItemContents>("ct", "Contents"),
            ContentField.Boolean("tr", "Can trade", defaultValue: true),
            .. ActivatableContent.TrailingFields,
        ]);

        public override void WriteProperties(ContentWriter writer, ItemDefinition value)
        {
            ActivatableContent.WriteLeading(writer, value, writesEffects: value.Activator is not ISpellHoldingActivator);
            writer.OptionalGuid(ItemContent.MapSpriteKey, value.MapSpriteId);
            writer.Polymorphic(ActivatableContent.ActivatorKey, value.Activator);
            writer.Integer("gv", value.GoldValue);
            writer.OptionalInteger("ms", value.MaximumShopStock);
            writer.Polymorphic("ct", value.Contents);
            writer.Boolean("tr", value.CanTrade, defaultValue: true);
            ActivatableContent.WriteTrailing(writer, value);
        }

        /// <exception cref="ContentFormatException">A scroll or wand holding effects of its own: its effects are its spell's.</exception>
        public override ItemDefinition Read(ContentObject element)
        {
            var activator = element.Polymorphic<IActionActivator>(ActivatableContent.ActivatorKey);
            var effects = element.List<Effect>(ActivatableContent.EffectsKey);
            if (effects.Count > 0 && HeldSpellContentValidation.OwnEffectsProblem(activator?.GetType()) is { } problem)
            {
                throw element.Problem(problem.FieldKey, problem.Message);
            }

            return new ItemDefinition(
                element.Guid(ContentTable.IdKey),
                element.String(ActivatableContent.NameKey),
                element.OptionalGuid(ActivatableContent.SpriteKey),
                element.String(ActivatableContent.GlyphKey),
                element.Color(ActivatableContent.GlyphColorKey),
                element.Tags(ActivatableContent.TagsKey),
                effects,
                element.String("d"),
                element.String("su"),
                activator,
                ContentNumbers.Int32(element.Integer("gv"), "gv"),
                ContentNumbers.Int32(element.OptionalInteger("ms"), "ms"),
                element.Polymorphic<IItemContents>("ct"),
                element.Boolean("tr", defaultValue: true),
                element.Object<ToggleSpec>(ActivatableContent.ToggleKey))
            {
                ActivationEffects = element.List<Effect>(ActivatableContent.ActivationEffectsKey),
                MapSpriteId = element.OptionalGuid(ItemContent.MapSpriteKey),
            };
        }
    }

    /// <summary>The item is a Guid in the Items table; it may be one registered after this record (a box holding a later item), so it is never resolved here.</summary>
    private sealed class ItemContentsEntryCodec : ContentCodec<ItemContentsEntry>
    {
        public override ContentSchema Schema { get; } = new(nameof(ItemContentsEntry),
        [
            ContentField.Reference(ContentTable.IdKey, "Item", ItemsTable, isRequired: true),
            ContentField.Integer("q", "Quantity", 1, ushort.MaxValue, defaultValue: 1),
        ]);

        public override void WriteProperties(ContentWriter writer, ItemContentsEntry value)
        {
            writer.Guid(ContentTable.IdKey, value.ItemDefinitionId);
            writer.Integer("q", value.Quantity, defaultValue: 1);
        }

        public override ItemContentsEntry Read(ContentObject element) =>
            new(element.Guid(ContentTable.IdKey), ContentNumbers.UInt16(element.Integer("q", 1), "q"));
    }

    private sealed class SetItemContentsCodec : ContentCodec<SetItemContents>
    {
        public override ContentSchema Schema { get; } = new(nameof(SetItemContents), [ContentField.ListOf<ItemContentsEntry>("e", "Entries", ContentFieldKind.Object)]);

        public override void WriteProperties(ContentWriter writer, SetItemContents value) => writer.List("e", value.Entries);

        public override SetItemContents Read(ContentObject element) => new(element.List<ItemContentsEntry>("e"));
    }
}
