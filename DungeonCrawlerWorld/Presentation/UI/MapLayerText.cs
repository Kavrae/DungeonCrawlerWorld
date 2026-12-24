using Game.Modules.Actions;
using Game.Modules.Core.Components;

namespace Presentation.UI;

/// <summary>How the map layers read in a details window.</summary>
public static class MapLayerText
{
    public const string ReachesTooltip = "From any of these layers it can be aimed at the others, wherever you can sense creatures. Page Up and Page Down change the layer you aim at.";

    public static string NameOf(MapLayer layer) => layer == MapLayer.UnderGround ? "Underground" : layer.ToString();

    /// <summary>"Reaches: Ground, Flying", the layers targeting reaches between; null when it stays on its user's own.</summary>
    public static string? Reaches(TargetingSpec targeting) =>
        targeting.CrossLayers == MapLayers.None ? null : $"Reaches: {string.Join(", ", targeting.CrossLayers.InOrder().Select(NameOf))}";
}
