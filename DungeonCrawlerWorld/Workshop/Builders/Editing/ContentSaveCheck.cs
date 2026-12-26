using Workshop.Editing;
using Workshop.Notes;

namespace Builders.Editing;

/// <summary>A record a save check marks TODO when its question is answered OK: its table and Guid, its row in the question's list, and the note it gets.</summary>
public sealed record ContentSaveCheckMark(IContentEditingTable Table, Guid Id, string Row, WorkshopNote Note);

/// <summary>What a save check found: what it is about ("grid changes", the question's title), why it asks, the undo step's description, and the records to mark.</summary>
public sealed record ContentSaveCheckResult(string Subject, string Message, string StepDescription, IReadOnlyList<ContentSaveCheckMark> Marks);

/// <summary>Something asked before every save and publish, of the records it would write (all, when only is null): what it finds is put to the user, whose OK marks the records it names TODO and then saves.</summary>
public interface IContentSaveCheck
{
    /// <summary>What a save of only (every record, when null) should ask about; null when nothing.</summary>
    ContentSaveCheckResult? Check(IReadOnlySet<ContentRecordKey>? only);
}
