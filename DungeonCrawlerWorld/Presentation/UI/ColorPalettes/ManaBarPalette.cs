using Microsoft.Xna.Framework;

namespace Presentation.UI.ColorPalettes;

/// <summary>Mana-bar color logic, mirroring HealthBarPalette's shape exactly -- shared by any future per-tile mana bar and the HUD mana bar (PlayerResourceBarContent). Sky blue at full mana, fading to dark blue at empty -- a single lerp (not HealthBarPalette's two-segment yellow midpoint), since only two named colors were specified for mana.</summary>
internal static class ManaBarPalette
{
    public static readonly Color OutlineColor = Color.Black;

    /// <summary>The regeneration rate in the HUD bar's hover popup.</summary>
    public static readonly Color RegenerationTextColor = Color.LightBlue;

    /// <summary>Mana in text: the bar's colour at full mana.</summary>
    public static readonly Color TextColor = FractionColor(1f);

    public static Color FractionColor(float manaFraction) => Color.Lerp(Color.DarkBlue, Color.SkyBlue, manaFraction);
}
