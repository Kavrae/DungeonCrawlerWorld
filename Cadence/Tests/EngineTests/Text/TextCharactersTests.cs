using System.Globalization;
using Engine.Text;

namespace Cadence.Tests.EngineTests.Text;

[TestClass]
public sealed class TextCharactersTests
{
    private const string Grin = "\U0001F600";
    private const string Heart = "❤️";
    private const string Thumb = "\U0001F44D\U0001F3FD";
    private const string Flag = "\U0001F1FA\U0001F1F8";
    private const string Family = "\U0001F468‍\U0001F469‍\U0001F467";
    private const string AccentedLetter = "é";

    [TestMethod]
    [DataRow("a")]
    [DataRow(Grin)]
    [DataRow(Heart)]
    [DataRow(Thumb)]
    [DataRow(Flag)]
    [DataRow(Family)]
    [DataRow(AccentedLetter)]
    [DataRow("\r\n")]
    public void ACharacter_IsOne_HoweverManyCharsItHas(string character)
    {
        var text = "x" + character + "y";
        var end = 1 + character.Length;

        Assert.AreEqual(3, TextCharacters.Count(text));
        Assert.AreEqual(end, TextCharacters.Next(text, 1));
        Assert.AreEqual(1, TextCharacters.Previous(text, end));
        Assert.AreEqual(end, TextCharacters.IndexAfter(text, 2));
        for (var index = 2; index < end; index++)
        {
            Assert.AreEqual(1, TextCharacters.StartOf(text, index));
            Assert.AreEqual(end, TextCharacters.EndOf(text, index));
        }
    }

    [TestMethod]
    public void TheEndsOfAText_AreBetweenCharacters()
    {
        foreach (var text in new[] { string.Empty, "a", Family })
        {
            Assert.AreEqual(0, TextCharacters.StartOf(text, 0));
            Assert.AreEqual(text.Length, TextCharacters.StartOf(text, text.Length));
            Assert.AreEqual(text.Length, TextCharacters.EndOf(text, text.Length));
            Assert.AreEqual(0, TextCharacters.Previous(text, 0));
            Assert.AreEqual(text.Length, TextCharacters.IndexAfter(text, 10));
        }
    }

    [TestMethod]
    public void RandomTexts_AreDividedWhereUnicodeDividesThem()
    {
        string[] pieces = ["a", " ", "\n", "\r", "\r\n", Grin, Heart, Thumb, Flag, Family, AccentedLetter, "́", "‍", "\U0001F1FA", "ж", "日", "؀", "\uD83D", "\uDE00"];
        var random = new Random(20261201);
        for (var round = 0; round < 2000; round++)
        {
            var text = string.Concat(Enumerable.Range(0, random.Next(12)).Select(_ => pieces[random.Next(pieces.Length)]));
            int[] divisions = [.. StringInfo.ParseCombiningCharacters(text), text.Length];

            Assert.AreEqual(divisions.Length - 1, TextCharacters.Count(text));
            for (var index = 0; index <= text.Length; index++)
            {
                Assert.AreEqual(divisions.Last(division => division <= index), TextCharacters.StartOf(text, index));
                Assert.AreEqual(divisions.First(division => division >= index), TextCharacters.EndOf(text, index));
            }
        }
    }
}
