using Engine.Persistence;
using Engine.Utilities;

namespace Game.Characters;

/// <summary>The game being played: the folder it writes to, the save it went on from, and the saves made of it.</summary>
/// <remarks>Only Finish makes it an auto-save. Disposed without that, as after a crash, it stays in the character's current folder and is recovered at the next start.</remarks>
public sealed class PlayedGame : IDisposable
{
    /// <summary>How often the time played is recorded, for a game that doesn't close.</summary>
    public static readonly TimeSpan TimeRecordInterval = CharacterSaves.ShortestGameKept;

    private readonly CharacterSaves? _saves;
    private readonly string? _temporaryDirectory;
    private SaveHeader? _header;
    private TimeSpan _nextTimeRecord = TimeRecordInterval;

    /// <summary>The last manual save asked for; each waits for the one before it.</summary>
    private Task _manualSaves = Task.CompletedTask;

    /// <param name="saves">Where its saves go; null for a game that saves nothing.</param>
    /// <param name="temporaryDirectory">Deleted when the game is disposed; null for none.</param>
    internal PlayedGame(CharacterSaves? saves, SaveFolder folder, string? loadedName, SaveHeader? loaded, string? temporaryDirectory = null)
    {
        _saves = saves;
        _temporaryDirectory = temporaryDirectory;
        Folder = folder;
        LoadedName = loadedName;
        Loaded = loaded;
    }

    public SaveFolder Folder { get; }

    /// <summary>The save the game went on from; null for a new game.</summary>
    public string? LoadedName { get; }

    public SaveHeader? Loaded { get; }

    /// <summary>Records what the game is played with, once its session is built.</summary>
    /// <exception cref="IOException">The header can't be written; UnauthorizedAccessException likewise.</exception>
    public void Begin(GameFacts facts)
    {
        if (_saves is null)
        {
            return;
        }

        var timePlayedBefore = Loaded?.TimePlayed ?? TimeSpan.Zero;
        _header = new SaveHeader
        {
            CharacterId = _saves.Character.Id,
            CharacterName = _saves.Character.Name,
            Kind = SaveKind.Playing,
            CreatedUtc = Loaded?.CreatedUtc ?? _saves.UtcNow,
            SavedUtc = _saves.UtcNow,
            TimePlayed = timePlayedBefore,
            TimePlayedBefore = timePlayedBefore,
            Seed = facts.Seed,
            MasterContentHash = facts.MasterContentHash,
            ModuleContentVersions = facts.ModuleContentVersions,
            Mods = facts.Mods,
            Settings = facts.Settings,
            Files = Loaded?.Files ?? [],
        };
        _saves.WriteCurrentHeader(_header);
    }

    /// <summary>Records the time played every TimeRecordInterval of it, on the writer's thread, so a save recovered after a crash has all but the last of it. Called each simulated frame.</summary>
    /// <param name="timePlayed">How long this session has been played.</param>
    public void RecordTimePlayed(TimeSpan timePlayed)
    {
        if (timePlayed < _nextTimeRecord || _saves is not { } saves || _header is not { } header)
        {
            return;
        }

        var isFirst = _nextTimeRecord == TimeRecordInterval;
        _nextTimeRecord = timePlayed + TimeRecordInterval;
        var playedSoFar = HeaderNow(saves, header, timePlayed);
        _ = Folder.Writer.RunWhenWritten(() =>
        {
            if (isFirst && Loaded is not null)
            {
                saves.FlushCurrentFiles();
            }

            saves.TryWriteCurrentHeader(playedSoFar);
            return true;
        });
    }

    /// <summary>Makes a save of everything asked to be written before this call, without waiting for the disk or holding up what is written after it.</summary>
    /// <param name="label">What the player calls it; null for no name.</param>
    /// <param name="timePlayed">How long this session has been played.</param>
    /// <param name="replacedName">A manual save to delete once this one is whole; null for none.</param>
    /// <returns>The save's name; faulted, with no save made, when it couldn't be written whole.</returns>
    public Task<string> SaveManually(string? label, TimeSpan timePlayed, string? replacedName = null)
    {
        if (_saves is not { } saves || _header is not { } header)
        {
            throw new InvalidOperationException("This game saves nothing, or hasn't begun.");
        }

        var saved = HeaderNow(saves, header, timePlayed) with { Label = label };
        var opening = Folder.Writer.RunWhenWritten(saves.OpenCurrentFiles);
        var before = _manualSaves;
        var saving = Task.Run(async () =>
        {
            using var files = await opening.ConfigureAwait(false);
            await before.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            return saves.WriteManual(saved, files, replacedName);
        });
        _manualSaves = saving;
        return saving;
    }

    /// <summary>Ends the game and makes it the newest auto-save; nothing can be written to it after.</summary>
    /// <param name="timePlayed">How long this session was played.</param>
    /// <returns>The save's name; null for a game that saves nothing, or one too short to keep (CharacterSaves.ShortestGameKept).</returns>
    /// <exception cref="IOException">The game stays where it is, and is recovered at the next start; UnauthorizedAccessException likewise.</exception>
    public string? Finish(TimeSpan timePlayed)
    {
        StopWriting();
        if (_saves is not { } saves || _header is not { } header)
        {
            return null;
        }

        _header = null;
        return saves.FinishCurrent(HeaderNow(saves, header, timePlayed), Folder.Writer.UnwrittenPaths);
    }

    public void Dispose()
    {
        StopWriting();
        if (_temporaryDirectory is { } directory && Directory.Exists(directory))
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
            {
                Console.Error.WriteLine($"[Save] {directory} wasn't deleted. {exception.Message}");
            }
        }
    }

    /// <summary>Once this returns nothing has a file of the folder open.</summary>
    private void StopWriting()
    {
        Folder.Dispose();
        Task.WaitAny(_manualSaves);
    }

    private static SaveHeader HeaderNow(CharacterSaves saves, SaveHeader header, TimeSpan timePlayed) =>
        header with { SavedUtc = saves.UtcNow, TimePlayed = header.TimePlayedBefore + timePlayed };
}
