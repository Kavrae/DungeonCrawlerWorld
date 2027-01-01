using Engine.Content;
using Engine.Persistence;

namespace Cadence.Tests.EngineTests.Persistence;

/// <summary>Appending to a table file that a crash cut short or another program holds open: no record is lost.</summary>
[TestClass]
public sealed class ContentTableAppenderTests
{
    private static readonly string Header = ContentTable.Header("Badges");

    private string _directory = null!;

    [TestInitialize]
    public void CreateDirectory() => _directory = Directory.CreateTempSubdirectory().FullName;

    [TestCleanup]
    public void DeleteDirectory() => Directory.Delete(_directory, recursive: true);

    private string TablePath => Path.Combine(_directory, "Badges.jsonl");

    private static string LineOf(int number) => $"{{\"id\":\"{ContentGuid.Format(new Guid(number, 0, 0, new byte[8]))}\"}}";

    [TestMethod]
    public void AHeaderCutShortAnywhere_IsWrittenWhole_BeforeTheNextRecord()
    {
        for (var length = 1; length < Header.Length; length++)
        {
            File.WriteAllText(TablePath, Header[..length]);

            using (var appender = new ContentTableAppender())
            {
                appender.Append(TablePath, Header, LineOf(1));
            }

            var lines = File.ReadAllLines(TablePath);
            Assert.AreEqual(Header, lines[0], $"Cut at {length}.");
            Assert.AreEqual(LineOf(1), lines[^1], $"Cut at {length}.");
        }
    }

    [TestMethod]
    public void ARecordAppendedWhileAnotherProgramHoldsTheTable_IsWrittenOnceItLetsGo_InOrder()
    {
        using var appender = new ContentTableAppender();
        appender.Append(TablePath, Header, LineOf(1));
        appender.Flush();

        using (new FileStream(TablePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            appender.Append(TablePath, Header, LineOf(2));
            appender.Append(TablePath, Header, LineOf(3));
            appender.Flush();
        }

        appender.Flush();

        CollectionAssert.AreEqual(new[] { Header, LineOf(1), LineOf(2), LineOf(3) }, File.ReadAllLines(TablePath));
    }
}
