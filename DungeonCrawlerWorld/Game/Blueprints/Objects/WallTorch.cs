using Game.Content;
using Game.Modules.Auras;
using Game.Modules.Core.Components;
using Microsoft.Xna.Framework;

namespace Game.Blueprints.Objects;

/// <summary>A torch fixed to a wall, standing on the floor tile in front of it and lighting the room it faces.</summary>
/// <remarks>
/// IMPLEMENTATION-NOTES "Field of view and darkness": a fixture on the floor, not on the wall, so its light spreads from the
/// floor tile and walls stop it as they stop every aura -- it lights its own side of the wall and never the other. Placed
/// by an area's fixed placements. Non-blocking and not Tiny, so it is walked past and never marked by Target mode.
/// Something hung on a wall itself is its own feature (TODO "Wall-mounted items").
/// </remarks>
public static class WallTorch
{
    public static readonly Guid Id = new("d9f6a1c4-8b2e-4f3a-9c1d-00000000012a");

    public const string Name = "Wall Torch";

    private const string Description = "A torch fixed to the wall, its flame pushing back the dark.";

    /// <summary>Full light at the torch, half three tiles out and a sixth five tiles out (LightFalloff over WallTorchLightSize and the aura's light extension).</summary>
    private const ushort WallTorchLightPower = 8;

    private const byte WallTorchLightSize = 5;

    public static readonly BlueprintDefinition Definition = new(Id, Name)
    {
        NonBlocking = NonBlockingKind.None,
        Auras = [new AuraGrant(BuiltInAuraIds.TorchLight, WallTorchLightPower, WallTorchLightSize)],
        Appearance = new() { Name = Name, Description = Description, Glyph = "!", GlyphColor = Color.Orange, SpriteId = BuiltInSpriteIds.WallTorch },
    };
}
