namespace Game.Content;

/// <summary>A content rule broken: the key of the field it blames, in the object the rule is about, and why, as a sentence.</summary>
/// <remarks>A rule joining two fields blames the one that follows, never the one that leads, so a list that leaves out what its field would be blamed for never locks the pair.</remarks>
public readonly record struct ContentRuleProblem(string FieldKey, string Message);
