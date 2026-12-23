namespace UIEngine.UI.Folders;

/// <summary>What a folder menu does to how a list is shown, which changes none of its folders.</summary>
public interface IFolderedListView
{
    /// <summary>Whether any folder shown is closed, so OpenAll would change something.</summary>
    bool HasClosedFolder { get; }

    /// <summary>Whether any folder shown is open, so CloseAll would change something.</summary>
    bool HasOpenFolder { get; }

    void OpenAll();

    void CloseAll();

    /// <summary>Scrolls the folder's heading into view, open or closed.</summary>
    void RevealFolder(Guid folderId);
}
