using System.Text;
using Engine.Math;
using Game.Modules.Containers;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.ItemPiles;
using Game.Views;
using Microsoft.Xna.Framework;
using Presentation.UI;
using Presentation.UI.Chrome;
using Presentation.UI.ColorPalettes;
using UIEngine.Fonts;
using UIEngine.Rendering;
using UIEngine.TileMaps;

namespace Presentation.MapRendering;

/// <summary>The names of what lies on the ground, over every item pile, lootable corpse and opened chest the player sees while the labels are asked for (Left Alt held); a click on one acts on what it names.</summary>
/// <remarks>
/// Laid out once a frame while shown, nearest the bottom of the screen first, each pushed up until it is clear of those below,
/// so no two overlap. The words are built when what an entity holds changes. A chest not opened yet gets no label: what it holds isn't known.
/// </remarks>
public sealed class MapItemLabels
{
    private const int HorizontalPadding = 6;
    private const int VerticalPadding = 2;
    private const int GapBetweenLabels = 2;

    private readonly IMapViewQuery _mapView;
    private readonly MapViewState _mapViewState;
    private readonly TileMapCamera _camera;
    private readonly InventoryView _inventoryView;
    private readonly CurrencyView _currencyView;
    private readonly ItemCatalog _itemCatalog;
    private readonly FontStashTextMeasurer _fontMeasurer;
    private readonly int _labelHeight;

    private TileRegion _grid = new();
    private readonly List<ItemLabel> _labels = [];
    private readonly List<InventoryItemStackComponent> _stacks = [];
    private readonly Dictionary<int, LabelText> _textByEntityId = [];

    public MapItemLabels(IMapViewQuery mapView, MapViewState mapViewState, TileMapCamera camera, InventoryView inventoryView, CurrencyView currencyView, ItemCatalog itemCatalog, FontService fontService)
    {
        _mapView = mapView;
        _mapViewState = mapViewState;
        _camera = camera;
        _inventoryView = inventoryView;
        _currencyView = currencyView;
        _itemCatalog = itemCatalog;
        _fontMeasurer = fontService.GetTextMeasurer(fontService.GetFont(GameFontChrome.MapItemLabelFontSize));
        _labelHeight = _fontMeasurer.Font.LineHeight + VerticalPadding * 2;
    }

    /// <summary>The labels as last laid out, in the map view's own coordinates; empty while they aren't shown.</summary>
    internal IReadOnlyList<ItemLabel> Labels => _labels;

    /// <summary>Lays the labels out for this frame, or takes them away.</summary>
    public void Update(bool isShown)
    {
        _labels.Clear();
        if (!isShown)
        {
            _textByEntityId.Clear();
            return;
        }

        var mapLayer = _mapViewState.CurrentMapLayer;
        _grid = _camera.GridRegionWith(TileOverscan.None);
        foreach (var cell in _mapView.GetOccupiedCellsIn(_grid.MinX, _grid.MinY, _grid.MaxXExclusive, _grid.MaxYExclusive, mapLayer))
        {
            if (!_grid.Contains(cell.Position.X, cell.Position.Y))
            {
                continue;
            }

            foreach (var entityId in cell.Occupants)
            {
                if (IsLabelled(entityId, cell.Position, out var occupant))
                {
                    _labels.Add(LabelOver(entityId, occupant));
                }
            }
        }

        _labels.Sort(static (first, second) =>
        {
            var byBottom = second.Area.Bottom.CompareTo(first.Area.Bottom);
            return byBottom != 0 ? byBottom : first.Area.X.CompareTo(second.Area.X);
        });

        for (var index = 1; index < _labels.Count; index++)
        {
            _labels[index] = _labels[index] with { Area = PushedClear(_labels[index].Area, index) };
        }
    }

    /// <summary>What the label under pointInView names; false when there is none there, or what it names has gone since the labels were laid out.</summary>
    public bool TryGetEntityAt(Point pointInView, out int entityId, out OccupantView occupant)
    {
        foreach (var label in _labels)
        {
            if (label.Area.Contains(pointInView))
            {
                entityId = label.EntityId;
                return _mapView.TryGetOccupant(entityId, out occupant) && _mapViewState.Sight.CanSee(entityId);
            }
        }

        entityId = -1;
        occupant = default;
        return false;
    }

    /// <summary>Whether a drop on tile goes into entityId (IMapViewQuery.FindDropReceiverAt), not into something else there.</summary>
    public bool TakesDrop(int entityId, Vector3Int tile) =>
        _mapView.FindDropReceiverAt(tile, out var receiverEntityId) == DropReceiverKind.Container && receiverEntityId == entityId;

    /// <param name="pointerInView">Where the pointer is, to light the label under it; null when it isn't over the map.</param>
    public void Draw(SpriteEffectBatch batch, Point? pointerInView)
    {
        foreach (var label in _labels)
        {
            var isHovered = pointerInView is { } pointer && label.Area.Contains(pointer);
            batch.FillRectangle(label.Area, isHovered ? MapPointerPalette.HoveredItemLabelBackgroundColor : MapPointerPalette.ItemLabelBackgroundColor, SpriteDrawStyle.Plain);
            LabelRenderer.DrawTextCentered(batch, _fontMeasurer, label.Text, new Vector2(label.Area.X, label.Area.Y), new Vector2(label.Area.Width, label.Area.Height), MapPointerPalette.ItemLabelTextColor);
        }
    }

    /// <summary>Whether entityId, standing from tile, is a pile, a corpse or an opened chest holding something, that the player sees.</summary>
    private bool IsLabelled(int entityId, Vector3Int tile, out OccupantView occupant)
    {
        if (!_mapView.TryGetOccupant(entityId, out occupant) || occupant.Position != tile ||
            (!occupant.IsDead && _mapView.GetBlockingEntityId(tile) == entityId && !_mapView.HasBeenOpened(entityId)) || !_mapViewState.Sight.CanSee(entityId))
        {
            return false;
        }

        var interaction = _mapView.GetInteraction(entityId);
        return interaction is { WindowKind: ContainerWindowKind.Loot, HoldsAnything: true };
    }

    private ItemLabel LabelOver(int entityId, OccupantView occupant)
    {
        var text = TextOf(entityId);
        var footprint = _camera.FootprintOnScreen(new Point(occupant.Position.X, occupant.Position.Y), new Point(occupant.Size.X, occupant.Size.Y));
        var width = (int)MathF.Ceiling(text.Width) + HorizontalPadding * 2;
        return new ItemLabel(entityId, text.Text, new Rectangle((int)(footprint.TopLeft.X + (footprint.Size.X - width) / 2f), (int)footprint.TopLeft.Y - _labelHeight, width, _labelHeight));
    }

    /// <summary>area moved up until it overlaps none of the first placedCount labels.</summary>
    private Rectangle PushedClear(Rectangle area, int placedCount)
    {
        for (var index = 0; index < placedCount; index++)
        {
            var placed = _labels[index].Area;
            if (area.X < placed.Right && placed.X < area.Right && area.Y < placed.Bottom + GapBetweenLabels && placed.Y < area.Bottom + GapBetweenLabels)
            {
                area.Y = placed.Y - GapBetweenLabels - area.Height;
                index = -1;
            }
        }

        return area;
    }

    private LabelText TextOf(int entityId)
    {
        var version = _inventoryView.GetVersion(entityId);
        _currencyView.TryGetCurrency(entityId, out var currency);
        if (_textByEntityId.TryGetValue(entityId, out var known) && known.InventoryVersion == version && known.Gold == currency.Gold && known.Credits == currency.Credits)
        {
            return known;
        }

        _stacks.Clear();
        _inventoryView.CopyStacks(entityId, _stacks);
        var text = Describe(_itemCatalog, _stacks, currency.Gold, currency.Credits);
        var described = new LabelText(version, currency.Gold, currency.Credits, text, _fontMeasurer.MeasureWidth(text));
        _textByEntityId[entityId] = described;
        return described;
    }

    /// <summary>The first thing held, by name and count, and how many other kinds there are: "Health Potion x3", "Gold x25 +2 more".</summary>
    internal static string Describe(ItemCatalog itemCatalog, List<InventoryItemStackComponent> stacks, int gold, int credits)
    {
        var quantityByName = new List<(string Name, int Quantity)>();
        foreach (var stack in stacks)
        {
            if (InventoryQueries.TryResolveEffectiveItem(itemCatalog, stack, out var item))
            {
                AddQuantity(quantityByName, item.Name, stack.Quantity);
            }
        }

        if (gold > 0)
        {
            AddQuantity(quantityByName, "Gold", gold);
        }

        if (credits > 0)
        {
            AddQuantity(quantityByName, "Credits", credits);
        }

        if (quantityByName.Count == 0)
        {
            return "Loot";
        }

        var (firstName, firstQuantity) = quantityByName[0];
        var text = new StringBuilder(firstName);
        if (firstQuantity > 1)
        {
            text.Append(" x").Append(firstQuantity);
        }

        if (quantityByName.Count > 1)
        {
            text.Append(" +").Append(quantityByName.Count - 1).Append(" more");
        }

        return text.ToString();
    }

    private static void AddQuantity(List<(string Name, int Quantity)> quantityByName, string name, int quantity)
    {
        for (var index = 0; index < quantityByName.Count; index++)
        {
            if (quantityByName[index].Name == name)
            {
                quantityByName[index] = (name, quantityByName[index].Quantity + quantity);
                return;
            }
        }

        quantityByName.Add((name, quantity));
    }

    /// <summary>One label where it is drawn, in the map view's own coordinates.</summary>
    internal readonly record struct ItemLabel(int EntityId, string Text, Rectangle Area);

    private readonly record struct LabelText(uint InventoryVersion, int Gold, int Credits, string Text, float Width);
}
