namespace Game.Bootstrap;

/// <summary>Where a player's own files live: their characters, their mods and their logs, each a folder under one root the player chooses.</summary>
/// <remarks>
/// Never inside the game's install or build folder, so a player adds a mod by dropping its folder into Mods -- its DLLs
/// and its Definitions folder (ModuleLoader.LoadMods) -- and starting the game, with nothing to build and no game folder
/// to find. The game, the Workshop and its Play all read the same folders: the ones PlayerStartup found.
/// </remarks>
public sealed class PlayerFolders(string root)
{
    public const string CharactersName = "Characters";
    public const string ModsName = "Mods";
    public const string LogsName = "Logs";

    /// <summary>The names of the folders under a root.</summary>
    public static readonly IReadOnlyList<string> Names = [CharactersName, ModsName, LogsName];

    /// <summary>%LocalAppData%\DungeonCrawlerWorld: where the files are until the player chooses another folder, and always where their settings are.</summary>
    public static PlayerFolders Default { get; } = new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DungeonCrawlerWorld"));

    public string Root { get; } = root;

    /// <summary>One folder per character (Game.Characters.CharacterFolder).</summary>
    public string Characters { get; } = Path.Combine(root, CharactersName);

    /// <summary>One folder per mod, loaded at every start.</summary>
    public string Mods { get; } = Path.Combine(root, ModsName);

    public string Logs { get; } = Path.Combine(root, LogsName);

    /// <summary>The base path of what the player did, a file a day (Engine.Diagnostics.RollingLogFile).</summary>
    public string PlayerActivityLog => Path.Combine(Logs, "player-activity.log");

    /// <summary>Whether two full paths name one folder, however each is written.</summary>
    public static bool IsSameFolder(string first, string second) =>
        string.Equals(Normalize(first), Normalize(second), StringComparison.OrdinalIgnoreCase);

    private static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
}
