using Engine.Content;
using Game.Views;
using UIEngine.Rendering;

namespace Presentation.Rendering;

/// <summary>Reports every sprite the content declares that the loaded manifest doesn't have, once each, at startup.</summary>
/// <remarks>
/// A missing sprite is not a failure here: whatever names it draws its glyph. Content records that name a sprite no layer holds already
/// failed the build (SpriteReferenceValidation); what is left is code naming one (BuiltInSpriteIds) and a sprite the manifest left out
/// for breaking a rule. Game never sees the manifest, so Presentation checks, once the session and the manifest both exist.
/// </remarks>
public static class MissingSpriteCheck
{
    /// <summary>Writes one line to output per declared sprite the manifest lacks, and returns them.</summary>
    public static IReadOnlyList<DeclaredSpriteId> Report(ContentSpriteIds contentSpriteIds, SpriteManifestResolver sprites, TextWriter output)
    {
        var missing = contentSpriteIds.Collect().Where(declared => !sprites.Contains(declared.SpriteId)).ToList();
        foreach (var declared in missing)
        {
            output.WriteLine($"Sprite {ContentGuid.Format(declared.SpriteId)} ({declared.DeclaredBy}) is not in the sprite manifest; it draws its glyph.");
        }

        return missing;
    }
}
