using System.Text.Json.Nodes;
using Engine.Content;
using Workshop.Editing;

namespace Builders.Editing;

/// <summary>A record that decodes standing in for one that doesn't: what the browser and preview show of it until it does.</summary>
public static class RecordPlaceholder
{
    /// <summary>record's Guid, its own name at nameKey when it has one as text, else "{kindName} {Guid}", and otherKeys as given.</summary>
    public static JsonObject For(EditableContentRecord record, string nameKey, string kindName, params ReadOnlySpan<(string Key, string Text)> otherKeys)
    {
        var id = ContentGuid.Format(record.Id);
        var placeholder = new JsonObject
        {
            [ContentTable.IdKey] = id,
            [nameKey] = TextOf(record, nameKey) ?? $"{kindName} {id}",
        };
        foreach (var (key, text) in otherKeys)
        {
            placeholder[key] = text;
        }

        return placeholder;
    }

    /// <summary>What record holds at key when that is text, and not empty; null otherwise.</summary>
    public static string? TextOf(EditableContentRecord record, string key) =>
        record.Root[key] is JsonValue value && value.TryGetValue<string>(out var text) && text.Length > 0 ? text : null;
}
