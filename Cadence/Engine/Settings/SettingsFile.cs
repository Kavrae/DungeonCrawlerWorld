using System.Text.Json;

namespace Engine.Settings;

/// <summary>The format of every settings file: one JSON object of text values named "Group.Name".</summary>
internal static class SettingsFile
{
    /// <summary>What the file at path holds, a value that isn't text as its JSON; nothing when there is no file.</summary>
    /// <exception cref="JsonException">The file isn't JSON.</exception>
    /// <exception cref="InvalidOperationException">The file isn't one object.</exception>
    public static SortedDictionary<string, string> ReadEntries(string path)
    {
        var entries = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (!File.Exists(path))
        {
            return entries;
        }

        using var document = JsonDocument.Parse(File.ReadAllText(path));
        foreach (var entry in document.RootElement.EnumerateObject())
        {
            entries[entry.Name] = entry.Value.ValueKind == JsonValueKind.String ? entry.Value.GetString()! : entry.Value.GetRawText();
        }

        return entries;
    }

    /// <summary>Whether exception says the file's content isn't settings.</summary>
    public static bool IsUnreadable(Exception exception) => exception is JsonException or InvalidOperationException;
}
