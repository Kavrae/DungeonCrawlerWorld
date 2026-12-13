using Workshop.Editing;

namespace Builders.Editing;

/// <summary>A "Select..." waiting for its record: the reference at FieldPath of OriginTableName's OriginId, to point at a record of TableName chosen on that table's tab.</summary>
/// <param name="PointAt">The edit pointing the reference at a chosen record, given its id.</param>
/// <param name="MakesNew">A "New..." on a table whose records are made on its own tab (ContentNewRecords.MadeOnItsTab): the tab starts its New at once, and the first record it makes is chosen.</param>
public sealed record ContentReferencePick(string OriginTableName, Guid OriginId, string TableName, Func<Guid, Action<EditableContentRecord>> PointAt, string FieldPath, bool MakesNew = false);
