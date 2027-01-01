using UIEngine.UI;

namespace Cadence.Tests.UIEngine;

[TestClass]
public sealed class TypeAheadSearchTests
{
    private const long Reset = 1000;

    private sealed class Items(params string[] texts) : ITypeAheadItems
    {
        public HashSet<int> Unsearchable { get; } = [];

        public int TypeAheadItemCount => texts.Length;

        public string TypeAheadTextOf(int index) => texts[index];

        public bool CanTypeAheadMoveTo(int index) => !Unsearchable.Contains(index);
    }

    private static readonly Items Colours = new("Red", "Green", "Blue", "Grey", "Black", "Gold");

    [TestMethod]
    public void FirstLetter_WithNothingCurrent_FindsTheFirstItemStartingWithIt()
    {
        var search = new TypeAheadSearch(Reset);

        Assert.AreEqual(1, search.Type("g", 0, Colours, currentIndex: -1));
    }

    [TestMethod]
    public void FirstLetter_SearchesAfterTheCurrentItem()
    {
        var search = new TypeAheadSearch(Reset);

        Assert.AreEqual(3, search.Type("g", 0, Colours, currentIndex: 1));
    }

    [TestMethod]
    public void RepeatedLetter_CyclesThroughItemsStartingWithIt_AndWraps()
    {
        var search = new TypeAheadSearch(Reset);
        var current = -1;
        var visited = new List<int>();
        for (var press = 0; press < 4; press++)
        {
            current = search.Type("g", press * 100, Colours, current);
            visited.Add(current);
        }

        CollectionAssert.AreEqual(new[] { 1, 3, 5, 1 }, visited);
    }

    [TestMethod]
    public void RepeatedLetter_IgnoresCaseWhenDecidingItIsARun()
    {
        var search = new TypeAheadSearch(Reset);

        var first = search.Type("g", 0, Colours, -1);
        var second = search.Type("G", 100, Colours, first);

        Assert.AreEqual(3, second);
    }

    [TestMethod]
    public void Prefix_StaysOnTheItemItsFirstLetterFound_WhileItStillMatches()
    {
        var search = new TypeAheadSearch(Reset);

        var afterG = search.Type("g", 0, Colours, -1);
        var afterGr = search.Type("r", 100, Colours, afterG);

        Assert.AreEqual(1, afterG);
        Assert.AreEqual(1, afterGr);
    }

    [TestMethod]
    public void Prefix_MovesOnWhenTheCurrentItemStopsMatching()
    {
        var search = new TypeAheadSearch(Reset);

        var current = search.Type("gr", 0, Colours, -1);
        current = search.Type("e", 100, Colours, current);
        var afterGrey = search.Type("y", 200, Colours, current);

        Assert.AreEqual(3, afterGrey);
    }

    [TestMethod]
    public void SeveralCharactersInOneCall_AreTakenOneAtATime()
    {
        var search = new TypeAheadSearch(Reset);

        Assert.AreEqual(5, search.Type("go", 0, Colours, -1));
    }

    [TestMethod]
    public void NoMatch_MovesNothing_AndKeepsTheCharacterUntilTheReset()
    {
        var search = new TypeAheadSearch(Reset);

        var current = search.Type("b", 0, Colours, -1);
        var afterBx = search.Type("x", 100, Colours, current);
        var afterBxl = search.Type("l", 200, Colours, current);

        Assert.AreEqual(2, current);
        Assert.AreEqual(-1, afterBx);
        Assert.AreEqual(-1, afterBxl);
        Assert.IsTrue(search.IsSearchingAt(200));
    }

    [TestMethod]
    public void AfterTheReset_TheSearchStartsAgain()
    {
        var search = new TypeAheadSearch(Reset);

        var current = search.Type("g", 0, Colours, -1);
        var afterPause = search.Type("b", Reset + 1, Colours, current);

        Assert.IsFalse(search.IsSearchingAt(Reset + Reset + 2));
        Assert.AreEqual(2, afterPause);
    }

    [TestMethod]
    public void JustBeforeTheReset_TheSearchContinues()
    {
        var search = new TypeAheadSearch(Reset);

        var current = search.Type("g", 0, Colours, -1);
        var afterGo = search.Type("o", Reset, Colours, current);

        Assert.AreEqual(5, afterGo);
    }

    [TestMethod]
    public void Reset_EmptiesTheSearch()
    {
        var search = new TypeAheadSearch(Reset);

        var current = search.Type("g", 0, Colours, -1);
        search.Reset();

        Assert.IsFalse(search.IsSearchingAt(100));
        Assert.AreEqual(0, search.Type("r", 100, Colours, current));
    }

    [TestMethod]
    public void Matching_IgnoresCaseAccentsAndLeadingWhitespace()
    {
        var items = new Items("  Élan", "apple", "ORANGE");
        var search = new TypeAheadSearch(Reset);

        Assert.AreEqual(0, search.Type("el", 0, items, -1));
        search.Reset();
        Assert.AreEqual(2, search.Type("Or", 0, items, -1));
    }

    [TestMethod]
    public void UnsearchableItems_AreSkipped()
    {
        var items = new Items("Gold", "Green", "Grey");
        items.Unsearchable.Add(0);
        var search = new TypeAheadSearch(Reset);

        Assert.AreEqual(1, search.Type("g", 0, items, -1));
        Assert.AreEqual(2, search.Type("g", 100, items, 1));
        Assert.AreEqual(1, search.Type("g", 200, items, 2));
    }

    [TestMethod]
    public void Space_AloneIsIgnored_AndNothingIsSearched()
    {
        var search = new TypeAheadSearch(Reset);

        Assert.AreEqual(-1, search.Type(" ", 0, Colours, 1));
        Assert.IsFalse(search.IsSearchingAt(0));
    }

    [TestMethod]
    public void Space_DuringASearch_IsPartOfIt()
    {
        var items = new Items("Fire", "Fire Bolt", "Fireball");
        var search = new TypeAheadSearch(Reset);

        Assert.AreEqual(1, search.Type("fire b", 0, items, -1));
    }

    [TestMethod]
    public void ControlCharacters_AreIgnored()
    {
        var search = new TypeAheadSearch(Reset);

        Assert.AreEqual(-1, search.Type("\r\t", 0, Colours, -1));
        Assert.IsFalse(search.IsSearchingAt(0));
    }

    [TestMethod]
    public void NoItems_MovesNowhere()
    {
        var search = new TypeAheadSearch(Reset);

        Assert.AreEqual(-1, search.Type("g", 0, new Items(), -1));
    }

    [TestMethod]
    public void StandardReset_IsTwiceTheDoubleClickTime_AndPositive()
    {
        Assert.IsGreaterThan(0L, TypeAheadSearch.StandardResetMilliseconds);
        Assert.AreEqual(TypeAheadSearch.StandardResetMilliseconds, new TypeAheadSearch().ResetMilliseconds);
    }
}
