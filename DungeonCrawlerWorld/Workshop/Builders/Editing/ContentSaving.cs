using Game.Bootstrap;
using Workshop.Editing;

namespace Builders.Editing;

/// <summary>Why one record of a set can't be acted on with the rest: its name, null for a refusal of the whole set (a table's limit), and why.</summary>
public sealed record ContentRefusal(string? Name, string Reason);

/// <summary>One record that names another: its name, kind and how it names it, and the table holding it -- null for what can't be edited here (code, a table no tab edits), which TabTitle may still show.</summary>
public sealed record ContentDependent(string Name, string Kind, string Relationship, IContentEditingTable? Table, Guid Id, string? TabTitle);

/// <summary>What disabling a record touches: the records naming it (Direct), those Cascade disables with it, those it can't (NotEditable, which refuse Cascade) and drafts, which neither block nor are disabled.</summary>
public sealed record ContentDisablePlan(IReadOnlyList<ContentDependent> Direct, IReadOnlyList<ContentDependent> Cascaded, IReadOnlyList<ContentDependent> NotEditable, IReadOnlyList<ContentDependent> Drafts)
{
    /// <summary>Why Cascade can't run: something it would have to disable can't be edited here; null when it can.</summary>
    public string? CascadeRefusal => NotEditable.Count == 0
        ? null
        : $"{string.Join(", ", NotEditable.Take(3).Select(dependent => $"{dependent.Kind} {dependent.Name}"))}{(NotEditable.Count > 3 ? $" and {NotEditable.Count - 3} more" : string.Empty)} can't be disabled here (code, or a table no tab edits).";
}

/// <summary>How the workspace saves and rebuilds: what a save reads and writes, and a fresh session over what is saved.</summary>
/// <param name="BuildSession">The Workshop's session over master as saved, built on a worker.</param>
public sealed record ContentSaving(ContentSaveSource Source, Func<GameSession> BuildSession)
{
    /// <summary>The file every save writes the TODO marks to (TodoMarks), beside the content and never in it; null keeps marks for the run only.</summary>
    public string? TodoMarksPath { get; init; }

    /// <summary>The file every save writes the browsers' folders to (RecordFolders), beside the content and never in it; null keeps them for the run only.</summary>
    public string? RecordFoldersPath { get; init; }
}
