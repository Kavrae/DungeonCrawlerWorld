using Engine.Tags;
using Game.Bootstrap;
using Game.Modules.Immunity;
using Game.Modules.Inventory;
using Game.Modules.StatusEffects;
using Game.Terrain;
using Game.Views;
using UIEngine.Input;

namespace Presentation.UI;

/// <summary>Where effect text finds the names it shows: gameplay tags, terrain, immunities, how long a status effect's duration tick lasts, what caused a modifier, items, and the player's keys.</summary>
/// <remarks>Each is optional: without one, a line falls back to the raw name (a tag's name, a terrain's key), counts in ticks, calls a modifier's cause "Modifier", or names a default key.</remarks>
public sealed record EffectTextNames(GameplayTagRegistry? Tags = null, TerrainRegistry? Terrain = null, StatusEffectDisplayRegistry? StatusEffects = null, ActionSourceNaming? Sources = null, ItemCatalog? Items = null, ImmunityCatalog? Immunities = null, InputActionMap? InputActions = null)
{
    public static readonly EffectTextNames None = new();

    /// <summary>Every name a session's catalogs hold, and its views' names for what caused an effect.</summary>
    public static EffectTextNames Of(GameCatalogs catalogs, ActionSourceNaming? sources = null, InputActionMap? inputActions = null) => new(catalogs.GameplayTags, catalogs.Terrain, catalogs.StatusEffectDisplays, sources, catalogs.ItemCatalog, catalogs.Immunities, inputActions);

    /// <summary>tag's display name, or its name without a registry.</summary>
    public string DisplayNameOf(GameplayTag tag) => Tags?.GetDisplayName(tag) ?? tag.LastSegment;

    /// <summary>The name of the item itemId, or its Guid when there is no catalog or it holds no such item.</summary>
    public string ItemNameOf(Guid itemId) => Items is not null && Items.TryGet(itemId, out var item) ? item.Name : itemId.ToString();

    /// <summary>The name of the immunity immunityId, or its Guid when there is no catalog or it holds no such immunity.</summary>
    public string ImmunityNameOf(Guid immunityId) => Immunities is not null && Immunities.TryGet(immunityId, out var immunity) ? immunity.Name : immunityId.ToString();

    /// <summary>The colour name of the immunity immunityId (EffectKeywords.ImmunityColorOf), or null when it isn't known.</summary>
    public string? ImmunityColorOf(Guid immunityId) => Immunities is not null && Immunities.TryGet(immunityId, out var immunity) ? EffectKeywords.ImmunityColorOf(immunity) : null;

    /// <summary>What tag means, or its name without a registry.</summary>
    public string DescriptionOf(GameplayTag tag) => Tags?.GetDescription(tag) ?? tag.Name;

    /// <summary>tag's plural display name, or its name without a registry.</summary>
    public string PluralDisplayNameOf(GameplayTag tag) => Tags?.GetPluralDisplayName(tag) ?? tag.LastSegment;

    /// <summary>The name of the terrain terrainId names, or the Guid itself when there is none.</summary>
    public string TerrainNameOf(Guid terrainId) =>
        Terrain is not null && Terrain.TryGet(terrainId, out var definition) ? definition.Name : terrainId.ToString();

    /// <summary>The colour name of the terrain terrainId names: the first damage its effects deal (Lava is Fire), or null for one with none.</summary>
    public string? TerrainColorOf(Guid terrainId) =>
        Terrain is not null && Terrain.TryGet(terrainId, out var definition) ? EffectKeywords.FirstDamageColorOf(definition.Effects) : null;

    /// <summary>How long one duration tick of effectType lasts, in frames, or null when it isn't known.</summary>
    public ushort? FramesPerDurationTickOf(StatusEffectType effectType) =>
        StatusEffects is not null && StatusEffects.TryGet(effectType, out var display) ? display.FramesPerDurationTick : null;
}
