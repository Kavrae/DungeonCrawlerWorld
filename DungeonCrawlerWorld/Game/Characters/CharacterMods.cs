using System.Text;
using System.Text.Json;
using Engine.Json;
using Engine.Persistence;
using Engine.Utilities;

namespace Game.Characters;

/// <summary>Which mods a character has on, as their mods.json holds it.</summary>
/// <remarks>
/// A mod is named as in the mods folder: its folder, or the file of a DLL on its own. With no file yet, every installed
/// mod is on; from then on one the file doesn't name is new, and is recorded as off, so a mod installed for one character
/// never changes another. One that is on but no longer installed stays on in the file, so putting it back is enough.
/// When the file can't be read no mod is on, since nothing says which should be.
/// A change is saved at once, on the thread of the FileWriteQueue when given one, and is for the next start: ModsToLoad stays as it was opened.
/// </remarks>
public sealed class CharacterMods
{
    public const string FileName = "mods.json";

    private const int CurrentFormatVersion = 1;
    private const string FormatKey = "format";
    private const string OnKey = "on";
    private const string OffKey = "off";

    private readonly string _path;
    private readonly HashSet<string> _installed;
    private readonly SortedDictionary<string, bool> _isOnByName = new(StringComparer.OrdinalIgnoreCase);
    private readonly UnsavedChanges<bool> _unsavedChanges;

    private CharacterMods(string path, IReadOnlyList<string> installed, Action<string> report, FileWriteQueue? writes)
    {
        _path = path;
        _unsavedChanges = new UnsavedChanges<bool>(TryWriteFile, problem => report($"[Mods] The character's mods weren't saved. {problem}"), StringComparer.OrdinalIgnoreCase, writes);
        _installed = new HashSet<string>(installed, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The mods to load this session: those that were on, and installed, when it started.</summary>
    public IReadOnlySet<string> ModsToLoad { get; private set; } = new HashSet<string>();

    /// <summary>Every installed mod, and every one that was on but isn't installed, in name order.</summary>
    public IReadOnlyList<string> Listed { get; private set; } = [];

    /// <summary>The mods installed since the character was last played, which are off.</summary>
    public IReadOnlyList<string> New { get; private set; } = [];

    /// <summary>The mods that are on but not installed.</summary>
    public IReadOnlyList<string> Missing { get; private set; } = [];

    /// <summary>Why no mod is on, when the character's choices couldn't be read.</summary>
    public string? OpenProblem { get; private set; }

    /// <summary>Why the last change wasn't saved; null when it was.</summary>
    public string? SaveProblem => _unsavedChanges.Problem;

    /// <param name="path">The character's mods.json, which need not exist.</param>
    /// <param name="installed">The name of every installed mod.</param>
    /// <param name="report">Told of each change that couldn't be saved.</param>
    /// <param name="writes">Saves each change on its own thread, which also calls report; null to save before SetOn returns.</param>
    public static CharacterMods Open(string path, IReadOnlyList<string> installed, Action<string> report, FileWriteQueue? writes = null)
    {
        var mods = new CharacterMods(path, installed, report, writes);
        mods.Read();
        mods.ModsToLoad = installed.Where(mods.IsOn).ToHashSet(StringComparer.OrdinalIgnoreCase);
        mods.Missing = [.. mods._isOnByName.Where(mod => mod.Value && !mods.IsInstalled(mod.Key)).Select(static mod => mod.Key)];
        mods.Listed = [.. installed.Concat(mods.Missing).Order(StringComparer.OrdinalIgnoreCase)];
        return mods;
    }

    /// <summary>No mods, on or listed, for a session that has nowhere to read them from.</summary>
    /// <param name="problem">Why.</param>
    public static CharacterMods None(string problem) => new(string.Empty, [], static _ => { }, writes: null) { OpenProblem = problem };

    public bool IsOn(string name) => _isOnByName.TryGetValue(name, out var isOn) && isOn;

    public bool IsInstalled(string name) => _installed.Contains(name);

    /// <summary>Switches a mod on or off from the next start, and saves it.</summary>
    public void SetOn(string name, bool isOn)
    {
        Record(name, isOn);
        _unsavedChanges.Save();
    }

    private void Record(string name, bool isOn)
    {
        lock (_isOnByName)
        {
            _isOnByName[name] = isOn;
        }

        _unsavedChanges.Set(name, isOn);
    }

    private void Read()
    {
        try
        {
            foreach (var (name, isOn) in ReadFile(_path))
            {
                _isOnByName[name] = isOn;
            }

            New = [.. _installed.Where(name => !_isOnByName.ContainsKey(name)).Order(StringComparer.OrdinalIgnoreCase)];
            RecordAll(New, isOn: false);
            if (New.Count > 0)
            {
                _unsavedChanges.Save();
            }
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            RecordAll(_installed, isOn: true);
            _unsavedChanges.Save();
        }
        catch (Exception exception) when (IsUnreadable(exception))
        {
            RecordAll(_installed, isOn: false);
            try
            {
                OpenProblem = $"{_path} can't be read, so no mods are on. It is kept as {FileReplacement.SetAside(_path)}. {exception.Message}";
                _unsavedChanges.Save();
            }
            catch (Exception renameException) when (FileReplacement.IsFileProblem(renameException))
            {
                RefuseToSave($"{_path} can't be read, and couldn't be renamed: {renameException.Message}");
            }
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            RecordAll(_installed, isOn: false);
            RefuseToSave($"{_path} couldn't be read when the game started: {exception.Message}");
        }
    }

    private void RefuseToSave(string reason)
    {
        _unsavedChanges.WhyNeverSaved = reason;
        OpenProblem = $"{reason} No mods are on, and changes aren't saved.";
    }

    private void RecordAll(IEnumerable<string> names, bool isOn)
    {
        foreach (var name in names)
        {
            Record(name, isOn);
        }
    }

    /// <summary>Makes changes to what the file holds now, so another game's are kept; null when it was written, otherwise why it wasn't.</summary>
    private string? TryWriteFile(IReadOnlyDictionary<string, bool> changes)
    {
        try
        {
            var mods = File.Exists(_path) ? ReadFile(_path) : KnownMods();
            foreach (var (name, isOn) in changes)
            {
                mods[name] = isOn;
            }

            FileReplacement.Write(_path, TextOf(mods));
            return null;
        }
        catch (Exception exception) when (IsUnreadable(exception) || FileReplacement.IsFileProblem(exception))
        {
            return exception.Message;
        }
    }

    private SortedDictionary<string, bool> KnownMods()
    {
        lock (_isOnByName)
        {
            return new SortedDictionary<string, bool>(_isOnByName, StringComparer.OrdinalIgnoreCase);
        }
    }

    private static string TextOf(SortedDictionary<string, bool> mods)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer, JsonWriting.Indented))
        {
            json.WriteStartObject();
            json.WriteNumber(FormatKey, CurrentFormatVersion);
            WriteNames(json, OnKey, isOn: true);
            WriteNames(json, OffKey, isOn: false);
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray()) + "\n";

        void WriteNames(Utf8JsonWriter json, string key, bool isOn)
        {
            json.WriteStartArray(key);
            foreach (var mod in mods.Where(mod => mod.Value == isOn))
            {
                json.WriteStringValue(mod.Key);
            }

            json.WriteEndArray();
        }
    }

    /// <summary>Whether each mod path names is on; off when it is named as both.</summary>
    /// <exception cref="FormatException">The file isn't a mods.json this build can read; JsonException, KeyNotFoundException and InvalidOperationException likewise.</exception>
    private static SortedDictionary<string, bool> ReadFile(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var root = document.RootElement;
        var format = root.GetProperty(FormatKey).GetInt32();
        if (format != CurrentFormatVersion)
        {
            throw new FormatException($"It is in format {format}, and this version of the game reads {CurrentFormatVersion}.");
        }

        var mods = new SortedDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        ReadNames(OnKey, isOn: true);
        ReadNames(OffKey, isOn: false);
        return mods;

        void ReadNames(string key, bool isOn)
        {
            foreach (var name in root.GetProperty(key).EnumerateArray())
            {
                mods[name.GetString() ?? throw new FormatException($"\"{key}\" must hold names, not null.")] = isOn;
            }
        }
    }

    private static bool IsUnreadable(Exception exception) => exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException;
}
