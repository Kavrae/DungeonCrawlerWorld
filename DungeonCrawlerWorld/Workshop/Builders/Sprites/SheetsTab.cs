using System.Text.Json.Nodes;
using Builders.Browsing;
using Builders.Editing;
using Engine.Content;
using Engine.Tags;
using Microsoft.Xna.Framework;
using Presentation.UI;
using Presentation.UI.Details;
using SpriteFormat;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;
using Workshop.Editing;
using Workshop.Files;
using Workshop.Sprites;

namespace Builders.Sprites;

/// <summary>The Sheets tab: every spritesheet sprites cut their cells from, by path under its folder, its cell size edited in the inspector over the whole sheet cut by its grid (SheetInspectorSource) -- no preview column (ContentEditingTab).</summary>
/// <remarks>
/// <para>
/// A sheet's cell size is every cell's on it: a change re-reads each sprite drawing from it at once (HeldSprites), and Used
/// By lists them. New opens the system's file picker at the folder, for PNGs: each chosen under the folder that no sheet
/// holds becomes a sheet, all of them one undo step; one outside the folder, or already a sheet, is named on the status line
/// and left. A sheet is never disabled, and is deleted only while no sprite draws from it (ContentWorkspace.DeleteRefusal, DisableRefusal).
/// </para>
/// <para>Sheets are presentation content, like sprites: two sheets with one path, or one whose file isn't there, is marked at its path.</para>
/// </remarks>
public sealed class SheetsTab(ContentEditingTable<SpriteSheetRecord> table, ContentEditing editing, IContentInspectorSource inspectorSource, ElementPoolService elementPool, SpriteCellDrawer drawer, SpritesheetFiles files, Func<Guid, int> spritesDrawingFrom, Func<SpriteSheetRecord, float> gameScaleOf)
    : ContentEditingTab<SpriteSheetRecord, Window>(table, editing, inspectorSource, elementPool)
{
    public const string TabTitle = "Sheets";

    public override string Title => TabTitle;

    protected override string SearchGhostText => "Search sheets";

    protected override string PreviewTitle => "Sheet";

    protected override bool HasPreview => false;

    /// <summary>The file picker while it is open; null otherwise.</summary>
    private FileOpenDialog? _fileDialog;

    /// <summary>The "New..." the picker was last opened for, so one waiting is opened for once.</summary>
    private ContentReferencePick? _pickerOpenedFor;

    protected override string SingularName => NewRecords.SingularName;

    protected override string NameKey => NewRecords.NameKey;

    /// <summary>A sheet is its file, so a copy of one would be a second sheet of the same file.</summary>
    protected override bool OffersDuplicate => false;

    /// <summary>A new sheet, named by path: made only here, from the file picker (MadeOnItsTab), so a "New..." on a cell's Sheet opens this tab and its picker.</summary>
    public static ContentNewRecords NewRecords { get; } = new("sheet", SpriteContentCodecs.SheetPathKey, static path => new JsonObject { [SpriteContentCodecs.SheetPathKey] = path }) { MadeOnItsTab = true };

    /// <summary>The folder a sheet's file is in, which it is listed under.</summary>
    public static string HeadingOf(SpriteSheetRecord sheet) => Path.GetDirectoryName(sheet.Path)?.Replace('\\', '/') is { Length: > 0 } folder ? folder : "(top folder)";

    protected override IReadOnlyList<RecordBrowserSection<SpriteSheetRecord>> SectionsOf(IEnumerable<SpriteSheetRecord> definitions, string search)
    {
        var sheets = definitions.ToList();
        IReadOnlyList<string> headings = [.. sheets.Select(HeadingOf).Distinct().Order(StringComparer.Ordinal)];
        return RecordBrowserSections.Build(sheets, headings, HeadingOf, static sheet => $"{sheet.DisplayName} {Path.GetFileName(sheet.Path)}", static _ => GameplayTagSet.Empty, search, Workspace.Session.Catalogs.GameplayTags);
    }

    protected override RecordRowAppearance LookOf(SpriteSheetRecord sheet) => new(sheet.DisplayName, null, "#", WindowPalette.BodyTextColor);

    protected override void ShowDefinition(Window preview, SpriteSheetRecord sheet, float contentWidth)
    {
    }

    /// <summary>The sheet's file on disk: Copy Location puts its full path on the clipboard, Open Location shows it in the system's file browser.</summary>
    protected override IReadOnlyList<RecordCommand> MenuOnlyCommandsFor(ContentRecordDocument<SpriteSheetRecord> document)
    {
        var file = FileOf(document.LastGood);
        var exists = File.Exists(file);
        return
        [
            new RecordCommand("Copy Location", $"Copy {file}", true, () =>
            {
                Clipboard.SetText(file);
                Context.Status.Show($"Copied {file}");
            }),
            new RecordCommand("Open Location", exists ? $"Show {Path.GetFileName(file)} in its folder" : $"{file} isn't there", exists, () => ShowInFileBrowser(file)),
            .. base.MenuOnlyCommandsFor(document),
        ];
    }

    /// <summary>While several are selected: Copy Location puts every one's full path on the clipboard, a line each; Open Location, which shows one file, is disabled.</summary>
    protected override IReadOnlyList<RecordCommand> MenuOnlyCommandsFor(IReadOnlyList<ContentRecordDocument<SpriteSheetRecord>> documents)
    {
        var files = string.Join("\n", documents.Select(document => FileOf(document.LastGood)));
        return
        [
            new RecordCommand("Copy Location", $"Copy the paths of {documents.Count} sheets, a line each", true, () =>
            {
                Clipboard.SetText(files);
                Context.Status.Show($"Copied the paths of {documents.Count} sheets.");
            }),
            .. base.MenuOnlyCommandsFor(documents),
        ];
    }

    /// <summary>The full path of sheet's file, under the spritesheets folder.</summary>
    public string FileOf(SpriteSheetRecord sheet) => Path.GetFullPath(Path.Combine(files.Folder, sheet.Path));

    private void ShowInFileBrowser(string file)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = false });
            }
            else
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.GetDirectoryName(file)!) { UseShellExecute = true });
            }
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            Context.Status.Show($"Couldn't open {Path.GetDirectoryName(file)}: {exception.Message}");
        }
    }

    protected override IDetailsContent DetailsContentOf(SpriteSheetRecord sheet)
    {
        var content = new SheetDetailsContent(ElementServices, drawer, spritesDrawingFrom, gameScaleOf, EffectTextNames.Of(Workspace.Session.Catalogs));
        content.Configure(sheet);
        return content;
    }

    protected override string? NewRecordRefusal => base.NewRecordRefusal ?? (_fileDialog is { IsOpen: true } ? "The file picker is open." : null);

    protected override string? NewRecordTooltip => "Choose PNGs under Spritesheets to add as sheets";

    /// <summary>Opens the file picker at the spritesheets folder, for PNGs; what is chosen is made sheets on a later Update (TakeChosenFiles).</summary>
    protected override ContentRecordDocument<SpriteSheetRecord>? CreateNewRecord()
    {
        _fileDialog = FileOpenDialog.Open("PNG images", "png", files.Folder + Path.DirectorySeparatorChar, allowsMany: true);
        return null;
    }

    /// <summary>Takes what the picker chose; and, once for each "New..." waiting on this tab (a cell's Sheet), opens the picker as New does.</summary>
    protected override void OnUpdate(GameTime gameTime)
    {
        base.OnUpdate(gameTime);
        if (_fileDialog is { } dialog && dialog.TryTakeChosen(out var chosen))
        {
            _fileDialog = null;
            TakeChosenFiles(chosen);
        }

        if (PendingNewPick is { } pick && !ReferenceEquals(pick, _pickerOpenedFor) && _fileDialog is null && NewRecordRefusal is null)
        {
            _pickerOpenedFor = pick;
            CreateNewRecord();
        }
    }

    /// <summary>
    /// Makes a sheet of each file chosen that is under the folder and no sheet holds -- one undo step -- selects the first, and
    /// names on the status line what was left; a "New..." waiting on this tab is then pointed at the first, and goes back to it.
    /// </summary>
    private void TakeChosenFiles(IReadOnlyList<string> chosen)
    {
        var plan = PlanNewSheets(chosen, files, Table.Documents.Select(static document => document.LastGood.Path), Table.DeletedDocuments.Select(static document => document.LastGood.Path));
        var jsons = plan.Paths.Select(path => Table.NewRecordJson(out _, out _, _ => NewRecords.FieldsOf(path))).ToList();
        var made = jsons.Count == 0 ? [] : Table.CreateNew(jsons, jsons.Count == 1 ? $"New sheet {plan.Paths[0]}" : $"New sheets ({jsons.Count})");
        if (made.Count > 0)
        {
            RefreshRows();
            TrySelectRecord(made[0].Id);
        }

        if (plan.Refusals.Count > 0 || made.Count > 0)
        {
            Context.Status.Show(string.Join(" ", [.. made.Count > 0 ? [$"Added {made.Count} sheet(s)."] : Array.Empty<string>(), .. plan.Refusals]));
        }

        if (made.Count > 0 && PendingNewPick is not null)
        {
            ChooseMadeForPick(made[0].Id);
        }
    }

    /// <summary>Of chosen, the sheet paths to add -- under the folder, not held, not a deleted sheet's, each once, in the order chosen -- and a line for each file left.</summary>
    /// <param name="deletedPaths">The paths of sheets deleted and not yet published or saved: master still holds them until then, so a second sheet for one would be two records for one file.</param>
    public static (IReadOnlyList<string> Paths, IReadOnlyList<string> Refusals) PlanNewSheets(IReadOnlyList<string> chosen, SpritesheetFiles files, IEnumerable<string> heldPaths, IEnumerable<string> deletedPaths)
    {
        var held = heldPaths.ToHashSet(SpriteSheetRecord.PathComparer);
        var deleted = deletedPaths.ToHashSet(SpriteSheetRecord.PathComparer);
        var paths = new List<string>();
        var refusals = new List<string>();
        foreach (var file in chosen)
        {
            if (files.SheetPathOf(file) is not { } path)
            {
                refusals.Add($"{Path.GetFileName(file)} isn't under Spritesheets: copy it there first.");
            }
            else if (deleted.Contains(path))
            {
                refusals.Add($"{path} is a deleted sheet's: Restore it rather than adding it again.");
            }
            else if (!held.Add(path))
            {
                refusals.Add($"{path} is a sheet already.");
            }
            else
            {
                paths.Add(path);
            }
        }

        return (paths, refusals);
    }

    /// <summary>A record standing in for one that doesn't decode: its own path when it has one as text, else "Sheet {Guid}".</summary>
    public static string PlaceholderJsonOf(EditableContentRecord record) =>
        new JsonObject
        {
            [ContentTable.IdKey] = ContentGuid.Format(record.Id),
            [SpriteContentCodecs.SheetPathKey] = record.Root[SpriteContentCodecs.SheetPathKey] is JsonValue value && value.TryGetValue<string>(out var path) && path.Length > 0 ? path : $"Sheet {ContentGuid.Format(record.Id)}",
        }.ToJsonString();

    /// <summary>Given every sheet, what is wrong with each against the others and the folder, each an error that keeps it in Drafts: a path another sheet also names, and a path that leaves the folder, names no file or names one that isn't a PNG (SpritesheetFiles.ProblemOf).</summary>
    public static Func<SpriteSheetRecord, IReadOnlyList<ContentFieldProblem>> CrossRecordProblemsOf(IReadOnlyList<SpriteSheetRecord> sheets, SpritesheetFiles files)
    {
        var countsByPath = new Dictionary<string, int>(SpriteSheetRecord.PathComparer);
        foreach (var sheet in sheets)
        {
            countsByPath[sheet.Path] = countsByPath.GetValueOrDefault(sheet.Path) + 1;
        }

        var pathField = ContentPath.Root.Key(SpriteContentCodecs.SheetPathKey);
        return sheet =>
        {
            var problems = new List<ContentFieldProblem>();
            if (countsByPath.GetValueOrDefault(sheet.Path) > 1)
            {
                problems.Add(new ContentFieldProblem(pathField, "Path", $"Another sheet is also {sheet.Path}; each file is one sheet, so delete one of them."));
            }

            if (files.ProblemOf(sheet.Path) is { } fileProblem)
            {
                problems.Add(new ContentFieldProblem(pathField, "Path", fileProblem));
            }

            return problems;
        };
    }
}
