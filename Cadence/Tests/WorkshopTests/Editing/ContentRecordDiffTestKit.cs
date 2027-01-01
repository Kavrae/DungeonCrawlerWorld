using Engine.Content;
using Workshop.Editing;

namespace Cadence.Tests.WorkshopTests.Editing;

/// <summary>Reverting a record's differences, for the engine's tests of the diff and the game's of its own records in it.</summary>
/// <remarks>Compiled into the game's IDE tests as well (Workshop.Tests.csproj): it uses the shell library, which Cadence.Tests.Support can't reference.</remarks>
internal static class ContentRecordDiffTestKit
{
    public static void RevertOneByOne(EditableContentRecord record, string baseline, ContentTypeRegistry types)
    {
        for (var step = 0; step < 20; step++)
        {
            var differences = ContentRecordDiff.Compare(baseline, record.Json, record.ValueType, types);
            if (differences.Count == 0)
            {
                return;
            }

            ContentRecordRevert.Revert(record, types, differences[0]);
            Assert.IsLessThan(differences.Count, ContentRecordDiff.Compare(baseline, record.Json, record.ValueType, types).Count, $"Reverting {differences[0]} left {record.Json}");
        }

        Assert.Fail($"Still differs after 20 reverts: {record.Json}");
    }
}
