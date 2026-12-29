using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Engine.Content;
using Engine.Text;
using Workshop.Notes;

namespace Workshop.Editing;

/// <summary>A record someone marked TODO: its table, its Guid and the notes left on it, oldest first.</summary>
public sealed record TodoMark(string TableName, Guid Id, IReadOnlyList<WorkshopNote> Notes)
{
    /// <summary>The tooltip title over a mark's notes.</summary>
    public const string TooltipTitle = "TODO";

    /// <summary>Each note on a line of its own, its date in bold; "No notes." for a mark with none: the text under a mark's TooltipTitle.</summary>
    public FormattedText NotesText => Notes.Count == 0 ? "No notes." : FormattedText.Join("\n", Notes.Select(static note => note.Line));
}

/// <summary>
/// Every record marked TODO, by table and Guid, held while the Workshop runs and kept in one JSON Lines file beside the
/// content (never in it: a mark is the editor's, not the game's).
/// </summary>
/// <remarks>
/// <para>
/// A line is one mark: <c>{"t":"Items","id":"...","n":[{"x":"the note","d":"2026-12-13"}]}</c>, in table then Guid order so a
/// change moves only its own lines. Two lines for one record, as a merge can leave, are read as one mark with the notes of
/// both. A line that can't be read is left out and listed in ReadProblems; the next write drops it.
/// </para>
/// <para>
/// The file is checked in, so a pull can change it while the Workshop runs: a write first takes in what the file holds now,
/// each mark this session changed kept as it is here (with the notes added to it there), each other as it is in the file.
/// </para>
/// <para>
/// Changes are recorded in the undo log as a record's are, under the table name LogTableNameOf gives, with a mark's line
/// before and after. Unsaved means the marks differ from what was last read or written.
/// </para>
/// </remarks>
public sealed class TodoMarks : IKeptBesideContent
{
    private const string LogTablePrefix = "TODO:";
    private const string TableKey = "t";
    private const string IdKey = "id";
    private const string NotesKey = "n";
    private const string NoteTextKey = "x";
    private const string NoteDateKey = "d";
    private const string DateFormat = "yyyy-MM-dd";

    private readonly Dictionary<(string TableName, Guid Id), TodoMark> _marks = [];
    private readonly Dictionary<(string TableName, Guid Id), TodoMark> _forgottenMarks = [];
    private readonly string? _path;
    private readonly List<string> _readProblems = [];
    private Dictionary<(string TableName, Guid Id), TodoMark> _savedMarks = [];
    private string _savedText = "";

    /// <summary>The file as last read or written, whatever its lines hold.</summary>
    private string _fileText = "";

    /// <summary>The marks kept at path, read now; none, and never written, with no path.</summary>
    public TodoMarks(string? path)
    {
        _path = path;
        if (path is not null && File.Exists(path))
        {
            _fileText = File.ReadAllText(path);
            _marks = Read(_fileText, _readProblems);
        }

        RememberSaved();
    }

    private void RememberSaved()
    {
        _savedMarks = new Dictionary<(string TableName, Guid Id), TodoMark>(_marks);
        _savedText = Text();
    }

    public string Name => "TODO marks";

    /// <summary>Moves whenever a mark is added, changed or taken away: what a view showing marks rebuilds on.</summary>
    public int Version { get; private set; }

    public IReadOnlyList<string> ReadProblems => _readProblems;

    public int ReadProblemsVersion { get; private set; }

    public bool HasUnsavedChanges => _readProblems.Count > 0 || Text() != _savedText;

    public bool IsKept => _path is not null;

    /// <summary>The undo log's name for the marks of tableName's records.</summary>
    public static string LogTableNameOf(string tableName) => LogTablePrefix + tableName;

    public string? TableOf(string logTableName) =>
        logTableName.StartsWith(LogTablePrefix, StringComparison.Ordinal) ? logTableName[LogTablePrefix.Length..] : null;

    public TodoMark? Find(string tableName, Guid id) => _marks.GetValueOrDefault((tableName, id));

    public bool IsMarked(string tableName, Guid id) => _marks.ContainsKey((tableName, id));

    /// <summary>Every mark, in file order.</summary>
    public IReadOnlyList<TodoMark> All => [.. Ordered()];

    public string? LineOf(string logTableName, Guid id) => Find(MarkedTable(logTableName), id) is { } mark ? LineOf(mark) : null;

    /// <summary>The mark the record has with note added (a new mark when it has none); a blank note adds nothing.</summary>
    public TodoMark With(string tableName, Guid id, WorkshopNote? note)
    {
        var notes = Find(tableName, id)?.Notes ?? [];
        return new TodoMark(tableName, id, note is { Text: var text } && !string.IsNullOrWhiteSpace(text) ? [.. notes, note with { Text = text.Trim() }] : notes);
    }

    public void Restore(string logTableName, Guid id, string? line)
    {
        var tableName = MarkedTable(logTableName);
        if (line is null)
        {
            _marks.Remove((tableName, id));
        }
        else if (Parse(line, out var problem) is { } mark)
        {
            _marks[(tableName, id)] = mark;
        }
        else
        {
            throw new InvalidOperationException($"A TODO mark's line can't be read back: {problem}");
        }

        Version++;
    }

    private string MarkedTable(string logTableName) => TableOf(logTableName) ?? throw new ArgumentException($"{logTableName} isn't a table of TODO marks.", nameof(logTableName));

    public void ForgetRecordsGone(Func<string, Guid, bool> isGone)
    {
        foreach (var (tableName, id) in _marks.Keys.Where(key => isGone(key.TableName, key.Id)).ToList())
        {
            _forgottenMarks[(tableName, id)] = _marks[(tableName, id)];
            _marks.Remove((tableName, id));
            Version++;
        }
    }

    public void PutBack(string tableName, Guid id)
    {
        if (_forgottenMarks.Remove((tableName, id), out var mark))
        {
            _marks[(tableName, id)] = mark;
            Version++;
        }
    }

    public string CountText(IReadOnlyList<ContentEditChange> changes) => $"{changes.Count} TODO mark{(changes.Count == 1 ? "" : "s")}";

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
                return $"Couldn't save the TODO marks, which stay unsaved: {refusal}";
            }

            var text = Text();
            var writes = new ContentFileWrites();
            writes.Write(_path, text);
            writes.Stage();
            writes.Commit();
            _fileText = text;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return $"Couldn't save the TODO marks, which stay unsaved: {exception.Message}";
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
    private string? TakeInFile()
    {
        var text = File.Exists(_path) ? File.ReadAllText(_path!) : "";
        if (text == _fileText)
        {
            return null;
        }

        var problems = new List<string>();
        var inFile = Read(text, problems);
        if (problems.Count > 0)
        {
            return $"the file changed on disk, and can't be read whole: {problems[0]} Correct it, then save again.";
        }

        foreach (var key in inFile.Keys.Union(_savedMarks.Keys))
        {
            var saved = _savedMarks.GetValueOrDefault(key);
            var there = inFile.GetValueOrDefault(key);
            var here = _marks.GetValueOrDefault(key);
            if (IsSame(there, saved) || IsSame(there, here))
            {
                continue;
            }

            if (IsSame(here, saved))
            {
                if (there is null)
                {
                    _marks.Remove(key);
                }
                else
                {
                    _marks[key] = there;
                }

                Version++;
            }
            else if (here is not null && there is not null)
            {
                _marks[key] = WithNotesOf(here, there.Notes.Where(note => saved?.Notes.Contains(note) != true));
                Version++;
            }
        }

        _fileText = text;
        _savedMarks = inFile;
        return null;
    }

    private static bool IsSame(TodoMark? first, TodoMark? second) =>
        first is null || second is null ? first is null && second is null : LineOf(first) == LineOf(second);

    /// <summary>mark with each of notes it doesn't have, oldest first.</summary>
    private static TodoMark WithNotesOf(TodoMark mark, IEnumerable<WorkshopNote> notes) =>
        mark with { Notes = [.. mark.Notes.Concat(notes.Where(note => !mark.Notes.Contains(note))).OrderBy(static note => note.Written)] };

    public static string LineOf(TodoMark mark)
    {
        var notes = new JsonArray();
        foreach (var note in mark.Notes)
        {
            notes.Add(new JsonObject { [NoteTextKey] = note.Text, [NoteDateKey] = note.Written.ToString(DateFormat, System.Globalization.CultureInfo.InvariantCulture) });
        }

        var line = new JsonObject { [TableKey] = mark.TableName, [IdKey] = ContentGuid.Format(mark.Id) };
        if (notes.Count > 0)
        {
            line[NotesKey] = notes;
        }

        return line.ToJsonString();
    }

    private IEnumerable<TodoMark> Ordered() =>
        _marks.Values.OrderBy(static mark => mark.TableName, StringComparer.Ordinal).ThenBy(static mark => mark.Id, ContentGuid.FileOrder);

    private string Text()
    {
        var text = new StringBuilder();
        foreach (var mark in Ordered())
        {
            text.Append(LineOf(mark)).Append('\n');
        }

        return text.ToString();
    }

    /// <summary>The marks text holds; each line that can't be read is added to problems.</summary>
    private Dictionary<(string TableName, Guid Id), TodoMark> Read(string text, List<string> problems)
    {
        var marks = new Dictionary<(string TableName, Guid Id), TodoMark>();
        var lineNumber = 0;
        foreach (var line in text.Split('\n'))
        {
            lineNumber++;
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            if (Parse(line.TrimEnd('\r'), out var problem) is { } mark)
            {
                var key = (mark.TableName, mark.Id);
                marks[key] = marks.TryGetValue(key, out var earlier) ? WithNotesOf(earlier, mark.Notes) : mark;
            }
            else
            {
                problems.Add($"{Path.GetFileName(_path)} line {lineNumber}: {problem}");
            }
        }

        return marks;
    }

    private static TodoMark? Parse(string line, out string problem)
    {
        problem = "";
        try
        {
            if (JsonNode.Parse(line, documentOptions: ContentTableFiles.NoRepeatedKeys) is not JsonObject json
                || json[TableKey]?.GetValue<string>() is not { Length: > 0 } tableName
                || json[IdKey]?.GetValue<string>() is not { } idText
                || !ContentGuid.TryParse(idText, out var id))
            {
                problem = "not a mark: it needs a table and an id.";
                return null;
            }

            var notes = new List<WorkshopNote>();
            if (json[NotesKey] is JsonArray noteArray)
            {
                foreach (var noteJson in noteArray)
                {
                    if (noteJson is not JsonObject note || note[NoteTextKey]?.GetValue<string>() is not { } noteText)
                    {
                        problem = "a note has no text.";
                        return null;
                    }

                    var written = note[NoteDateKey]?.GetValue<string>() is { } dateText && DateOnly.TryParseExact(dateText, DateFormat, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var date) ? date : DateOnly.MinValue;
                    notes.Add(new WorkshopNote(noteText, written));
                }
            }

            return new TodoMark(tableName, id, notes);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException)
        {
            problem = exception.Message;
            return null;
        }
    }
}
