using Engine.Tags;
using Game.Effects;
using Game.Modules.Immunity;
using Game.Modules.Actions;
using Game.Modules.Auras;
using Game.Modules.Inventory;
using Game.Modules.StatModifiers;
using Game.Modules.StatusEffects;
using Game.Tags;
using Game.Terrain;

namespace Game.Content;

/// <summary>The build's content checks for one definition at a time, for a definition made or overridden during a session: declared tags, markup, toggle and targeting rules, the auras, terrain and sprite it names.</summary>
/// <remarks>
/// The same rules the build runs over its whole content after every Configure (ContentTagValidation,
/// ContentMarkupValidation, ActivatorContentValidation, ToggleContentValidation, TargetingContentValidation, PotionTargetingContentValidation, AuraContentRegistration, TerrainReferenceValidation, StatusEffectContentValidation, StatModifierContentValidation, ImmunityContentValidation): each
/// whole-build check is its per-record form run over every definition, so the two can't disagree. Each problem is a
/// sentence naming the definition and the rule; none means it passes.
/// </remarks>
/// <param name="textColorNames">The colour names markup can use (ContentTypeRegistry.TextColorNames).</param>
/// <param name="heldAuraOf">What an aura's Guid means where a record is checked, for the shared-Guid rule; the catalog's registered definition when null.</param>
public sealed class ContentChecks(GameplayTagRegistry gameplayTags, IReadOnlySet<string> textColorNames, AuraCatalog auras, TerrainRegistry terrain, StatusEffectApplierRegistry statusEffectAppliers, ImmunityCatalog immunities, Func<Guid, AuraDefinition?>? heldAuraOf = null, Func<Guid, bool>? terrainExists = null, Func<Guid, bool>? spriteExists = null)
{
    private readonly Func<Guid, AuraDefinition?> _heldAuraOf = heldAuraOf ?? AuraContentRegistration.CatalogDefinitionOf(auras);

    private readonly Func<Guid, bool> _terrainExists = terrainExists ?? (id => terrain.TryGetId(id, out _));

    private readonly Func<Guid, bool> _spriteExists = spriteExists ?? (static _ => true);

    /// <summary>These checks, with every aura a record names compared against heldAuraOf's definition rather than the catalog's -- the Workshop's held records, as edited.</summary>
    public ContentChecks ResolvingAurasThrough(Func<Guid, AuraDefinition?> heldAuraOf) =>
        new(gameplayTags, textColorNames, auras, terrain, statusEffectAppliers, immunities, heldAuraOf, _terrainExists, _spriteExists);

    /// <summary>These checks, with a terrain a record names found when terrainExists says so rather than only when the session registers it -- the Workshop's held records, as edited.</summary>
    public ContentChecks ResolvingTerrainThrough(Func<Guid, bool> terrainExists) =>
        new(gameplayTags, textColorNames, auras, terrain, statusEffectAppliers, immunities, _heldAuraOf, terrainExists, _spriteExists);

    /// <summary>These checks, with a sprite a record names found when spriteExists says so -- the session's content, or the Workshop's held sprites.</summary>
    public ContentChecks ResolvingSpritesThrough(Func<Guid, bool> spriteExists) =>
        new(gameplayTags, textColorNames, auras, terrain, statusEffectAppliers, immunities, _heldAuraOf, _terrainExists, spriteExists);

    /// <summary>Whether a grant of type may name a duration.</summary>
    public bool TakesDuration(StatusEffectType type) => StatusEffectContentValidation.TakesDuration(statusEffectAppliers, type);

    public IReadOnlyList<string> ProblemsOf(ActionDefinition action)
    {
        var heldBy = $"Action '{action.Name}'";
        return
        [
            .. ContentTagValidation.ProblemsOf(gameplayTags, action, heldBy),
            .. ContentMarkupValidation.ProblemsOf(textColorNames, action, heldBy),
            .. ActivatorContentValidation.ProblemsOf(action),
            .. ToggleContentValidation.ProblemsOf(action),
            .. TargetingContentValidation.ProblemsOf(action),
            .. Dodges.ProblemsOf(action, heldBy),
            .. SpriteReferenceValidation.ProblemsOf(_spriteExists, action, heldBy),
            .. StatModifierContentValidation.ProblemsOf(action, heldBy),
            .. ReferenceProblemsOf(entries => EffectEntries.ForEach(action, entries), heldBy),
        ];
    }

    public IReadOnlyList<string> ProblemsOf(ItemDefinition item)
    {
        var heldBy = $"Item '{item.Name}'";
        return
        [
            .. ContentTagValidation.ProblemsOf(gameplayTags, item, heldBy),
            .. ContentMarkupValidation.ProblemsOf(textColorNames, item, heldBy),
            .. ActivatorContentValidation.ProblemsOf(item),
            .. ToggleContentValidation.ProblemsOf(item),
            .. TargetingContentValidation.ProblemsOf(item),
            .. PotionTargetingContentValidation.ProblemsOf(item),
            .. ItemCooldownContentValidation.ProblemsOf(item),
            .. HeldSpellContentValidation.ProblemsOf(item),
            .. Dodges.ProblemsOf(item, heldBy),
            .. SpriteReferenceValidation.ProblemsOf(_spriteExists, item, heldBy),
            .. StatModifierContentValidation.ProblemsOf(item, heldBy),
            .. ReferenceProblemsOf(entries => EffectEntries.ForEach(item, entries), heldBy),
        ];
    }

    public IReadOnlyList<string> ProblemsOf(AuraDefinition aura)
    {
        var heldBy = $"Aura '{aura.Name}'";
        return
        [
            .. ContentTagValidation.ProblemsOf(gameplayTags, aura, heldBy),
            .. ContentMarkupValidation.ProblemsOf(textColorNames, aura, heldBy),
            .. AuraContentValidation.ProblemsOf(aura),
            .. StatModifierContentValidation.ProblemsOf(aura.Effects, heldBy),
            .. ReferenceProblemsOf(entries => EffectEntries.ForEach(aura.Effects, entries), heldBy),
        ];
    }

    public IReadOnlyList<string> ProblemsOf(TerrainDefinition terrainDefinition)
    {
        var heldBy = $"Terrain '{terrainDefinition.Name}'";
        return
        [
            .. ContentTagValidation.ProblemsOf(gameplayTags, terrainDefinition, heldBy),
            .. TerrainContentValidation.ProblemsOf(terrainDefinition),
            .. SpriteReferenceValidation.ProblemsOf(_spriteExists, terrainDefinition, heldBy),
            .. StatModifierContentValidation.ProblemsOf(terrainDefinition.Effects, heldBy),
            .. ReferenceProblemsOf(entries => EffectEntries.ForEach(terrainDefinition.Effects, entries), heldBy),
        ];
    }

    /// <summary>What the entries forEachEntry visits name that this session can't take: terrain nothing registers, a duration for a status effect that takes none or of 0 ticks, and auras clashing with the catalog's.</summary>
    private List<string> ReferenceProblemsOf(Action<Action<IEffectEntry>> forEachEntry, string heldBy)
    {
        var problems = new List<string>();
        var namedAuras = new List<AuraDefinition>();
        forEachEntry(entry =>
        {
            problems.AddRange(TerrainReferenceValidation.ProblemsOf(_terrainExists, entry, heldBy));
            problems.AddRange(StatusEffectContentValidation.ProblemsOf(statusEffectAppliers, entry, heldBy));
            problems.AddRange(ImmunityContentValidation.ProblemsOf(immunities, entry, heldBy));
            namedAuras.AddRange(entry.ReferencedAuras);
        });

        problems.AddRange(AuraContentRegistration.ProblemsOf(auras, _heldAuraOf, namedAuras, heldBy));
        return problems;
    }
}
