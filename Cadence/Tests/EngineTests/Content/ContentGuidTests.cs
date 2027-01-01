using Engine.Content;

namespace Cadence.Tests.EngineTests.Content;

[TestClass]
public sealed class ContentGuidTests
{
    private static List<Guid> ManyGuids()
    {
        var random = new Random(1);
        var bytes = new byte[16];
        var ids = new List<Guid> { Guid.Empty, new([.. Enumerable.Repeat((byte)0xFF, 16)]), new([.. Enumerable.Repeat((byte)0xFB, 16)]) };
        for (var index = 0; index < 200; index++)
        {
            random.NextBytes(bytes);
            ids.Add(new Guid(bytes));
        }

        return ids;
    }

    [TestMethod]
    public void Format_IsBase64UrlWithoutPadding_AndParsesBack()
    {
        foreach (var id in ManyGuids())
        {
            var written = ContentGuid.Format(id);

            Assert.AreEqual(Convert.ToBase64String(id.ToByteArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_'), written);
            Assert.IsTrue(ContentGuid.TryParse(written, out var parsed));
            Assert.AreEqual(id, parsed);
        }
    }

    [TestMethod]
    public void FileOrder_IsTheOrdinalOrderOfTheWrittenForm()
    {
        var ids = ManyGuids();

        CollectionAssert.AreEqual(
            ids.OrderBy(ContentGuid.Format, StringComparer.Ordinal).ToList(),
            ids.Order(ContentGuid.FileOrder).ToList());
    }
}
