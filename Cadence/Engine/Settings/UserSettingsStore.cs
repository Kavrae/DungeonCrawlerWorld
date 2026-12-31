using System.Text.Json;
using Engine.Persistence;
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
/// A store can be opened over another. A setting both hold then has the one below's value until it is set here, and
/// is set by having an entry, whatever its value: setting it to what it was already keeps it from following the one below.
/// Given a FileWriteQueue, a change is saved on its thread, so SaveProblem may come a moment after the change (IsSaving).
/// </remarks>
public sealed class UserSettingsStore
{
    private static readonly JsonSerializerOptions FileFormat = new() { WriteIndented = true };

    private readonly string _path;
    private readonly Action<string> _report;
    private readonly UserSettingsStore? _below;

    /// <summary>Each entry's new text; null for one to take out of the file.</summary>
    private readonly UnsavedChanges<string?> _unsavedEntries;

    /// <summary>Each setting's value here; null for one of _below's that isn't set here.</summary>
    private readonly Dictionary<UserSetting, object?> _values = [];

    /// <summary>What the file held when last read or written; replaced whole, never changed.</summary>
    private volatile SortedDictionary<string, string> _entries = new(StringComparer.Ordinal);

    private UserSettingsStore(string path, Action<string> report, UserSettingsStore? below, FileWriteQueue? writes)
    {
        _unsavedEntries = new UnsavedChanges<string?>(TryWriteFile, problem => report($"Settings weren't saved. {problem}"), StringComparer.Ordinal, writes);
        _path = path;
        _report = report;
        _below = below;
        if (below is not null)
        {
            below.Changed += OnChangedBelow;
        }
    }

    /// <summary>Raised after a setting's value changed, or whether it is set here did.</summary>
    public event Action<UserSetting>? Changed;

    /// <summary>Why the last change wasn't saved; null when it was, or nothing has changed.</summary>
    public string? SaveProblem => _unsavedEntries.Problem;

    /// <summary>Whether a change is still being saved, so SaveProblem may change.</summary>
    public bool IsSaving => _unsavedEntries.IsSaving;

    /// <summary>Why the whole file couldn't be read when the store was opened, so every setting has its default; null when it could.</summary>
    public string? OpenProblem { get; private set; }

    /// <summary>Reads path, which need not exist.</summary>
    /// <param name="report">Told each problem with the file, a line of text at a time.</param>
    /// <param name="setsUnreadableFileAside">Whether a file that isn't settings is renamed; when it isn't, changes aren't saved.</param>
    /// <param name="below">The store this one is over, for the settings both hold.</param>
    /// <param name="writes">Saves each change on its own thread, which also calls report; null to save before Set returns.</param>
    public static UserSettingsStore Open(string path, IReadOnlyList<UserSetting> settings, Action<string> report, bool setsUnreadableFileAside = true, UserSettingsStore? below = null, FileWriteQueue? writes = null)
    {
        var store = new UserSettingsStore(path, report, below, writes);
        store.OpenFile(setsUnreadableFileAside);
        foreach (var setting in settings)
        {
            store._values.Add(setting, store.ReadValue(setting));
        }

        return store;
    }

    /// <summary>A store with no file, every setting at its default: changes apply, and none is saved.</summary>
    /// <param name="whyNotSaved">What SaveProblem says after a change.</param>
    /// <param name="below">As for Open.</param>
    public static UserSettingsStore Unsaved(IReadOnlyList<UserSetting> settings, string whyNotSaved, Action<string> report, UserSettingsStore? below = null)
    {
        var store = new UserSettingsStore(string.Empty, report, below, writes: null);
        store._unsavedEntries.WhyNeverSaved = whyNotSaved;
        foreach (var setting in settings)
        {
            store._values.Add(setting, store.UnsetValueOf(setting));
        }

        return store;
    }

    /// <summary>What the file holds now for modules' settings (SettingDefinition), as a source a build resolves them against.</summary>
    public ISettingsSource ModuleSettings(SettingsLayer layer) => new FileSettingsSource(_path, layer, _entries);

    /// <exception cref="KeyNotFoundException">The store wasn't opened with setting.</exception>
    public T Get<T>(UserSetting<T> setting)
        where T : notnull =>
        (T)ValueOf(setting);

    /// <summary>What setting would be with no value of its own here: the store below's value, or its default.</summary>
    public T GetIfReset<T>(UserSetting<T> setting)
        where T : notnull =>
        IsBelow(setting) ? _below!.Get(setting) : setting.DefaultValue;

    public bool IsDefault(UserSetting setting) => ValueOf(setting).Equals(setting.DefaultValueObject);

    /// <summary>Whether setting has a value of its own here, which Reset takes away: over another store, any it was given; otherwise one that isn't its default.</summary>
    public bool IsSet(UserSetting setting) => _values[setting] is { } value && (IsBelow(setting) || !value.Equals(setting.DefaultValueObject));

    /// <summary>Changes setting to value and saves it; nothing when it has that value here already.</summary>
    /// <exception cref="ArgumentException">setting doesn't allow value.</exception>
    public void Set<T>(UserSetting<T> setting, T value)
        where T : notnull =>
        Set([(setting, value)]);

    /// <summary>Makes every change and saves once, so the file never holds only some of them; Changed is raised after all are made.</summary>
    /// <param name="resets">Settings to reset in the same save.</param>
    /// <exception cref="ArgumentException">A setting doesn't allow its value; nothing is changed.</exception>
    public void Set<T>(IReadOnlyList<(UserSetting<T> Setting, T Value)> changes, IReadOnlyList<UserSetting>? resets = null)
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
            if (IsSet(setting))
            {
                _unsavedEntries.Set(setting.QualifiedName, UserSetting<T>.Format(value));
            }
        }

        ApplyResets(resets ?? [], changed);
        SaveAndTell(changed);
    }

    /// <summary>Puts every one of settings back to what it is with no entry here, the store below's value or its default, saving once.</summary>
    public void Reset(IReadOnlyList<UserSetting> settings)
    {
        var changed = new List<UserSetting>();
        ApplyResets(settings, changed);
        SaveAndTell(changed);
    }

    private void ApplyResets(IReadOnlyList<UserSetting> settings, List<UserSetting> changed)
    {
        foreach (var setting in settings)
        {
            if (Apply(setting, UnsetValueOf(setting)))
            {
                changed.Add(setting);
            }
        }
    }

    private void OnChangedBelow(UserSetting setting)
    {
        if (_values.TryGetValue(setting, out var value) && value is null)
        {
            Changed?.Invoke(setting);
        }
    }

    private bool IsBelow(UserSetting setting) => _below?._values.ContainsKey(setting) == true;

    private object ValueOf(UserSetting setting) => _values[setting] ?? _below!.ValueOf(setting);

    private object? UnsetValueOf(UserSetting setting) => IsBelow(setting) ? null : setting.DefaultValueObject;

    private void SaveAndTell(List<UserSetting> changed)
    {
        if (changed.Count == 0)
        {
            return;
        }

        _unsavedEntries.Save();
        foreach (var setting in changed)
        {
            Changed?.Invoke(setting);
        }
    }

    /// <summary>Holds value as setting's, dropping its entry in the file at the next save; false when it was its value already.</summary>
    private bool Apply(UserSetting setting, object? value)
    {
        if (Equals(_values[setting], value))
        {
            return false;
        }

        _values[setting] = value;
        _unsavedEntries.Set(setting.QualifiedName, null);
        return true;
    }

    private object? ReadValue(UserSetting setting)
    {
        if (!_entries.TryGetValue(setting.QualifiedName, out var text))
        {
            return UnsetValueOf(setting);
        }

        if (setting.TryParse(text, out var value) is { } rejection)
        {
            _report($"{_path}: {setting.QualifiedName} {(IsBelow(setting) ? "isn't used" : "uses its default")}. {rejection}");
            return UnsetValueOf(setting);
        }

        return value!;
    }

    private void OpenFile(bool setsUnreadableFileAside)
    {
        string? whyNeverSaved = null;
        try
        {
            _entries = SettingsFile.ReadEntries(_path);
        }
        catch (Exception exception) when (SettingsFile.IsUnreadable(exception))
        {
            if (!setsUnreadableFileAside)
            {
                whyNeverSaved = $"{_path} can't be read: {exception.Message}";
            }
            else
            {
                try
                {
                    OpenProblem = $"{_path} can't be read, so every setting uses its default. It is kept as {FileReplacement.SetAside(_path)}. {exception.Message}";
                }
                catch (Exception renameException) when (FileReplacement.IsFileProblem(renameException))
                {
                    whyNeverSaved = $"{_path} can't be read, and couldn't be renamed: {renameException.Message}";
                }
            }
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            whyNeverSaved = $"{_path} couldn't be read when the program started: {exception.Message}";
        }

        if (whyNeverSaved is not null)
        {
            _unsavedEntries.WhyNeverSaved = whyNeverSaved;
            OpenProblem = $"{whyNeverSaved} Every setting uses its default, and changes aren't saved.";
        }

        if (OpenProblem is { } problem)
        {
            _report(problem);
        }
    }

    /// <summary>What the file holds now, or, when something has made it unreadable since, what it held when last read.</summary>
    private SortedDictionary<string, string> ReadEntriesToSave()
    {
        try
        {
            return SettingsFile.ReadEntries(_path);
        }
        catch (Exception exception) when (SettingsFile.IsUnreadable(exception))
        {
            FileReplacement.SetAside(_path);
            return new SortedDictionary<string, string>(_entries, StringComparer.Ordinal);
        }
    }

    /// <summary>Null when the file was written, otherwise why it wasn't.</summary>
    private string? TryWriteFile(IReadOnlyDictionary<string, string?> changes)
    {
        try
        {
            if (Path.GetDirectoryName(_path) is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
            }

            var entries = ReadEntriesToSave();
            foreach (var (name, text) in changes)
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

            FileReplacement.Write(_path, JsonSerializer.Serialize(entries, FileFormat));
            _entries = entries;
            return null;
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            return exception.Message;
        }
    }
}
