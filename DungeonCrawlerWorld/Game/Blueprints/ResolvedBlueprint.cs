using Engine.Decisions;
using Engine.Math;
using Game.Modules.Actions;
using Game.Modules.Core.Components;
using Game.Modules.Lootboxes;

namespace Game.Blueprints;

/// <summary>A definition with its includes flattened: the order its parts build in, and what the entity it spawns is, computed once.</summary>
/// <remarks>Every reader of "what is this entity" -- its races, classes, actions, look, name and occupancy -- reads this, so none of them walks the includes itself.</remarks>
/// <cleanupVersion>1</cleanupVersion>
public sealed class ResolvedBlueprint
{
    private readonly ActionGrant[] _actions;

    internal ResolvedBlueprint(BlueprintDefinition definition, ushort[] buildOrder, BlueprintDefinition[] credits, ushort[] races, ushort[] classes, ActionGrant[] actions, AuraGrant[] auras, Guid[] immunities, NonBlockingKind[] nonBlocking, EntityAppearance appearance, MapLayer layer, Vector2Byte size, LootboxReward? lootbox, Guid[] contentActionIds, Guid[] contentItemIds, NpcBehaviorGrant[][] behaviorGrantLists, BehaviorModifier[] behaviorModifiers)
    {
        BehaviorGrantLists = behaviorGrantLists;
        BehaviorModifiers = behaviorModifiers;
        ContentActionIds = contentActionIds;
        ContentItemIds = contentItemIds;
        Lootbox = lootbox;
        Layer = layer;
        Size = size;
        Definition = definition;
        BuildOrder = buildOrder;
        Credits = credits;
        Races = races;
        Classes = classes;
        _actions = actions;
        Auras = auras;
        Immunities = immunities;
        NonBlocking = nonBlocking;
        Appearance = appearance;
    }

    public BlueprintDefinition Definition { get; }

    /// <summary>Every action building an entity of it reads from the catalog: each part's grants, what its Build uses (BlueprintDefinition.UsesActions) and its race's default attack, each once.</summary>
    public IReadOnlyList<Guid> ContentActionIds { get; }

    /// <summary>Every item building an entity of it reads from the catalog (BlueprintDefinition.UsesItems), each once.</summary>
    public IReadOnlyList<Guid> ContentItemIds { get; }

    /// <summary>Every definition this one builds, itself last, as registry ids: its includes, and the class combinations its classes hold together.</summary>
    public IReadOnlyList<ushort> BuildOrder { get; }

    /// <summary>What the grants of each part of BuildOrder are credited to, by the same index: the part itself, or for a class feature the first class, else combination, that includes it.</summary>
    public IReadOnlyList<BlueprintDefinition> Credits { get; }

    /// <summary>The races it builds, in build order.</summary>
    public IReadOnlyList<ushort> Races { get; }

    /// <summary>The classes it builds, in build order.</summary>
    public IReadOnlyList<ushort> Classes { get; }

    /// <summary>Every action its definitions grant, one per action: a later definition's grant of an action replaces an earlier one's, so a composite can override what a race gives.</summary>
    public IReadOnlyList<ActionGrant> Actions => _actions;

    /// <summary>Every aura its definitions grant, one per aura: a later definition's grant of an aura replaces an earlier one's.</summary>
    public IReadOnlyList<AuraGrant> Auras { get; }

    /// <summary>Every immunity its definitions grant, each once, in build order.</summary>
    public IReadOnlyList<Guid> Immunities { get; }

    /// <summary>Each part's behavior grants, in build order, for every part that grants any: what NpcBehaviorSets resolves into the set an entity of it decides with.</summary>
    public IReadOnlyList<IReadOnlyList<NpcBehaviorGrant>> BehaviorGrantLists { get; }

    /// <summary>Every part's behavior modifiers, in build order.</summary>
    public IReadOnlyList<BehaviorModifier> BehaviorModifiers { get; }

    /// <summary>Each occupancy kind a part declares, in build order.</summary>
    public IReadOnlyList<NonBlockingKind> NonBlocking { get; }

    public EntityAppearance Appearance { get; }

    /// <summary>The MapLayer an entity of it spawns on unless the spawn names one: the last definition to declare one, a second race aside; Ground when none does.</summary>
    public MapLayer Layer { get; }

    /// <summary>The footprint an entity of it spawns with unless the spawn names one, decided the same way as Layer; 1x1 when none does.</summary>
    public Vector2Byte Size { get; }

    /// <summary>The widest and tallest footprint any entity may have: Huge, 3x3.</summary>
    /// <remarks>
    /// The map draws everything inside the sprite format's reach box -- 2 rows above and 2 columns beside the footprint's
    /// bottom-left tile -- and the row walk overscans by exactly that much; a Huge footprint fills the box. Anything bigger
    /// is built from pieces, never as one entity. A test holds this equal to the reach box's rows above plus one.
    /// </remarks>
    public const byte MaximumFootprintTiles = 3;

    /// <summary>The size of a creature of two races: each side averaged on its own and rounded down.</summary>
    public static Vector2Byte AverageOfRaceSizes(Vector2Byte first, Vector2Byte second) =>
        new((byte)((first.X + second.X) / 2), (byte)((first.Y + second.Y) / 2));

    /// <summary>Throws when size is past MaximumFootprintTiles on either axis, naming whatever asked for it.</summary>
    /// <exception cref="InvalidOperationException">size is too big; the message names subject and the limit.</exception>
    public static void RequireFootprintWithinCap(Vector2Byte size, string subject)
    {
        if (size.X > MaximumFootprintTiles || size.Y > MaximumFootprintTiles)
        {
            throw new InvalidOperationException(
                $"{subject} is {size.X}x{size.Y} tiles; the largest footprint is {MaximumFootprintTiles}x{MaximumFootprintTiles} (Huge). Build anything bigger from pieces.");
        }
    }

    /// <summary>The loot box its killer is granted: the last definition in build order to declare one; null when none does.</summary>
    public LootboxReward? Lootbox { get; }

    /// <summary>Whether it declares everything an entity needs to be drawn and named -- a trait (Boss, Tiny) doesn't, and is only ever built as part of something else.</summary>
    public bool IsSpawnable => Appearance.Missing.Count == 0;

    /// <summary>Whether an entity of it can be spawned unbuilt: only a creature, a blueprint holding a race, is ever left as a skeleton.</summary>
    public bool Deferrable => Races.Count > 0;

    /// <inheritdoc cref="EntityAppearance.NameFor"/>
    public string NameFor(uint seed) => Appearance.NameFor(seed);

    /// <remarks>A scan of an array a handful long, on the path every action activation and NPC decision takes.</remarks>
    public bool TryGetAction(Guid actionId, out ActionGrant grant)
    {
        foreach (var candidate in _actions)
        {
            if (candidate.ActionId == actionId)
            {
                grant = candidate;
                return true;
            }
        }

        grant = null!;
        return false;
    }}
