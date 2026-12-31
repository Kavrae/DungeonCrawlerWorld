using Engine.Modules;

namespace Engine.Settings;

/// <summary>Every setting a module set declares, and the values those settings take once overrides are applied.</summary>
/// <cleanupVersion>1</cleanupVersion>
public sealed class SettingsCatalog
{
    private readonly Dictionary<(Guid ModuleId, string Name), SettingDefinition> _definitionsByKey;

    private SettingsCatalog(Dictionary<(Guid ModuleId, string Name), SettingDefinition> definitionsByKey) => _definitionsByKey = definitionsByKey;

    public IReadOnlyCollection<SettingDefinition> Definitions => _definitionsByKey.Values;

    /// <summary>Runs every module's DeclareSettings, in order.</summary>
    /// <exception cref="InvalidOperationException">A declaration is invalid -- see SettingsDeclarations.Declare.</exception>
    public static SettingsCatalog Declare(IEnumerable<IModule> modules)
    {
        var definitionsByKey = new Dictionary<(Guid ModuleId, string Name), SettingDefinition>();

        foreach (var module in modules)
        {
            module.DeclareSettings(new SettingsDeclarations(module, definitionsByKey));
        }

        return new SettingsCatalog(definitionsByKey);
    }

    /// <summary>Every setting's default, replaced by the sources' overrides: lowest layer first, and within a layer in the order given.</summary>
    /// <remarks>
    /// An override naming no declared setting, one whose value doesn't parse or validate, and an entry a
    /// source couldn't read are each reported as a failure and change nothing. Setting names match
    /// case-insensitively. In the user's own files (IsUsersFile) a name nothing declares is passed over in silence:
    /// they also hold what a UserSettingsStore reads, and may hold what a newer version or a missing mod does.
    /// </remarks>
    public SettingsResolution Resolve(IEnumerable<ISettingsSource> sources)
    {
        var values = _definitionsByKey.ToDictionary(entry => entry.Key, entry => entry.Value.DefaultValue);
        var definitionsByQualifiedName = _definitionsByKey.Values.ToDictionary(definition => definition.QualifiedName, StringComparer.OrdinalIgnoreCase);
        var applied = new Dictionary<(Guid ModuleId, string Name), AppliedSettingOverride>();
        var failures = new List<SettingsFailure>();

        foreach (var source in sources.OrderBy(static source => source.Layer))
        {
            if (!IsUsersFile(source.Layer))
            {
                failures.AddRange(source.Failures);
            }

            foreach (var settingOverride in source.Overrides)
            {
                var qualifiedName = settingOverride.QualifiedName;

                if (!definitionsByQualifiedName.TryGetValue(qualifiedName, out var definition))
                {
                    if (!IsUsersFile(source.Layer))
                    {
                        failures.Add(new SettingsFailure(source.Name, qualifiedName, "No module in this build declares this setting."));
                    }

                    continue;
                }

                if (definition.TryParse(settingOverride.Value, out var value) is { } rejection)
                {
                    failures.Add(new SettingsFailure(source.Name, qualifiedName, rejection));
                    continue;
                }

                values[(definition.ModuleId, definition.Name)] = value!;
                applied[(definition.ModuleId, definition.Name)] = new AppliedSettingOverride(definition.QualifiedName, settingOverride.Value, source.Layer, source.Name);
            }
        }

        return new SettingsResolution(new SettingValues(values), [.. applied.Values.OrderBy(static entry => entry.Setting, StringComparer.Ordinal)], failures);
    }

    private static bool IsUsersFile(SettingsLayer layer) => layer is SettingsLayer.Application or SettingsLayer.Profile;
}

/// <summary>The resolved values, the override each setting that has one took, and every override that was rejected along the way.</summary>
/// <cleanupVersion>1</cleanupVersion>
public sealed record SettingsResolution(SettingValues Values, IReadOnlyList<AppliedSettingOverride> Overrides, IReadOnlyList<SettingsFailure> Failures);

/// <summary>The override a setting's value came from, the highest layer's that was accepted.</summary>
/// <param name="Setting">"ModuleName.SettingName", as declared.</param>
public readonly record struct AppliedSettingOverride(string Setting, string Value, SettingsLayer Layer, string Source);

/// <summary>An override that was rejected, where it came from, and why.</summary>
/// <cleanupVersion>1</cleanupVersion>
public readonly record struct SettingsFailure(string Source, string Setting, string Message);
