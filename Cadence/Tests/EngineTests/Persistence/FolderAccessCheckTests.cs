using System.Security.AccessControl;
using System.Security.Principal;
using Engine.Persistence;

namespace Cadence.Tests.EngineTests.Persistence;

[TestClass]
public sealed class FolderAccessCheckTests
{
    private readonly string _directory = Directory.CreateTempSubdirectory("FolderAccessCheckTests-").FullName;

    [TestCleanup]
    public void Delete() => TestDirectory.TryDelete(_directory);

    [TestMethod]
    public void AFolderThatWorks_HasNoProblem_AndNothingIsLeftInIt()
    {
        Directory.CreateDirectory(Path.Combine(_directory, "Saves"));

        Assert.IsNull(FolderAccessCheck.ProblemWith(_directory, ["Saves", "Mods"], createsFolder: false));

        Assert.AreEqual("Saves", Path.GetFileName(Directory.EnumerateFileSystemEntries(_directory, "*", SearchOption.AllDirectories).Single()));
    }

    [TestMethod]
    public void AMissingFolder_IsTheProblem_UnlessItIsToBeMade()
    {
        var folder = Path.Combine(_directory, "New", "Deeper");

        StringAssert.Contains(FolderAccessCheck.ProblemWith(folder, [], createsFolder: false), "doesn't exist");
        Assert.IsFalse(Directory.Exists(folder));

        Assert.IsNull(FolderAccessCheck.ProblemWith(folder, [], createsFolder: true));
        Assert.IsTrue(Directory.Exists(folder));
    }

    [TestMethod]
    public void AFolderThatCannotBe_IsRefused_LeavingNothingBehind()
    {
        var file = Path.Combine(_directory, "file");
        File.WriteAllText(file, string.Empty);

        Assert.IsNotNull(FolderAccessCheck.ProblemWith(Path.Combine(file, "Under"), [], createsFolder: true));
        Assert.IsNotNull(FolderAccessCheck.ProblemWith(Path.Combine(_directory, "New", "bad\0name"), [], createsFolder: true));

        Assert.AreEqual(file, Directory.EnumerateFileSystemEntries(_directory).Single());
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public void AFolderWithNoRightToWrite_IsRefused_AndSoIsOneHoldingIt()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_directory, "Saves"));
        var denied = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.CreateFiles, AccessControlType.Deny);
        var security = folder.GetAccessControl();
        security.AddAccessRule(denied);
        folder.SetAccessControl(security);
        try
        {
            StringAssert.StartsWith(FolderAccessCheck.ProblemWith(folder.FullName, [], createsFolder: false), "Can't write to this folder");
            StringAssert.StartsWith(FolderAccessCheck.ProblemWith(_directory, ["Saves"], createsFolder: false), "Can't write to this folder");
        }
        finally
        {
            security.RemoveAccessRule(denied);
            folder.SetAccessControl(security);
        }

        Assert.IsEmpty(folder.EnumerateFileSystemInfos());
    }
}
