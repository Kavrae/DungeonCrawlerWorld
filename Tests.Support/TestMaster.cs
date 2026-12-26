namespace TestSupport;

/// <summary>The tests' own master content: a small copy of every table, checked in beside this class and read by every test in place of the shipped tables.</summary>
/// <remarks>The shipped content is retuned, renamed and deleted freely, so no test may expect a value of it. A test expects values of these files, which change only with a test. What is true of any shipped content, whatever its values, is checked through ShippedMaster.</remarks>
public static class TestMaster
{
    /// <summary>The test master in the test output, laid out as the game's master folder is.</summary>
    public static string Directory { get; } = Path.Combine(AppContext.BaseDirectory, "TestMaster");

    /// <summary>One of its files, by the name the game gives it.</summary>
    public static string PathOf(string fileName) => Path.Combine(Directory, fileName);
}
