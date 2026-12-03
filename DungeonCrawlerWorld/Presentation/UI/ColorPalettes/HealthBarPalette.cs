using Microsoft.Xna.Framework;

namespace Presentation.UI.ColorPalettes;

/// <summary>Health-bar color logic shared by MapRenderer's per-entity bars and the HUD health bar (PlayerResourceBarContent), so both render identically.</summary>
internal static class HealthBarPalette
{
    public static readonly Color OutlineColor = Color.Black;

    /// <summary>The regeneration rate in the HUD bar's hover popup.</summary>
    public static readonly Color RegenerationTextColor = Color.LimeGreen;

    /// <summary>Health and healing in text: the bar's colour at full health, lightened so it reads on the dark panels.</summary>
    public static readonly Color TextColor = Color.Lerp(FractionColor(1f), Color.White, 0.45f);

    /// <summary>Green at full health, yellow at half, red at empty -- two linear segments (100%-50% and 50%-0%) rather than one 100%-0% lerp, so the midpoint lands exactly on yellow instead of a muddy green-red blend.</summary>
    public static Color FractionColor(float healthFraction) =>
        healthFraction >= 0.5f
            ? Color.Lerp(Color.Yellow, Color.Green, (healthFraction - 0.5f) / 0.5f)
            : Color.Lerp(Color.Red, Color.Yellow, healthFraction / 0.5f);
}
