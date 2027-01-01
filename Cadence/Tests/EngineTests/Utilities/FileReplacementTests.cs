using Engine.Utilities;

namespace Cadence.Tests.EngineTests.Utilities;

/// <summary>Writing, setting aside and renaming in a temporary folder, with other programs' hands on the files.</summary>
[TestClass]
public sealed class FileReplacementTests
{
    private readonly string _directory = Directory.CreateTempSubdirectory("FileReplacementTests-").FullName;

    private string FilePath => Path.Combine(_directory, "file.json");

    [TestCleanup]
    public void Delete() => TestDirectory.TryDelete(_directory);

    [TestMethod]
    public void Write_ReplacesTheFile_AndLeavesNothingElse()
    {
        FileReplacement.Write(FilePath, "one");
        FileReplacement.Write(FilePath, "two");

        Assert.AreEqual("two", File.ReadAllText(FilePath));
        Assert.HasCount(1, Directory.GetFileSystemEntries(_directory));
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public void Write_ThatIsRefused_KeepsTheOldFile_AndLeavesNoTemporaryOne()
    {
        File.WriteAllText(FilePath, "one");
        using (new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.IsTrue(FileReplacement.IsFileProblem(Assert.Throws<Exception>(() => FileReplacement.Write(FilePath, "two"))));
        }

        Assert.AreEqual("one", File.ReadAllText(FilePath));
        Assert.HasCount(1, Directory.GetFileSystemEntries(_directory));
    }

    [TestMethod]
    public void SetAside_NeverWritesOverAnEarlierOne()
    {
        foreach (var text in new[] { "one", "two", "three" })
        {
            File.WriteAllText(FilePath, text);
            FileReplacement.SetAside(FilePath);
        }

        Assert.AreEqual("one", File.ReadAllText(FilePath + ".bad"));
        Assert.AreEqual("two", File.ReadAllText(FilePath + ".bad-2"));
        Assert.AreEqual("three", File.ReadAllText(FilePath + ".bad-3"));
        Assert.IsFalse(File.Exists(FilePath));
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public void MoveDirectory_WithAFileInItHeldOpen_IsRefused_AndLosesNothing()
    {
        var from = Directory.CreateDirectory(Path.Combine(_directory, "From")).FullName;
        var to = Path.Combine(_directory, "To");
        var path = Path.Combine(from, "file");
        File.WriteAllText(path, "text");
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.IsTrue(FileReplacement.IsFileProblem(Assert.Throws<Exception>(() => FileReplacement.MoveDirectory(from, to))));
        }

        Assert.IsTrue(File.Exists(path));
        FileReplacement.MoveDirectory(from, to);
        Assert.IsTrue(File.Exists(Path.Combine(to, "file")));
    }

    [TestMethod]
    public void FlushToDisk_LeavesAReadOnlyFileReadOnly()
    {
        File.WriteAllText(FilePath, "text");
        File.SetAttributes(FilePath, FileAttributes.ReadOnly);

        FileReplacement.FlushToDisk(FilePath);

        Assert.IsTrue(File.GetAttributes(FilePath).HasFlag(FileAttributes.ReadOnly));
        File.SetAttributes(FilePath, FileAttributes.Normal);
    }
}
