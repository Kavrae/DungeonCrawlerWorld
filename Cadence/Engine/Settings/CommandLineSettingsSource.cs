namespace Engine.Settings;

/// <summary>Setting overrides from command-line arguments of the form "--setting=ModuleName.SettingName=Value".</summary>
/// <remarks>Arguments without the "--setting=" prefix are ignored. The value is everything after the second '=', so it may contain '='.</remarks>
/// <cleanupVersion>1</cleanupVersion>
public sealed class CommandLineSettingsSource : ISettingsSource
{
    public const string Prefix = "--setting=";

    public CommandLineSettingsSource(IEnumerable<string> arguments)
    {
        var overrides = new List<SettingOverride>();
        var failures = new List<SettingsFailure>();

        foreach (var argument in arguments)
        {
            if (!argument.StartsWith(Prefix, StringComparison.Ordinal))
            {
                continue;
            }

            if (TryParse(argument[Prefix.Length..], out var settingOverride))
            {
                overrides.Add(settingOverride);
            }
            else
            {
                failures.Add(new SettingsFailure(Name, argument, "Not a setting override; expected ModuleName.SettingName=Value."));
            }
        }

        Overrides = overrides;
        Failures = failures;
    }

    public string Name => "command line";

    public SettingsLayer Layer => SettingsLayer.CommandLine;

    public IReadOnlyList<SettingOverride> Overrides { get; }

    public IReadOnlyList<SettingsFailure> Failures { get; }

    private static bool TryParse(string assignment, out SettingOverride settingOverride)
    {
        settingOverride = default;

        var equalsIndex = assignment.IndexOf('=');
        return equalsIndex > 0 && SettingOverride.TryCreate(assignment[..equalsIndex], assignment[(equalsIndex + 1)..], out settingOverride);
    }
}
