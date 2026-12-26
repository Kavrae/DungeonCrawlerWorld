using Microsoft.Xna.Framework;

namespace Presentation.UI.ColorPalettes;

/// <summary>What an area on the ground means to the player, by the colour of its edge: get out, come in, or ignore it.</summary>
/// <remarks>Orange, magenta and cyan stay apart under every kind of colour blindness; orange beside red or green doesn't. IMPLEMENTATION-NOTES "Aura look".</remarks>
internal static class AreaPalette
{
    public static readonly Color Harmful = new(255, 140, 26);
    public static readonly Color HarmfulUndodgeable = new(230, 30, 130);
    public static readonly Color Beneficial = new(60, 200, 255);
    public static readonly Color NotForYou = new(205, 210, 215);
}
