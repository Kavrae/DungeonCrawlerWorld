using Engine.Settings;

namespace Cadence.Tests.EngineTests.Settings;

/// <summary>FileSettingsSource over a file in the test's own folder.</summary>
[TestClass]
public sealed class FileSettingsSourceTests
{
    private string _directory = null!;

    private string FilePath => Path.Combine(_directory, FileSettingsSource.FileName);

    [TestInitialize]
    public void CreateDirectory() => _directory = Directory.CreateTempSubdirectory().FullName;

    [TestCleanup]
    public void DeleteDirectory() => TestDirectory.TryDelete(_directory);

    private FileSettingsSource Read(string text)
    {
        File.WriteAllText(FilePath, text);
        return FileSettingsSource.Read(FilePath, SettingsLayer.Mod);
    }

    [TestMethod]
    public void EachEntry_IsAnOverride_WhetherItsValueIsTextOrNot()
    {
        var source = Read("""{ "Alpha.Capacity": "32", "Alpha.Rate": 1.5, "Alpha.Enabled": false }""");

        Assert.IsEmpty(source.Failures);
        Assert.AreEqual(FilePath, source.Name);
        Assert.AreEqual(SettingsLayer.Mod, source.Layer);
        CollectionAssert.AreEquivalent(
            new[] { new SettingOverride("Alpha", "Capacity", "32"), new SettingOverride("Alpha", "Rate", "1.5"), new SettingOverride("Alpha", "Enabled", "false") },
            source.Overrides.ToArray());
    }

    [TestMethod]
    public void AMissingFile_GivesNothing_AndIsNoFailure()
    {
        var source = FileSettingsSource.Read(FilePath, SettingsLayer.Game);

        Assert.IsEmpty(source.Overrides);
        Assert.IsEmpty(source.Failures);
    }

    [TestMethod]
    [DataRow("""{ "Alpha.Capacity": """)]
    [DataRow("""["Alpha.Capacity"]""")]
    [DataRow("")]
    public void AMalformedFile_IsSkipped_WithOneFailure_AndLeftAsItIs(string text)
    {
        var source = Read(text);

        Assert.IsEmpty(source.Overrides);
        Assert.AreEqual(FilePath, Assert.ContainsSingle(source.Failures).Source);
        Assert.AreEqual(text, File.ReadAllText(FilePath));
    }

    [TestMethod]
    public void AFileAnotherProgramHolds_IsSkipped_WithOneFailure()
    {
        File.WriteAllText(FilePath, """{ "Alpha.Capacity": "32" }""");
        using var held = new FileStream(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var source = FileSettingsSource.Read(FilePath, SettingsLayer.Game);

        Assert.IsEmpty(source.Overrides);
        Assert.ContainsSingle(source.Failures);
    }

    [TestMethod]
    [DataRow("Capacity")]
    [DataRow(".Capacity")]
    [DataRow("Alpha.")]
    public void ANameThatIsNoSettings_IsAFailure_AndTheRestStillCounts(string name)
    {
        var source = Read($$"""{ "{{name}}": "1", "Alpha.Capacity": "32" }""");

        Assert.AreEqual(name, Assert.ContainsSingle(source.Failures).Setting);
        Assert.AreEqual("Alpha.Capacity", Assert.ContainsSingle(source.Overrides).QualifiedName);
    }
}
