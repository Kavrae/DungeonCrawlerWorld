using System.Text.Json;
using System.Text.Json.Nodes;
using Engine.Content;
using Engine.Text;
using SpriteFormat;
using UIEngine.UI;
using Workshop;
using Workshop.Editing;
using Workshop.Sprites;

namespace Builders.Sprites;

/// <summary>What the Sprites tab's inspector asks the tab: the sprite a record is, and the cell chosen for it.</summary>
public interface ISpriteCellPicking
{
    /// <summary>The record shown in the inspector; null when none is.</summary>
    Guid? InspectedId { get; }

    /// <summary>Sprite id as last decoded, as the tab shows it; null for a record the tab doesn't hold.</summary>
    SpriteEntryView? ViewOf(Guid id);

    /// <summary>The cell chosen last for sprite id; null before one is.</summary>
    SpriteCellSelection? SelectedCellOf(Guid id);

    /// <summary>Makes cell sprite id's selected cell, everywhere the tab shows it -- the inspector's rows included.</summary>
    void ChooseCell(Guid id, SpriteCellSelection cell);

    /// <summary>Runs edit on sprite id as it is now and applies what it makes as one undo step, selecting the cell it names; a refusal goes to the status line.</summary>
    void Edit(Guid id, Func<SpriteManifestEntry, SpriteEditResult> edit);

    /// <summary>Whether cell may be turned a quarter: it is square on its sheet.</summary>
    bool CanQuarterTurn(SpriteManifestCell cell);

    /// <summary>Asks which slots of its set the piece in slot cell of sprite id is copied into, and how, then copies it as one step.</summary>
    void OpenCopyTo(Guid id, SpriteCellSelection cell);

    /// <summary>Asks how part partIndex of sprite id fills its empty slots -- mirrored, turned -- then fills them as one step.</summary>
    void OpenFillEmpty(Guid id, int partIndex);
}

/// <summary>
/// The Sprites tab's inspector over the game's: each part's cells -- the face's at the root, a wall top's under Top, alike -- as a
/// picker under that part's own Linking (SpriteCellPicker), the picked cell's fields under the picker holding it, and a linked
/// part's variant set chances on the sets themselves, each a percent field, with New variant set beside them.
/// </summary>
/// <remarks>
/// The cell lists are never shown as lists: the picker stands for both, so a top's cells read as the face's do. A "+" adds
/// a cell on the sheet of the part's selected or last cell, one span along, and picks it; a part with no cell starts on the
/// sprite's first sheet, else the first sheet held. Going to a field inside a cell (a problem, a change) picks that cell.
/// Changing one set's chance shares the rest among the others in proportion (Rebalanced), so the chances always add up to
/// 100; New variant set copies the last set and gives the copy an equal share; Delete beside each set, while there are several, removes it
/// and its slots, sharing its chance among the rest (WithoutSet). Each is one undo step. A sprite of one cell has a second
/// picker under its cells, its sizes (SpriteSizePicker), picked and edited as a cell is.
/// </remarks>
public sealed class SpriteInspectorSource(IContentInspectorSource inner, ElementPoolService elementPool, SpriteCellDrawer drawer)
    : DelegatingContentInspectorSource(inner)
{
    /// <summary>The picker's heading.</summary>
    public const string CellsTitle = "Cells";

    /// <summary>The sizes picker's heading.</summary>
    public const string SizesTitle = "Sizes";

    /// <summary>The list a sprite's sizes are in.</summary>
    public static readonly ContentPath SizesPath = ContentPath.Root.Key(SpriteContentCodecs.SizesKey);

    private static readonly HashSet<string> PartTypeNames = new(StringComparer.Ordinal) { nameof(SpriteManifestEntry), nameof(SpriteManifestPart) };

    /// <summary>The tab cells are picked for; set once it is built.</summary>
    public ISpriteCellPicking? Picking { get; set; }

    /// <summary>The list a part's cells are in: the face's at the root, a wall's top's under "top".</summary>
    public static ContentPath CellsPathOf(int partIndex) =>
        partIndex == 0 ? ContentPath.Root.Key(SpriteContentCodecs.CellsKey) : ContentPath.Root.Key(SpriteContentCodecs.TopKey).Key(SpriteContentCodecs.CellsKey);

    /// <summary>A sprite part's Linking just before its cells: it decides how they are picked and drawn.</summary>
    public override IReadOnlyList<ContentField> FieldsInDisplayOrder(ContentSchema schema)
    {
        var fields = base.FieldsInDisplayOrder(schema);
        if (!PartTypeNames.Contains(schema.TypeName) || fields.FirstOrDefault(static field => field.Key == SpriteContentCodecs.LinkingKey) is not { } linking)
        {
            return fields;
        }

        var reordered = fields.Where(static field => field.Key != SpriteContentCodecs.LinkingKey).ToList();
        var cells = reordered.FindIndex(static field => field.Key == SpriteContentCodecs.CellsKey);
        reordered.Insert(cells < 0 ? reordered.Count : cells, linking);
        return reordered;
    }

    /// <summary>What each kind of Linking means, as Linking's tooltip: a paragraph each.</summary>
    public static readonly FormattedText LinkingHint = FormattedText.Parse(
        "[b]None:[/b] the cells are options, and each tile draws one of them at random.\n\n" +
        "[b]Horizontal:[/b] a wall's face. Each set holds 4 slots -- standalone, left end, right end and middle -- and a tile draws the one matching whether walls stand east and west of it.\n\n" +
        "[b]Cardinal:[/b] a wall's top. Each set holds 16 slots, one per combination of the north, east, south and west sides joining another wall, and a tile draws the one matching its neighbours.\n\n" +
        "With several sets, each tile picks one set at random first.");

    public override FormattedText? HintFor(ContentSchema schema, ContentField field) =>
        PartTypeNames.Contains(schema.TypeName) && field.Key == SpriteContentCodecs.LinkingKey ? LinkingHint : base.HintFor(schema, field);

    public override bool IsShownByPicker(ContentSchema schema, ContentField field) =>
        PartTypeNames.Contains(schema.TypeName) && field.Key is SpriteContentCodecs.CellsKey or SpriteContentCodecs.VariantWeightsKey or SpriteContentCodecs.SizesKey || base.IsShownByPicker(schema, field);

    private static readonly SpriteEntryKind[] KindsInOrder = [SpriteEntryKind.Options, SpriteEntryKind.LinkedSet, SpriteEntryKind.Wall];

    /// <summary>What Kind tells: how each kind lays out its cells, and what changing it does to them.</summary>
    public static readonly FormattedText KindHint = FormattedText.Parse(
        "[b]Options:[/b] cells drawn at random, one per tile.\n\n" +
        "[b]Linked set:[/b] slots chosen by which neighbours join, as a floor edge or a wall's top.\n\n" +
        "[b]Wall:[/b] a face, joined east and west, and a top above it with its own slots.\n\n" +
        "Changing it reshapes the cells as one step: options become one variant set each, and a linked part's filled pieces become options.");

    /// <summary>Kind, a property row above Linking: Options, Linked set or Wall, read from the sprite's fields; a change reshapes the cells as one step (SpritePartEdits.ChangeKind).</summary>
    public override ContentInspectorChoice? ChoiceFor(ContentSchema schema) =>
        schema.TypeName == nameof(SpriteManifestEntry)
            ? new ContentInspectorChoice("Kind", SpriteContentCodecs.LinkingKey, [.. KindsInOrder.Select(SpriteDetailsContent.KindText)], static json => Array.IndexOf(KindsInOrder, KindOf(json)), ChooseKind, KindHint)
            : base.ChoiceFor(schema);

    /// <summary>The kind the sprite's fields make: SpritePartEdits.KindOf, the browser's and ChangeKind's rule, of the record as it decodes; read from the same two fields directly while it doesn't decode.</summary>
    private static SpriteEntryKind KindOf(JsonElement json) =>
        ContentTable.ReadLine<SpriteManifestEntry>(System.Text.Encoding.UTF8.GetBytes(json.GetRawText()), SpriteManifest.FileName, 1, SpriteManifest.Types, NoContentReferences.Instance, []) is { } entry
            ? SpritePartEdits.KindOf(entry)
        : json.TryGetProperty(SpriteContentCodecs.TopKey, out var top) && top.ValueKind == JsonValueKind.Object ? SpriteEntryKind.Wall
        : json.TryGetProperty(SpriteContentCodecs.LinkingKey, out var linking) && linking.ValueKind == JsonValueKind.String && linking.GetString() != nameof(SpriteLinking.None) ? SpriteEntryKind.LinkedSet
        : SpriteEntryKind.Options;

    private void ChooseKind(int index)
    {
        if (Picking is { } picking && picking.InspectedId is { } id && index >= 0 && index < KindsInOrder.Length)
        {
            picking.Edit(id, entry => SpritePartEdits.ChangeKind(entry, KindsInOrder[index]));
        }
    }

    public override IReadOnlyList<ContentInspectorPicker> PickersFor(ContentSchema schema, JsonElement json) => schema.TypeName switch
    {
        nameof(SpriteManifestEntry) => InspectedWith(0) is var (_, view) && (view.Entry.Sizes.Count > 0 || SpritePartEdits.CanHaveSizes(view.Entry)) ? [PickerOf(0), SizesPicker()] : [PickerOf(0)],
        nameof(SpriteManifestPart) => [PickerOf(1)],
        _ => base.PickersFor(schema, json),
    };

    public override void FocusingField(ContentPath path)
    {
        if (Picking is { InspectedId: { } id } picking && SpritesTab.CellAt(path) is { } cell)
        {
            picking.ChooseCell(id, cell);
        }

        base.FocusingField(path);
    }

    /// <summary>The picker of part partIndex -- the face's (or an options sprite's) at the root, a wall top's under Top -- each under its own Linking.</summary>
    private ContentInspectorPicker PickerOf(int partIndex) =>
        new(CellsTitle, SpriteContentCodecs.CellsKey, (json, width) => HeightOf(partIndex, width), fill => Fill(partIndex, fill), (json, _) => PickedElement(partIndex, json), ElementTitle);

    /// <summary>The picker of the sprite's sizes, under its cells: only for a sprite that may have sizes, or that has some to remove.</summary>
    private ContentInspectorPicker SizesPicker() =>
        new(SizesTitle, SpriteContentCodecs.CellsKey,
            (_, width) => SpriteSizePicker.HeightOf(InspectedWith(0)?.View.Entry.Sizes.Count ?? 0, width),
            FillSizes,
            (_, _) => InspectedWith(0) is var (id, view) && Picking?.SelectedCellOf(id) is { IsSize: true } size && size.CellIn(view) is not null ? SizesPath.Element(size.CellIndex) : null,
            ElementTitle);

    private void FillSizes(ContentInspectorPickerFill fill)
    {
        if (InspectedWith(0) is not var (id, view) || Picking is not { } picking)
        {
            return;
        }

        SpriteSizePicker.Build(elementPool, fill.Host, fill.Width, drawer, view, picking.SelectedCellOf(id), cell => WorstProblemOf(fill.Problems, cell),
            chosen: cell => picking.ChooseCell(id, cell),
            added: () => picking.Edit(id, entry => SpritePartEdits.AddSize(entry, drawer.Sheets)),
            removed: cell => picking.Edit(id, entry => SpritePartEdits.RemoveSize(entry, cell.CellIndex)));
    }

    /// <summary>The inspected sprite as last decoded, when it has part partIndex.</summary>
    private (Guid Id, SpriteEntryView View)? InspectedWith(int partIndex) =>
        Picking is { InspectedId: { } id } picking && picking.ViewOf(id) is { } view && partIndex < view.Parts.Count ? (id, view) : null;

    private float HeightOf(int partIndex, float width) =>
        InspectedWith(partIndex) is { } inspected ? SpriteCellPicker.HeightOf(inspected.View, partIndex, width) : SpriteCellPicker.HeadingHeight + SpriteCellPicker.TileSize;

    private void Fill(int partIndex, ContentInspectorPickerFill fill)
    {
        if (InspectedWith(partIndex) is not var (id, view) || Picking is not { } picking)
        {
            return;
        }

        var selected = SpriteCellSelection.Resolve(view, picking.SelectedCellOf(id));
        var cellCount = CellCountOf(fill.Json);
        var part = view.Parts[partIndex];
        SpriteCellPicker.Build(elementPool, fill.Host, fill.Width, drawer, view, partIndex, selected, cell => WorstProblemOf(fill.Problems, cell), new SpriteCellPickerActions(
            Chosen: cell => picking.ChooseCell(id, cell),
            Added: () =>
            {
                picking.ChooseCell(id, new SpriteCellSelection(partIndex, cellCount));
                fill.AddTo(CellsPathOf(partIndex), NewCellJson(view, partIndex, selected));
            },
            ChanceChanged: (set, percent) => ChangeChance(fill, part, set, percent),
            TintChanged: (set, tint) => picking.Edit(id, entry => SpritePartEdits.TintSet(entry, partIndex, set, tint)),
            NewSet: () => AddVariantSet(fill, part, id, partIndex),
            DeleteSet: set => DeleteVariantSet(fill, part, id, partIndex, set),
            Removed: cell => picking.Edit(id, entry => SpritePartEdits.Remove(entry, cell.PartIndex, cell.CellIndex)),
            CopyTo: () =>
            {
                if (picking.SelectedCellOf(id) is { } chosen && chosen.PartIndex == partIndex)
                {
                    picking.OpenCopyTo(id, chosen);
                }
            },
            FillEmpty: () => picking.OpenFillEmpty(id, partIndex)));
    }

    /// <summary>Sets set's chance to percent and shares the rest among the other sets in their present proportions (equally when they hold none), as one step.</summary>
    private static void ChangeChance(ContentInspectorPickerFill fill, SpriteEntryPartView part, int set, int percent)
    {
        if (part.Layout is not { } layout)
        {
            return;
        }

        var sets = Math.Max(1, (part.Part.Cells.Count + layout.SlotCount - 1) / layout.SlotCount);
        var chances = SpriteCellPicker.ChancesOf(part.Part, sets);
        var rebalanced = Rebalanced(chances, set, Math.Clamp(percent, 0, SpriteLinks.PercentileRange));
        fill.Change($"Change variant set {set + 1}'s chance", record => record.SetField(fill.ObjectPath, fill.Schema, SpriteContentCodecs.VariantWeightsKey, new JsonArray([.. rebalanced.Select(static chance => (JsonNode)chance)])));
    }

    /// <summary>Removes set and its slots -- never the only set -- sharing its chance among the sets left in their proportions, and picks the first slot of the set before it (the new first set's, when it was the first), as one step.</summary>
    private void DeleteVariantSet(ContentInspectorPickerFill fill, SpriteEntryPartView part, Guid id, int partIndex, int set)
    {
        if (part.Layout is not { } layout || set < 0)
        {
            return;
        }

        JsonArray cells = fill.Json.TryGetProperty(SpriteContentCodecs.CellsKey, out var cellsJson) && JsonNode.Parse(cellsJson.GetRawText()) is JsonArray array ? array : [];
        var sets = Math.Max(1, (cells.Count + layout.SlotCount - 1) / layout.SlotCount);
        if (set >= sets || sets == 1)
        {
            return;
        }

        var first = set * layout.SlotCount;
        for (var removed = Math.Min(layout.SlotCount, cells.Count - first); removed > 0; removed--)
        {
            cells.RemoveAt(first);
        }

        int[]? chances = null;
        if (part.Part.VariantWeights is { } weights && weights.Count == sets)
        {
            chances = WithoutSet(weights, set);
        }

        Picking?.ChooseCell(id, new SpriteCellSelection(partIndex, Math.Max(0, set - 1) * layout.SlotCount));
        fill.Change($"Delete variant set {set + 1}", record =>
        {
            record.SetField(fill.ObjectPath, fill.Schema, SpriteContentCodecs.CellsKey, cells.DeepClone());
            if (chances is not null)
            {
                record.SetField(fill.ObjectPath, fill.Schema, SpriteContentCodecs.VariantWeightsKey, new JsonArray([.. chances.Select(static chance => (JsonNode)chance)]));
            }
        });
    }

    /// <summary>chances without set's, the rest scaled in their proportions to add up to the whole range again (equal shares when they held nothing).</summary>
    public static int[] WithoutSet(IReadOnlyList<int> chances, int set)
    {
        var left = chances.Where((_, index) => index != set).ToList();
        return [.. Rebalanced([0, .. left], 0, 0).Skip(1)];
    }

    /// <summary>chances with set at percent, the others sharing the rest in proportion to what they held, whole numbers adding up to the whole range.</summary>
    public static int[] Rebalanced(IReadOnlyList<int> chances, int set, int percent)
    {
        var result = new int[chances.Count];
        result[set] = percent;
        var others = Enumerable.Range(0, chances.Count).Where(index => index != set).ToList();
        if (others.Count == 0)
        {
            result[set] = SpriteLinks.PercentileRange;
            return result;
        }

        var rest = SpriteLinks.PercentileRange - percent;
        var held = others.Sum(index => chances[index]);
        var shares = others.Select(index => held > 0 ? rest * (double)chances[index] / held : rest / (double)others.Count).ToList();
        for (var position = 0; position < others.Count; position++)
        {
            result[others[position]] = (int)Math.Floor(shares[position]);
        }

        var left = rest - others.Sum(index => result[index]);
        foreach (var position in Enumerable.Range(0, others.Count).OrderByDescending(position => shares[position] - Math.Floor(shares[position])).Take(left))
        {
            result[others[position]]++;
        }

        return result;
    }

    /// <summary>Adds a variant set copying the last -- the last filled out with empty slots first -- giving it an equal share of the chances when the part holds any, and picks its first slot, as one step.</summary>
    private void AddVariantSet(ContentInspectorPickerFill fill, SpriteEntryPartView part, Guid id, int partIndex)
    {
        if (part.Layout is not { } layout)
        {
            return;
        }

        JsonArray cells = fill.Json.TryGetProperty(SpriteContentCodecs.CellsKey, out var cellsJson) && JsonNode.Parse(cellsJson.GetRawText()) is JsonArray array ? array : [];
        while (cells.Count == 0 || cells.Count % layout.SlotCount != 0)
        {
            cells.Add(null);
        }

        var sets = cells.Count / layout.SlotCount;
        var firstOfNew = cells.Count;
        foreach (var cell in cells.Skip(firstOfNew - layout.SlotCount).ToList())
        {
            cells.Add(cell?.DeepClone());
        }

        int[]? chances = null;
        if (part.Part.VariantWeights is { } weights && weights.Count == sets)
        {
            chances = Rebalanced([.. weights, 0], sets, SpriteLinks.PercentileRange / (sets + 1));
        }

        Picking?.ChooseCell(id, new SpriteCellSelection(partIndex, firstOfNew));
        fill.Change($"Add variant set {sets + 1}", record =>
        {
            record.SetField(fill.ObjectPath, fill.Schema, SpriteContentCodecs.CellsKey, cells.DeepClone());
            if (chances is not null)
            {
                record.SetField(fill.ObjectPath, fill.Schema, SpriteContentCodecs.VariantWeightsKey, new JsonArray([.. chances.Select(static chance => (JsonNode)chance)]));
            }
        });
    }

    /// <summary>The cell of part partIndex picked, json being the part: the one chosen while the part holds it, else the sprite's first when that is in this part; null when the chosen cell is in the other part, or is a size.</summary>
    private ContentPath? PickedElement(int partIndex, JsonElement json)
    {
        if (InspectedWith(partIndex) is not var (id, view) || Picking is not { } picking)
        {
            return null;
        }

        if (picking.SelectedCellOf(id) is { IsSize: true } size && size.CellIn(view) is not null)
        {
            return null;
        }

        var cells = CellCountOf(json);
        var chosen = picking.SelectedCellOf(id) is { } raw && raw.PartIndex < view.Parts.Count ? raw : SpriteCellSelection.Resolve(view, null);
        return chosen is { } cell && cell.PartIndex == partIndex && cell.CellIndex < cells ? CellsPathOf(partIndex).Element(cell.CellIndex) : null;
    }

    /// <summary>"Cell 3 of 5", "Top: cell 2 of 20: slot N+E, set 1" -- as Sprite Details heads it; "New cell" for one the sprite as last decoded doesn't hold yet.</summary>
    private string ElementTitle(ContentPath path) =>
        SpritesTab.CellAt(path) is { } cell && Picking is { InspectedId: { } id } picking && picking.ViewOf(id) is { } view && cell.CellIn(view) is not null
            ? cell.Describe(view)
            : "New cell";

    private static int CellCountOf(JsonElement part) =>
        part.ValueKind == JsonValueKind.Object && part.TryGetProperty(SpriteContentCodecs.CellsKey, out var cells) && cells.ValueKind == JsonValueKind.Array ? cells.GetArrayLength() : 0;

    private static WorkshopProblemSeverity? WorstProblemOf(IReadOnlyList<ContentFieldProblem> problems, SpriteCellSelection cell)
    {
        WorkshopProblemSeverity? worst = null;
        foreach (var problem in problems)
        {
            if (SpritesTab.CellAt(problem.Path) == cell)
            {
                if (!problem.IsWarning)
                {
                    return WorkshopProblemSeverity.Error;
                }

                worst = WorkshopProblemSeverity.Warning;
            }
        }

        return worst;
    }

    /// <summary>A new cell for part partIndex, in the tint of the variant set it joins: on the sheet of its selected or last cell, just after it and on the sheet's grid (SpritePartEdits.NextCellAfter); else on the sprite's first sheet, else the first sheet held, at its top-left.</summary>
    private JsonObject NewCellJson(SpriteEntryView view, int partIndex, SpriteCellSelection? selected)
    {
        var json = NewCellPlaceJson(view, partIndex, selected);
        var part = view.Parts[partIndex];
        if (json.Count > 0 && part.Layout is { } layout && SpritePartEdits.SetTintOf(part.Part.Cells, layout, part.Part.Cells.Count / layout.SlotCount) is { } tint)
        {
            json[SpriteContentCodecs.TintKey] = SpriteContentCodecs.PackTint(tint);
        }

        return json;
    }

    private JsonObject NewCellPlaceJson(SpriteEntryView view, int partIndex, SpriteCellSelection? selected)
    {
        var cells = view.Parts[partIndex].Part.Cells;
        var from = selected is { } chosen && chosen.PartIndex == partIndex ? chosen.CellIn(view) : null;
        from ??= cells.LastOrDefault(static cell => cell is not null);
        if (from is { } neighbour)
        {
            var (column, row) = drawer.Sheets.SheetOf(neighbour) is { } neighbourSheet
                ? SpritePartEdits.NextCellAfter(neighbour, neighbourSheet, drawer.TextureOf(neighbourSheet) is { } texture ? (texture.Width, texture.Height) : null)
                : (neighbour.Column + neighbour.EffectiveColumnSpan, neighbour.Row);
            return new JsonObject
            {
                [SpriteContentCodecs.SheetKey] = ContentGuid.Format(neighbour.SheetId),
                [SpriteContentCodecs.ColumnKey] = column,
                [SpriteContentCodecs.RowKey] = row,
            };
        }

        var sheet = view.Sheets.FirstOrDefault() ?? drawer.Sheets.All.FirstOrDefault();
        return sheet is null ? [] : new JsonObject { [SpriteContentCodecs.SheetKey] = ContentGuid.Format(sheet.Id) };
    }
}
