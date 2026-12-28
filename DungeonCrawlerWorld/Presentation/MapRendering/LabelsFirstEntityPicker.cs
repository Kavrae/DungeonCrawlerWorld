using Microsoft.Xna.Framework;

namespace Presentation.MapRendering;

/// <summary>Picks what the item label under the pointer names, else what entityPicker finds there: a label is drawn over every sprite.</summary>
/// <remarks>A label's pick is on the tile its entity stands from, whatever is asked for: a label only ever names something that can be opened or dropped into. A drop on it goes into what it names or is refused (MapEntityPick.RefusesDrop), never into something else on that tile.</remarks>
internal sealed class LabelsFirstEntityPicker(MapItemLabels itemLabels, IMapEntityPicker entityPicker) : IMapEntityPicker
{
    public bool TryPick(Point pointerPosition, Vector2 viewPosition, int mapLayer, MapPickTarget target, out MapEntityPick pick)
    {
        var pointInView = new Point((int)(pointerPosition.X - viewPosition.X), (int)(pointerPosition.Y - viewPosition.Y));
        if (itemLabels.TryGetEntityAt(pointInView, out var entityId, out var occupant))
        {
            pick = new MapEntityPick(entityId, occupant.Position, new Point(occupant.Position.X, occupant.Position.Y), occupant.Size)
            {
                IsOnItemLabel = true,
                RefusesDrop = target == MapPickTarget.DropReceiver && !itemLabels.TakesDrop(entityId, occupant.Position),
            };
            return true;
        }

        return entityPicker.TryPick(pointerPosition, viewPosition, mapLayer, target, out pick);
    }
}
