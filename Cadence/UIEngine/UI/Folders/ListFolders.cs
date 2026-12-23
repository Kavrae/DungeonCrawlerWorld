using Engine.Text;

namespace UIEngine.UI.Folders;

/// <summary>The folders a list's items are grouped into, and which folder each item, named by its key, is in: one, or none.</summary>
/// <remarks>
/// <para>
/// It holds no items and no elements: a key that is in no folder isn't known here at all, and a key whose item is gone stays
/// in its folder until it is moved out. FolderedList shows a list by it.
/// </para>
/// <para>
/// Put, Remove and Assign are the whole of what changes it, so an owner that records what it did (an undo log) can put
/// any of them back. A user's gestures come through IListFolderEdits instead.
/// </para>
/// </remarks>
public sealed class ListFolders<TKey>
    where TKey : notnull
{
    private static readonly StringComparer NameComparer = StringComparer.OrdinalIgnoreCase;

    private readonly Dictionary<Guid, ListFolder> _folders = [];
    private readonly Dictionary<TKey, Guid> _folderIdByKey = [];
    private IReadOnlyList<ListFolder>? _inNameOrder;

    /// <summary>Moves whenever a folder or what is in one changes: what a view of the folders rebuilds on.</summary>
    public int Version { get; private set; }

    /// <summary>Every folder, empty ones included, by name ignoring case.</summary>
    public IReadOnlyList<ListFolder> InNameOrder => _inNameOrder ??= [.. _folders.Values.OrderBy(static folder => folder.Name, NameComparer)];

    public ListFolder? Find(Guid folderId) => _folders.GetValueOrDefault(folderId);

    /// <summary>The folder key is in; null for none.</summary>
    public ListFolder? FolderOf(TKey key) => _folderIdByKey.TryGetValue(key, out var folderId) ? _folders[folderId] : null;

    /// <summary>Every key in the folder, in no order.</summary>
    public IReadOnlyList<TKey> KeysIn(Guid folderId) => [.. _folderIdByKey.Where(pair => pair.Value == folderId).Select(static pair => pair.Key)];

    /// <summary>Why name can't be a folder's, or null when it can: it is blank, or another folder than exceptFolderId has it, ignoring case and the spaces around it.</summary>
    public FormattedText? NameProblem(string name, Guid? exceptFolderId = null)
    {
        var trimmedName = name.Trim();
        if (trimmedName.Length == 0)
        {
            return "A folder needs a name.";
        }

        foreach (var folder in _folders.Values)
        {
            if (folder.Id != exceptFolderId && NameComparer.Equals(folder.Name, trimmedName))
            {
                return $"There is already a folder named {folder.Name}.";
            }
        }

        return null;
    }

    /// <summary>Adds folder, or renames the one with its id.</summary>
    /// <exception cref="ArgumentException">Its name can't be used (NameProblem).</exception>
    public void Put(ListFolder folder)
    {
        if (NameProblem(folder.Name, folder.Id) is { } problem)
        {
            throw new ArgumentException(problem.Text, nameof(folder));
        }

        _folders[folder.Id] = folder with { Name = folder.Name.Trim() };
        _inNameOrder = null;
        Version++;
    }

    /// <summary>Takes the folder away, leaving what was in it in no folder.</summary>
    public void Remove(Guid folderId)
    {
        if (!_folders.Remove(folderId))
        {
            return;
        }

        foreach (var key in KeysIn(folderId))
        {
            _folderIdByKey.Remove(key);
        }

        _inNameOrder = null;
        Version++;
    }

    /// <summary>Puts key in the folder, out of any other; null puts it in none.</summary>
    /// <exception cref="ArgumentException">There is no such folder.</exception>
    public void Assign(TKey key, Guid? folderId)
    {
        if (folderId is not { } id)
        {
            if (_folderIdByKey.Remove(key))
            {
                Version++;
            }

            return;
        }

        if (!_folders.ContainsKey(id))
        {
            throw new ArgumentException($"There is no folder {id}.", nameof(folderId));
        }

        if (!_folderIdByKey.TryGetValue(key, out var currentId) || currentId != id)
        {
            _folderIdByKey[key] = id;
            Version++;
        }
    }
}
