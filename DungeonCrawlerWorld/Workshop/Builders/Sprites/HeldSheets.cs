using Builders.Editing;
using SpriteFormat;
using Workshop.Editing;

namespace Builders.Sprites;

/// <summary>The Sheets table as it is held -- saved or not -- as the sheets every sprite check, preview and the Workshop's manifest read.</summary>
/// <remarks>Built again from the held records only once the table's records have changed (ContentEditingTable.ProblemsVersion), so reading Current costs nothing between edits.</remarks>
public sealed class HeldSheets(ContentEditingTable<SpriteSheetRecord> table)
{
    private int _builtForVersion = -1;
    private SpriteSheets _sheets = SpriteSheets.Empty;

    public ContentEditingTable<SpriteSheetRecord> Table => table;

    /// <summary>Every held sheet as it last decoded, deleted ones left out.</summary>
    public SpriteSheets Current
    {
        get
        {
            if (table.ProblemsVersion != _builtForVersion)
            {
                _builtForVersion = table.ProblemsVersion;
                _sheets = SpriteSheets.FromRecords(table.Documents.Select(static document => document.LastGood));
            }

            return _sheets;
        }
    }
}
