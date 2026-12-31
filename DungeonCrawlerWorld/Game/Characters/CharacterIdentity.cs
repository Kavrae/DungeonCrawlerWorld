using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Engine.Json;

namespace Game.Characters;

/// <summary>Whose a character's folder is, as its character.json holds it.</summary>
/// <param name="Id">IdLength lowercase hex digits, no other character's.</param>
/// <param name="Name">As the player gave it, whatever a folder can hold.</param>
public sealed record CharacterIdentity(string Id, string Name, DateTimeOffset CreatedUtc, DateTimeOffset LastPlayedUtc)
{
    public const int IdLength = 8;

    private const int CurrentFormatVersion = 1;
    private const string FormatKey = "format";
    private const string IdKey = "id";
    private const string NameKey = "name";
    private const string CreatedKey = "created";
    private const string LastPlayedKey = "lastPlayed";

    public string Write()
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer, JsonWriting.Indented))
        {
            json.WriteStartObject();
            json.WriteNumber(FormatKey, CurrentFormatVersion);
            json.WriteString(IdKey, Id);
            json.WriteString(NameKey, Name);
            json.WriteString(CreatedKey, CreatedUtc.ToString("O", CultureInfo.InvariantCulture));
            json.WriteString(LastPlayedKey, LastPlayedUtc.ToString("O", CultureInfo.InvariantCulture));
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray()) + "\n";
    }

    /// <summary>The identity text holds; false, with what is wrong, when it isn't one this build can read.</summary>
    public static bool TryRead(string text, [MaybeNullWhen(false)] out CharacterIdentity identity, out string problem)
    {
        identity = null;
        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            var format = root.GetProperty(FormatKey).GetInt32();
            if (format != CurrentFormatVersion)
            {
                problem = $"It is in format {format}, and this version of the game reads {CurrentFormatVersion}.";
                return false;
            }

            var id = RequiredString(root, IdKey);
            var name = RequiredString(root, NameKey);
            if (id.Length != IdLength || !id.All(char.IsAsciiHexDigitLower))
            {
                problem = $"'{id}' isn't a character's ID.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                problem = "It has no name.";
                return false;
            }

            identity = new CharacterIdentity(id, name, RequiredTime(root, CreatedKey), RequiredTime(root, LastPlayedKey));
            problem = string.Empty;
            return true;
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            problem = exception.Message;
            return false;
        }
    }

    private static string RequiredString(JsonElement root, string key) =>
        root.GetProperty(key).GetString() ?? throw new FormatException($"\"{key}\" must be text, not null.");

    private static DateTimeOffset RequiredTime(JsonElement root, string key) =>
        DateTimeOffset.Parse(RequiredString(root, key), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
