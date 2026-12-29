using UIEngine.UI.Chrome;

namespace Presentation.UI.Chrome;

/// <summary>The game windows' font-size constants -- both fixed point sizes and the per-widget size-fraction multipliers
/// passed to FontService.GetFont -- collected from across Presentation's own windows/content, mirroring FontChrome for
/// the window framework's own. Plain mutable fields for the same reason as FontChrome's.</summary>
public static class GameFontChrome
{
    public static int DiagnosticsWindowFontSize = 12;
    public static int PlayerHealthHoverFontSize = 10;

    /// <summary>Item Details window's own item-name row -- double FontChrome.DefaultFontSize, so the name reads as this window's real heading now that its title bar no longer carries one (see ItemDetailsWindow.BuildNameRow).</summary>
    public static int ItemDetailsNameFontSize = FontChrome.DefaultFontSize * 2;

    /// <summary>MapWindow's own fixed glyph sizes -- the tiny-entity grid, the main glyph at medium zoom, and two escalating "huge" zoom tiers.</summary>
    public static int MapTinyFontSize = 6;
    public static int MapMediumFontSize = 24;
    public static int MapLargeFontSize = 72;
    public static int MapHugeFontSize = 108;

    /// <summary>Double MapTinyFontSize -- legible at a glance without competing with the main glyph. See MapWindow's own up/down layer-occupancy badges.</summary>
    public static int MapBadgeFontSize = MapTinyFontSize * 2;

    /// <summary>Floating text over the map at the game's tile scale; another scale draws it in proportion.</summary>
    public static int FloatingTextFontSize = 14;

    /// <summary>Admin Mode's debug labels over the map (MapDebugOverlay).</summary>
    public static int MapDebugLabelFontSize = 14;

    /// <summary>The names over item piles and lootable corpses (MapItemLabels).</summary>
    public static int MapItemLabelFontSize = 14;

    public static float HotbarSlotGlyphFontFraction = 0.75f;
    public static float HotbarOverlayFontFraction = 0.3f;
    public static float HotbarCountdownFontFraction = 0.4375f;

    public static float ActionLockGlyphFontFraction = 0.75f;

    public static float PlayerStatusGlyphFontFraction = 0.75f;
    public static float PlayerStatusBadgeFontFraction = 0.55f;
    public static float PlayerStatusMarkFontFraction = 0.45f;

    /// <summary>The shield around an immunity's icon: its outline fills the icon inside its border.</summary>
    public static float PlayerStatusShieldFontFraction = 1.17f;

    /// <summary>What an immunity stops, inside the shield.</summary>
    public static float PlayerStatusShieldedGlyphFontFraction = 0.5f;

    /// <summary>The damage type in a conditional modifier's corner.</summary>
    public static float PlayerStatusConditionGlyphFontFraction = 0.67f;

    public static float DragGhostGlyphFontFraction = 0.6f;

    public static float InventoryStackIconGlyphFontFraction = 0.6f;
    public static float InventoryStackQuantityFontFraction = 0.5f;
    public static float InventoryStackBadgeFontFraction = 0.45f;

    public static float AbilityScoreModifierRowFontFraction = 0.6f;
    public static float AbilityScoreColumnNameFontFraction = 0.35f;
    public static float AbilityScoreColumnTotalFontFraction = 0.3f;
}
