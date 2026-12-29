using Engine.Math;

namespace Presentation.UI;

/// <summary>What a click of the Move button on the map does, decided by MapWindow.DecideClick.</summary>
public enum MapClickKind : byte
{
    /// <summary>Nothing, or something else has the click: an armed action or drop takes it.</summary>
    None,

    /// <summary>Selects what is there for the inspector.</summary>
    Inspect,

    /// <summary>Walks to the tile of ground, past any creature or item there; refused (IsRefused) when the tile is blocked.</summary>
    ForceMove,

    /// <summary>Walks to the tile of ground.</summary>
    Walk,

    /// <summary>Opens the entity's items, walking there first when it is out of reach.</summary>
    OpenContainer,

    /// <summary>Attacks the creature, or walks up to it when the player has nothing to attack it with.</summary>
    AttackOrWalkUpTo,

    /// <summary>Nothing: the map shows another layer than the player's, where they can only look. Always refused (IsRefused).</summary>
    OnAnotherLayer,

    /// <summary>Attacks the entity from where the player stands, if it can be attacked.</summary>
    AttackInPlace,
}

/// <summary>What a click of the Move button at one place on the map does, with the modifier keys it was asked for.</summary>
/// <remarks>The press and the click carry it out and the cursor text says it, so the word always matches what happens.</remarks>
/// <param name="Tile">Where it goes: the entity's tile, else the tile of ground.</param>
/// <param name="EntityId">What it is about, or -1.</param>
/// <param name="Text">The word shown at the cursor, or null for a click that needs none.</param>
/// <param name="IsRefused">Whether the click is refused, saying Text: the refusal cursor shows.</param>
public readonly record struct MapClickAction(MapClickKind Kind, Vector3Int Tile = default, int EntityId = -1, string? Text = null, bool IsRefused = false);
