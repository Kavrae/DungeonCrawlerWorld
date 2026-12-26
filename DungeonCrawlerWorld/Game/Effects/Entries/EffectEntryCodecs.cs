using Engine.Content;
using Engine.Tags;
using Game.Content;
using Game.Modules.Core.Components;
using Game.Modules.Health;
using Game.Modules.Sight;
using Game.Modules.StatModifiers;
using Game.Modules.StatusEffects;
using Game.Tags;

namespace Game.Effects.Entries;

/// <summary>Codecs for the general effect entries in Game.Effects.Entries, each registered under its type's name; registered by Core.</summary>
internal static class EffectEntryCodecs
{
    public static void Register(ContentTypeDeclarations contentTypes)
    {
        contentTypes.RegisterValue(new DamagePortionCodec());
        contentTypes.RegisterPolymorphic<IEffectEntry, DirectDamage>(nameof(DirectDamage), new DirectDamageCodec());
        contentTypes.RegisterPolymorphic<IEffectEntry, DirectHeal>(nameof(DirectHeal), new DirectHealCodec());
        contentTypes.RegisterPolymorphic<IEffectEntry, DirectManaRestore>(nameof(DirectManaRestore), new DirectManaRestoreCodec());
        contentTypes.RegisterPolymorphic<IEffectEntry, HealthDrain>(nameof(HealthDrain), new HealthDrainCodec());
        contentTypes.RegisterPolymorphic<IEffectEntry, ManaDrain>(nameof(ManaDrain), new ManaDrainCodec());
        contentTypes.RegisterPolymorphic<IEffectEntry, StatModifierGrant>(nameof(StatModifierGrant), new StatModifierGrantCodec());
        contentTypes.RegisterPolymorphic<IEffectEntry, StatusEffectGrant>(nameof(StatusEffectGrant), new StatusEffectGrantCodec());
        contentTypes.RegisterPolymorphic<IEffectEntry, ImmunityGrant>(nameof(ImmunityGrant), new ImmunityGrantCodec());
        contentTypes.RegisterPolymorphic<IEffectEntry, ActivationDisableGrant>(nameof(ActivationDisableGrant), new ActivationDisableGrantCodec());
        contentTypes.RegisterPolymorphic<IEffectEntry, StatusEffectRemoval>(nameof(StatusEffectRemoval), new StatusEffectRemovalCodec());
        contentTypes.RegisterPolymorphic<IEffectEntry, ChainedEffect>(nameof(ChainedEffect), new ChainedEffectCodec());
        contentTypes.RegisterPolymorphic<IEffectEntry, TerrainChange>(nameof(TerrainChange), new TerrainChangeCodec());
        contentTypes.RegisterPolymorphic<IEffectEntry, LayerChange>(nameof(LayerChange), new LayerChangeCodec());
        contentTypes.RegisterPolymorphic<IEffectEntry, LayerSenseGrant>(nameof(LayerSenseGrant), new LayerSenseGrantCodec());
        contentTypes.RegisterPolymorphic<IEffectEntry, SizeChange>(nameof(SizeChange), new SizeChangeCodec());
    }

    private sealed class LayerChangeCodec : ContentCodec<LayerChange>
    {
        public override ContentSchema Schema { get; } = new(nameof(LayerChange),
        [
            ContentField.Enum<LayerDirection>("dir", "Direction", isRequired: true),
        ]);

        public override void WriteProperties(ContentWriter writer, LayerChange value) => writer.Enum("dir", value.Direction);

        public override LayerChange Read(ContentObject element) => new(element.Enum<LayerDirection>("dir"));
    }

    private sealed class SizeChangeCodec : ContentCodec<SizeChange>
    {
        public override ContentSchema Schema { get; } = new(nameof(SizeChange),
        [
            ContentField.Enum<SizeChangeDirection>("dir", "Direction", isRequired: true),
            ContentField.Integer("d", "Duration in frames", 1, ushort.MaxValue),
        ]);

        public override void WriteProperties(ContentWriter writer, SizeChange value)
        {
            writer.Enum("dir", value.Direction);
            writer.Integer("d", value.DurationFrames);
        }

        public override SizeChange Read(ContentObject element) =>
            new(element.Enum<SizeChangeDirection>("dir"), ContentNumbers.UInt16(element.Integer("d"), "d"));
    }

    private sealed class LayerSenseGrantCodec : ContentCodec<LayerSenseGrant>
    {
        public override ContentSchema Schema { get; } = new(nameof(LayerSenseGrant),
        [
            ContentField.Enum<LayerSense>("ls", "Sense", isRequired: true),
        ]);

        public override void WriteProperties(ContentWriter writer, LayerSenseGrant value) => writer.Enum("ls", value.Sense);

        public override LayerSenseGrant Read(ContentObject element) => new(element.Enum<LayerSense>("ls"));
    }

    private sealed class DirectDamageCodec : ContentCodec<DirectDamage>
    {
        public override ContentSchema Schema { get; } = new(nameof(DirectDamage),
        [
            ContentField.ListOf<DamagePortion>("p", "Portions", ContentFieldKind.Object),
            BodyPartTargetingContent.Field with { ReadWhen = ContentFieldCondition.On(BodyPartTargetingContent.ModeKey, isRequired: false, BodyPartTargetMode.SingleTarget) },
            ContentField.Enum(BodyPartTargetingContent.ModeKey, "Body part target mode", BodyPartTargetMode.SingleTarget),
        ]);

        public override void WriteProperties(ContentWriter writer, DirectDamage value)
        {
            writer.List("p", value.Portions);
            BodyPartTargetingContent.Write(writer, value.BodyPart, value.BodyPartTargetMode);
            writer.Enum(BodyPartTargetingContent.ModeKey, value.BodyPartTargetMode, BodyPartTargetMode.SingleTarget);
        }

        public override DirectDamage Read(ContentObject element)
        {
            var portions = element.List<DamagePortion>("p");
            if (DamagePortions.ProblemWith(portions) is { } problem)
            {
                throw element.Problem("p", problem);
            }

            return new(portions, BodyPartTargetingContent.Read(element), element.Enum(BodyPartTargetingContent.ModeKey, BodyPartTargetMode.SingleTarget));
        }
    }

    /// <summary>One damage type's share of a hit, as {"ty", "mn", "mx", "pct"}, either end left out for none (DamagePortion); one with no type fails the hit holding it (DamagePortions).</summary>
    private sealed class DamagePortionCodec : ContentCodec<DamagePortion>
    {
        public override ContentSchema Schema { get; } = new(nameof(DamagePortion),
        [
            ContentField.Tag("ty", "Damage type", GameTagDomains.DamageType),
            ContentField.OptionalInteger("mn", "Minimum flat damage (alone: one amount)", short.MinValue, short.MaxValue),
            ContentField.OptionalInteger("mx", "Maximum flat damage (none: the minimum alone)", short.MinValue, short.MaxValue),
            ContentField.Number("pct", "Percentage damage"),
        ]);

        public override void WriteProperties(ContentWriter writer, DamagePortion value)
        {
            writer.Tag("ty", value.Type);
            writer.OptionalInteger("mn", value.Minimum);
            writer.OptionalInteger("mx", value.Maximum);
            writer.Number("pct", value.PercentageDamage);
        }

        public override DamagePortion Read(ContentObject element) =>
            new(element.Tag("ty"), ContentNumbers.Int16(element.OptionalInteger("mn"), "mn"), ContentNumbers.Int16(element.OptionalInteger("mx"), "mx"), element.Number("pct"));
    }

    private sealed class DirectHealCodec : ContentCodec<DirectHeal>
    {
        public override ContentSchema Schema { get; } = new(nameof(DirectHeal),
        [
            ContentField.Number("pct", "Percent of maximum health"),
            ContentField.Number("fl", "Flat amount"),
            BodyPartTargetingContent.Field with { ReadWhen = ContentFieldCondition.On(BodyPartTargetingContent.ModeKey, isRequired: false, BodyPartTargetMode.SingleTarget) },
            ContentField.Enum(BodyPartTargetingContent.ModeKey, "Body part target mode", BodyPartTargetMode.All),
        ]);

        public override void WriteProperties(ContentWriter writer, DirectHeal value)
        {
            writer.Number("pct", value.PercentOfMaxHealth);
            writer.Number("fl", value.FlatAmount);
            BodyPartTargetingContent.Write(writer, value.BodyPart, value.BodyPartTargetMode);
            writer.Enum(BodyPartTargetingContent.ModeKey, value.BodyPartTargetMode, BodyPartTargetMode.All);
        }

        public override DirectHeal Read(ContentObject element) => new(
            element.Number("pct"),
            element.Number("fl"),
            BodyPartTargetingContent.Read(element),
            element.Enum(BodyPartTargetingContent.ModeKey, BodyPartTargetMode.All));
    }

    private sealed class DirectManaRestoreCodec : ContentCodec<DirectManaRestore>
    {
        public override ContentSchema Schema { get; } = new(nameof(DirectManaRestore), [ContentField.Number("f", "Fraction of maximum mana", 0, 1)]);

        public override void WriteProperties(ContentWriter writer, DirectManaRestore value) => writer.Number("f", value.Fraction);

        public override DirectManaRestore Read(ContentObject element) => new(element.Number("f"));
    }

    private sealed class HealthDrainCodec : ContentCodec<HealthDrain>
    {
        public override ContentSchema Schema { get; } = new(nameof(HealthDrain), [ContentField.Integer("a", "Amount", 0, ushort.MaxValue)]);

        public override void WriteProperties(ContentWriter writer, HealthDrain value) => writer.Integer("a", value.Amount);

        public override HealthDrain Read(ContentObject element) => new(ContentNumbers.UInt16(element.Integer("a"), "a"));
    }

    private sealed class ManaDrainCodec : ContentCodec<ManaDrain>
    {
        public override ContentSchema Schema { get; } = new(nameof(ManaDrain), [ContentField.Integer("a", "Amount", 0, ushort.MaxValue)]);

        public override void WriteProperties(ContentWriter writer, ManaDrain value) => writer.Integer("a", value.Amount);

        public override ManaDrain Read(ContentObject element) => new(ContentNumbers.UInt16(element.Integer("a"), "a"));
    }

    private sealed class TerrainChangeCodec : ContentCodec<TerrainChange>
    {
        public override ContentSchema Schema { get; } = new(nameof(TerrainChange), [ContentField.Reference(TerrainChangeContent.TerrainKey, "Terrain", GameContent.TerrainTable, isRequired: true)]);

        public override void WriteProperties(ContentWriter writer, TerrainChange value) => writer.Guid(TerrainChangeContent.TerrainKey, value.TerrainId);

        public override TerrainChange Read(ContentObject element) => new(element.Guid(TerrainChangeContent.TerrainKey));
    }

    private sealed class StatModifierGrantCodec : ContentCodec<StatModifierGrant>
    {
        public override ContentSchema Schema { get; } = new(nameof(StatModifierGrant),
        [
            ContentField.Enum<StatModifierTarget>(StatModifierGrantContent.TargetKey, "Target", isRequired: true),
            ContentField.Enum<StatModifierOperation>(StatModifierGrantContent.OperationKey, "Operation"),
            ContentField.Enum<StatModifierPolarity>(StatModifierGrantContent.PolarityKey, "Polarity", isRequired: true),
            ContentField.Boolean("cm", "Can be modified"),
            ContentField.Number("m", "Magnitude"),
            ContentField.Enum<StatModifierDurationKind>(StatModifierGrantContent.DurationKindKey, "Duration"),
            ContentField.OptionalInteger(StatModifierGrantContent.DurationKey, "Duration in frames", 0, ushort.MaxValue) with { ReadWhen = ContentFieldCondition.On(StatModifierGrantContent.DurationKindKey, isRequired: true, StatModifierDurationKind.NumberOfFrames, StatModifierDurationKind.NumberOfFramesNeverScaled) },
            ContentField.Tag(StatModifierGrantContent.ConditionTagKey, "Condition tag", GameTagDomains.Activation),
        ]);

        public override void WriteProperties(ContentWriter writer, StatModifierGrant value)
        {
            writer.Enum(StatModifierGrantContent.TargetKey, value.Target);
            writer.Enum(StatModifierGrantContent.OperationKey, value.Operation);
            writer.Enum(StatModifierGrantContent.PolarityKey, value.Polarity);
            writer.Boolean("cm", value.CanModify);
            writer.Number("m", value.Magnitude);
            writer.Enum(StatModifierGrantContent.DurationKindKey, value.DurationKind);
            writer.OptionalInteger(StatModifierGrantContent.DurationKey, value.DurationFrames);
            writer.Tag(StatModifierGrantContent.ConditionTagKey, value.ConditionTag);
        }

        public override StatModifierGrant Read(ContentObject element) => new(
            element.Enum<StatModifierTarget>(StatModifierGrantContent.TargetKey),
            element.Enum<StatModifierOperation>(StatModifierGrantContent.OperationKey),
            element.Enum<StatModifierPolarity>(StatModifierGrantContent.PolarityKey),
            element.Boolean("cm"),
            element.Number("m"),
            ContentNumbers.UInt16(element.OptionalInteger(StatModifierGrantContent.DurationKey), StatModifierGrantContent.DurationKey),
            element.Tag(StatModifierGrantContent.ConditionTagKey),
            element.Enum<StatModifierDurationKind>(StatModifierGrantContent.DurationKindKey) == StatModifierDurationKind.NumberOfFramesNeverScaled);
    }

    private sealed class StatusEffectGrantCodec : ContentCodec<StatusEffectGrant>
    {
        public override ContentSchema Schema { get; } = new(nameof(StatusEffectGrant),
        [
            ContentField.Enum<StatusEffectType>(StatusEffectGrantContent.TypeKey, "Status effect", isRequired: true),
            ContentField.Integer("c", "Stacks", 0, defaultValue: 1),
            ContentField.Enum("md", "Mode", StatusEffectGrantMode.Add),
            BodyPartTargetingContent.Field,
            ContentField.OptionalInteger(StatusEffectGrantContent.DurationKey, "Duration in the effect's ticks (none: the effect's own)", 1, ushort.MaxValue),
        ]);

        public override void WriteProperties(ContentWriter writer, StatusEffectGrant value)
        {
            writer.Enum(StatusEffectGrantContent.TypeKey, value.Type);
            writer.Integer("c", value.StackCount, defaultValue: 1);
            writer.Enum("md", value.Mode, StatusEffectGrantMode.Add);
            BodyPartTargetingContent.Write(writer, value.BodyPart);
            writer.OptionalInteger(StatusEffectGrantContent.DurationKey, value.DurationTicks);
        }

        public override StatusEffectGrant Read(ContentObject element) => new(
            element.Enum<StatusEffectType>(StatusEffectGrantContent.TypeKey),
            ContentNumbers.Int32(element.Integer("c", 1), "c"),
            element.Enum("md", StatusEffectGrantMode.Add),
            BodyPartTargetingContent.Read(element),
            ContentNumbers.UInt16(element.OptionalInteger(StatusEffectGrantContent.DurationKey), StatusEffectGrantContent.DurationKey));
    }

    /// <summary>The immunity is its Guid in the Immunities table, checked once the build has read it (ImmunityContentValidation).</summary>
    private sealed class ImmunityGrantCodec : ContentCodec<ImmunityGrant>
    {
        public override ContentSchema Schema { get; } = new(nameof(ImmunityGrant),
        [
            ContentField.Reference("im", "Immunity", GameContent.ImmunitiesTable, isRequired: true),
            ContentField.OptionalInteger("d", "Duration in frames (none: until revoked)", 0, ushort.MaxValue),
        ]);

        public override void WriteProperties(ContentWriter writer, ImmunityGrant value)
        {
            writer.Guid("im", value.ImmunityId);
            writer.OptionalInteger("d", value.DurationFrames);
        }

        public override ImmunityGrant Read(ContentObject element) =>
            new(element.Guid("im"), ContentNumbers.UInt16(element.OptionalInteger("d"), "d"));
    }

    /// <summary>The query is three tag lists -- all of, any of, none of -- each omitted when empty; it is read into one shared instance per entry.</summary>
    private sealed class ActivationDisableGrantCodec : ContentCodec<ActivationDisableGrant>
    {
        public override ContentSchema Schema { get; } = new(nameof(ActivationDisableGrant),
        [
            ContentField.TagSet("all", "Disables what has all of", GameTagDomains.Activation),
            ContentField.TagSet("any", "Disables what has any of", GameTagDomains.Activation),
            ContentField.TagSet("none", "Except what has any of", GameTagDomains.Activation),
            ContentField.Integer("d", "Duration in frames", 1, ushort.MaxValue),
            ContentField.Boolean("fd", "Duration is fixed (never scaled)"),
        ]);

        public override void WriteProperties(ContentWriter writer, ActivationDisableGrant value)
        {
            writer.Tags("all", value.Query.RequireAll);
            writer.Tags("any", value.Query.RequireAny);
            writer.Tags("none", value.Query.Exclude);
            writer.Integer("d", value.DurationFrames);
            writer.Boolean("fd", value.FixedDuration);
        }

        /// <exception cref="ContentFormatException">The record names no tag at all: its query would match, and so disable, every action and item.</exception>
        public override ActivationDisableGrant Read(ContentObject element)
        {
            var query = new GameplayTagQuery(element.Tags("all"), element.Tags("any"), element.Tags("none"));
            if (query.RequireAll.IsEmpty && query.RequireAny.IsEmpty && query.Exclude.IsEmpty)
            {
                throw new ContentFormatException("An ActivationDisableGrant names no tag in \"all\", \"any\" or \"none\": it would disable every action and item.");
            }

            return new(query, ContentNumbers.UInt16(element.Integer("d"), "d"), element.Boolean("fd"));
        }
    }

    private sealed class StatusEffectRemovalCodec : ContentCodec<StatusEffectRemoval>
    {
        public override ContentSchema Schema { get; } = new(nameof(StatusEffectRemoval), [ContentField.Enum<StatusEffectType>("ty", "Status effect", isRequired: true)]);

        public override void WriteProperties(ContentWriter writer, StatusEffectRemoval value) => writer.Enum("ty", value.Type);

        public override StatusEffectRemoval Read(ContentObject element) => new(element.Enum<StatusEffectType>("ty"));
    }

    /// <summary>Nested effects to any depth up to ChainedEffect.MaxChainDepth, which the content checks enforce.</summary>
    private sealed class ChainedEffectCodec : ContentCodec<ChainedEffect>
    {
        public override ContentSchema Schema { get; } = new(nameof(ChainedEffect),
        [
            ContentField.Number("ch", "Trigger chance", 0, 1),
            ContentField.ListOf<Effect>("fx", "Triggered effects", ContentFieldKind.Object),
        ]);

        public override void WriteProperties(ContentWriter writer, ChainedEffect value)
        {
            writer.Number("ch", value.TriggerChance);
            writer.List("fx", value.TriggeredEffects);
        }

        public override ChainedEffect Read(ContentObject element) => new(element.Number("ch"), element.List<Effect>("fx"));
    }
}

/// <summary>The keys of a TerrainChange record, for a tool that offers choices for them.</summary>
public static class TerrainChangeContent
{
    public const string TerrainKey = "tr";
}

/// <summary>The keys of a StatusEffectGrant record that say what it grants and for how long.</summary>
public static class StatusEffectGrantContent
{
    public const string TypeKey = "ty";
    public const string DurationKey = "d";
}

/// <summary>The keys of a StatModifierGrant record: which modifier it is (for finding a repeated one in a record), and how long it holds.</summary>
internal static class StatModifierGrantContent
{
    public const string TargetKey = "tg";
    public const string OperationKey = "op";
    public const string PolarityKey = "pol";
    public const string ConditionTagKey = "ct";
    public const string DurationKindKey = "dk";
    public const string DurationKey = "d";
}
