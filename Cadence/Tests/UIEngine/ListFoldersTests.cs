using UIEngine.UI.Folders;

namespace Cadence.Tests.UIEngine;

[TestClass]
public sealed class ListFoldersTests
{
    private static (ListFolders<string> Folders, DirectListFolderEdits<string> Edits) Create()
    {
        var folders = new ListFolders<string>();
        return (folders, new DirectListFolderEdits<string>(folders));
    }

    [TestMethod]
    public void AnItem_IsInOneFolderAtMost()
    {
        var (folders, edits) = Create();
        var first = edits.Create("First", ["a", "b"]);
        var second = edits.Create("Second", ["b"]);

        Assert.AreEqual(second, folders.FolderOf("b")?.Id);
        CollectionAssert.AreEqual(new[] { "a" }, folders.KeysIn(first).ToArray());

        edits.Move(["a", "b"], null);
        Assert.IsNull(folders.FolderOf("a"));
        Assert.IsEmpty(folders.KeysIn(second));
        Assert.HasCount(2, folders.InNameOrder, "An emptied folder stays.");
    }

    [TestMethod]
    public void DeletingAFolder_LeavesItsItemsInNone_AndOtherFoldersAlone()
    {
        var (folders, edits) = Create();
        var first = edits.Create("First", ["a", "b"]);
        var second = edits.Create("Second", ["c"]);

        edits.Delete(first);

        Assert.IsNull(folders.FolderOf("a"));
        Assert.IsNull(folders.FolderOf("b"));
        Assert.AreEqual(second, folders.FolderOf("c")?.Id);
        Assert.IsNull(folders.Find(first));
    }

    [TestMethod]
    public void Folders_AreInNameOrder_IgnoringCase_AndFollowARename()
    {
        var (folders, edits) = Create();
        var pears = edits.Create("pears", []);
        edits.Create("Zebras", []);
        edits.Create("Apples", []);
        CollectionAssert.AreEqual(new[] { "Apples", "pears", "Zebras" }, folders.InNameOrder.Select(static folder => folder.Name).ToArray());

        edits.Rename(pears, " Aardvarks ");
        CollectionAssert.AreEqual(new[] { "Aardvarks", "Apples", "Zebras" }, folders.InNameOrder.Select(static folder => folder.Name).ToArray());
    }

    [TestMethod]
    public void AName_IsRefusedWhenBlankOrTaken_ButAFolderMayKeepItsOwn()
    {
        var (folders, edits) = Create();
        var walls = edits.Create("Walls", ["a"]);

        Assert.IsNotNull(folders.NameProblem("  "));
        Assert.IsNotNull(folders.NameProblem(" wALLS "));
        Assert.IsNull(folders.NameProblem("walls", walls));
        Assert.IsNull(folders.NameProblem("Floors"));
        Assert.ThrowsExactly<ArgumentException>(() => edits.Create("walls", ["a"]));
        Assert.AreEqual(walls, folders.FolderOf("a")?.Id, "A refused folder moves nothing.");
    }

    [TestMethod]
    public void Version_MovesOnlyWhenSomethingChanged()
    {
        var (folders, edits) = Create();
        var walls = edits.Create("Walls", ["a"]);
        var version = folders.Version;

        edits.Move(["a"], walls);
        edits.Move(["b"], null);
        edits.Delete(Guid.NewGuid());
        Assert.AreEqual(version, folders.Version);

        edits.Move(["b"], walls);
        Assert.AreNotEqual(version, folders.Version);
    }

    [TestMethod]
    public void AssigningToAFolderThatIsntThere_Throws() =>
        Assert.ThrowsExactly<ArgumentException>(() => new ListFolders<string>().Assign("a", Guid.NewGuid()));
}
