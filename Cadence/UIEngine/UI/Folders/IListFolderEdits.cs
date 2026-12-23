using Engine.Text;

namespace UIEngine.UI.Folders;

/// <summary>What a user may do to a list's folders, asked for by its menus and drags alike; the owner decides what each does beyond changing the folders (an undo step, a status line).</summary>
/// <remarks>Each call is one gesture, however many items it moves.</remarks>
public interface IListFolderEdits<TKey>
    where TKey : notnull
{
    /// <summary>Makes a folder named name with keys in it, each out of any other; returns its id.</summary>
    Guid Create(string name, IReadOnlyList<TKey> keys);

    void Rename(Guid folderId, string name);

    /// <summary>Takes the folder away; what was in it is in no folder.</summary>
    void Delete(Guid folderId);

    /// <summary>Puts keys in the folder, or in none for null.</summary>
    void Move(IReadOnlyList<TKey> keys, Guid? folderId);

    /// <summary>Why keys can't be moved, or null, the default, when they can: their menu option is then disabled with it, and a drag of them refused everywhere.</summary>
    FormattedText? MoveRefusal(IReadOnlyList<TKey> keys) => null;
}
