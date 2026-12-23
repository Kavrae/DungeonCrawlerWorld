namespace UIEngine.UI.Folders;

/// <summary>Where in a FolderedList a drop lands: in a folder, or, with no FolderId, outside them.</summary>
internal readonly record struct FolderPlace(Guid? FolderId);
