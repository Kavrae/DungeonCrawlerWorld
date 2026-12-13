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
/// change moves only its own lines. A line that can't be read is left out and listed in ReadProblems; the next write
/// drops it.
/// </para>
/// <para>
/// Changes are recorded in the undo log as a record's are, under the table name LogTableNameOf gives, with a mark's line
/// before and after (LineOf, Restore). Unsaved means the marks differ from what was last read or written.
/// </para>
/// </remarks>
public sealed class TodoMarks
{
    private const string LogTablePrefix = "TODO:";
    private const string TableKey = "t";
    private const string IdKey = "id";
    private const string NotesKey = "n";
    private const string NoteTextKey = "x";
    private const string NoteDateKey = "d";
    private const string DateFormat = "yyyy-MM-dd";

    private readonly Dictionary<(string TableName, Guid Id), TodoMark> _marks = [];
    private readonly string? _path;
    private readonly List<string> _readProblems = [];
    private string _savedText = "";

    /// <summary>The marks kept at path, read now; none, and never written, with no path.</summary>
    public TodoMarks(string? path)
    {
        _path = path;
        if (path is not null && File.Exists(path))
        {
            Read(File.ReadAllText(path));
        }

        _savedText = Text();
    }

    /// <summary>Moves whenever a mark is added, changed or taken away: what a view showing marks rebuilds on.</summary>
    public int Version { get; private set; }

    /// <summary>The lines of the file that couldn't be read, each with why; empty once a write has dropped them.</summary>
    public IReadOnlyList<string> ReadProblems => _readProblems;

    /// <summary>Moves when ReadProblems changes: what a view listing them rebuilds on.</summary>
    public int ReadProblemsVersion { get; private set; }

    /// <summary>Whether the marks differ from what the file held when last read or written, or the file holds lines that couldn't be read, which a write drops.</summary>
    public bool HasUnsavedChanges => _readProblems.Count > 0 || Text() != _savedText;

    /// <summary>Whether a save writes the marks anywhere.</summary>
    public bool IsKept => _path is not null;

    /// <summary>The undo log's name for the marks of tableName's records.</summary>
    public static string LogTableNameOf(string tableName) => LogTablePrefix + tableName;

    /// <summary>The table whose marks logTableName names; false for a record's table.</summary>
    public static bool TryGetMarkedTable(string logTableName, out string tableName)
    {
        var isMarks = logTableName.StartsWith(LogTablePrefix, StringComparison.Ordinal);
        tableName = isMarks ? logTableName[LogTablePrefix.Length..] : "";
        return isMarks;
    }

    public TodoMark? Find(string tableName, Guid id) => _marks.GetValueOrDefault((tableName, id));

    public bool IsMarked(string tableName, Guid id) => _marks.ContainsKey((tableName, id));

    /// <summary>Every mark, in file order.</summary>
    public IReadOnlyList<TodoMark> All => [.. Ordered()];

    /// <summary>The mark's line as the file holds it; null when the record isn't marked.</summary>
    public string? LineOf(string tableName, Guid id) => Find(tableName, id) is { } mark ? LineOf(mark) : null;

    /// <summary>The mark the record has with note added (a new mark when it has none); a blank note adds nothing.</summary>
    public TodoMark With(string tableName, Guid id, WorkshopNote? note)
    {
        var notes = Find(tableName, id)?.Notes ?? [];
        return new TodoMark(tableName, id, note is { Text: var text } && !string.IsNullOrWhiteSpace(text) ? [.. notes, note with { Text = text.Trim() }] : notes);
    }

    /// <summary>Puts the record's mark as line says -- null takes it away -- as undo and redo do.</summary>
    public void Restore(string tableName, Guid id, string? line)
    {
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

    /// <summary>Takes the record's mark away outside the undo log: once the record itself is gone for good.</summary>
    public void Forget(string tableName, Guid id)
    {
        if (_marks.Remove((tableName, id)))
        {
            Version++;
        }
    }

    /// <summary>Writes every mark to the file when anything is unsaved, through a temporary file moved over it, so a refused write leaves the file as it was; returns why it couldn't, or null.</summary>
    public string? Write()
    {
        if (_path is null || !HasUnsavedChanges)
        {
            return null;
        }

        var text = Text();
        var writes = new ContentFileWrites();
        writes.Write(_path, text);
        try
        {
            writes.Stage();
            writes.Commit();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return $"Couldn't save the TODO marks, which stay unsaved: {exception.Message}";
        }

        _savedText = text;
        if (_readProblems.Count > 0)
        {
            _readProblems.Clear();
            ReadProblemsVersion++;
        }

        return null;
    }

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

    private void Read(string text)
    {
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
                _marks[(mark.TableName, mark.Id)] = mark;
            }
            else
            {
                _readProblems.Add($"{Path.GetFileName(_path)} line {lineNumber}: {problem}");
            }
        }
    }

    private static TodoMark? Parse(string line, out string problem)
    {
        problem = "";
        try
        {
            if (JsonNode.Parse(line) is not JsonObject json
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
