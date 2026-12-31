using Engine.Modules;
using Engine.Persistence;
using Engine.Settings;
using Engine.Utilities;
using Game.Characters;

namespace Game.Bootstrap;

/// <summary>Something the player should know about how their files were found at the start.</summary>
public sealed record PlayerStartupNotice(string Title, string Text);

/// <summary>The first thing a program using the player's files does: opens their settings, moves their files if they asked for it, finds the folders this session uses, and opens the character it plays.</summary>
/// <remarks>
/// A chosen folder that is missing or can't be written to is replaced by the default one for the session, and the setting
/// kept, since it may be a drive that isn't plugged in. Only the game moves files or writes to the settings, and only
/// while no other program holds the lock every one of them keeps until it is disposed; until the move is made, the
/// folders the files are still in stay in use.
/// The character is the one asked for, or the most recently played in the folders found; with none there, the game makes one, unless a
/// character's folder only couldn't be opened this time. One game at a time saves a character's game: another playing it too goes on
/// without saving.
/// What the player changes while the game runs is saved on a thread of its own; disposing this waits for the last of it, before
/// it lets another program at the files.
/// </remarks>
public sealed class PlayerStartup : IDisposable
{
    public const string LockFileName = "files-in-use.lock";

    private const string SettingsNoticeTitle = "Settings";
    private const string UiLayoutNoticeTitle = "Window Layout";
    private const string CharacterNoticeTitle = "Character";
    private const string ModsNoticeTitle = "Mods";
    internal const string SaveNoticeTitle = "Saves";
    private const string FolderNoticeTitle = "Save Location";
    private const string MoveNoticeTitle = "Moving Your Files";
    private const int MostItemsNamed = 5;

    /// <summary>The character made when there is none, until the player can make their own.</summary>
    private const string FirstCharacterName = "Test";

    /// <summary>How long a start waits for another program that is moving the files.</summary>
    private static readonly TimeSpan MovePatience = TimeSpan.FromMinutes(10);

    private readonly PlayerFolders _home;
    private readonly IReadOnlyList<UserSetting> _settingsToOpen;
    private readonly Action<string> _report;
    private readonly bool _isReadOnly;
    private readonly List<PlayerStartupNotice> _notices = [];

    /// <summary>Saves what the player changes; null for a program beside the game, which changes nothing.</summary>
    private readonly FileWriteQueue? _writes;

    private FilesInUseLock? _lock;
    private FilesInUseLock? _characterLock;
    private CharacterSaves? _saves;
    private bool _hasRunMove;

    private PlayerStartup(PlayerFolders home, IReadOnlyList<UserSetting> settingsToOpen, Action<string> report, bool isReadOnly)
    {
        _isReadOnly = isReadOnly;
        _home = home;
        _settingsToOpen = settingsToOpen;
        _report = report;
        _lock = FilesInUseLock.Share(LockPath, MovePatience);
        _writes = isReadOnly ? null : new FileWriteQueue();
        Settings = OpenSettings();
        CharacterSettings = UserSettingsStore.Unsaved([], "This program plays no character.", report);
        UiLayout = UserSettingsStore.Unsaved([], "This program plays no character.", report);
        Mods = CharacterMods.None("This program plays no character.");
        Folders = home;
    }

    /// <summary>For the game: makes a pending move, remembers which folders were in use, and takes the character to play.</summary>
    /// <param name="home">PlayerFolders.Default, which holds the application's settings.</param>
    /// <param name="settings">Every setting to open Settings with, PlayerStartupSettings.All among them.</param>
    /// <param name="characterSettings">Every setting to open CharacterSettings with.</param>
    /// <param name="uiLayoutSettings">Every setting to open UiLayout with.</param>
    /// <param name="report">Told each problem with a settings file, and each notice, a line of text at a time.</param>
    /// <param name="characterId">Whom to play (CharacterArgument); null for the most recently played.</param>
    /// <exception cref="GameStartRefusedException">No character has characterId.</exception>
    public static PlayerStartup ForGame(PlayerFolders home, IReadOnlyList<UserSetting> settings, IReadOnlyList<UserSetting> characterSettings, IReadOnlyList<UserSetting> uiLayoutSettings, Action<string> report, string? characterId = null)
    {
        var startup = new PlayerStartup(home, settings, report, isReadOnly: false);
        try
        {
            startup.MakePendingMove();
            startup.FindFolders();
            startup.RememberFoldersInUse();
            startup.OpenCharacter(characterSettings, uiLayoutSettings, characterId);
            return startup;
        }
        catch
        {
            startup.Dispose();
            throw;
        }
    }

    /// <summary>For a program beside the game -- the Workshop, a headless run: the same folders and character, moving, making and writing nothing.</summary>
    /// <param name="characterId">As for ForGame.</param>
    /// <exception cref="GameStartRefusedException">No character has characterId.</exception>
    public static PlayerStartup ReadOnly(PlayerFolders home, Action<string> report, string? characterId = null)
    {
        var startup = new PlayerStartup(home, PlayerStartupSettings.All, report, isReadOnly: true);
        try
        {
            startup.FindFolders();
            startup.FindCharacterToRead(characterId);
            return startup;
        }
        catch
        {
            startup.Dispose();
            throw;
        }
    }

    /// <summary>The application's settings, the same for every character.</summary>
    public UserSettingsStore Settings { get; private set; }

    /// <summary>The settings of the character being played, over Settings for those both hold; for a program beside the game, a store of none.</summary>
    public UserSettingsStore CharacterSettings { get; private set; }

    /// <summary>How the character being played left the windows; for a program beside the game, a store of none.</summary>
    public UserSettingsStore UiLayout { get; private set; }

    /// <summary>The mods of the character being played; none for a program beside the game.</summary>
    public CharacterMods Mods { get; private set; }

    /// <summary>The character being played, or most recently played for a program beside the game; null when there is none and none could be made.</summary>
    public CharacterFolder? Character { get; private set; }

    /// <summary>The character's saves; null when this session can't use them, so it saves nothing. A program beside the game only reads them.</summary>
    public CharacterSaves? Saves => _isReadOnly || _characterLock is not null ? _saves : null;

    /// <summary>What the player's two settings files set of the modules' settings.</summary>
    public IReadOnlyList<ISettingsSource> ModuleSettings => [Settings.ModuleSettings(SettingsLayer.Application), CharacterSettings.ModuleSettings(SettingsLayer.Profile)];

    /// <summary>The folders this session uses.</summary>
    public PlayerFolders Folders { get; private set; }

    public int LogRetentionDays => Settings.Get(PlayerStartupSettings.LogExpirationDays);

    /// <summary>What to tell the player once there is a window to tell them in.</summary>
    public IReadOnlyList<PlayerStartupNotice> Notices => _notices;

    public PlayerSaveLocation CreateSaveLocation() => new(Settings, _home, Folders);

    /// <summary>Begins the game this session plays, after making a save of the last one if it didn't close.</summary>
    /// <param name="saveName">The save to go on from; null for a new game. A program beside the game gets a copy in the temporary files, so it never touches a game being played.</param>
    /// <param name="savesNewGame">False for a benchmark: a new game isn't saved, and a damaged save is refused rather than an older one measured in its place.</param>
    /// <returns>Null for a game that saves nothing.</returns>
    /// <exception cref="GameStartRefusedException">The save named can't be loaded, nor an older one in its place (CharacterSaves.Load).</exception>
    public PlayedGame? BeginGame(string? saveName, bool savesNewGame)
    {
        if (saveName is null && (!savesNewGame || _isReadOnly || Saves is null))
        {
            return null;
        }

        if (Saves is not { } saves)
        {
            throw new GameStartRefusedException($"The save '{saveName}' can't be loaded, because {(Character is null ? "there is no character to play" : $"{Character.Identity.Name}'s game can't be saved now")}.");
        }

        if (_isReadOnly)
        {
            return saves.LoadCopy(saveName!, out var copyProblem) ?? throw RefusalOf(saveName!, copyProblem);
        }

        try
        {
            var recovered = saves.Recover(keptName: saveName);
            if (recovered is not null)
            {
                Notify(SaveNoticeTitle, recovered);
            }

            if (saveName is null)
            {
                return saves.StartNew();
            }

            var game = saves.Load(saveName, triesOlder: savesNewGame, out var told);
            if (game is null)
            {
                throw new GameStartRefusedException(recovered is null ? told : $"{told}\n\n{recovered}");
            }

            if (told.Length > 0)
            {
                Notify(SaveNoticeTitle, told);
            }

            return game;
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            if (saveName is not null)
            {
                throw RefusalOf(saveName, exception.Message);
            }

            Notify(SaveNoticeTitle, $"This game won't be saved. {exception.Message}");
            return null;
        }
    }

    private static GameStartRefusedException RefusalOf(string saveName, string problem) => new($"The save '{saveName}' can't be loaded. {problem}");

    public void Dispose()
    {
        _writes?.Dispose();
        _characterLock?.Dispose();
        _lock?.Dispose();
    }

    private string LockPath => Path.Combine(_home.Root, LockFileName);

    private UserSettingsStore OpenSettings()
    {
        var settings = UserSettingsStore.Open(Path.Combine(_home.Root, FileSettingsSource.FileName), _settingsToOpen, _report, setsUnreadableFileAside: !_isReadOnly, writes: _writes);
        if (settings.OpenProblem is { } problem)
        {
            _notices.Add(new PlayerStartupNotice(SettingsNoticeTitle, $"{problem}\n\nThat includes the Save Location: if you had chosen a folder, your characters and mods are still there, and choosing it again brings them back."));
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

            _writes?.Flush();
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
            : $"{CountsText(result.CharacterCount, result.ModCount, result.LogFileCount)} moved from {from.Root} to {to.Root}.";
        if (result.Left.Count > 0)
        {
            text += $"\n\nStill in the old folder:\n{Listed([.. result.Left.Select(static left => $"{left.Item}: {left.Reason}")])}";
        }

        return result.CleanupProblems.Count == 0 ? text : $"{text}\n\nOld copies left behind:\n{Listed(result.CleanupProblems)}";
    }

    /// <summary>"3 characters, 1 mod and 2 log files".</summary>
    public static string CountsText(int characters, int mods, int logFiles)
    {
        return $"{Count(characters, "character")}, {Count(mods, "mod")} and {Count(logFiles, "log file")}";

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
        Notify(FolderNoticeTitle, $"Your save location, {root}, can't be used. {problem}\n\nUntil the game is closed, your characters, mods and logs are in {_home.Root}. The setting hasn't changed.");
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

    private void OpenCharacter(IReadOnlyList<UserSetting> settings, IReadOnlyList<UserSetting> uiLayoutSettings, string? characterId)
    {
        try
        {
            var found = FindCharacters();
            Character = ChosenFrom(found, characterId);
            if (Character is null && found.Unreadable.Any(static folder => folder.MayBeReadableLater))
            {
                PlayNoCharacter("a character's folder is there but can't be opened, so no new one is made. Starting the game again may be enough.");
                return;
            }

            Character ??= CharacterFolder.Create(Folders.Characters, FirstCharacterName, DateTimeOffset.UtcNow);
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            PlayNoCharacter($"no character can be opened or made in {Folders.Characters}. {exception.Message}");
            return;
        }

        _report($"[Startup] Playing {Character.Identity.Name}, in {Character.Directory}");
        _saves = SavesOf(Character);
        _characterLock = Character.TryTake(out var isHeldByAnother);
        if (_characterLock is null)
        {
            Notify(CharacterNoticeTitle, isHeldByAnother
                ? $"{Character.Identity.Name} is already being played in another game, so this one won't be saved. Changes to settings still are."
                : $"{Character.Directory} can't be written to, so this game won't be saved.");
        }
        else
        {
            TryMarkPlayed(Character);
        }

        CharacterSettings = UserSettingsStore.Open(Character.SettingsPath, settings, _report, below: Settings, writes: _writes);
        if (CharacterSettings.OpenProblem is { } problem)
        {
            _notices.Add(new PlayerStartupNotice(SettingsNoticeTitle, problem));
        }

        UiLayout = UserSettingsStore.Open(Character.UiLayoutPath, uiLayoutSettings, _report, writes: _writes);
        if (UiLayout.OpenProblem is { } layoutProblem)
        {
            _notices.Add(new PlayerStartupNotice(UiLayoutNoticeTitle, layoutProblem));
        }

        OpenMods(Character);

        void PlayNoCharacter(string reason)
        {
            Notify(CharacterNoticeTitle, $"This game won't be saved and no mods are on, because {reason}");
            Mods = CharacterMods.None("No character could be opened.");
            CharacterSettings = UserSettingsStore.Unsaved(settings, "No character could be opened.", _report, Settings);
            UiLayout = UserSettingsStore.Unsaved(uiLayoutSettings, "No character could be opened.", _report);
        }
    }

    private void OpenMods(CharacterFolder character)
    {
        IReadOnlyList<string> installed;
        try
        {
            installed = [.. ModuleLoader.InstalledMods(Folders.Mods).Where(static name => !PlayerFolderMove.IsUnfinishedItem(name))];
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            var problem = $"The mods in {Folders.Mods} can't be read, so none are on. {exception.Message}";
            Mods = CharacterMods.None(problem);
            Notify(ModsNoticeTitle, problem);
            return;
        }

        Mods = CharacterMods.Open(character.ModsPath, installed, _report, _writes);
        if (Mods.OpenProblem is { } openProblem)
        {
            Notify(ModsNoticeTitle, openProblem);
        }

        if (Mods.New.Count > 0)
        {
            Notify(ModsNoticeTitle, $"New mods are installed, and off for {character.Identity.Name}:\n{Listed(Mods.New)}\n\nSwitch them on in Settings, on the Mods tab.");
        }

        if (Mods.Missing.Count > 0)
        {
            Notify(ModsNoticeTitle, $"These mods are on for {character.Identity.Name}, but aren't installed:\n{Listed(Mods.Missing)}");
        }
    }

    private void FindCharacterToRead(string? characterId)
    {
        try
        {
            Character = ChosenFrom(FindCharacters(), characterId);
            _saves = Character is null ? null : SavesOf(Character);
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            Notify(CharacterNoticeTitle, $"The characters in {Folders.Characters} can't be read. {exception.Message}");
        }
    }

    private CharacterSaves SavesOf(CharacterFolder character) => new(character.Saves, character.Current, character.Damaged, character.Identity, _report);

    /// <summary>The character with id, or the most recently played when id is null; null when there are none to choose from.</summary>
    /// <exception cref="GameStartRefusedException">No character has id, or two folders say they are it.</exception>
    private static CharacterFolder? ChosenFrom(CharactersFound found, string? id)
    {
        if (id is null)
        {
            return found.MostRecentlyPlayed;
        }

        var matches = found.Characters.Where(character => character.Identity.Id == id).ToList();
        return matches.Count switch
        {
            1 => matches[0],
            0 => throw new GameStartRefusedException($"No character has the ID '{id}'.{(found.Characters.Count == 0 ? string.Empty : $" There are:\n{Listed([.. found.Characters.Select(static character => $"{character.Identity.Name}: {character.Identity.Id}")])}")}"),
            _ => throw new GameStartRefusedException($"More than one folder has the character ID '{id}':\n{Listed([.. matches.Select(static character => character.Directory)])}"),
        };
    }

    private CharactersFound FindCharacters()
    {
        var found = CharacterFolder.FindAll(Folders.Characters, PlayerFolderMove.IsUnfinishedItem);
        if (found.Unreadable.Count > 0)
        {
            Notify(CharacterNoticeTitle, $"These folders in {Folders.Characters} can't be used as characters, and are left as they are:\n{Listed([.. found.Unreadable.Select(static folder => $"{Path.GetFileName(folder.Directory)}: {folder.Problem}")])}");
        }

        return found;
    }

    private void TryMarkPlayed(CharacterFolder character)
    {
        try
        {
            character.MarkPlayed(DateTimeOffset.UtcNow);
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            _report($"[Startup] {character.Directory} couldn't record that it was played: {exception.Message}");
        }
    }

    private void Notify(string title, string text)
    {
        _notices.Add(new PlayerStartupNotice(title, text));
        _report($"[Startup] {text.ReplaceLineEndings(" ")}");
    }
}
