namespace Tests.Presentation.MapRendering;

/// <summary>Holds a recording equal to the one checked in under Recordings, by name.</summary>
internal static class RecordedDraws
{
    private static readonly string RecordingsDirectory = Path.Combine(TestRepository.Root, "Tests", "Presentation", "MapRendering", "Recordings");

    /// <remarks>A recording that differs, or has none checked in, is written to the temporary folder, so a deliberate change can be inspected and checked in.</remarks>
    public static void AssertMatches(string name, string actual)
    {
        var expectedPath = Path.Combine(RecordingsDirectory, name + ".txt");
        var expected = File.Exists(expectedPath) ? File.ReadAllText(expectedPath).ReplaceLineEndings("\n") : null;
        if (expected == actual)
        {
            return;
        }

        var actualDirectory = Path.Combine(Path.GetTempPath(), "DungeonCrawlerWorld-map-recordings");
        Directory.CreateDirectory(actualDirectory);
        var actualPath = Path.Combine(actualDirectory, name + ".txt");
        File.WriteAllText(actualPath, actual);
        Assert.Fail(expected is null
            ? $"No recording is checked in at {expectedPath}. This run's is at {actualPath}."
            : $"The draws differ from {expectedPath}{FirstDifference(expected, actual)}. This run's are at {actualPath}.");
    }

    private static string FirstDifference(string expected, string actual)
    {
        var expectedLines = expected.Split('\n');
        var actualLines = actual.Split('\n');
        for (var index = 0; index < Math.Max(expectedLines.Length, actualLines.Length); index++)
        {
            var expectedLine = index < expectedLines.Length ? expectedLines[index] : "(none)";
            var actualLine = index < actualLines.Length ? actualLines[index] : "(none)";
            if (expectedLine != actualLine)
            {
                return $" at line {index + 1}: expected \"{expectedLine}\", drew \"{actualLine}\"";
            }
        }

        return string.Empty;
    }
}
