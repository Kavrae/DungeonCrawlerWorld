using Engine.Persistence;
using Engine.Settings;

namespace Game.Bootstrap;

/// <summary>Where the player wants their folders, over the settings that say so: the root they chose, and the move of the files in the old one that the next start makes.</summary>
/// <remarks>
/// Choosing a root moves nothing and changes nothing in this session. A move is a pair of roots, on only while its
/// destination is the chosen one, so choosing another root calls it off.
/// </remarks>
/// <param name="home">The default folders, which hold the settings.</param>
/// <param name="inUse">The folders this session uses.</param>
public sealed class PlayerSaveLocation(UserSettingsStore settings, PlayerFolders home, PlayerFolders inUse)
{
    /// <summary>The root this session uses.</summary>
    public string RootInUse => inUse.Root;

    /// <summary>The root the next start uses.</summary>
    public string ChosenRoot => ChosenRootOf(settings, home);

    public bool IsMovePending => PendingMoveSourceOf(settings, home) is not null;

    /// <summary>Reads text as a root, taking off quotes around it (Explorer's "Copy as path").</summary>
    /// <returns>Null on success, otherwise what is wrong with it.</returns>
    public static string? TryRead(string text, out string root)
    {
        root = text.Trim().Trim('"').Trim();
        if (root.Length == 0)
        {
            return "Enter a folder.";
        }

        if (!Path.IsPathFullyQualified(root) || PlayerStartupSettings.SaveLocation.Validate(root) is not null)
        {
            return "Enter a full path, such as D:\\Games\\Dungeon Crawler World.";
        }

        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        return null;
    }

    /// <summary>Why the player's files can't be kept under root, making it if it doesn't exist; null when they can.</summary>
    public static string? ProblemWith(string root) => FolderAccessCheck.ProblemWith(root, PlayerFolders.Names, createsFolder: true);

    /// <summary>Uses root from the next start on, calling off a move to another.</summary>
    /// <param name="root">One ProblemWith finds nothing wrong with.</param>
    public void Choose(string root)
    {
        if (PlayerFolders.IsSameFolder(root, ChosenRoot))
        {
            return;
        }

        CancelMove();
        settings.Set(PlayerStartupSettings.SaveLocation, PlayerFolders.IsSameFolder(root, home.Root) ? string.Empty : root);
    }

    /// <summary>The roots that may hold files left behind by a change of root, likeliest first; reads nothing on disk.</summary>
    public IReadOnlyList<string> PossibleMoveSources()
    {
        var chosen = ChosenRoot;
        return [.. new[] { inUse.Root, settings.Get(PlayerStartupSettings.EarlierRoot) }.Where(root => root.Length > 0 && !PlayerFolders.IsSameFolder(root, chosen))];
    }

    /// <summary>Has the next start move the files under fromRoot to the chosen root.</summary>
    public void MoveAtNextStart(string fromRoot)
    {
        settings.Set(PlayerStartupSettings.MoveFromRoot, fromRoot);
        settings.Set(PlayerStartupSettings.MoveToRoot, ChosenRoot);
    }

    public void CancelMove() => settings.Reset([PlayerStartupSettings.MoveFromRoot, PlayerStartupSettings.MoveToRoot]);

    internal static string ChosenRootOf(UserSettingsStore settings, PlayerFolders home) => OrHome(settings.Get(PlayerStartupSettings.SaveLocation), home);

    internal static string LastRootOf(UserSettingsStore settings, PlayerFolders home) => OrHome(settings.Get(PlayerStartupSettings.LastRoot), home);

    /// <summary>The root a move waiting to be made takes files from; null when none is.</summary>
    internal static string? PendingMoveSourceOf(UserSettingsStore settings, PlayerFolders home)
    {
        var from = settings.Get(PlayerStartupSettings.MoveFromRoot);
        var to = settings.Get(PlayerStartupSettings.MoveToRoot);
        return from.Length > 0 && to.Length > 0 && PlayerFolders.IsSameFolder(to, ChosenRootOf(settings, home)) ? from : null;
    }

    private static string OrHome(string root, PlayerFolders home) => root.Length == 0 ? home.Root : root;
}
