using System.Globalization;
using System.Text;
using UIEngine.Input;

namespace UIEngine.UI;

/// <summary>Finds the item whose text starts with what was just typed -- an open list's, a closed dropdown field's or a list view's type-ahead.</summary>
/// <remarks>
/// Typed characters build a search that empties once none has arrived for ResetMilliseconds. A single character, or a
/// run of the same one, cycles: the next item after the current one starting with it. Any other search is a prefix,
/// looked for from the current item inclusive, so it stays where its first letter landed while it still matches. Both
/// wrap. Matching ignores case, accents and the item's leading whitespace, in the current culture. When nothing
/// matches nothing moves and the character stays in the search until it resets. A space is a character of the search
/// only while one is under way (IsSearchingAt); otherwise it is ignored, so the caller may give it a meaning of its
/// own. What a match does -- highlight, choose, select -- is the caller's.
/// </remarks>
public sealed class TypeAheadSearch
{
    /// <summary>Twice the operating system's double-click time (WPF's TextSearch rule), 0.6 s where it can't be read.</summary>
    public static readonly long StandardResetMilliseconds = (long)System.Math.Round(OperatingSystemDoubleClickTime.ReadSecondsOr(0.3f) * 2000f);

    private const CompareOptions MatchOptions = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    private string _search = string.Empty;

    /// <summary>The length of the search's first character -- two chars for one outside the Basic Multilingual Plane.</summary>
    private int _firstCharacterLength;

    private bool _isRunOfOneCharacter;

    private long _lastTypedAtMilliseconds;

    public TypeAheadSearch()
        : this(StandardResetMilliseconds)
    {
    }

    public TypeAheadSearch(long resetMilliseconds)
    {
        ResetMilliseconds = resetMilliseconds;
    }

    /// <summary>How long after the last character the search empties.</summary>
    public long ResetMilliseconds { get; }

    /// <summary>Whether a search is under way at nowMilliseconds: something was typed and it hasn't reset.</summary>
    public bool IsSearchingAt(long nowMilliseconds) =>
        _search.Length > 0 && nowMilliseconds - _lastTypedAtMilliseconds <= ResetMilliseconds;

    /// <summary>Empties the search -- what it looks through changed, or the current item was moved some other way.</summary>
    public void Reset()
    {
        _search = string.Empty;
        _firstCharacterLength = 0;
        _isRunOfOneCharacter = false;
    }

    /// <summary>Adds typedText to the search and returns the index of the item it moves to among items, or -1 when it moves nowhere.</summary>
    /// <param name="currentIndex">The item the search moves from -- the highlighted or selected one -- or -1 for none, which searches from the top.</param>
    /// <remarks>Several characters typed in one update are taken one at a time, each from where the one before moved; the result is where the last move landed.</remarks>
    public int Type(string typedText, long nowMilliseconds, ITypeAheadItems items, int currentIndex)
    {
        if (!IsSearchingAt(nowMilliseconds))
        {
            Reset();
        }

        var movedTo = -1;
        foreach (var character in typedText.EnumerateRunes())
        {
            if (Rune.IsControl(character) || (Rune.IsWhiteSpace(character) && _search.Length == 0))
            {
                continue;
            }

            AddToSearch(character);
            _lastTypedAtMilliseconds = nowMilliseconds;
            var found = Find(items, currentIndex);
            if (found >= 0)
            {
                currentIndex = found;
                movedTo = found;
            }
        }

        return movedTo;
    }

    private void AddToSearch(Rune character)
    {
        var characterText = character.ToString();
        if (_search.Length == 0)
        {
            _firstCharacterLength = characterText.Length;
            _isRunOfOneCharacter = true;
        }
        else if (_isRunOfOneCharacter)
        {
            _isRunOfOneCharacter = CultureInfo.CurrentCulture.CompareInfo.Compare(characterText, _search[.._firstCharacterLength], MatchOptions) == 0;
        }

        _search += characterText;
    }

    private int Find(ITypeAheadItems items, int currentIndex)
    {
        var count = items.TypeAheadItemCount;
        if (count == 0)
        {
            return -1;
        }

        var prefix = _isRunOfOneCharacter ? _search.AsSpan(0, _firstCharacterLength) : _search.AsSpan();
        var start = currentIndex < 0 || currentIndex >= count
            ? 0
            : _isRunOfOneCharacter ? currentIndex + 1 : currentIndex;
        var compareInfo = CultureInfo.CurrentCulture.CompareInfo;
        for (var step = 0; step < count; step++)
        {
            var index = (start + step) % count;
            if (items.CanTypeAheadMoveTo(index) &&
                compareInfo.IsPrefix(items.TypeAheadTextOf(index).AsSpan().TrimStart(), prefix, MatchOptions))
            {
                return index;
            }
        }

        return -1;
    }
}
