using System.Text.Json.Nodes;

namespace Workshop.Editing;

/// <summary>How a table makes a new record: what one is called ("aura"), the key its name is written under, and the fields it starts with besides its id given its name -- what it needs to decode.</summary>
public sealed record ContentNewRecords(string SingularName, string NameKey, Func<string, JsonObject> FieldsOf)
{
    /// <summary>
    /// Whether a new record is made only on the table's own tab, by its own New (a sheet, from the file picker): a "New..." on a
    /// reference to the table then opens that tab, waiting to name what is made there, rather than making one from FieldsOf.
    /// </summary>
    public bool MadeOnItsTab { get; init; }
}
