using System.Text.Json;
using Engine.Utilities;

namespace Engine.Settings;

/// <summary>The settings a user can change while the program runs, saved in one JSON file as they change.</summary>
/// <remarks>
/// The file is one object of text values named "Group.Name", holding only what differs from its default, so a default changed
/// later still reaches everyone who never set it. An entry no setting reads is kept as it is. Nothing wrong with the file
/// stops the program: an entry that can't be read leaves its setting at its default, a file that isn't such an object is
/// renamed with ".bad" added, and each is reported. A change that can't be saved still applies, and SaveProblem says why.
/// Several programs can have the file open: a save reads it again and changes only the entries set here, so it keeps
/// what the others saved, though each goes on with the values it started with.
/// </remarks>
public sealed class UserSettingsStore
{
    private const string UnreadableFileSuffix = ".bad";
    private const string TemporaryFileSuffix = ".tmp";

    private static readonly JsonSerializerOptions FileFormat = new() { WriteIndented = true };

    private readonly string _path;
    private readonly Action<string> _report;
    private readonly Dictionary<string, string?> _unsavedEntries = new(StringComparer.Ordinal);
    private readonly Dictionary<UserSetting, object> _values = [];
    private SortedDictionary<string, string> _entries = new(StringComparer.Ordinal);
    private string? _whyNotSaved;

    private UserSettingsStore(string path, Action<string> report)
    {
        _path = path;
        _report = report;
    }

    /// <summary>Raised after a setting's value changed.</summary>
    public event Action<UserSetting>? Changed;

    /// <summary>Why the last change wasn't saved; null when it was, or nothing has changed.</summary>
    public string? SaveProblem { get; private set; }

    /// <summary>Why the whole file couldn't be read when the store was opened, so every setting has its default; null when it could.</summary>
    public string? OpenProblem { get; private set; }

    /// <summary>Reads path, which need not exist.</summary>
    /// <param name="report">Told each problem with the file, a line of text at a time.</param>
    /// <param name="setsUnreadableFileAside">Whether a file that isn't settings is renamed; when it isn't, changes aren't saved.</param>
    public static UserSettingsStore Open(string path, IReadOnlyList<UserSetting> settings, Action<string> report, bool setsUnreadableFileAside = true)
    {
        var store = new UserSettingsStore(path, report);
        store.OpenFile(setsUnreadableFileAside);
        foreach (var setting in settings)
        {
            store._values.Add(setting, store.ReadValue(setting));
        }

        return store;
    }

    /// <exception cref="KeyNotFoundException">The store wasn't opened with setting.</exception>
    public T Get<T>(UserSetting<T> setting)
        where T : notnull =>
        (T)_values[setting];

    public bool IsDefault(UserSetting setting) => _values[setting].Equals(setting.DefaultValueObject);

    /// <summary>Changes setting to value and saves it; nothing when it has that value already.</summary>
    /// <exception cref="ArgumentException">setting doesn't allow value.</exception>
    public void Set<T>(UserSetting<T> setting, T value)
        where T : notnull =>
        Set([(setting, value)]);

    /// <summary>Makes every change and saves once, so the file never holds only some of them; Changed is raised after all are made.</summary>
    /// <exception cref="ArgumentException">A setting doesn't allow its value; nothing is changed.</exception>
    public void Set<T>(IReadOnlyList<(UserSetting<T> Setting, T Value)> changes)
        where T : notnull
    {
        foreach (var (setting, value) in changes)
        {
            if (setting.Validate(value) is { } rejection)
            {
                throw new ArgumentException(rejection, nameof(changes));
            }
        }

        var changed = new List<UserSetting>();
        foreach (var (setting, value) in changes)
        {
            if (!Apply(setting, value))
            {
                continue;
            }

            changed.Add(setting);
            if (!IsDefault(setting))
            {
                _unsavedEntries[setting.QualifiedName] = UserSetting<T>.Format(value);
            }
        }

        SaveAndTell(changed);
    }

    /// <summary>Puts every one of settings back to its default, saving once.</summary>
    public void Reset(IReadOnlyList<UserSetting> settings)
    {
        var changed = new List<UserSetting>();
        foreach (var setting in settings)
        {
            if (Apply(setting, setting.DefaultValueObject))
            {
                changed.Add(setting);
            }
        }

        SaveAndTell(changed);
    }

    private void SaveAndTell(List<UserSetting> changed)
    {
        if (changed.Count == 0)
        {
            return;
        }

        Save();
        foreach (var setting in changed)
        {
            Changed?.Invoke(setting);
        }
    }

    /// <summary>Holds value as setting's, dropping its entry in the file at the next save; false when it was its value already.</summary>
    private bool Apply(UserSetting setting, object value)
    {
        if (_values[setting].Equals(value))
        {
            return false;
        }

        _values[setting] = value;
        _unsavedEntries[setting.QualifiedName] = null;
        return true;
    }

    private object ReadValue(UserSetting setting)
    {
        if (!_entries.TryGetValue(setting.QualifiedName, out var text))
        {
            return setting.DefaultValueObject;
        }

        if (setting.TryParse(text, out var value) is { } rejection)
        {
            _report($"{_path}: {setting.QualifiedName} uses its default. {rejection}");
            return setting.DefaultValueObject;
        }

        return value!;
    }

    private void OpenFile(bool setsUnreadableFileAside)
    {
        try
        {
            _entries = ReadEntries();
        }
        catch (Exception exception) when (IsUnreadable(exception))
        {
            if (!setsUnreadableFileAside)
            {
                _whyNotSaved = $"{_path} can't be read: {exception.Message}";
            }
            else if (TrySetFileAside() is { } renameProblem)
            {
                _whyNotSaved = $"{_path} can't be read, and couldn't be renamed: {renameProblem}";
            }
            else
            {
                OpenProblem = $"{_path} can't be read, so every setting uses its default. It is kept as {_path}{UnreadableFileSuffix}. {exception.Message}";
            }
        }
        catch (Exception exception) when (IsFileProblem(exception))
        {
            _whyNotSaved = $"{_path} couldn't be read when the program started: {exception.Message}";
        }

        if (_whyNotSaved is not null)
        {
            OpenProblem = $"{_whyNotSaved} Every setting uses its default, and changes aren't saved.";
        }

        if (OpenProblem is { } problem)
        {
            _report(problem);
        }
    }

    /// <summary>What the file holds now; nothing when there is none.</summary>
    private SortedDictionary<string, string> ReadEntries()
    {
        var entries = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (!File.Exists(_path))
        {
            return entries;
        }

        using var document = JsonDocument.Parse(File.ReadAllText(_path));
        foreach (var entry in document.RootElement.EnumerateObject())
        {
            entries[entry.Name] = entry.Value.ValueKind == JsonValueKind.String ? entry.Value.GetString()! : entry.Value.GetRawText();
        }

        return entries;
    }

    /// <summary>Null when the file was renamed, otherwise why it wasn't.</summary>
    private string? TrySetFileAside()
    {
        try
        {
            File.Move(_path, _path + UnreadableFileSuffix, overwrite: true);
            return null;
        }
        catch (Exception exception) when (IsFileProblem(exception))
        {
            return exception.Message;
        }
    }

    /// <summary>What the file holds now, or, when something has made it unreadable since, what it held when last read.</summary>
    private SortedDictionary<string, string> ReadEntriesToSave()
    {
        try
        {
            return ReadEntries();
        }
        catch (Exception exception) when (IsUnreadable(exception))
        {
            return TrySetFileAside() is { } problem ? throw new IOException(problem, exception) : _entries;
        }
    }

    private static bool IsUnreadable(Exception exception) => exception is JsonException or InvalidOperationException;

    private static bool IsFileProblem(Exception exception) => exception is IOException or UnauthorizedAccessException;

    private void Save()
    {
        SaveProblem = _whyNotSaved ?? TryWriteFile();
        if (SaveProblem is { } problem)
        {
            _report($"Settings weren't saved. {problem}");
        }
    }

    /// <summary>Null when the file was written, otherwise why it wasn't.</summary>
    private string? TryWriteFile()
    {
        try
        {
            if (Path.GetDirectoryName(_path) is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
            }

            var entries = ReadEntriesToSave();
            foreach (var (name, text) in _unsavedEntries)
            {
                if (text is null)
                {
                    entries.Remove(name);
                }
                else
                {
                    entries[name] = text;
                }
            }

            var temporaryPath = _path + TemporaryFileSuffix;
            FileReplacement.WriteTemporary(temporaryPath, JsonSerializer.Serialize(entries, FileFormat));
            FileReplacement.Replace(temporaryPath, _path);
            _entries = entries;
            _unsavedEntries.Clear();
            return null;
        }
        catch (Exception exception) when (IsFileProblem(exception))
        {
            return exception.Message;
        }
    }
}
