using Engine.Content;
using Game.Modules.Health;
using Game.Modules.Health.Components;

namespace Game.Effects;

/// <summary>Codecs for Effect and BodyPartTargeting, the values every effect holder shares; registered by Core.</summary>
internal static class EffectContentCodecs
{
    public static void Register(ContentTypeDeclarations contentTypes)
    {
        contentTypes.RegisterValue(new EffectCodec());
        contentTypes.RegisterValue(new BodyPartTargetingCodec());
    }

    /// <summary>An Effect as {"e":[entries]}, each entry with its discriminator first.</summary>
    private sealed class EffectCodec : ContentCodec<Effect>
    {
        public override ContentSchema Schema { get; } = new(nameof(Effect),
        [
            ContentField.ListOf<IEffectEntry>(EffectRecordKeys.Entries, "Entries", ContentFieldKind.Polymorphic),
        ]);

        public override void WriteProperties(ContentWriter writer, Effect value) => writer.List(EffectRecordKeys.Entries, value.Entries);

        public override Effect Read(ContentObject element) => new(element.List<IEffectEntry>(EffectRecordKeys.Entries));
    }

    /// <summary>Which body part an entry lands on; Unspecified (the default) is omitted by every entry that holds one.</summary>
    private sealed class BodyPartTargetingCodec : ContentCodec<BodyPartTargeting>
    {
        public override ContentSchema Schema { get; } = new(nameof(BodyPartTargeting),
        [
            ContentField.Enum<BodyPartChoice>("k", "Part"),
            ContentField.Enum("fb", "Fallback", BodyPartFallback.Random) with { ReadWhen = ContentFieldCondition.On("k", isRequired: false, [.. BodyPartChoices.PartTypes]) },
        ]);

        public override void WriteProperties(ContentWriter writer, BodyPartTargeting value)
        {
            writer.Enum("k", BodyPartChoices.Of(value));
            if (value.Kind == BodyPartTargetingKind.Type)
            {
                writer.Enum("fb", value.Fallback, BodyPartFallback.Random);
            }
        }

        public override BodyPartTargeting Read(ContentObject element) =>
            BodyPartChoices.ToTargeting(element.Enum<BodyPartChoice>("k"), element.Enum("fb", BodyPartFallback.Random));
    }
}

/// <summary>The keys of an Effect's record.</summary>
public static class EffectRecordKeys
{
    public const string Entries = "e";
}

/// <summary>Writing and reading an entry's body part targeting, omitted when Unspecified.</summary>
public static class BodyPartTargetingContent
{
    public const string Key = "bp";

    /// <summary>An entry's BodyPartTargetMode, for one that has it: its body part is read only for SingleTarget.</summary>
    public const string ModeKey = "bm";

    internal static ContentField Field { get; } = ContentField.Object<BodyPartTargeting>(Key, "Body part");

    internal static void Write(ContentWriter writer, BodyPartTargeting value)
    {
        if (value != BodyPartTargeting.Unspecified)
        {
            writer.ValueObject(Key, value);
        }
    }

    /// <summary>Writes value for an entry with a target mode: left out unless mode is SingleTarget, the only one that reads it.</summary>
    internal static void Write(ContentWriter writer, BodyPartTargeting value, BodyPartTargetMode mode)
    {
        if (mode == BodyPartTargetMode.SingleTarget)
        {
            Write(writer, value);
        }
    }

    internal static BodyPartTargeting Read(ContentObject element) => element.ValueObject(Key, BodyPartTargeting.Unspecified);
}
