using Engine.Utilities;

namespace Engine.Settings;

/// <summary>Setting overrides from a settings file, named by its path.</summary>
/// <remarks>A file that can't be read gives no overrides and one failure, never an exception. A file that doesn't exist gives neither.</remarks>
public sealed class FileSettingsSource : ISettingsSource
{
    /// <summary>The name of the settings file in a folder that has one.</summary>
    public const string FileName = "settings.json";

    internal FileSettingsSource(string path, SettingsLayer layer, IEnumerable<KeyValuePair<string, string>> entries)
    {
        Name = path;
        Layer = layer;
        var overrides = new List<SettingOverride>();
        var failures = new List<SettingsFailure>();
        foreach (var (qualifiedName, value) in entries)
        {
            if (SettingOverride.TryCreate(qualifiedName, value, out var settingOverride))
            {
                overrides.Add(settingOverride);
            }
            else
            {
                failures.Add(new SettingsFailure(path, qualifiedName, "Not a setting's name; expected ModuleName.SettingName."));
            }
        }

        Overrides = overrides;
        Failures = failures;
    }

    private FileSettingsSource(string path, SettingsLayer layer, string problem)
    {
        Name = path;
        Layer = layer;
        Overrides = [];
        Failures = [new SettingsFailure(path, "the whole file", $"It can't be read, so it is skipped: {problem}")];
    }

    public static FileSettingsSource Read(string path, SettingsLayer layer)
    {
        try
        {
            return new FileSettingsSource(path, layer, SettingsFile.ReadEntries(path));
        }
        catch (Exception exception) when (SettingsFile.IsUnreadable(exception) || FileReplacement.IsFileProblem(exception))
        {
            return new FileSettingsSource(path, layer, exception.Message);
        }
    }

    public string Name { get; }

    public SettingsLayer Layer { get; }

    public IReadOnlyList<SettingOverride> Overrides { get; }

    public IReadOnlyList<SettingsFailure> Failures { get; }
}
