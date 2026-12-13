using Game.Modules;
using Game.Modules.Actions;
using Game.Terrain;

namespace Game.Content;

/// <summary>Checks that every sprite the content names -- an action's, an item's, a terrain's -- is held by some layer's Sprites table.</summary>
/// <remarks>
/// Sprites are presentation content: the build reads only the Sprites table's index (GameContent.HasSprite), never a sprite. A
/// reference to a sprite nothing holds fails its record at its file, line and column, as a reference to a missing terrain or aura
/// does, rather than quietly drawing a glyph; a sprite that is held but was left out at run time for breaking a rule still draws its
/// glyph. Blueprints and loot boxes name sprites from code (BuiltInSpriteIds), so they aren't records and aren't checked here.
/// </remarks>
public static class SpriteReferenceValidation
{
    /// <summary>Throws on a sprite reference a master or mod record makes to nothing -- or, in a build that CollectsContentFailures, reports every one.</summary>
    /// <exception cref="InvalidOperationException">A master or mod record names a sprite no layer holds, listing every one.</exception>
    public static void EnsureHeld(GameModuleContext context)
    {
        var failures = context.Content.SpriteReferenceFailures();
        if (failures.Count == 0)
        {
            return;
        }

        if (context.CollectsContentFailures)
        {
            context.ReportContentFailures(failures);
            return;
        }

        context.Content.ThrowIfFailed(failures);
    }

    /// <summary>A sentence for definition's sprite when spriteExists doesn't find it, naming heldBy -- the per-record form, for a definition made or edited during a session.</summary>
    public static IEnumerable<string> ProblemsOf(Func<Guid, bool> spriteExists, Guid? spriteId, string heldBy)
    {
        if (spriteId is { } id && !spriteExists(id))
        {
            yield return $"{heldBy} names sprite {Engine.Content.ContentGuid.Format(id)}, which no content layer's {GameContent.SpritesTable} table holds.";
        }
    }

    /// <inheritdoc cref="ProblemsOf(Func{Guid, bool}, Guid?, string)"/>
    public static IEnumerable<string> ProblemsOf(Func<Guid, bool> spriteExists, ActivatableDefinition definition, string heldBy) =>
        ProblemsOf(spriteExists, definition.SpriteId, heldBy);

    /// <inheritdoc cref="ProblemsOf(Func{Guid, bool}, Guid?, string)"/>
    public static IEnumerable<string> ProblemsOf(Func<Guid, bool> spriteExists, TerrainDefinition definition, string heldBy) =>
        ProblemsOf(spriteExists, definition.SpriteId, heldBy);
}
