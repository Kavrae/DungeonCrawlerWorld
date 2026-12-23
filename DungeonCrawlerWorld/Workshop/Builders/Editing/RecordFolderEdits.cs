using Engine.Text;
using UIEngine.UI.Folders;
using Workshop.Editing;

namespace Builders.Editing;

/// <summary>What a tab's user does to the folders its table's records are listed under: each gesture one undo step, said on the status line.</summary>
/// <remarks>A record a mod supplies can't be moved: its folder would be checked in for everyone, whoever has the mod.</remarks>
public sealed class RecordFolderEdits(ContentWorkspace workspace, IContentEditingTable table, Action<string> showStatus) : IListFolderEdits<Guid>
{
    private ListFolders<Guid> Folders => workspace.Folders.For(table.TableName);

    public Guid Create(string name, IReadOnlyList<Guid> keys)
    {
        var folder = new ListFolder(Guid.NewGuid(), name);
        var subject = keys.Count == 0 ? null : SubjectOf(keys);
        workspace.ChangeFolders(subject is null ? $"New folder {name}" : $"Move {subject} to new folder {name}", table.TableName, keys.Count == 0 ? folder.Id : keys[0],
            [(RecordFolders.FolderLogTableOf(table.TableName), folder.Id, RecordFolders.LineOf(table.TableName, folder)), .. MovesTo(keys, folder.Id)]);
        showStatus(subject is null ? $"Made the folder {name}." : $"Moved {subject} to the new folder {name}.");
        return folder.Id;
    }

    public void Rename(Guid folderId, string name)
    {
        if (Folders.Find(folderId) is not { } folder || folder.Name == name)
        {
            return;
        }

        workspace.ChangeFolders($"Rename folder {folder.Name} to {name}", table.TableName, folderId, [(RecordFolders.FolderLogTableOf(table.TableName), folderId, RecordFolders.LineOf(table.TableName, folder with { Name = name }))]);
        showStatus($"Renamed the folder {folder.Name} to {name}.");
    }

    public void Delete(Guid folderId)
    {
        if (Folders.Find(folderId) is not { } folder)
        {
            return;
        }

        var keys = Folders.KeysIn(folderId);
        workspace.ChangeFolders($"Delete folder {folder.Name}", table.TableName, folderId, [.. MovesTo(keys, null), (RecordFolders.FolderLogTableOf(table.TableName), folderId, null)]);
        showStatus(keys.Count == 0 ? $"Deleted the folder {folder.Name}." : $"Deleted the folder {folder.Name}: {ContentWorkspace.CountText(table, keys.Count)} now outside folders.");
    }

    public void Move(IReadOnlyList<Guid> keys, Guid? folderId)
    {
        var destinationFolder = folderId is { } id ? Folders.Find(id) : null;
        if (folderId is not null && destinationFolder is null)
        {
            showStatus("That folder is gone, so nothing was moved.");
            return;
        }

        IReadOnlyList<Guid> moving = [.. keys.Where(key => Folders.FolderOf(key)?.Id != folderId)];
        if (moving.Count == 0)
        {
            return;
        }

        var subject = SubjectOf(moving);
        var destination = destinationFolder is not null ? $"to {destinationFolder.Name}" : "out of folders";
        workspace.ChangeFolders($"Move {subject} {destination}", table.TableName, moving[0], [.. MovesTo(moving, folderId)]);
        showStatus($"Moved {subject} {destination}.");
    }

    public FormattedText? MoveRefusal(IReadOnlyList<Guid> keys)
    {
        foreach (var key in keys)
        {
            if (table.IsReadOnly(key))
            {
                return $"{table.NameOf(key)} is supplied by a mod, so it can't be put in a folder.";
            }
        }

        return null;
    }

    private string SubjectOf(IReadOnlyList<Guid> keys) => keys.Count == 1 ? table.NameOf(keys[0]) : ContentWorkspace.CountText(table, keys.Count);

    private IEnumerable<(string LogTableName, Guid Id, string? Line)> MovesTo(IReadOnlyList<Guid> keys, Guid? folderId) =>
        keys.Select(key => (RecordFolders.RecordLogTableOf(table.TableName), key, folderId is { } id ? RecordFolders.LineOf(table.TableName, key, id) : null));
}
