using Microsoft.Xna.Framework;
using Presentation.UI;
using Presentation.UI.Details;
using SpriteFormat;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;
using Workshop.Sprites;

namespace Builders.Sprites;

/// <summary>Sprite Details: a sprite's details from its record alone, about its selected cell, built by SpriteDetailsContent a section at a time, under a choice of the footprint its placement is previewed on.</summary>
/// <remarks>The host is WrapContent and tiles its children vertically; every row is built against the width Configure is given. The footprint chosen is kept while the IDE runs.</remarks>
public sealed class SpriteDetailsWindow(ElementServices services, SpriteCellDrawer drawer, EffectTextNames names)
    : Window(services)
{
    private const float FootprintRowHeight = 26f;
    private const float FootprintLabelWidth = 90f;
    private const float FootprintChoiceWidth = 100f;
    private const float SetPivotButtonWidth = 90f;

    private bool _settingPivot;

    private static readonly string[] FootprintOptions = ["1x1", "2x2", "3x3"];

    private static int _footprintTiles = 1;

    private readonly SpriteDetailsContent _content = new(services, drawer, names);

    private bool _configured;
    private float _contentWidth;
    private bool _childrenReady;

    /// <summary>The cell shown; null when the sprite holds none.</summary>
    public SpriteCellSelection? Selected => _content.Selected;

    /// <summary>Shows entry about selected (its first cell when selected names none) with every row built to contentWidth -- safe before the first Initialize (the build waits for it) and after (rebuilds at once).</summary>
    /// <param name="cellChosen">Called with the cell an arrow chose; null hides the arrows.</param>
    /// <param name="pivotPicked">Called, while Set pivot is pressed in, with the part and the pixel of its cell a click on the placement preview picked; null hides Set pivot.</param>
    public void Configure(SpriteManifestEntry entry, float contentWidth, SpriteCellSelection? selected = null, Action<SpriteCellSelection>? cellChosen = null, Action<int, int, int>? pivotPicked = null)
    {
        _content.Configure(entry, selected);
        _content.CellChosen = cellChosen;
        _content.PivotPicked = pivotPicked;
        _content.IsSettingPivot = _settingPivot && pivotPicked is not null;
        _configured = true;
        _contentWidth = contentWidth;

        if (_childrenReady)
        {
            Rebuild();
        }
    }

    protected override void OnChildrenInitialized()
    {
        base.OnChildrenInitialized();
        _childrenReady = true;

        Rebuild();
    }

    private void Rebuild()
    {
        ElementPoolService.CloseAllChildren(this);

        if (!_configured)
        {
            return;
        }

        var width = _contentWidth - ContentPadding.X * 2;
        BuildFootprintRow(width);
        _content.FootprintTiles = _footprintTiles;
        _content.Refresh();
        var column = new DetailsColumn(DetailsMode.Advanced, static stat => LineStyle.Of(stat), []);
        foreach (var section in DetailsSections.InOrder)
        {
            _content.Build(section, this, width, column);
        }
    }

    private void BuildFootprintRow(float width)
    {
        var row = ElementPoolService.CreateElement<Window>(this, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = new Vector2(width, FootprintRowHeight), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
        });
        row.ContentPadding = Vector2.Zero;

        var label = ElementPoolService.CreateElement<TextWindow>(row, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = new Vector2(FootprintLabelWidth, FootprintRowHeight), DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Text = new TextOptions { Text = "Footprint", TextColor = WindowPalette.BodyTextColor },
        });
        row.AddChild(label);

        var choice = ElementPoolService.CreateElement<DropdownField>(row, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(FootprintLabelWidth, 0f), Size = new Vector2(FootprintChoiceWidth, FootprintRowHeight), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true },
        });
        choice.SetOptions([.. FootprintOptions], _footprintTiles - 1);
        if (_content.PivotPicked is not null)
        {
            var setPivot = ElementPoolService.CreateElement<Button>(row, new ElementOptions
            {
                Layout = new ElementLayoutOptions { RelativePosition = new Vector2(Math.Max(FootprintLabelWidth + FootprintChoiceWidth + 8f, width - SetPivotButtonWidth), 0f), Size = new Vector2(SetPivotButtonWidth, FootprintRowHeight), DisplayMode = ElementDisplayMode.Fixed },
            });
            setPivot.SetText("Set pivot");
            setPivot.IsSelected = _settingPivot;
            setPivot.TooltipText = "While pressed in, a click on a piece in the placement preview below sets its part's pivot there: the pixel that stands on the centre of the footprint's bottom edge. Needs Pixels per tile.";
            setPivot.Clicked += _ =>
            {
                _settingPivot = !_settingPivot;
                setPivot.IsSelected = _settingPivot;
                _content.IsSettingPivot = _settingPivot;
                if (_content.PlacementPreview is { } shown)
                {
                    shown.IsSettingPivot = _settingPivot;
                }
            };
            row.AddChild(setPivot);
        }

        choice.TooltipText = "The footprint the placement is previewed on: a larger one shrinks the sprite to fit, as the game does";
        choice.SelectionChanged += index =>
        {
            if (index + 1 == _footprintTiles)
            {
                return;
            }

            _footprintTiles = index + 1;
            _content.FootprintTiles = _footprintTiles;
            if (_content.PlacementPreview is { } preview)
            {
                preview.FootprintTiles = _footprintTiles;
            }
        };
        row.AddChild(choice);
        AddChild(row);
    }
}
