namespace Cadence.Tests.Architecture;

[TestClass]
public sealed class EngineRootArchitectureTests
{
    private const string EngineRootFolderName = "Cadence";

    /// <summary>The engine root is reusable by another game: every project under it, its tests among them, references only projects under it.</summary>
    [TestMethod]
    public void EngineRootProjects_ReferenceOnlyEngineRootProjects()
    {
        var repositoryRoot = TestRepository.Root;
        var engineRoot = Path.Combine(repositoryRoot, EngineRootFolderName) + Path.DirectorySeparatorChar;
        var engineProjectFiles = RepositoryProjects.ProjectFilesUnder(engineRoot);

        CollectionAssert.Contains(engineProjectFiles.Select(Path.GetFileName).ToList(), "Cadence.Tests.csproj", $"The engine's test project was not found under {engineRoot}.");
        var violations = engineProjectFiles
            .SelectMany(static projectFile => RepositoryProjects.ReferencedProjectPaths(projectFile), static (projectFile, referenced) => (projectFile, referenced))
            .Where(reference => !reference.referenced.StartsWith(engineRoot, StringComparison.OrdinalIgnoreCase))
            .Select(reference => $"{Path.GetRelativePath(repositoryRoot, reference.projectFile)} -> {Path.GetRelativePath(repositoryRoot, reference.referenced)}")
            .ToList();

        Assert.IsEmpty(violations, $"Projects under {EngineRootFolderName}/ must reference only projects under it:{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
    }
}
