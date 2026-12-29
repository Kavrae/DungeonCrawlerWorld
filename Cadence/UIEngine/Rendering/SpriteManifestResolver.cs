using Microsoft.Xna.Framework;
using SpriteFormat;
using System.Diagnostics.CodeAnalysis;

namespace UIEngine.Rendering;

/// <summary>The loaded sprite manifest, resolved for drawing: a sprite's Guid -- with an entity's or a cell's seed -- to the cell it draws as.</summary>
/// <remarks>
/// Built once from the Sprites table Presentation loads at startup, every entry resolved here into the drawing types. Game only names
/// sprites, by Guid, and hands out seeds; which cell, placement, turn and tint they mean is decided here. A disabled sprite's Guid
/// resolves to its replacement (SpriteManifest.Redirects). An absent Guid, or a slot an unfinished set leaves empty, is a miss, and the
/// caller draws its glyph. Safe to read from any thread. Every sprite on one sheet shares one SpriteSheet, which holds the sheet's
/// texture once loaded.
/// </remarks>
public sealed class SpriteManifestResolver
{
    /// <summary>Mixed into an entity's seed before it picks a variant, so the pick doesn't follow the sprite's (EntityAppearance).</summary>
    private const uint EntityVariantSalt = 0x85EBCA6B;

    private readonly Dictionary<Guid, ResolvedEntry> _entriesById = [];
    private readonly Dictionary<string, SpriteSheet> _sheetsByPath = new(StringComparer.Ordinal);

    public SpriteManifestResolver(SpriteManifest manifest)
    {
        ManifestProblems = manifest.Problems;

        foreach (var entry in manifest.Entries)
        {
            if (entry.Cells.Count == 0)
            {
                continue;
            }

            var cells = new SpriteView?[entry.Cells.Count];
            for (var index = 0; index < cells.Length; index++)
            {
                if (entry.Cells[index] is { } cell && manifest.Sheets.SheetOf(cell) is { } sheet)
                {
                    cells[index] = ToSpriteView(cell, sheet, entry.PlacementFor(cell, sheet), SheetFor(sheet));
                }
            }

            if (entry.Sizes.Count > 0 && cells[0] is { } master)
            {
                cells[0] = master with { Sizes = SizesOf(entry, manifest.Sheets) };
            }

            _entriesById[entry.Id] = new ResolvedEntry(cells, new TerrainSpriteSet(entry, manifest.Sheets, SheetFor));
        }

        foreach (var retired in manifest.Redirects.Keys)
        {
            if (manifest.TryGetEntry(retired, out var replacement) && _entriesById.TryGetValue(replacement.Id, out var resolved))
            {
                _entriesById[retired] = resolved;
            }
        }

        Entries = [.. manifest.Entries.Select(entry => new SpriteEntryName(entry.Id, entry.Name)).OrderBy(entry => entry.Name, StringComparer.Ordinal)];
    }

    /// <summary>Loads and checks the Sprites table at path, holding each entry to reachBox; a record that fails or breaks a rule is left out and listed in ManifestProblems.</summary>
    public static SpriteManifestResolver Load(string path, SpritePlacementRules reachBox) => new(SpriteManifest.Load(path, reachBox));

    /// <summary>Why each record left out was left out (SpriteManifest.Problems); a host reports them at startup.</summary>
    public IReadOnlyList<string> ManifestProblems { get; }

    /// <summary>Every loaded sprite's Guid and name, in ordinal order of name -- what a picker of sprites offers.</summary>
    public IReadOnlyList<SpriteEntryName> Entries { get; }

    /// <summary>Writes one line per record the manifest left out, and returns how many there were.</summary>
    public int ReportManifestProblems(TextWriter output)
    {
        foreach (var problem in ManifestProblems)
        {
            output.WriteLine($"Sprite manifest: {problem}");
        }

        return ManifestProblems.Count;
    }

    /// <summary>Whether id names a loaded sprite with any cells, directly or through a disabled sprite's replacement.</summary>
    public bool Contains(Guid id) => _entriesById.ContainsKey(id);

    /// <summary>The first cell listed under id -- the stable choice, for a sprite that must look the same everywhere it's drawn: icons, badges and chrome.</summary>
    public bool TryGetFirst(Guid id, out SpriteView sprite)
    {
        if (_entriesById.TryGetValue(id, out var entry) && entry.Cells[0] is { } first)
        {
            sprite = first;
            return true;
        }

        sprite = default;
        return false;
    }

    /// <summary>The first cell listed under id, or null when there is none or id is null -- TryGetFirst's shape for a caller that keeps the result.</summary>
    public SpriteView? FirstOrNull(Guid? id) => id is { } spriteId && TryGetFirst(spriteId, out var sprite) ? sprite : null;

    /// <summary>The cell an entity of seed draws id as: one of the entry's cells, picked by hashing the seed, so every entity of a blueprint keeps its look whether built or not.</summary>
    public bool TryGetForEntity(Guid id, uint seed, out SpriteView sprite)
    {
        if (_entriesById.TryGetValue(id, out var entry) && entry.Cells[EntityVariant(seed, entry.Cells.Length)] is { } picked)
        {
            sprite = picked;
            return true;
        }

        sprite = default;
        return false;
    }

    /// <summary>id's sprites as terrain draws them: a floor's options, a wall's face and top.</summary>
    public bool TryGetTerrainSprites(Guid id, [NotNullWhen(true)] out TerrainSpriteSet? sprites)
    {
        sprites = _entriesById.GetValueOrDefault(id)?.Terrain;
        return sprites is not null;
    }

    /// <summary>cell, drawn from sheetRecord, in the drawing types, on a texture of its own, placed by placement (null stretches it to whatever it is drawn into).</summary>
    /// <remarks>For a cell outside a resolver; the resolver's own sprites share one SpriteSheet per path.</remarks>
    public static SpriteView ToSpriteView(SpriteManifestCell cell, SpriteSheetRecord sheetRecord, SpritePlacement? placement) =>
        ToSpriteView(cell, sheetRecord, placement, new SpriteSheet(sheetRecord.Path, sheetRecord.Smooth));

    internal static SpriteView ToSpriteView(SpriteManifestCell cell, SpriteSheetRecord sheetRecord, SpritePlacement? placement, SpriteSheet sheet)
    {
        var source = cell.SourceRectangleOn(sheetRecord);
        Color? tint = cell.TintColor is { } color ? Color.FromNonPremultiplied(color.R, color.G, color.B, color.A) : null;
        return new SpriteView(sheet, new Rectangle(source.X, source.Y, source.Width, source.Height), placement, SpriteCellTransform.Of(cell), tint);
    }

    private SpriteSizes SizesOf(SpriteManifestEntry entry, SpriteSheets sheets)
    {
        var sizes = new List<(int Pixels, SpriteView Sprite)>(entry.Sizes.Count);
        foreach (var size in entry.Sizes)
        {
            if (sheets.SheetOf(size.Cell) is { } sheet)
            {
                sizes.Add((size.Pixels, ToSpriteView(size.Cell, sheet, placement: null, SheetFor(sheet))));
            }
        }

        return new SpriteSizes(sizes);
    }

    private SpriteSheet SheetFor(SpriteSheetRecord sheetRecord)
    {
        if (!_sheetsByPath.TryGetValue(sheetRecord.Path, out var sheet))
        {
            sheet = new SpriteSheet(sheetRecord.Path, sheetRecord.Smooth);
            _sheetsByPath.Add(sheetRecord.Path, sheet);
        }

        return sheet;
    }

    private static int EntityVariant(uint seed, int count)
    {
        var mixed = (seed ^ EntityVariantSalt) * 0x9E3779B97F4A7C15UL;
        mixed ^= mixed >> 31;
        return (int)(mixed % (uint)count);
    }

    /// <summary>One manifest entry, resolved: its cells for entities and icons, and its sprites as terrain draws them.</summary>
    private sealed record ResolvedEntry(SpriteView?[] Cells, TerrainSpriteSet Terrain);
}

/// <summary>A loaded sprite as a picker lists it: its Guid and its name.</summary>
public readonly record struct SpriteEntryName(Guid Id, string Name);
