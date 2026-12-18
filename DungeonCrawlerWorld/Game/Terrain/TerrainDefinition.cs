using Engine.Tags;
using Game.Effects;
using Game.Modules.Auras;
using Game.Modules.Health.Components;
using Game.World;
using Microsoft.Xna.Framework;

namespace Game.Terrain;

/// <summary>Everything every cell of one kind of terrain or structure shares: how it looks, what it's called, and what it does to whatever stands on or near it.</summary>
/// <remarks>
/// <para>
/// Terrain cells are not entities: a cell stores only a TerrainCell -- this definition's registry id -- and everything
/// else is read from here. That is what keeps a 1024x1024x2 neighborhood of terrain to a few megabytes.
/// </para>
/// <para>
/// Every terrain is content: a record of the Terrain table (Terrain.jsonl), its identity the Guid, read across layers
/// like any other table, so master, mods and a save add or replace one by Guid. Code names a built-in by its
/// BuiltInTerrainIds constant.
/// </para>
/// <para>
/// Effects is one list, as an action holds, and each entry's placement says what it does here: an entry placed on
/// each target (EffectPlacement.OnEachTarget) is a contact, applied to whatever steps onto the terrain and, with
/// ContactRepeatEveryFrames, again while it stays (TerrainContactSystem); an AuraSourceGrant is an aura every cell
/// radiates, at the grant's power and size, unscaled -- a cell is no entity. Nothing else may be held
/// (TerrainContentValidation). Effects are read from floors only, never from a structure.
/// </para>
/// <para>
/// The same definitions fill two stores in Map: the floor beneath a MapLayer, and the structure (a wall) standing on a
/// MapLayer. A terrain's sprite is its background: there is no colour under it. Terrain with no sprite draws its
/// glyph, if any, on the map's own flat fill, under its aura's glow.
/// </para>
/// </remarks>
/// <param name="Id">The record's Guid: its identity in every layer, and what content names it by.</param>
public sealed record TerrainDefinition(
    Guid Id,
    string Name,
    string Description,
    string Glyph,
    Color GlyphColor)
{
    private IReadOnlyList<Effect> _effects = [];
    private IReadOnlyList<AuraSourceGrant>? _auras;
    private bool? _hasContact;

    /// <summary>The sprite manifest entry whose cells are this terrain's variants (a wall's face and top), or null for glyph-only terrain. Named only: what it draws as is Presentation's.</summary>
    public Guid? SpriteId { get; init; }

    /// <summary>Structures with the same group join each other (a door frame and the stone wall it sits in); null is the SpriteId, else the Guid.</summary>
    public string? LinkGroup { get; init; }

    /// <summary>No mover can enter a cell holding this, except a Phasing one.</summary>
    public bool BlocksMovement { get; init; }

    /// <summary>What entering a tile of this floor multiplies a path's step by (PathCosts): above 1 a path goes around, below 1 out of its way to cross.</summary>
    public float PathCost { get; init; } = PathCosts.Neutral;

    /// <summary>What the terrain does: its contacts and the auras its cells radiate, each by its entries' placement (see remarks).</summary>
    public IReadOnlyList<Effect> Effects
    {
        get => _effects;
        init
        {
            _effects = value;
            _auras = null;
            _hasContact = null;
        }
    }

    /// <summary>What kind of contact this is (Damage.Fire for lava), for modifiers conditioned on a tag.</summary>
    public GameplayTagSet ContactTags { get; init; }

    /// <summary>How often the contacts apply again while an entity stays on the terrain; null for contacts that apply only on stepping on.</summary>
    public ushort? ContactRepeatEveryFrames { get; init; }

    /// <summary>The body part that touches this ground, for the contacts that ask for it (BodyPartTargeting.GroundContact); the bottommost part when absent or when the entity has no such part.</summary>
    public BodyPartType? GroundContactBodyPart { get; init; }

    /// <summary>Whether any entry is a contact: placed on each target.</summary>
    public bool HasContact => _hasContact ??= _effects.Any(static effect => effect.Entries.Any(static entry => entry.Placement == EffectPlacement.OnEachTarget));

    /// <summary>The auras every cell radiates: Effects' AuraSourceGrants, in list order.</summary>
    public IReadOnlyList<AuraSourceGrant> Auras => _auras ??= [.. _effects.SelectMany(static effect => effect.Entries).OfType<AuraSourceGrant>()];

    public bool Equals(TerrainDefinition? other) =>
        other is not null
        && Id == other.Id && Name == other.Name && Description == other.Description && Glyph == other.Glyph && GlyphColor == other.GlyphColor
        && SpriteId == other.SpriteId && LinkGroup == other.LinkGroup && BlocksMovement == other.BlocksMovement && PathCost == other.PathCost
        && _effects.SequenceEqual(other._effects) && ContactTags.Equals(other.ContactTags)
        && ContactRepeatEveryFrames == other.ContactRepeatEveryFrames && GroundContactBodyPart == other.GroundContactBodyPart;

    public override int GetHashCode() => HashCode.Combine(Id, Name, _effects.Count);
}
