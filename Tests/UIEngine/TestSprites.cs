using SpriteFormat;
using UIEngine.Rendering;

namespace Tests.UIEngine;

/// <summary>The checked-in Sprites table, loaded once from the test output's master, for every test that builds a SpriteSheetService.</summary>
public static class TestSprites
{
    /// <summary>The Sprites table the test output's master holds.</summary>
    public static string ManifestPath { get; } = Path.Combine(AppContext.BaseDirectory, "Definitions", "Master", SpriteManifest.FileName);

    /// <summary>The Sheets table beside it.</summary>
    public static string SheetsPath { get; } = Path.Combine(AppContext.BaseDirectory, "Definitions", "Master", SpriteSheets.FileName);

    private static readonly Lazy<SpriteSheets> LoadedSheets = new(() => SpriteSheets.Load(SheetsPath));

    /// <summary>The checked-in sheets.</summary>
    public static SpriteSheets Sheets => LoadedSheets.Value;

    private static readonly Lazy<SpriteManifestResolver> LoadedResolver = new(() => SpriteManifestResolver.Load(ManifestPath, global::Presentation.MapRendering.GameMapView.PlacementRules));

    public static SpriteManifestResolver Resolver => LoadedResolver.Value;
}
