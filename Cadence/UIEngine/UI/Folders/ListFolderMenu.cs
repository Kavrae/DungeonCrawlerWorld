namespace UIEngine.UI.Folders;

/// <summary>Asks the user for text (TextEntryDialog), focused, and hands what they save to saved.</summary>
public delegate void AskForText(TextEntryRequest request, Action<string> saved);

/// <summary>The menu options of a list with folders: for its items, for a folder's heading and for the list's empty space.</summary>
/// <remarks>The host opens the menu, adding options of its own; every option goes through edits, as a drag does.</remarks>
public sealed class ListFolderMenu<TKey>(ListFolders<TKey> folders, IListFolderEdits<TKey> edits, IFolderedListView view, AskForText askForText)
    where TKey : notnull
{
    public const string AddLabel = "Add to folder...";
    public const string MoveLabel = "Move to folder...";
    public const string NewLabel = "New...";
    public const string RemoveFromSeveralLabel = "Remove from folders";
    public const string NewFolderLabel = "New Folder...";
    public const string RenameLabel = "Rename...";
    public const string DeleteLabel = "Delete";
    public const string OpenAllLabel = "Open All";
    public const string CloseAllLabel = "Close All";

    private const string NamePrompt = "Name";

    /// <summary>For keys, acted on together: which folder to put them in, and out of the one they are in when any is in one.</summary>
    public IReadOnlyList<DropdownOption> OptionsForItems(IReadOnlyList<TKey> keys)
    {
        var folderOfEach = keys.Select(folders.FolderOf).Distinct().ToList();
        var holdingFolders = folderOfEach.OfType<ListFolder>().ToList();
        var folderHoldingAll = folderOfEach.Count == 1 ? folderOfEach[0] : null;

        var label = holdingFolders.Count == 0 ? AddLabel : MoveLabel;
        if (edits.MoveRefusal(keys) is { } refusal)
        {
            return [new DropdownOption(label, null, Enabled: false, static () => { }) { TooltipText = refusal }];
        }

        List<DropdownOption> destinations = [new DropdownOption(NewLabel, null, Enabled: true, () => AskForNewFolder(keys))];
        destinations.AddRange(folders.InNameOrder.Select(folder => new DropdownOption(folder.Name, null, Enabled: folder != folderHoldingAll, () => edits.Move(keys, folder.Id))));

        List<DropdownOption> options = [DropdownOption.Opening(label, destinations)];
        if (holdingFolders.Count > 0)
        {
            options.Add(new DropdownOption(holdingFolders.Count == 1 ? $"Remove from {holdingFolders[0].Name}" : RemoveFromSeveralLabel, null, Enabled: true, () => edits.Move(keys, null)));
        }

        return options;
    }

    public IReadOnlyList<DropdownOption> OptionsForHeading(Guid folderId) =>
    [
        NewFolderOption(),
        new DropdownOption(RenameLabel, null, Enabled: true, () => AskForRename(folderId)),
        new DropdownOption(DeleteLabel, null, Enabled: true, () => edits.Delete(folderId)) { TooltipText = "Items are unassigned" },
        .. OpenAndCloseOptions(),
    ];

    public IReadOnlyList<DropdownOption> OptionsForEmptySpace() => [NewFolderOption(), .. OpenAndCloseOptions()];

    private DropdownOption NewFolderOption() => new(NewFolderLabel, null, Enabled: true, () => AskForNewFolder([]));

    private IReadOnlyList<DropdownOption> OpenAndCloseOptions()
    {
        List<DropdownOption> options = [];
        if (view.HasClosedFolder)
        {
            options.Add(new DropdownOption(OpenAllLabel, null, Enabled: true, view.OpenAll));
        }

        if (view.HasOpenFolder)
        {
            options.Add(new DropdownOption(CloseAllLabel, null, Enabled: true, view.CloseAll));
        }

        return options;
    }

    private void AskForNewFolder(IReadOnlyList<TKey> keys) =>
        askForText(new TextEntryRequest("New folder", NamePrompt) { IsSingleLine = true, ProblemOf = name => folders.NameProblem(name) },
            name => view.RevealFolder(edits.Create(name.Trim(), keys)));

    private void AskForRename(Guid folderId)
    {
        if (folders.Find(folderId) is not { } folder)
        {
            return;
        }

        askForText(new TextEntryRequest($"Rename {folder.Name}", NamePrompt, folder.Name) { IsSingleLine = true, ProblemOf = name => folders.NameProblem(name, folderId) },
            name =>
            {
                edits.Rename(folderId, name.Trim());
                view.RevealFolder(folderId);
            });
    }
}
