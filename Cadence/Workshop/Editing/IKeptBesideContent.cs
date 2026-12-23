namespace Workshop.Editing;

/// <summary>Something the editor keeps about content records in a file of its own, beside the content and never in it: TODO marks, folders.</summary>
/// <remarks>
/// <para>
/// Its changes are steps of the records' own undo log, each change under a table name only this uses (TableOf) with the
/// line it had before and after. Every save writes it, and drops what it holds of records gone for good.
/// </para>
/// <para>
/// A line of the file that can't be read is left out and listed in ReadProblems; the next write drops it.
/// </para>
/// </remarks>
public interface IKeptBesideContent
{
    /// <summary>What it holds, in the plural, lower case but for names ("TODO marks").</summary>
    string Name { get; }

    /// <summary>Whether a save writes it anywhere.</summary>
    bool IsKept { get; }

    /// <summary>Whether it differs from what the file held when last read or written, or the file holds lines a write drops.</summary>
    bool HasUnsavedChanges { get; }

    /// <summary>The lines of the file that couldn't be read, each with where and why; empty once a write has dropped them.</summary>
    IReadOnlyList<string> ReadProblems { get; }

    /// <summary>Moves when ReadProblems changes: what a view listing them rebuilds on.</summary>
    int ReadProblemsVersion { get; }

    /// <summary>The content table a change logged under logTableName is about; null when the change isn't one of this one's.</summary>
    string? TableOf(string logTableName);

    /// <summary>The line held now for id under logTableName; null for none.</summary>
    string? LineOf(string logTableName, Guid id);

    /// <summary>Puts id under logTableName as line says -- null takes it away.</summary>
    void Restore(string logTableName, Guid id, string? line);

    /// <summary>Drops, outside the undo log, what is held of every record isGone says no table has any more; PutBack brings it back.</summary>
    void ForgetRecordsGone(Func<string, Guid, bool> isGone);

    /// <summary>Holds again what ForgetRecordsGone dropped of tableName's id, once an undo or redo made the record again; nothing when it dropped none.</summary>
    void PutBack(string tableName, Guid id);

    /// <summary>Writes the file when anything is unsaved, through a temporary file moved over it, so a refused write leaves it as it was; returns why it couldn't, or null.</summary>
    string? Write();

    /// <summary>"3 TODO marks": how the status line counts changes, all this one's, once undone or redone.</summary>
    string CountText(IReadOnlyList<ContentEditChange> changes);
}
