using UIEngine.UI.Folders;

namespace Builders.Browsing;

/// <summary>The folders a tab's browser lists its records under, by the records' Guids, and what the user may do to them.</summary>
public sealed record RecordBrowserFolders(ListFolders<Guid> Folders, IListFolderEdits<Guid> Edits);
