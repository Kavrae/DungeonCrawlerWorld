using System.Text.Json.Nodes;
using Engine.Content;
using Game.Modules.Actions;
using Workshop.Editing;

namespace Builders.Editing;

/// <summary>A record that decodes standing in for an action or item that doesn't -- its own name and glyph where it has them as text -- what the browser and preview show of it until it decodes.</summary>
public static class ActivatablePlaceholder
{
    /// <summary>The glyph a record with none of its own is shown with.</summary>
    public const string Glyph = "?";

    /// <summary>The activator a new action starts with and an action's stand-in holds: Direct, Self on the caster, the timing's defaults -- what decodes and passes every check.</summary>
    public static JsonObject SelfActivator() => new()
    {
        ["$"] = "Direct",
        [ActivatableContent.TargetingKey] = new JsonObject { ["sh"] = "Self", ["an"] = "Caster" },
        [ActivatableContent.TimingKey] = new JsonObject(),
    };

    /// <summary>SelfActivator as a Spell: what a new action a scroll names starts with, since a scroll casts only a spell.</summary>
    public static JsonObject SelfSpellActivator()
    {
        var activator = SelfActivator();
        activator["$"] = "Spell";
        return activator;
    }

    /// <summary>What a Potion activator starts with when one is chosen: thrown (Lobbed) at a single target 3 tiles away, reaching only whom it marks -- so it may be thrown at its user's own tile and drunk.</summary>
    public static JsonObject ThrownPotionStart() => new()
    {
        [ActivatableContent.TargetingKey] = new JsonObject { ["sh"] = "SingleTarget", ["r"] = 3, ["ta"] = "MarkedOnly", ["pa"] = "Lobbed" },
    };

    /// <summary>record's stand-in: its Guid, its name ("{kindName} {Guid}" when it has none) and its glyph, plus withActivator's activator when the kind requires one (an action).</summary>
    public static string JsonOf(EditableContentRecord record, string kindName, bool withActivator)
    {
        var placeholder = new JsonObject
        {
            [ContentTable.IdKey] = ContentGuid.Format(record.Id),
            [ActivatableContent.NameKey] = TextOf(record, ActivatableContent.NameKey) ?? $"{kindName} {ContentGuid.Format(record.Id)}",
            [ActivatableContent.GlyphKey] = TextOf(record, ActivatableContent.GlyphKey) ?? Glyph,
        };

        if (withActivator)
        {
            placeholder[ActivatableContent.ActivatorKey] = SelfActivator();
        }

        return placeholder.ToJsonString();
    }

    private static string? TextOf(EditableContentRecord record, string key) =>
        record.Root[key] is JsonValue value && value.TryGetValue<string>(out var text) && text.Length > 0 ? text : null;
}
