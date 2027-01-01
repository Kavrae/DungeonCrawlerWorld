using Engine.Content;

namespace Game.Bootstrap;

/// <summary>What to tell the player about a save the game went on from that isn't played as it was made.</summary>
public static class LoadedSaveNotice
{
    /// <param name="modsThen">The mods that were on when the save was made.</param>
    /// <param name="lost">The save's own records this game left out.</param>
    /// <returns>Null when the same mods are on and nothing was left out.</returns>
    public static PlayerStartupNotice? For(string saveName, IReadOnlyList<string> modsThen, IReadOnlyList<string> modsNow, IReadOnlyList<ContentFailure> lost)
    {
        var parts = new List<string>();
        AddMods("These mods were on when the save was made, and are off now", modsThen.Except(modsNow, StringComparer.OrdinalIgnoreCase));
        AddMods("These mods are on now, and weren't when the save was made", modsNow.Except(modsThen, StringComparer.OrdinalIgnoreCase));
        if (lost.Count > 0)
        {
            parts.Add($"These things made in the save can't be used now, and are left out of this game. They are still in the save:\n{PlayerStartup.Listed([.. lost.Select(static failure => $"{failure.Location}: {failure.Reason}")])}");
        }

        return parts.Count == 0 ? null : new PlayerStartupNotice(PlayerStartup.SaveNoticeTitle, $"This game goes on from the save '{saveName}'.\n\n{string.Join("\n\n", parts)}");

        void AddMods(string what, IEnumerable<string> mods)
        {
            var names = mods.ToList();
            if (names.Count > 0)
            {
                parts.Add($"{what}:\n{PlayerStartup.Listed(names)}");
            }
        }
    }
}
