using Engine.Content;
using Game.Content;
using Game.Effects;
using Game.Modules.Health.Components;
using Game.Tags;

namespace Game.Terrain;

/// <summary>The codec for TerrainDefinition, the Terrain table's records: TerrainModule's.</summary>
/// <remarks>Its aura grants are AuraSourceGrant entries, decoded through AurasModule's codec, which is why TerrainModule requires it.</remarks>
public static class TerrainContentCodecs
{
    public const string NameKey = "n";
    public const string SpriteNameKey = "sp";
    public const string GlyphKey = "g";
    public const string GlyphColorKey = "gc";
    public const string BlocksMovementKey = "bm";
    public const string EffectsKey = "fx";

    internal static void Register(ContentTypeDeclarations contentTypes) => contentTypes.RegisterValue(new TerrainDefinitionCodec());

    private sealed class TerrainDefinitionCodec : ContentCodec<TerrainDefinition>
    {
        public override ContentSchema Schema { get; } = new(nameof(TerrainDefinition),
        [
            ContentField.Guid(ContentTable.IdKey, "Id", isRequired: true),
            ContentField.Text(NameKey, "Name", isRequired: true),
            ContentField.Text("d", "Description") with { IsMultiline = true },
            ContentGlyphs.Field(GlyphKey, "Glyph"),
            ContentColors.Field(GlyphColorKey, "Glyph colour"),
            ContentField.OptionalText(SpriteNameKey, "Sprite"),
            ContentField.OptionalText("lg", "Link group"),
            ContentField.Boolean(BlocksMovementKey, "Blocks movement"),
            ContentField.ListOf<Effect>(EffectsKey, "Effects (contacts, and auras every cell radiates)", ContentFieldKind.Object),
            ContentField.TagSet("t", "Contact tags", GameTagDomains.Activation),
            ContentField.OptionalInteger("re", "Contact repeats every N frames (none: on stepping on only)", 1, ushort.MaxValue),
            ContentField.OptionalEnum<BodyPartType>("bp", "Ground contact body part (none: the bottommost)"),
        ]);

        public override void WriteProperties(ContentWriter writer, TerrainDefinition value)
        {
            writer.Guid(ContentTable.IdKey, value.Id);
            writer.String(NameKey, value.Name);
            writer.String("d", value.Description);
            writer.String(GlyphKey, value.Glyph);
            writer.Color(GlyphColorKey, value.GlyphColor);
            writer.OptionalString(SpriteNameKey, value.SpriteName);
            writer.OptionalString("lg", value.LinkGroup);
            writer.Boolean(BlocksMovementKey, value.BlocksMovement);
            writer.List(EffectsKey, value.Effects);
            writer.Tags("t", value.ContactTags);
            writer.OptionalInteger("re", value.ContactRepeatEveryFrames);
            writer.OptionalEnum("bp", value.GroundContactBodyPart);
        }

        public override TerrainDefinition Read(ContentObject element) => new(
            element.Guid(ContentTable.IdKey),
            element.String(NameKey),
            element.String("d"),
            element.String(GlyphKey),
            element.Color(GlyphColorKey))
        {
            SpriteName = element.OptionalString(SpriteNameKey),
            LinkGroup = element.OptionalString("lg"),
            BlocksMovement = element.Boolean(BlocksMovementKey),
            Effects = element.List<Effect>(EffectsKey),
            ContactTags = element.Tags("t"),
            ContactRepeatEveryFrames = ContentNumbers.UInt16(element.OptionalInteger("re"), "re"),
            GroundContactBodyPart = element.OptionalEnum<BodyPartType>("bp"),
        };
    }
}
