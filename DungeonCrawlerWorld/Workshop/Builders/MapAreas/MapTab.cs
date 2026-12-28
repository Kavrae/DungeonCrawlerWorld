using Builders.Browsing;
using Builders.Editing;
using Builders.Palettes;
using Builders.References;
using Game.Areas;
using Game.Content;
using Game.Tags;
using Microsoft.Xna.Framework;
using UIEngine.Input;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;
using UIEngine.UI.Filtering;
using Workshop;

namespace Builders.MapAreas;

/// <summary>The Map tab: every area, palette and fixed placement, the selected area shown as the game builds it (MapPreviewWindow), the selected record's details (MapDetailsWindow) with the hovered cell's under them (CellDetailsWindow), and what it uses and is used by -- read-only.</summary>
/// <remarks>
/// Its preview is wider than the other tabs', so a 32x32 area fits whole at the map's middle zoom. The preview and details
/// titles name the kind selected (Area, Palette, Placement). Cell Details sits under the details pane in the third
/// column, shown while the record has a map; the pointer is followed by an input handler registered while the tab is
/// open, for its readout.
/// </remarks>
public sealed class MapTab : RecordBrowserTab<MapContentRecord, MapPreviewWindow>
{
    public const string TabTitle = "Map";
    public const string CellDetailsTitle = "Cell Details";

    private const float MapPreviewWidth = 720f;
    private const float CellDetailsGap = 8f;

    private readonly ContentWorkspace _workspace;
    private IReadOnlyList<MapContentRecord> _records;
    private int _recordsSessionVersion;

    private WorkshopTabContext? _context;
    private CellDetailsWindow? _cellDetailsWindow;

    public MapTab(ContentWorkspace workspace)
    {
        _workspace = workspace;
        _records = MapContentRecord.AllIn(workspace.Session.Catalogs.Areas);
        _recordsSessionVersion = workspace.SessionVersion;
        workspace.SessionReplaced += Reopen;
    }

    private AreaCatalog Areas => _workspace.Session.Catalogs.Areas;

    private ContentReferenceIndex References => _workspace.References;

    private ContentOrigins Origins => _workspace.Origins;

    private IReadOnlyList<MapContentRecord> Records
    {
        get
        {
            if (_recordsSessionVersion != _workspace.SessionVersion)
            {
                _recordsSessionVersion = _workspace.SessionVersion;
                _records = MapContentRecord.AllIn(Areas);
            }

            return _records;
        }
    }

    public override string Title => TabTitle;

    protected override string BrowserTitle => $"Map ({Areas.Areas.Count} areas)";

    protected override string SearchGhostText => "Search areas";

    protected override string PreviewTitle => "Area";

    protected override float PreviewWidth => MapPreviewWidth;

    protected override IEnumerable<MapContentRecord> AllRecords => Records;

    protected override Guid IdOf(MapContentRecord record) => record.Id;

    protected override IReadOnlyList<RecordBrowserSection<MapContentRecord>> BuildSections(string search) =>
        MapBrowserSections.Build(Records, Areas, search, _workspace.Session.Catalogs.GameplayTags);

    /// <summary>Kind (Area, Palette, Placement: any of), an area's Tags (all of), then Source.</summary>
    protected override IReadOnlyList<ListFilterGroup<MapContentRecord>> FilterGroups =>
    [
        RecordFilterGroups.OneOf<MapContentRecord>("kind", "Kind", KindsInOrder, static record => KindOf(record)),
        RecordFilterGroups.Tags<MapContentRecord>(_workspace.Types, GameTagDomains.Area, static record => record.Tags),
        RecordFilterGroups.Source(Records, record => Origins.ModOf(TableOf(record), record.Id)),
    ];

    private static readonly IReadOnlyList<string> KindsInOrder = ["Area", "Palette", "Placement"];

    private static string KindOf(MapContentRecord record) => record.Kind switch
    {
        ContentRecordKind.Area => "Area",
        ContentRecordKind.AreaPalette => "Palette",
        _ => "Placement",
    };

    private static string TableOf(MapContentRecord record) => record.Kind switch
    {
        ContentRecordKind.Area => GameContent.AreasTable,
        ContentRecordKind.AreaPalette => GameContent.AreaPalettesTable,
        _ => GameContent.AreaPlacementsTable,
    };

    protected override string RecordsNoun => "map records";

    protected override RecordRowAppearance AppearanceOf(MapContentRecord record) => record.Kind switch
    {
        ContentRecordKind.Area => new(Origins.Label(GameContent.AreasTable, record.Id, record.Name), null, "#", BuildersPalette.MapRecordSymbol),
        ContentRecordKind.AreaPalette => new(Origins.Label(GameContent.AreaPalettesTable, record.Id, record.Name), null, "%", BuildersPalette.MapRecordSymbol),
        _ => new(Origins.Label(GameContent.AreaPlacementsTable, record.Id, record.Name), null, "+", BuildersPalette.MapRecordSymbol),
    };

    protected override string PreviewTitleFor(MapContentRecord record) => record.Kind switch
    {
        ContentRecordKind.Area => "Area",
        ContentRecordKind.AreaPalette => "Palette",
        _ => "Placement",
    };

    protected override string DetailsTitleFor(MapContentRecord record) => $"{PreviewTitleFor(record)} Details";

    protected override void ShowInPreview(MapPreviewWindow preview, MapContentRecord record, float contentWidth) =>
        preview.Configure(record, contentWidth);

    protected override string DetailsTitle => "Details";

    protected override bool HasDetails => true;

    protected override Window? CreateDetailsWindow(ElementPoolService elementPool, ElementOptions options) =>
        elementPool.CreateElement<MapDetailsWindow>(null, options);

    protected override void ShowInDetails(Window details, MapContentRecord record, float contentWidth) =>
        ((MapDetailsWindow)details).Configure(record, contentWidth);

    protected override IReadOnlyList<WorkshopRelatedRecord> UsesOf(MapContentRecord record) =>
        ContentLinks.UsesOf(References, record.Kind, record.Id);

    protected override IReadOnlyList<WorkshopRelatedRecord> UsedByOf(MapContentRecord record) =>
        ContentLinks.UsedByOf(References, record.Kind, record.Id);

    protected override void OnOpened(WorkshopTabContext context)
    {
        _context = context;
        context.AddInputHandler(new PointerFollower(this));

        var cellDetails = context.UiEngine.ElementPoolService.CreateElement<CellDetailsWindow>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
            Layout = new ElementLayoutOptions { RelativePosition = CellDetailsPosition(), MaximumSize = new Vector2(DetailsWidth, 1000f), DisplayMode = ElementDisplayMode.WrapContent },
            Chrome = new ElementChromeOptions { ShowTitle = true, TitleText = CellDetailsTitle, ShowBorder = true, CanUserFocus = true },
            Content = new ElementContentOptions { ContentColor = WindowPalette.PanelBackgroundColor },
        });
        cellDetails.Configure(DetailsWidth);
        cellDetails.Initialize();
        context.Layers.Add(UiLayer.Base, cellDetails);
        _cellDetailsWindow = cellDetails;
        PreviewWindow.CellDetails = cellDetails;
        PreviewWindow.Details = DetailsWindow as MapDetailsWindow;
    }

    /// <summary>Cell Details is shown only for a record with a map: an area or a placement; the details pane, just rebuilt, is told what the preview shows.</summary>
    protected override void OnSelected(MapContentRecord record)
    {
        if (_cellDetailsWindow is { } cellDetails)
        {
            cellDetails.IsVisible = record.Kind != ContentRecordKind.AreaPalette;
        }

        PreviewWindow.PublishShownBuild();
    }

    /// <summary>Keeps Cell Details right under the details pane, however tall that grows.</summary>
    protected override void OnUpdate(GameTime gameTime)
    {
        if (_cellDetailsWindow is { } cellDetails && cellDetails.RelativePosition != CellDetailsPosition())
        {
            cellDetails.SetRelativePosition(CellDetailsPosition());
        }
    }

    /// <summary>The preview's map is as tall as the area leaves room for, so a new area builds it again.</summary>
    protected override void OnResized(Rectangle area) => PreviewWindow.Refit();

    protected override void OnClosing()
    {
        PreviewWindow.CellDetails = null;
        PreviewWindow.Details = null;
        if (_cellDetailsWindow is { } cellDetails && _context is { } context)
        {
            context.Layers.Remove(UiLayer.Base, cellDetails);
            cellDetails.Close();
        }

        _cellDetailsWindow = null;
    }

    private Vector2 CellDetailsPosition() =>
        DetailsWindow is { } details
            ? new Vector2(details.RelativePosition.X, details.RelativePosition.Y + details.CurrentSize.Y + CellDetailsGap)
            : Vector2.Zero;

    /// <summary>Hands the pointer to the preview every frame, for the hover readout.</summary>
    private sealed class PointerFollower(MapTab tab) : IUiInputHandler
    {
        public void OnPointerUpdate(Element? hoveredElement, Point position, bool isInteractionInProgress) =>
            tab.PreviewWindow.TrackPointer(hoveredElement, position);
    }
}
