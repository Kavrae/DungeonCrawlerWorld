using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Engine.Content;
using UIEngine.UI.Folders;

namespace Workshop.Editing;

/// <summary>The folders each content table's records are listed under in its browser, and which record is in which, kept in one JSON Lines file beside the content.</summary>
/// <remarks>
/// <para>
/// A line is one folder, <c>{"t":"Sprites","f":"...","n":"Goblins"}</c>, or one record in a folder,
/// <c>{"t":"Sprites","id":"...","f":"..."}</c>. A table's folders come first, then its records, each by Guid, so a change
/// moves only its own lines. A record in no folder has no line.
/// </para>
/// <para>
/// Each table's folders are apart from every other's. They change only through Restore, which keeps count of what is
/// unsaved; a view reads For and never changes it.
/// </para>
/// <para>
/// The file is checked in, so a pull can change it while the Workshop runs: a write first takes in what the file holds now,
/// each line this session changed kept as it is here, each other as it is in the file.
/// </para>
/// </remarks>
public sealed class RecordFolders : IKeptBesideContent
{
    private const string FolderLogPrefix = "Folder:";
    private const string RecordLogPrefix = "InFolder:";
    private const string TableKey = "t";
    private const string RecordKey = "id";
    private const string FolderKey = "f";
    private const string FolderNameKey = "n";

    private readonly SortedDictionary<string, ListFolders<Guid>> _foldersByTable = new(StringComparer.Ordinal);
    private readonly Dictionary<(string LogTableName, Guid Id), string> _savedLines = [];
    private readonly HashSet<(string LogTableName, Guid Id)> _unsaved = [];
    private readonly Dictionary<(string TableName, Guid Id), Guid> _forgottenFolderIds = [];
    private readonly List<string> _readProblems = [];
    private readonly string? _path;

    /// <summary>The file as last read or written, whatever its lines hold.</summary>
    private string _fileText = "";

    /// <summary>The folders kept at path, read now; none, and never written, with no path.</summary>
    public RecordFolders(string? path)
    {
        _path = path;
        if (path is not null && File.Exists(path))
        {
            _fileText = File.ReadAllText(path);
            Read(_fileText);
        }

        RememberSaved();
    }

    private void RememberSaved()
    {
        _savedLines.Clear();
        foreach (var (key, line) in Lines())
        {
            _savedLines[key] = line;
        }

        _unsaved.Clear();
    }

    public string Name => "folders";

    public bool IsKept => _path is not null;

    public bool HasUnsavedChanges => _readProblems.Count > 0 || _unsaved.Count > 0;

    public IReadOnlyList<string> ReadProblems => _readProblems;

    public int ReadProblemsVersion { get; private set; }

    /// <summary>The folders of tableName's records, by the records' Guids.</summary>
    public ListFolders<Guid> For(string tableName)
    {
        if (!_foldersByTable.TryGetValue(tableName, out var folders))
        {
            _foldersByTable[tableName] = folders = new ListFolders<Guid>();
        }

        return folders;
    }

    /// <summary>The undo log's name for tableName's folders themselves: their ids are folders'.</summary>
    public static string FolderLogTableOf(string tableName) => FolderLogPrefix + tableName;

    /// <summary>The undo log's name for which folder each of tableName's records is in: their ids are the records'.</summary>
    public static string RecordLogTableOf(string tableName) => RecordLogPrefix + tableName;

    public static string LineOf(string tableName, ListFolder folder) =>
        new JsonObject { [TableKey] = tableName, [FolderKey] = ContentGuid.Format(folder.Id), [FolderNameKey] = folder.Name }.ToJsonString();

    public static string LineOf(string tableName, Guid recordId, Guid folderId) =>
        new JsonObject { [TableKey] = tableName, [RecordKey] = ContentGuid.Format(recordId), [FolderKey] = ContentGuid.Format(folderId) }.ToJsonString();

    public string? TableOf(string logTableName) =>
        logTableName.StartsWith(FolderLogPrefix, StringComparison.Ordinal) ? logTableName[FolderLogPrefix.Length..]
        : logTableName.StartsWith(RecordLogPrefix, StringComparison.Ordinal) ? logTableName[RecordLogPrefix.Length..]
        : null;

    private static bool IsFolderLog(string logTableName) => logTableName.StartsWith(FolderLogPrefix, StringComparison.Ordinal);

    private string FolderedTable(string logTableName) => TableOf(logTableName) ?? throw new ArgumentException($"{logTableName} isn't a table of folders.", nameof(logTableName));

    public string? LineOf(string logTableName, Guid id)
    {
        var tableName = FolderedTable(logTableName);
        var folders = For(tableName);
        return IsFolderLog(logTableName)
            ? folders.Find(id) is { } folder ? LineOf(tableName, folder) : null
            : folders.FolderOf(id) is { } holding ? LineOf(tableName, id, holding.Id) : null;
    }

    public void Restore(string logTableName, Guid id, string? line)
    {
        var tableName = FolderedTable(logTableName);
        var folders = For(tableName);
        if (IsFolderLog(logTableName))
        {
            if (line is null)
            {
                var recordIds = folders.KeysIn(id);
                folders.Remove(id);
                foreach (var recordId in recordIds)
                {
                    NoteChange(RecordLogTableOf(tableName), recordId);
                }
            }
            else
            {
                folders.Put(new ListFolder(id, ParseHeld(line).FolderName!));
            }
        }
        else
        {
            folders.Assign(id, line is null ? null : ParseHeld(line).FolderId);
        }

        NoteChange(logTableName, id);
    }

    private static FolderLine ParseHeld(string line) =>
        Parse(line, out var problem) ?? throw new InvalidOperationException($"A folder's line can't be read back: {problem}");

    private void NoteChange(string logTableName, Guid id)
    {
        if (LineOf(logTableName, id) == _savedLines.GetValueOrDefault((logTableName, id)))
        {
            _unsaved.Remove((logTableName, id));
        }
        else
        {
            _unsaved.Add((logTableName, id));
        }
    }

    public void ForgetRecordsGone(Func<string, Guid, bool> isGone)
    {
        foreach (var (tableName, folders) in _foldersByTable)
        {
            foreach (var recordId in folders.InNameOrder.SelectMany(folder => folders.KeysIn(folder.Id)).Where(recordId => isGone(tableName, recordId)).ToList())
            {
                _forgottenFolderIds[(tableName, recordId)] = folders.FolderOf(recordId)!.Id;
                Restore(RecordLogTableOf(tableName), recordId, null);
            }
        }
    }

    /// <remarks>A record whose folder is gone by then stays outside folders.</remarks>
    public void PutBack(string tableName, Guid id)
    {
        if (_forgottenFolderIds.Remove((tableName, id), out var folderId) && For(tableName).Find(folderId) is not null)
        {
            Restore(RecordLogTableOf(tableName), id, LineOf(tableName, id, folderId));
        }
    }

    public string? Write()
    {
        if (_path is null || !HasUnsavedChanges)
        {
            return null;
        }

        try
        {
            if (TakeInFile() is { } refusal)
            {
                return $"Couldn't save the folders, which stay unsaved: {refusal}";
            }

            var text = new StringBuilder();
            foreach (var (_, line) in Lines())
            {
                text.Append(line).Append('\n');
            }

            var writes = new ContentFileWrites();
            writes.Write(_path, text.ToString());
            writes.Stage();
            writes.Commit();
            _fileText = text.ToString();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return $"Couldn't save the folders, which stay unsaved: {exception.Message}";
        }

        RememberSaved();
        if (_readProblems.Count > 0)
        {
            _readProblems.Clear();
            ReadProblemsVersion++;
        }

        return null;
    }

    /// <summary>Takes in what something else (git) changed in the file since it was last read or written; returns why it can't be, for a line there that can't be read, else null.</summary>
    /// <remarks>
    /// A folder made there with the name of another one here gets a number after its name; one deleted there stays while a record
    /// this session put in it does; a record put there in a folder deleted here stays outside folders.
    /// </remarks>
    private string? TakeInFile()
    {
        var fileText = File.Exists(_path) ? File.ReadAllText(_path!) : "";
        if (fileText == _fileText)
        {
            return null;
        }

        var inFile = new RecordFolders(_path);
        if (inFile._readProblems.Count > 0)
        {
            return $"the file changed on disk, and can't be read whole: {inFile._readProblems[0]} Correct it, then save again.";
        }

        var pulled = inFile._savedLines.Keys.Union(_savedLines.Keys)
            .Where(key => !_unsaved.Contains(key) && inFile._savedLines.GetValueOrDefault(key) != _savedLines.GetValueOrDefault(key))
            .Select(key => (key.LogTableName, key.Id, Line: inFile._savedLines.GetValueOrDefault(key)))
            .ToList();
        var recordsMovedHere = _unsaved.Where(static key => !IsFolderLog(key.LogTableName)).ToHashSet();

        foreach (var (logTableName, id, line) in pulled.Where(static change => IsFolderLog(change.LogTableName) && change.Line is not null))
        {
            var folders = For(FolderedTable(logTableName));
            folders.Put(new ListFolder(id, UnusedName(folders, ParseHeld(line!).FolderName!, id)));
        }

        foreach (var (logTableName, id, line) in pulled.Where(static change => !IsFolderLog(change.LogTableName)))
        {
            var folders = For(FolderedTable(logTableName));
            var folderId = line is null ? (Guid?)null : ParseHeld(line).FolderId;
            folders.Assign(id, folderId is { } inFolder && folders.Find(inFolder) is not null ? folderId : null);
        }

        foreach (var (logTableName, id, _) in pulled.Where(static change => IsFolderLog(change.LogTableName) && change.Line is null))
        {
            var tableName = FolderedTable(logTableName);
            if (!For(tableName).KeysIn(id).Any(recordId => recordsMovedHere.Contains((RecordLogTableOf(tableName), recordId))))
            {
                For(tableName).Remove(id);
            }
        }

        _fileText = inFile._fileText;
        _savedLines.Clear();
        foreach (var (key, line) in inFile._savedLines)
        {
            _savedLines[key] = line;
        }

        _unsaved.Clear();
        foreach (var key in Lines().Select(static line => line.Key).Union(_savedLines.Keys).ToList())
        {
            NoteChange(key.LogTableName, key.Id);
        }

        return null;
    }

    private static string UnusedName(ListFolders<Guid> folders, string name, Guid folderId)
    {
        var unusedName = name;
        for (var number = 2; folders.NameProblem(unusedName, folderId) is not null; number++)
        {
            unusedName = $"{name} {number}";
        }

        return unusedName;
    }

    public string CountText(IReadOnlyList<ContentEditChange> changes)
    {
        var folderCount = changes.Count(static change => IsFolderLog(change.TableName));
        var movedCount = changes.Count - folderCount;
        List<string> counts = [];
        if (folderCount > 0)
        {
            counts.Add($"{folderCount} folder{(folderCount == 1 ? "" : "s")}");
        }

        if (movedCount > 0)
        {
            counts.Add($"{movedCount} moved");
        }

        return string.Join(", ", counts);
    }

    /// <summary>Every line in file order, each with what it is about.</summary>
    private IEnumerable<((string LogTableName, Guid Id) Key, string Line)> Lines()
    {
        foreach (var (tableName, folders) in _foldersByTable)
        {
            foreach (var folder in folders.InNameOrder.OrderBy(static folder => folder.Id, ContentGuid.FileOrder))
            {
                yield return ((FolderLogTableOf(tableName), folder.Id), LineOf(tableName, folder));
            }

            foreach (var (recordId, folderId) in folders.InNameOrder.SelectMany(folder => folders.KeysIn(folder.Id).Select(recordId => (recordId, folder.Id))).OrderBy(static pair => pair.recordId, ContentGuid.FileOrder))
            {
                yield return ((RecordLogTableOf(tableName), recordId), LineOf(tableName, recordId, folderId));
            }
        }
    }

    /// <summary>One line as read: a folder with its name, or a record with the folder it is in.</summary>
    private sealed record FolderLine(string TableName, Guid FolderId, string? FolderName, Guid? RecordId);

    /// <summary>Reads the folders before any record, so a line may name a folder further down.</summary>
    private void Read(string text)
    {
        var lineNumber = 0;
        var recordLines = new List<(int LineNumber, FolderLine Line)>();
        foreach (var line in text.Split('\n'))
        {
            lineNumber++;
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            if (Parse(line.TrimEnd('\r'), out var problem) is not { } read)
            {
                AddProblem(lineNumber, problem);
            }
            else if (read.RecordId is not null)
            {
                recordLines.Add((lineNumber, read));
            }
            else if (For(read.TableName).Find(read.FolderId) is { } sameId)
            {
                AddProblem(lineNumber, $"the {read.TableName} folder {read.FolderName} has the id of {sameId.Name}.");
            }
            else if (For(read.TableName).NameProblem(read.FolderName!) is { } nameProblem)
            {
                AddProblem(lineNumber, $"{read.TableName}: {nameProblem.Text}");
            }
            else
            {
                For(read.TableName).Put(new ListFolder(read.FolderId, read.FolderName!));
            }
        }

        foreach (var (recordLineNumber, read) in recordLines)
        {
            var folders = For(read.TableName);
            if (folders.Find(read.FolderId) is null)
            {
                AddProblem(recordLineNumber, $"{read.TableName} {ContentGuid.Format(read.RecordId!.Value)} is in a folder that isn't there, so it is listed outside folders.");
            }
            else
            {
                folders.Assign(read.RecordId!.Value, read.FolderId);
            }
        }
    }

    private void AddProblem(int lineNumber, string problem) => _readProblems.Add($"{Path.GetFileName(_path)} line {lineNumber}: {problem}");

    private static FolderLine? Parse(string line, out string problem)
    {
        problem = "not a folder or a record in one: it needs a table, and a folder with a name or a record.";
        try
        {
            if (JsonNode.Parse(line, documentOptions: ContentTableFiles.NoRepeatedKeys) is not JsonObject json
                || json[TableKey]?.GetValue<string>() is not { Length: > 0 } tableName
                || !TryGetGuid(json, FolderKey, out var folderId))
            {
                return null;
            }

            if (TryGetGuid(json, RecordKey, out var recordId))
            {
                return new FolderLine(tableName, folderId, null, recordId);
            }

            return json[FolderNameKey]?.GetValue<string>() is { } folderName ? new FolderLine(tableName, folderId, folderName, null) : null;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException)
        {
            problem = exception.Message;
            return null;
        }
    }

    private static bool TryGetGuid(JsonObject json, string key, out Guid id)
    {
        id = default;
        return json[key]?.GetValue<string>() is { } text && ContentGuid.TryParse(text, out id);
    }
}
