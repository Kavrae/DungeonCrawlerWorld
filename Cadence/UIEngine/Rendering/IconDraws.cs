using Engine.Diagnostics;

namespace UIEngine.Rendering;

/// <summary>The channel SpriteOrGlyphRenderer and UiLayerHost emit icon draws on: a read and a branch per icon while nothing listens.</summary>
/// <remarks>Process-wide, as EngineHooks' channels are, so a test that subscribes must not run in parallel with other tests.</remarks>
public static class IconDraws
{
    public static readonly EngineHookChannel<IIconDrawListener> Channel = new(nameof(IconDraws));
}
