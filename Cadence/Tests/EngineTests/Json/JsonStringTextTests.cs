using System.Text.Json;
using Engine.Json;

namespace Cadence.Tests.EngineTests.Json;

[TestClass]
public sealed class JsonStringTextTests
{
    /// <summary>The written text from each character on, read as a string, is the string from that character on.</summary>
    [TestMethod]
    [DataRow("\"\"")]
    [DataRow("\"plain\"")]
    [DataRow("\"a\\nb\\\\c\\\"d\\/e\"")]
    [DataRow("\"\\u005bb\\u005D \\uD83D\\uDE00 x\"")]
    [DataRow("\"\\\\u005b\"")]
    public void EachCharacter_IsFoundWhereItIsWritten(string stringText)
    {
        var value = JsonSerializer.Deserialize<string>(stringText)!;

        for (var characterIndex = 0; characterIndex < value.Length; characterIndex++)
        {
            if (char.IsLowSurrogate(value[characterIndex]))
            {
                continue;
            }

            var index = JsonStringText.IndexOfCharacter(stringText, characterIndex);
            Assert.AreEqual(value[characterIndex..], JsonSerializer.Deserialize<string>("\"" + stringText[index..]));
        }

        Assert.AreEqual(stringText.Length - 1, JsonStringText.IndexOfCharacter(stringText, value.Length));
    }
}
