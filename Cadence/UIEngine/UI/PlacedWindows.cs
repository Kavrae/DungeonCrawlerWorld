using Engine.Settings;
using Microsoft.Xna.Framework;
using UIEngine.Geometry;

namespace UIEngine.UI;

/// <summary>Opens windows where the user left them, and saves where they leave them, one setting per kind of window.</summary>
/// <remarks>
/// Only the user's own drag is saved (Element.PlacedByUser), so code that moves or resizes a window never changes its saved
/// place. What the user never changed follows the window's default. Fitting a place to the screen changes what opens, never
/// what is saved.
/// </remarks>
/// <param name="store">Opened with every setting given to this.</param>
public sealed class PlacedWindows(UserSettingsStore store, Vector2 screenSize)
{
    private readonly Dictionary<Element, FollowedWindow> _followedWindows = new(ReferenceEqualityComparer.Instance);

    /// <param name="DefaultSize">Null when what the window shows decides its size, which is then neither saved nor reset.</param>
    private readonly record struct FollowedWindow(UserSetting<WindowPlacement> Setting, Vector2? DefaultSize, Func<Vector2, Vector2> DefaultPositionOf);

    /// <summary>The least a saved size opens at, so a window shrunk to almost nothing can still be found and dragged.</summary>
    internal static readonly Vector2 SmallestRestoredSize = new(160, 80);

    /// <summary>Raised after Reset put a window where it opens by default, for what places it somewhere else while it is open.</summary>
    public event Action<Window>? WasReset;

    /// <summary>Whether the user chose where the window setting is for opens.</summary>
    public bool HasSavedPosition(UserSetting<WindowPlacement> setting) => store.Get(setting).Position is not null;

    /// <summary>Where to open the window setting is for, and how big: as the user left it, otherwise as by default, and wholly on the screen.</summary>
    /// <param name="defaultPositionOf">Where it opens by default, given the size it opens at.</param>
    /// <param name="minimumSize">The window's own minimum; null for none.</param>
    public (Vector2 Position, Vector2 Size) BoundsFor(UserSetting<WindowPlacement> setting, Vector2 defaultSize, Func<Vector2, Vector2> defaultPositionOf, Vector2? minimumSize = null)
    {
        var size = store.Get(setting).Size is { } savedSize
            ? Vector2.Max(Vector2.Min(new Vector2(savedSize.X, savedSize.Y), screenSize), minimumSize ?? SmallestRestoredSize)
            : defaultSize;
        return (PositionFor(setting, size, defaultPositionOf), size);
    }

    /// <summary>Where to open the window setting is for, when what it shows decides its size: as the user left it, otherwise as by default, and wholly on the screen.</summary>
    /// <param name="defaultPositionOf">Where it opens by default, given size.</param>
    public Vector2 PositionFor(UserSetting<WindowPlacement> setting, Vector2 size, Func<Vector2, Vector2> defaultPositionOf)
    {
        var position = store.Get(setting).Position is { } savedPosition ? new Vector2(savedPosition.X, savedPosition.Y) : defaultPositionOf(size);
        return RectangleClamp.ClampInside(position, size, screenSize);
    }

    /// <summary>Saves to setting wherever the user leaves window, until it closes or is followed for another setting.</summary>
    /// <param name="defaultSize">As given to BoundsFor; Reset goes back to it.</param>
    /// <param name="defaultPositionOf">As given to BoundsFor; Reset asks it again, so it must hold for as long as window is open.</param>
    public void Follow(Window window, UserSetting<WindowPlacement> setting, Vector2 defaultSize, Func<Vector2, Vector2> defaultPositionOf) =>
        Follow(window, new FollowedWindow(setting, defaultSize, defaultPositionOf));

    /// <summary>Follow, for a window whose size comes from what it shows: the size the user gives it is neither saved nor reset.</summary>
    public void FollowPosition(Window window, UserSetting<WindowPlacement> setting, Func<Vector2, Vector2> defaultPositionOf) =>
        Follow(window, new FollowedWindow(setting, DefaultSize: null, defaultPositionOf));

    /// <summary>Whether Reset would do anything: window has a saved place, and nothing else is placing it for now (Element.PlaceTemporarily).</summary>
    public bool CanReset(Window window) =>
        !window.IsTemporarilyPlaced && _followedWindows.TryGetValue(window, out var followedWindow) && store.IsSet(followedWindow.Setting);

    /// <summary>Forgets where the user left window and puts it where it opens by default; nothing when CanReset is false.</summary>
    public void Reset(Window window)
    {
        if (!CanReset(window))
        {
            return;
        }

        var (setting, defaultSize, defaultPositionOf) = _followedWindows[window];
        store.Reset([setting]);
        if (defaultSize is { } size)
        {
            window.SetBounds(PositionFor(setting, size, defaultPositionOf), size);
        }
        else
        {
            window.SetRelativePosition(PositionFor(setting, window.CurrentSize, defaultPositionOf));
        }

        WasReset?.Invoke(window);
    }

    private void Follow(Window window, FollowedWindow followedWindow)
    {
        if (!_followedWindows.ContainsKey(window))
        {
            window.PlacedByUser += Save;
            window.Closed += StopFollowing;
        }

        _followedWindows[window] = followedWindow;
    }

    private void Save(Element window, PlacementChange change)
    {
        var (setting, defaultSize, _) = _followedWindows[window];
        var savedParts = defaultSize is null ? PlacementChange.Position : PlacementChange.Position | PlacementChange.Size;
        store.Set(setting, store.Get(setting).With(change & savedParts, window.RelativePosition, window.CurrentSize));
    }

    private void StopFollowing(Element window) => _followedWindows.Remove(window);
}
