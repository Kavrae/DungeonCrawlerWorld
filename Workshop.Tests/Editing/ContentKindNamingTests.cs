using Builders.Editing;
using Game.Content;

namespace Workshop.Tests.Editing;

/// <summary>How a table's records are named in messages and in the bottom panel's Kind column.</summary>
[TestClass]
public sealed class ContentKindNamingTests
{
    [TestMethod]
    [DataRow(GameContent.ActionsTable, "action")]
    [DataRow(GameContent.ImmunitiesTable, "immunity")]
    [DataRow("Terrain", "terrain")]
    public void Singular_NamesOneRecordOfTheTable_InLowerCase(string tableName, string expected) =>
        Assert.AreEqual(expected, ContentWorkspace.Singular(tableName));

    [TestMethod]
    public void TheKindColumn_StartsWithACapital() =>
        Assert.AreEqual("Immunity", ContentWorkspace.KindColumnText(ContentWorkspace.Singular(GameContent.ImmunitiesTable)));
}
