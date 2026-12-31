using Game.Modules.Actions;
using Game.Modules.Core.Components;
using Presentation.Input;
using UIEngine.Input;

namespace Presentation.UI;

/// <summary>How the map layers read in a details window.</summary>
public static class MapLayerText
{
    /// <summary>What reaching between layers means, and the keys that change the layer aimed at.</summary>
    public static string ReachesTooltip(InputActionMap inputActions)
    {
        const string Meaning = "From any of these layers it can be aimed at the others, wherever you can sense creatures.";
        var keyAbove = inputActions.LongNameOf(GameInputActions.LayerUp);
        var keyBelow = inputActions.LongNameOf(GameInputActions.LayerDown);
        return (keyAbove.Length > 0, keyBelow.Length > 0) switch
        {
            (true, true) => $"{Meaning} {keyAbove} and {keyBelow} change the layer you aim at.",
            (true, false) => $"{Meaning} {keyAbove} aims at the layer above.",
            (false, true) => $"{Meaning} {keyBelow} aims at the layer below.",
            _ => Meaning,
        };
    }

    public static string NameOf(MapLayer layer) => layer == MapLayer.UnderGround ? "Underground" : layer.ToString();

    /// <summary>"Reaches: Ground, Flying", the layers targeting reaches between; null when it stays on its user's own.</summary>
    public static string? Reaches(TargetingSpec targeting) =>
        targeting.CrossLayers == MapLayers.None ? null : $"Reaches: {string.Join(", ", targeting.CrossLayers.InOrder().Select(NameOf))}";
}
