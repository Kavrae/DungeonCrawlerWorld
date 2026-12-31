using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Engine.Json;
using Engine.Persistence;

namespace Game.Characters;

/// <summary>What a save is of: the game being played, never a finished save; a game that ended, or did when it crashed; or one the player asked for.</summary>
public enum SaveKind
{
    Playing,
    Auto,
    Manual,
}

/// <summary>A file a save holds: its path under the save's folder, with '/' between folders, its size and its SHA-256.</summary>
public sealed record SavedFile(string Path, long ByteCount, string Hash);

/// <summary>What a save's save.json records: whose game it is, when and how it was saved, what it was played with, and every file the save holds.</summary>
/// <remarks>Listing saves reads nothing else of them.</remarks>
public sealed record SaveHeader
{
    public const string FileName = "save.json";

    /// <summary>The save format this build reads and writes.</summary>
    public const int CurrentFormatVersion = 2;

    private const string FormatKey = "fmt";
    private const string CharacterKey = "character";
    private const string CharacterNameKey = "characterName";
    private const string KindKey = "kind";
    private const string RecoveredKey = "recovered";
    private const string CreatedKey = "created";
    private const string SavedKey = "saved";
    private const string LabelKey = "label";
    private const string SecondsPlayedKey = "secondsPlayed";
    private const string SecondsPlayedBeforeKey = "secondsPlayedBefore";
    private const string SequenceKey = "sequence";
    private const string UnwrittenKey = "unwritten";
    private const string SeedKey = "seed";
    private const string MasterHashKey = "master";
    private const string VersionsKey = "ver";
    private const string ModsKey = "mods";
    private const string SettingsKey = "settings";
    private const string FilesKey = "files";
    private const string FilePathKey = "path";
    private const string FileBytesKey = "bytes";
    private const string FileHashKey = "sha256";

    /// <summary>CharacterIdentity.Id of whose save it is.</summary>
    public required string CharacterId { get; init; }

    public required string CharacterName { get; init; }

    public required SaveKind Kind { get; init; }

    /// <summary>Whether the game ended without closing, so the save was made at the next start.</summary>
    public bool WasRecovered { get; init; }

    /// <summary>When the game was started anew.</summary>
    public required DateTimeOffset CreatedUtc { get; init; }

    public required DateTimeOffset SavedUtc { get; init; }

    /// <summary>What the player called the save; null when they gave it no name.</summary>
    public string? Label { get; init; }

    public TimeSpan TimePlayed { get; init; }

    /// <summary>What TimePlayed was when the session that wrote this began: zero for a new game.</summary>
    public TimeSpan TimePlayedBefore { get; init; }

    /// <summary>Higher than that of every save the character had when this one was made, whatever the clock said; 0 for one made before there were any.</summary>
    public long Sequence { get; init; }

    /// <summary>The files something was asked to be written to and never was, so the save lacks it; none for a whole one.</summary>
    public IReadOnlyList<string> Unwritten { get; init; } = [];

    public required int Seed { get; init; }

    /// <summary>ContentLayer.ComputeContentHash of the master layer the game was played over.</summary>
    public required string MasterContentHash { get; init; }

    /// <summary>Each module's content version, by module name (ContentTypeRegistry.ModuleContentVersions).</summary>
    public required IReadOnlyDictionary<string, int> ModuleContentVersions { get; init; }

    /// <summary>The mods that were on, as CharacterMods names them.</summary>
    public IReadOnlyList<string> Mods { get; init; } = [];

    /// <summary>The module settings a file or the command line had set, by qualified name.</summary>
    public IReadOnlyDictionary<string, string> Settings { get; init; } = new Dictionary<string, string>();

    /// <summary>Every file of the save but this one; while the game is being played, those of the save it went on from.</summary>
    public IReadOnlyList<SavedFile> Files { get; init; } = [];

    /// <summary>How the game about to go on from this save differs from the one that made it: its master content, its modules' content versions, its mods and its module settings. Empty when nothing does.</summary>
    public IReadOnlyList<string> DifferencesFrom(GameFacts current)
    {
        var differences = new List<string>();
        if (!string.Equals(MasterContentHash, current.MasterContentHash, StringComparison.Ordinal))
        {
            differences.Add("the master content has changed since the save was made");
        }

        foreach (var moduleName in ModuleContentVersions.Keys.Union(current.ModuleContentVersions.Keys).Order(StringComparer.Ordinal))
        {
            var wasPresent = ModuleContentVersions.TryGetValue(moduleName, out var savedVersion);
            var isPresent = current.ModuleContentVersions.TryGetValue(moduleName, out var currentVersion);
            if (!wasPresent)
            {
                differences.Add($"{moduleName} (content version {currentVersion}) wasn't there when the save was made");
            }
            else if (!isPresent)
            {
                differences.Add($"{moduleName} (content version {savedVersion}) was there when the save was made and isn't now");
            }
            else if (savedVersion != currentVersion)
            {
                differences.Add($"{moduleName} was at content version {savedVersion}, now {currentVersion}");
            }
        }

        differences.AddRange(Mods.Except(current.Mods, StringComparer.OrdinalIgnoreCase).Select(static mod => $"the mod {mod} was on when the save was made and isn't now"));
        differences.AddRange(current.Mods.Except(Mods, StringComparer.OrdinalIgnoreCase).Select(static mod => $"the mod {mod} wasn't on when the save was made and is now"));
        foreach (var setting in Settings.Keys.Union(current.Settings.Keys).Order(StringComparer.Ordinal))
        {
            var savedValue = Settings.GetValueOrDefault(setting, "its default");
            var currentValue = current.Settings.GetValueOrDefault(setting, "its default");
            if (!string.Equals(savedValue, currentValue, StringComparison.Ordinal))
            {
                differences.Add($"{setting} was {savedValue}, now {currentValue}");
            }
        }

        return differences;
    }

    /// <summary>The header as save.json holds it, indented.</summary>
    public string Write()
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer, JsonWriting.Indented))
        {
            json.WriteStartObject();
            json.WriteNumber(FormatKey, CurrentFormatVersion);
            json.WriteString(CharacterKey, CharacterId);
            json.WriteString(CharacterNameKey, CharacterName);
            json.WriteString(KindKey, Kind.ToString());
            json.WriteBoolean(RecoveredKey, WasRecovered);
            json.WriteString(CreatedKey, CreatedUtc.ToString("O", CultureInfo.InvariantCulture));
            json.WriteString(SavedKey, SavedUtc.ToString("O", CultureInfo.InvariantCulture));
            json.WriteString(LabelKey, Label);
            json.WriteNumber(SecondsPlayedKey, (long)TimePlayed.TotalSeconds);
            json.WriteNumber(SecondsPlayedBeforeKey, (long)TimePlayedBefore.TotalSeconds);
            json.WriteNumber(SequenceKey, Sequence);
            json.WriteStartArray(UnwrittenKey);
            foreach (var path in Unwritten)
            {
                json.WriteStringValue(path);
            }

            json.WriteEndArray();
            json.WriteNumber(SeedKey, Seed);
            json.WriteString(MasterHashKey, MasterContentHash);
            json.WriteStartObject(VersionsKey);
            foreach (var (moduleName, version) in ModuleContentVersions.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
            {
                json.WriteNumber(moduleName, version);
            }

            json.WriteEndObject();
            json.WriteStartArray(ModsKey);
            foreach (var mod in Mods)
            {
                json.WriteStringValue(mod);
            }

            json.WriteEndArray();
            json.WriteStartObject(SettingsKey);
            foreach (var (setting, value) in Settings.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
            {
                json.WriteString(setting, value);
            }

            json.WriteEndObject();
            json.WriteStartArray(FilesKey);
            foreach (var file in Files)
            {
                json.WriteStartObject();
                json.WriteString(FilePathKey, file.Path);
                json.WriteNumber(FileBytesKey, file.ByteCount);
                json.WriteString(FileHashKey, file.Hash);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray()) + "\n";
    }

    /// <summary>The header text holds; false, with what is wrong, when it isn't one this build can read.</summary>
    /// <param name="isOtherFormat">Whether it is only another version's, which is no damage.</param>
    public static bool TryRead(string text, [MaybeNullWhen(false)] out SaveHeader header, out string problem, out bool isOtherFormat)
    {
        header = null;
        isOtherFormat = false;
        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            var format = root.GetProperty(FormatKey).GetInt32();
            if (format != CurrentFormatVersion)
            {
                problem = $"It is in format {format}, and this version of the game reads {CurrentFormatVersion}.";
                isOtherFormat = true;
                return false;
            }

            if (!Enum.TryParse<SaveKind>(RequiredString(root, KindKey), out var kind) || !Enum.IsDefined(kind))
            {
                problem = $"\"{KindKey}\" isn't a kind of save.";
                return false;
            }

            header = new SaveHeader
            {
                CharacterId = RequiredString(root, CharacterKey),
                CharacterName = RequiredString(root, CharacterNameKey),
                Kind = kind,
                WasRecovered = root.GetProperty(RecoveredKey).GetBoolean(),
                CreatedUtc = RequiredTime(root, CreatedKey),
                SavedUtc = RequiredTime(root, SavedKey),
                Label = root.GetProperty(LabelKey).GetString(),
                TimePlayed = TimeSpan.FromSeconds(root.GetProperty(SecondsPlayedKey).GetInt64()),
                TimePlayedBefore = root.TryGetProperty(SecondsPlayedBeforeKey, out var secondsPlayedBefore) ? TimeSpan.FromSeconds(secondsPlayedBefore.GetInt64()) : TimeSpan.Zero,
                Sequence = root.TryGetProperty(SequenceKey, out var sequence) ? sequence.GetInt64() : 0,
                Unwritten = root.TryGetProperty(UnwrittenKey, out var unwritten) ? [.. unwritten.EnumerateArray().Select(static path => path.GetString() ?? throw new FormatException("A file's path can't be null."))] : [],
                Seed = root.GetProperty(SeedKey).GetInt32(),
                MasterContentHash = RequiredString(root, MasterHashKey),
                ModuleContentVersions = root.GetProperty(VersionsKey).EnumerateObject().ToDictionary(static version => version.Name, static version => version.Value.GetInt32(), StringComparer.Ordinal),
                Mods = [.. root.GetProperty(ModsKey).EnumerateArray().Select(static mod => mod.GetString() ?? throw new FormatException("A mod's name can't be null."))],
                Settings = root.GetProperty(SettingsKey).EnumerateObject().ToDictionary(static setting => setting.Name, static setting => setting.Value.GetString() ?? string.Empty, StringComparer.Ordinal),
                Files = [.. root.GetProperty(FilesKey).EnumerateArray().Select(ReadFile)],
            };
            problem = string.Empty;
            return true;
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or ArgumentException or OverflowException)
        {
            problem = exception.Message;
            return false;
        }
    }

    /// <summary>A file of the save, refusing a path that could lead out of its folder: a save may come from someone else.</summary>
    private static SavedFile ReadFile(JsonElement file)
    {
        var path = RequiredString(file, FilePathKey);
        return path.Split('/').All(SaveFolder.IsValidName)
            ? new SavedFile(path, file.GetProperty(FileBytesKey).GetInt64(), RequiredString(file, FileHashKey))
            : throw new FormatException($"'{path}' can't be a file of a save.");
    }

    private static string RequiredString(JsonElement root, string key) =>
        root.GetProperty(key).GetString() ?? throw new FormatException($"\"{key}\" must be a string, not null.");

    private static DateTimeOffset RequiredTime(JsonElement root, string key) =>
        DateTimeOffset.Parse(RequiredString(root, key), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
