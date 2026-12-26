namespace Workshop.Editing;

/// <summary>Follows a disabled record's replacements through the table holding it.</summary>
public static class ContentReplacements
{
    /// <summary>How many replacements a lookup follows from a disabled record before giving up: past any real chain, so a cycle (which the table already flags at its field) ends.</summary>
    private const int MaximumReplacementHops = 64;

    /// <summary>Whether naming named in table reaches id: named is id, or a held record on named's chain of replacements is -- so a scroll naming a disabled spell is re-evaluated when its replacement changes.</summary>
    /// <param name="table">The held table named and id are in; null when it isn't held, so only named itself reaches.</param>
    public static bool Reaches(IContentEditingTable? table, Guid named, Guid id)
    {
        if (named == id)
        {
            return true;
        }

        if (table is null)
        {
            return false;
        }

        var current = named;
        for (var hops = 0; hops < MaximumReplacementHops && table.IsDisabled(current) && table.ReplacementOf(current) is { } replacement; hops++)
        {
            if (replacement == id)
            {
                return true;
            }

            current = replacement;
        }

        return false;
    }

    /// <summary>What id stands for in table: itself, or the end of a disabled record's replacements.</summary>
    public static Guid Follow(IContentEditingTable table, Guid id)
    {
        var resolved = id;
        for (var hops = 0; hops < MaximumReplacementHops && table.IsDisabled(resolved) && table.ReplacementOf(resolved) is { } replacement; hops++)
        {
            resolved = replacement;
        }

        return resolved;
    }
}
