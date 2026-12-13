using Engine.Content;
using Game.Modules.StatusEffects;
using Game.Tags;

namespace Game.Modules.Immunity;

/// <summary>The codec for ImmunityDefinition, its own table, registered by CoreModule: every build reads the Immunities table, since blueprints and effect entries name their immunities in it.</summary>
internal static class ImmunityContentCodecs
{
    public static void Register(ContentTypeDeclarations contentTypes) => contentTypes.RegisterValue(new ImmunityDefinitionCodec());

    /// <remarks>Status effects are written by name, one string each.</remarks>
    private sealed class ImmunityDefinitionCodec : ContentCodec<ImmunityDefinition>
    {
        public override ContentSchema Schema { get; } = new(nameof(ImmunityDefinition),
        [
            ContentField.Guid(ContentTable.IdKey, "Id", isRequired: true),
            ContentField.Text("n", "Name (unique display name)", isRequired: true),
            ContentField.Markup("d", "Description") with { IsMultiline = true },
            ContentField.TagSet("dt", "Damage types", GameTagDomains.DamageType),
            ContentField.ListOf<string>("se", "Status effects", ContentFieldKind.Text),
        ]);

        public override void WriteProperties(ContentWriter writer, ImmunityDefinition value)
        {
            writer.Guid(ContentTable.IdKey, value.Id);
            writer.String("n", value.Name);
            writer.String("d", value.Description);
            writer.Tags("dt", value.DamageTypes);
            writer.StringList("se", [.. value.StatusEffects.Select(effectType => effectType.ToString())]);
        }

        public override ImmunityDefinition Read(ContentObject element)
        {
            var damageTypes = element.Tags("dt");
            var statusEffects = new List<StatusEffectType>();
            foreach (var name in element.StringList("se"))
            {
                if (!Enum.GetNames<StatusEffectType>().Contains(name))
                {
                    throw element.Problem("se", $"'{name}' is not a status effect: {string.Join(", ", Enum.GetNames<StatusEffectType>())}.");
                }

                var effectType = Enum.Parse<StatusEffectType>(name);
                if (statusEffects.Contains(effectType))
                {
                    throw element.Problem("se", $"'{name}' is listed twice.");
                }

                statusEffects.Add(effectType);
            }

            if (damageTypes.Count == 0 && statusEffects.Count == 0)
            {
                throw element.Problem("n", "An immunity stops at least one damage type or status effect.");
            }

            return new ImmunityDefinition(element.Guid(ContentTable.IdKey), element.String("n"), damageTypes, statusEffects, element.String("d"));
        }
    }
}
