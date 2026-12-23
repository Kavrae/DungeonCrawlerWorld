namespace UIEngine.UI.Folders;

/// <summary>Edits that change the folders at once and do nothing else: for a list with no undo.</summary>
public sealed class DirectListFolderEdits<TKey>(ListFolders<TKey> folders) : IListFolderEdits<TKey>
    where TKey : notnull
{
    public Guid Create(string name, IReadOnlyList<TKey> keys)
    {
        var folder = new ListFolder(Guid.NewGuid(), name);
        folders.Put(folder);
        Move(keys, folder.Id);
        return folder.Id;
    }

    public void Rename(Guid folderId, string name) => folders.Put(new ListFolder(folderId, name));

    public void Delete(Guid folderId) => folders.Remove(folderId);

    public void Move(IReadOnlyList<TKey> keys, Guid? folderId)
    {
        foreach (var key in keys)
        {
            folders.Assign(key, folderId);
        }
    }
}
