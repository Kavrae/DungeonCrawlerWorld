using Builders.Editing;
using SpriteFormat;
using UIEngine.Rendering;
using Workshop.Editing;

namespace Builders.Sprites;

/// <summary>Keeps the Workshop's sprite manifest equal to the Sprites and Sheets tables as they are held -- saved or not -- so every icon, preview and map the Workshop draws shows a sprite edit at once.</summary>
/// <remarks>
/// Each Update between frames, once either table's records have changed (ContentEditingTable.ProblemsVersion), the manifest is
/// built again from every held record over the held sheets (a disabled one as a redirect to its replacement) and swapped in through
/// SpriteSheetService.ReplaceSprites. A record breaking a rule is left out, as the game leaves it out, and draws its glyph.
/// </remarks>
public sealed class HeldSprites(ContentEditingTable<SpriteManifestEntry> table, HeldSheets sheets, SpriteSheetService spriteSheetService, SpritePlacementRules reachBox)
{
    private int _builtForVersion = -1;
    private int _builtForSheetsVersion = -1;

    public void Update()
    {
        if (table.ProblemsVersion == _builtForVersion && sheets.Table.ProblemsVersion == _builtForSheetsVersion)
        {
            return;
        }

        _builtForVersion = table.ProblemsVersion;
        _builtForSheetsVersion = sheets.Table.ProblemsVersion;
        spriteSheetService.ReplaceSprites(new SpriteManifestResolver(ManifestOf(table, sheets.Current, reachBox)));
    }

    /// <summary>The manifest the table's held records make over sheets, held to reachBox: each enabled record as it last decoded, and each disabled one with a replacement as a redirect to it.</summary>
    public static SpriteManifest ManifestOf(ContentEditingTable<SpriteManifestEntry> table, SpriteSheets sheets, SpritePlacementRules reachBox)
    {
        var entries = new List<SpriteManifestEntry>();
        var redirects = new Dictionary<Guid, Guid>();
        foreach (var document in table.Documents)
        {
            if (!document.IsDisabled)
            {
                entries.Add(document.LastGood);
            }
            else if (document.Replacement is { } replacement)
            {
                redirects[document.Id] = replacement;
            }
        }

        return SpriteManifest.FromEntries(entries, redirects, sheets, reachBox);
    }
}
