using Engine.Diagnostics;
using Engine.Settings;

namespace Game.Bootstrap;

/// <summary>The player's settings that are read once, as a program starts: where their files are and how long logs are kept.</summary>
/// <remarks>Here, not with the rest in Presentation, because PlayerStartup reads them before anything is built, in the game and in the Workshop.</remarks>
public static class PlayerStartupSettings
{
    public const int MinimumLogExpirationDays = 1;
    public const int MaximumLogExpirationDays = 365;

    private const string GeneralGroup = "General";

    /// <summary>The root of the player's folders; empty for the default one (PlayerSaveLocation.ChosenRoot).</summary>
    public static readonly UserSetting<string> SaveLocation = UserSetting.Of(GeneralGroup, "SaveLocation", string.Empty, ProblemWithPath);

    /// <summary>How many days of log files are kept, today among them.</summary>
    public static readonly UserSetting<int> LogExpirationDays = UserSetting.Of(
        GeneralGroup, "LogExpirationDays", RollingLogTarget.DefaultRetentionDays,
        static days => days is >= MinimumLogExpirationDays and <= MaximumLogExpirationDays ? null : $"Logs are kept from {MinimumLogExpirationDays} to {MaximumLogExpirationDays} days.");

    /// <summary>The root the game used last time; empty for the default one.</summary>
    internal static readonly UserSetting<string> LastRoot = UserSetting.Of(GeneralGroup, "LastSaveLocation", string.Empty, ProblemWithPath);

    /// <summary>The root the game used before the last one, which may still hold files; empty for none.</summary>
    internal static readonly UserSetting<string> EarlierRoot = UserSetting.Of(GeneralGroup, "EarlierSaveLocation", string.Empty, ProblemWithPath);

    /// <summary>The root the next start moves files from; empty for no move.</summary>
    internal static readonly UserSetting<string> MoveFromRoot = UserSetting.Of(GeneralGroup, "MoveFilesFrom", string.Empty, ProblemWithPath);

    /// <summary>The root the next start moves files to; the move is off when it isn't the Save Location any more.</summary>
    internal static readonly UserSetting<string> MoveToRoot = UserSetting.Of(GeneralGroup, "MoveFilesTo", string.Empty, ProblemWithPath);

    /// <summary>The General tab's.</summary>
    public static readonly IReadOnlyList<UserSetting> General = [SaveLocation, LogExpirationDays];

    /// <summary>Every setting here, for UserSettingsStore.Open.</summary>
    public static readonly IReadOnlyList<UserSetting> All = [.. General, LastRoot, EarlierRoot, MoveFromRoot, MoveToRoot];

    private static string? ProblemWithPath(string path) =>
        path.Length == 0 || (Path.IsPathFullyQualified(path) && !path.Contains('\0')) ? null : $"'{path}' isn't a full path.";
}
