using System.Text.Json.Nodes;

namespace Builders.Editing;

/// <summary>How a table makes a new record: what one is called ("aura"), the key its name is written under, and the fields it starts with besides its id given its name -- what it needs to decode.</summary>
public sealed record ContentNewRecords(string SingularName, string NameKey, Func<string, JsonObject> FieldsOf);
