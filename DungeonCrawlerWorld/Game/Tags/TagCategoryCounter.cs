using Engine.Tags;

namespace Game.Tags;

/// <summary>Counts how many things fall in each category tag, for a window's per-category tabs.</summary>
/// <remarks>Each thing counts once under each category it is in, however many of its tags lead there.</remarks>
/// <param name="isCategory">Whether a tag is a category, asked of a tag and then of each of its ancestors until one isn't.</param>
public sealed class TagCategoryCounter(GameplayTagRegistry gameplayTags, Func<GameplayTagRegistry, GameplayTag, bool> isCategory)
{
    private readonly Dictionary<GameplayTag, int> _counts = [];
    private readonly HashSet<GameplayTag> _categories = [];

    /// <summary>Counts one thing under every category its tags fall in, and under extraCategory when it is given one.</summary>
    public void Count(GameplayTagSet tags, GameplayTag extraCategory = default)
    {
        _categories.Clear();
        foreach (var tag in tags)
        {
            for (var category = tag; isCategory(gameplayTags, category); category = category.Parent)
            {
                _categories.Add(category);
            }
        }

        if (!extraCategory.IsNone)
        {
            _categories.Add(extraCategory);
        }

        foreach (var category in _categories)
        {
            _counts[category] = _counts.GetValueOrDefault(category) + 1;
        }
    }

    /// <summary>Every category anything was counted under with how many, most populated first; ties by display name, then full name, for a stable order.</summary>
    public List<(GameplayTag Tag, int Count)> MostPopulatedFirst()
    {
        var result = new List<(GameplayTag Tag, int Count)>(_counts.Count);
        foreach (var (tag, count) in _counts)
        {
            result.Add((tag, count));
        }

        result.Sort((a, b) =>
        {
            var byCount = b.Count.CompareTo(a.Count);
            if (byCount != 0)
            {
                return byCount;
            }

            var byDisplayName = string.CompareOrdinal(gameplayTags.GetDisplayName(a.Tag), gameplayTags.GetDisplayName(b.Tag));
            return byDisplayName != 0 ? byDisplayName : string.CompareOrdinal(a.Tag.Name, b.Tag.Name);
        });

        return result;
    }
}
