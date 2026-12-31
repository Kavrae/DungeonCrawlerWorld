namespace Engine.Settings;

/// <summary>The layers setting overrides come in, lowest first: a later one overrides an earlier one.</summary>
public enum SettingsLayer : byte
{
    /// <summary>The game's own file.</summary>
    Game,

    /// <summary>A mod's file; among mods, the later in load order wins.</summary>
    Mod,

    /// <summary>The user's file, for the whole program.</summary>
    Application,

    /// <summary>The user's file for the profile in use, one of several they may keep for the program.</summary>
    Profile,

    CommandLine,
}

/// <summary>Somewhere setting overrides come from: a settings file, or the command line.</summary>
/// <cleanupVersion>1</cleanupVersion>
public interface ISettingsSource
{
    /// <summary>Names the source in a SettingsFailure and an AppliedSettingOverride.</summary>
    string Name { get; }

    SettingsLayer Layer { get; }

    /// <summary>Every override this source gives, in the order a later one replaces an earlier one.</summary>
    IReadOnlyList<SettingOverride> Overrides { get; }

    /// <summary>What this source could not read as an override at all.</summary>
    IReadOnlyList<SettingsFailure> Failures { get; }
}

/// <summary>A value for one setting, named the way a player writes it: "ModuleName.SettingName".</summary>
/// <cleanupVersion>1</cleanupVersion>
public readonly record struct SettingOverride(string ModuleName, string SettingName, string Value)
{
    public string QualifiedName => $"{ModuleName}.{SettingName}";

    /// <summary>Splits qualifiedName at its first dot; false when either part would be empty.</summary>
    public static bool TryCreate(string qualifiedName, string value, out SettingOverride settingOverride)
    {
        settingOverride = default;
        var dotIndex = qualifiedName.IndexOf('.');
        if (dotIndex <= 0 || dotIndex == qualifiedName.Length - 1)
        {
            return false;
        }

        settingOverride = new SettingOverride(qualifiedName[..dotIndex], qualifiedName[(dotIndex + 1)..], value);
        return true;
    }
}
