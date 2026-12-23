namespace UIEngine.UI.Folders;

/// <summary>A named folder of a list: its id, which never changes, and its name as shown.</summary>
public sealed record ListFolder(Guid Id, string Name);
