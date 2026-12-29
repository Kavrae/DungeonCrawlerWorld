using Engine.Persistence;
using Engine.Settings;

namespace Game.Bootstrap;

/// <summary>Something the player should know about how their files were found at the start.</summary>
public sealed record PlayerStartupNotice(string Title, string Text);

/// <summary>The first thing a program using the player's files does: opens their settings, moves their files if they asked for it, and finds the folders this session uses.</summary>
/// <remarks>
/// A chosen folder that is missing or can't be written to is replaced by the default one for the session, and the setting
/// kept, since it may be a drive that isn't plugged in. Only the game moves files or writes to the settings, and only
/// while no other program holds the lock every one of them keeps until it is disposed; until the move is made, the
/// folders the files are still in stay in use.
/// </remarks>
public sealed class PlayerStartup : IDisposable
{
    public const string SettingsFileName = "settings.json";
    public const string LockFileName = "files-in-use.lock";

    private const string SettingsNoticeTitle = "Settings";
    private const string FolderNoticeTitle = "Save Location";
    private const string MoveNoticeTitle = "Moving Your Files";
    private const int MostItemsNamed = 5;

    /// <summary>How long a start waits for another program that is moving the files.</summary>
    private static readonly TimeSpan MovePatience = TimeSpan.FromMinutes(10);

    private readonly PlayerFolders _home;
    private readonly IReadOnlyList<UserSetting> _settingsToOpen;
    private readonly Action<string> _report;
    private readonly bool _isReadOnly;
    private readonly List<PlayerStartupNotice> _notices = [];
    private FilesInUseLock? _lock;
    private bool _hasRunMove;

    private PlayerStartup(PlayerFolders home, IReadOnlyList<UserSetting> settingsToOpen, Action<string> report, bool isReadOnly)
    {
        _isReadOnly = isReadOnly;
        _home = home;
        _settingsToOpen = settingsToOpen;
        _report = report;
        _lock = FilesInUseLock.Share(LockPath, MovePatience);
        Settings = OpenSettings();
        Folders = home;
    }

    /// <summary>For the game: makes a pending move, and remembers which folders were in use.</summary>
    /// <param name="home">PlayerFolders.Default, which holds the settings.</param>
    /// <param name="settings">Every setting to open the store with, PlayerStartupSettings.All among them.</param>
    /// <param name="report">Told each problem with the settings file, and each notice, a line of text at a time.</param>
    public static PlayerStartup ForGame(PlayerFolders home, IReadOnlyList<UserSetting> settings, Action<string> report)
    {
        var startup = new PlayerStartup(home, settings, report, isReadOnly: false);
        startup.MakePendingMove();
        startup.FindFolders();
        startup.RememberFoldersInUse();
        return startup;
    }

    /// <summary>For a program beside the game -- the Workshop, a headless run: the same folders, moving and writing nothing.</summary>
    public static PlayerStartup ReadOnly(PlayerFolders home, Action<string> report)
    {
        var startup = new PlayerStartup(home, PlayerStartupSettings.All, report, isReadOnly: true);
        startup.FindFolders();
        return startup;
    }

    public UserSettingsStore Settings { get; private set; }

    /// <summary>The folders this session uses.</summary>
    public PlayerFolders Folders { get; private set; }

    public int LogRetentionDays => Settings.Get(PlayerStartupSettings.LogExpirationDays);

    /// <summary>What to tell the player once there is a window to tell them in.</summary>
    public IReadOnlyList<PlayerStartupNotice> Notices => _notices;

    public PlayerSaveLocation CreateSaveLocation() => new(Settings, _home, Folders);

    public void Dispose() => _lock?.Dispose();

    private string LockPath => Path.Combine(_home.Root, LockFileName);

    private UserSettingsStore OpenSettings()
    {
        var settings = UserSettingsStore.Open(Path.Combine(_home.Root, SettingsFileName), _settingsToOpen, _report, setsUnreadableFileAside: !_isReadOnly);
        if (settings.OpenProblem is { } problem)
        {
            _notices.Add(new PlayerStartupNotice(SettingsNoticeTitle, $"{problem}\n\nThat includes the Save Location: if you had chosen a folder, your saves and mods are still there, and choosing it again brings them back."));
        }

        return settings;
    }

    private void MakePendingMove()
    {
        if (PlayerSaveLocation.PendingMoveSourceOf(Settings, _home) is null)
        {
            return;
        }

        _lock?.Dispose();
        using (var alone = FilesInUseLock.TryTakeAlone(LockPath))
        {
            // Another start may have made the move while this one waited for the lock.
            Settings = OpenSettings();
            if (PlayerSaveLocation.PendingMoveSourceOf(Settings, _home) is { } fromRoot)
            {
                if (alone is null)
                {
                    Notify(MoveNoticeTitle, "Your files haven't moved yet, because the game or the Workshop is already open. They will move the next time the game starts with neither open.");
                }
                else
                {
                    Move(new PlayerFolders(fromRoot), new PlayerFolders(PlayerSaveLocation.ChosenRootOf(Settings, _home)));
                }
            }
        }

        _lock = FilesInUseLock.Share(LockPath, MovePatience);
    }

    private void Move(PlayerFolders from, PlayerFolders to)
    {
        foreach (var folders in new[] { from, to })
        {
            if (FolderAccessCheck.ProblemWith(folders.Root, PlayerFolders.Names, createsFolder: false) is { } problem)
            {
                Notify(MoveNoticeTitle, $"Your files haven't moved from {from.Root} to {to.Root}, because {folders.Root} can't be used. {problem}\n\nThey will move the next time the game starts and can use both folders.");
                return;
            }
        }

        var move = new PlayerFolderMove(from, to);
        if (!move.WasInterrupted && PlayerFolderMove.HoldsFiles(from) && move.Plan().Refusal is { } refusal)
        {
            Notify(MoveNoticeTitle, $"Your files didn't move from {from.Root} to {to.Root}. {refusal}");
        }
        else
        {
            _report($"[Startup] Moving the player's files from {from.Root} to {to.Root}");
            var result = move.Run();
            _hasRunMove = true;
            var text = TextOf(result, from, to);
            if (result.IsUnfinished)
            {
                Notify(MoveNoticeTitle, $"{text}\n\nThe game will try again the next time it starts.");
                return;
            }

            Notify(MoveNoticeTitle, text);
        }

        Settings.Reset([PlayerStartupSettings.MoveFromRoot, PlayerStartupSettings.MoveToRoot]);
    }

    private static string TextOf(PlayerFolderMoveResult result, PlayerFolders from, PlayerFolders to)
    {
        var text = result.MovedCount == 0 && result.Left.Count == 0
            ? $"There were no files in {from.Root} to move."
            : $"{CountsText(result.SaveCount, result.ModCount, result.LogFileCount)} moved from {from.Root} to {to.Root}.";
        if (result.Left.Count > 0)
        {
            text += $"\n\nStill in the old folder:\n{Listed([.. result.Left.Select(static left => $"{left.Item}: {left.Reason}")])}";
        }

        return result.CleanupProblems.Count == 0 ? text : $"{text}\n\nOld copies left behind:\n{Listed(result.CleanupProblems)}";
    }

    /// <summary>"3 saves, 1 mod and 2 log files".</summary>
    public static string CountsText(int saves, int mods, int logFiles)
    {
        return $"{Count(saves, "save")}, {Count(mods, "mod")} and {Count(logFiles, "log file")}";

        static string Count(int count, string name) => count == 1 ? $"1 {name}" : $"{count} {name}s";
    }

    /// <summary>The first few of items, a line each, then how many more there are.</summary>
    public static string Listed(IReadOnlyList<string> items)
    {
        var lines = string.Join('\n', items.Take(MostItemsNamed));
        return items.Count > MostItemsNamed ? $"{lines}\nand {items.Count - MostItemsNamed} more" : lines;
    }

    private void FindFolders()
    {
        if (!_hasRunMove
            && PlayerSaveLocation.PendingMoveSourceOf(Settings, _home) is { } fromRoot
            && PlayerFolders.IsSameFolder(fromRoot, PlayerSaveLocation.LastRootOf(Settings, _home))
            && ProblemWithUsing(fromRoot) is null)
        {
            Use(fromRoot);
            return;
        }

        var root = PlayerSaveLocation.ChosenRootOf(Settings, _home);
        if (ProblemWithUsing(root) is not { } problem)
        {
            Use(root);
            return;
        }

        Folders = _home;
        Notify(FolderNoticeTitle, $"Your save location, {root}, can't be used. {problem}\n\nUntil the game is closed, your saves, mods and logs are in {_home.Root}. The setting hasn't changed.");
    }

    private string? ProblemWithUsing(string root) =>
        PlayerFolders.IsSameFolder(root, _home.Root) ? null : FolderAccessCheck.ProblemWith(root, PlayerFolders.Names, createsFolder: false);

    private void Use(string root) => Folders = PlayerFolders.IsSameFolder(root, _home.Root) ? _home : new PlayerFolders(root);

    /// <summary>Keeps the root used before this one, when it holds files, for Move Existing to offer.</summary>
    private void RememberFoldersInUse()
    {
        var lastRoot = PlayerSaveLocation.LastRootOf(Settings, _home);
        if (PlayerFolders.IsSameFolder(lastRoot, Folders.Root))
        {
            return;
        }

        if (PlayerFolderMove.HoldsFiles(new PlayerFolders(lastRoot)))
        {
            Settings.Set(PlayerStartupSettings.EarlierRoot, lastRoot);
        }

        Settings.Set(PlayerStartupSettings.LastRoot, PlayerFolders.IsSameFolder(Folders.Root, _home.Root) ? string.Empty : Folders.Root);
    }

    private void Notify(string title, string text)
    {
        _notices.Add(new PlayerStartupNotice(title, text));
        _report($"[Startup] {text.ReplaceLineEndings(" ")}");
    }
}
