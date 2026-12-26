namespace Tests.Architecture;

/// <summary>Shipped content is retuned, renamed and deleted freely, so tests read the test master (TestMaster), and only the files listed here read the shipped tables, each to check what must hold whatever their values.</summary>
[TestClass]
public sealed class ShippedContentArchitectureTests
{
    private static readonly string[] MayReadShippedContent =
    [
        "Tests/Architecture/SpritesByGuidArchitectureTests.cs",
        "Tests/EngineTests/SpriteManifestFormat/SpriteManifestFileTests.cs",
        "Tests/EngineTests/SpriteManifestFormat/SpriteManifestFormatTests.cs",
        "Tests/GameTests/Content/ShippedContentTests.cs",
        "Tests/UIEngine/Rendering/SpriteManifestResolverTests.cs",
        "Tests/UIEngine/Rendering/SpritePlacementMathTests.cs",
        "Tests/UIEngine/TestSprites.cs",
        "Workshop.Tests/Browsing/SpritesTabTests.cs",
        "Workshop.Tests/Editing/ContentSessionTests.cs",
        "Workshop.Tests/Editing/RecordFoldersTests.cs",
    ];

    /// <summary>Every way a test reaches the shipped tables: the helpers, the copy in the test output, and a path spelled out.</summary>
    private static readonly string[] ShippedReads = ["ShippedMaster.", "TestSprites.Shipped", "DefaultMasterDirectory", "\"Definitions\", \"Master\""];

    [TestMethod]
    public void OnlyValidityChecks_ReadShippedContent()
    {
        var readers = new[] { "Tests", "Workshop.Tests" }
            .SelectMany(static folder => Directory.EnumerateFiles(Path.Combine(TestRepository.Root, folder), "*.cs", SearchOption.AllDirectories))
            .Select(static path => (Path: Path.GetRelativePath(TestRepository.Root, path).Replace(Path.DirectorySeparatorChar, '/'), FullPath: path))
            .Where(static file => !file.Path.Split('/').Any(static segment => segment is "bin" or "obj") && !file.Path.EndsWith(nameof(ShippedContentArchitectureTests) + ".cs", StringComparison.Ordinal))
            .Where(static file => ShippedReads.Any(File.ReadAllText(file.FullPath).Contains))
            .Select(static file => file.Path)
            .Order(StringComparer.Ordinal)
            .ToArray();

        CollectionAssert.AreEqual(MayReadShippedContent, readers, $"Read the test master instead (TestContent, TestMaster, WorkshopTestContent). Reading shipped content: {string.Join(", ", readers)}");
    }
}
