using SpriteFormat;
using UIEngine.Rendering;

namespace Tests.UIEngine;

/// <summary>The test master's Sprites table, loaded once, for every test that builds a SpriteSheetService; and the shipped one, only for tests of what must be true of every shipped sprite.</summary>
public static class TestSprites
{
    /// <summary>The Sprites table the test master holds.</summary>
    public static string ManifestPath { get; } = TestMaster.PathOf(SpriteManifest.FileName);

    /// <summary>The Sheets table beside it.</summary>
    public static string SheetsPath { get; } = TestMaster.PathOf(SpriteSheets.FileName);

    private static readonly Lazy<SpriteSheets> LoadedSheets = new(() => SpriteSheets.Load(SheetsPath));

    /// <summary>The test master's sheets.</summary>
    public static SpriteSheets Sheets => LoadedSheets.Value;

    private static readonly Lazy<SpriteManifestResolver> LoadedResolver = new(() => SpriteManifestResolver.Load(ManifestPath, global::Presentation.MapRendering.GameMapView.PlacementRules));

    public static SpriteManifestResolver Resolver => LoadedResolver.Value;

    /// <summary>The Sprites table the game ships: for a check every shipped sprite must pass, never for a sprite's values.</summary>
    public static string ShippedManifestPath { get; } = ShippedMaster.PathOf(SpriteManifest.FileName);

    private static readonly Lazy<SpriteSheets> LoadedShippedSheets = new(() => SpriteSheets.Load(ShippedMaster.PathOf(SpriteSheets.FileName)));

    /// <summary>The sheets the game ships.</summary>
    public static SpriteSheets ShippedSheets => LoadedShippedSheets.Value;
}
