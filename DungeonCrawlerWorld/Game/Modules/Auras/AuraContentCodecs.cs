using Engine.Content;
using Engine.Tiles;
using Game.Content;
using Game.Effects;
using Game.Tags;
using Game.World;

namespace Game.Modules.Auras;

/// <summary>Codecs for AuraDefinition (its own table) and AuraSourceGrant, which names its aura by Guid.</summary>
/// <remarks>
/// Both are AurasModule's, the module that radiates and applies auras: a build without it can't radiate one, so it
/// reads no Auras table and registers no aura (GameBuildPass reads the table only when this codec is declared).
/// </remarks>
public static class AuraContentCodecs
{
    public const string AurasTable = "Auras";

    public const string EffectsKey = "fx";

    /// <summary>The key of whether an aura emits light, which decides whether LightExtensionKey means anything.</summary>
    public const string EmitsLightKey = "li";

    /// <summary>An AuraSourceGrant's duration, which a terrain's own grants never have.</summary>
    public const string SourceGrantDurationKey = "d";

    public const string LightExtensionKey = "lx";

    public static void RegisterDefinitions(ContentTypeDeclarations contentTypes) => contentTypes.RegisterValue(new AuraDefinitionCodec());

    public static void RegisterEntries(ContentTypeDeclarations contentTypes) =>
        contentTypes.RegisterPolymorphic<IEffectEntry, AuraSourceGrant>(nameof(AuraSourceGrant), new AuraSourceGrantCodec());

    private sealed class AuraDefinitionCodec : ContentCodec<AuraDefinition>
    {
        public override ContentSchema Schema { get; } = new(nameof(AuraDefinition),
        [
            ContentField.Guid(ContentTable.IdKey, "Id", isRequired: true),
            ContentField.Text("n", "Name (unique display name)", isRequired: true),
            ContentField.Markup("d", "Description") with { IsMultiline = true },
            ContentColors.Field("gc", "Glow colour"),
            ContentField.ListOf<Effect>(EffectsKey, "Effects each tick", ContentFieldKind.Object),
            ContentField.TagSet("t", "Tags", GameTagDomains.Activation),
            ContentField.Enum("mg", "Magnitude", AuraMagnitude.Scaling),
            ContentField.Enum("fo", "Falloff", AuraFalloff.Linear),
            ContentField.Number("go", "Glow opacity multiplier", 0, 1, 0.5f),
            ContentField.Boolean(EmitsLightKey, "Emits light"),
            ContentField.Integer(LightExtensionKey, "Light extension (tiles its light fades out over past its size)", 0, AuraDefinition.MaximumLightExtension, AuraDefinition.DefaultLightExtension),
            ContentField.Number("pc", "Path cost (1 neutral; above, paths go around; below, out of their way to cross)", PathCosts.Minimum, PathCosts.Maximum, PathCosts.Neutral),
        ]);

        public override void WriteProperties(ContentWriter writer, AuraDefinition value)
        {
            writer.Guid(ContentTable.IdKey, value.Id);
            writer.String("n", value.Name);
            writer.String("d", value.Description);
            writer.Color("gc", value.GlowColor);
            writer.List(EffectsKey, value.Effects);
            writer.Tags("t", value.Tags);
            writer.Enum("mg", value.Magnitude, AuraMagnitude.Scaling);
            writer.Enum("fo", value.Falloff, AuraFalloff.Linear);
            writer.Number("go", value.GlowOpacityMultiplier, 0.5f);
            writer.Boolean(EmitsLightKey, value.EmitsLight);
            writer.Integer(LightExtensionKey, value.LightExtension, AuraDefinition.DefaultLightExtension);
            writer.Number("pc", value.PathCost, PathCosts.Neutral);
        }

        public override AuraDefinition Read(ContentObject element) => new(
            element.Guid(ContentTable.IdKey),
            element.String("n"),
            element.Color("gc"),
            element.List<Effect>(EffectsKey),
            element.Tags("t"),
            element.Enum("mg", AuraMagnitude.Scaling),
            element.Enum("fo", AuraFalloff.Linear),
            element.Number("go", 0.5f),
            element.String("d"),
            element.Boolean(EmitsLightKey))
        {
            PathCost = element.Number("pc", PathCosts.Neutral),
            LightExtension = ContentNumbers.Byte(element.Integer(LightExtensionKey, AuraDefinition.DefaultLightExtension), LightExtensionKey),
        };
    }

    /// <summary>The aura is its Guid in the Auras table, resolved when the record is read -- the table is loaded before anything that grants one.</summary>
    private sealed class AuraSourceGrantCodec : ContentCodec<AuraSourceGrant>
    {
        public override ContentSchema Schema { get; } = new(nameof(AuraSourceGrant),
        [
            ContentField.Reference("au", "Aura", AurasTable, isRequired: true),
            ContentField.Integer("p", "Power", 0, ushort.MaxValue),
            ContentField.Integer("s", "Size", 0, byte.MaxValue),
            ContentField.OptionalInteger(SourceGrantDurationKey, "Duration in frames (none: until revoked)", 0, ushort.MaxValue),
        ]);

        public override void WriteProperties(ContentWriter writer, AuraSourceGrant value)
        {
            writer.Guid("au", value.Aura.Id);
            writer.Integer("p", value.Power);
            writer.Integer("s", value.Size);
            writer.OptionalInteger(SourceGrantDurationKey, value.DurationFrames);
        }

        public override AuraSourceGrant Read(ContentObject element) => new(
            element.Reference<AuraDefinition>("au"),
            ContentNumbers.UInt16(element.Integer("p"), "p"),
            ContentNumbers.Byte(element.Integer("s"), "s"),
            ContentNumbers.UInt16(element.OptionalInteger(SourceGrantDurationKey), SourceGrantDurationKey));
    }
}
