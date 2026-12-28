using Engine.Math;
using Game.Modules.ItemPiles;
using Game.Views;

namespace Presentation.UI;

/// <summary>What an armed drop is over: a container it would go into reads "Add" at the cursor, and a shop it would open a trade with "Trade"; either is lit green, or red where it would refuse, and always red is what an item label names when the drop would go into something else on its tile. Refused there or on the ground, the cursor says why.</summary>
/// <remarks>
/// The armed drop's side of what a drag over a container shows (MapDropHandler), so a menu Drop and a drag look the same before
/// they land. Driven by ActionTargetingController.ArmedDropHovered every update while a drop is armed, held or not; it clears
/// only the highlight it set itself, so it never takes away a drag's.
/// </remarks>
public sealed class ArmedDropHover
{
    private readonly IMapViewQuery _mapView;
    private readonly MapViewState _mapViewState;
    private readonly DropCursorText _dropCursorText;
    private readonly ActionTargetingController _actionTargeting;
    private bool _setsHighlight;

    public ArmedDropHover(IMapViewQuery mapView, MapViewState mapViewState, DropCursorText dropCursorText, ActionTargetingController actionTargeting)
    {
        _mapView = mapView;
        _mapViewState = mapViewState;
        _dropCursorText = dropCursorText;
        _actionTargeting = actionTargeting;
        actionTargeting.ArmedDropHovered += OnArmedDropHovered;
        actionTargeting.ArmedDropChanged += OnArmedDropChanged;
    }

    private void OnArmedDropHovered(Vector3Int? hoveredTile)
    {
        if (_actionTargeting.RefusedDropEntityId is { } refusedEntityId)
        {
            _mapViewState.ContainerDropHighlight = (refusedEntityId, false);
            _setsHighlight = true;
            _dropCursorText.SetArmedDropTarget(DropCursorText.DropText, DropRefusalText.CantGoHere);
            return;
        }

        if (_actionTargeting.AimedDrop is null || hoveredTile is not { } tile)
        {
            ClearOwnHighlight();
            _dropCursorText.SetArmedDropTarget(DropCursorText.DropText, _actionTargeting.AimedDropLayerRefusalText);
            return;
        }

        var receiver = _mapView.FindDropReceiverAt(tile, out var containerEntityId);
        var refusal = _actionTargeting.WhyNotPutAimedDropDown(tile);
        if (receiver == DropReceiverKind.Ground)
        {
            ClearOwnHighlight();
            _dropCursorText.SetArmedDropTarget(DropCursorText.DropText, refusal);
            return;
        }

        _mapViewState.ContainerDropHighlight = (containerEntityId, refusal is null);
        _setsHighlight = true;
        _dropCursorText.SetArmedDropTarget(receiver == DropReceiverKind.Shop ? DropCursorText.TradeText : DropCursorText.AddText, refusal);
    }

    private void OnArmedDropChanged()
    {
        if (_actionTargeting.AimedDrop is null)
        {
            ClearOwnHighlight();
        }
    }

    private void ClearOwnHighlight()
    {
        if (!_setsHighlight)
        {
            return;
        }

        _mapViewState.ContainerDropHighlight = null;
        _setsHighlight = false;
    }
}
