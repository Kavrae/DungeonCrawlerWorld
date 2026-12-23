using Microsoft.Xna.Framework;

namespace UIEngine.TileMaps;

/// <summary>How TileMapCameraFollow keeps up with what it follows.</summary>
/// <param name="DelaySeconds">How long the camera waits after the followed footprint sets off.</param>
/// <param name="EaseSeconds">About how long it takes to settle on one that has stopped.</param>
/// <param name="MarginTiles">How near an edge of the view the footprint may come, in tiles.</param>
/// <param name="WalkGapSeconds">How long after the last step a walk counts as over: longer than the slowest usual step, so the wait doesn't come back mid-walk.</param>
public readonly record struct TileMapCameraFollowOptions(float DelaySeconds, float EaseSeconds, int MarginTiles, float WalkGapSeconds);

/// <summary>Moves a camera after a footprint that steps from tile to tile: a pause when it sets off, then an ease toward where it is drawn.</summary>
/// <remarks>
/// <para>
/// The pause is for the pointer: a press picks what is under the cursor and the click lands on release, so the map must not
/// move in between. It comes once per walk, not per step, or a walk would stop and start; a caller may hold the camera still
/// for longer.
/// </para>
/// <para>
/// Whatever holds it, the footprint never comes nearer an edge of the view than the margin. At rest it writes nothing, so a
/// camera moved by hand stays where it was put until the next step.
/// </para>
/// </remarks>
public sealed class TileMapCameraFollow(TileMapCamera camera, TileMapCameraFollowOptions options)
{
    private const float SettledTiles = 0.01f;

    /// <summary>A critically damped spring this stiff is within 2% of where it is going after EaseSeconds.</summary>
    private readonly float _springFrequency = 6f / options.EaseSeconds;

    private enum FollowState : byte
    {
        Resting,
        Waiting,
        Following,
    }

    private FollowState _state;
    private Vector2 _centerPosition;
    private Vector2 _velocity;
    private float _waitSeconds;
    private float _secondsSinceStep;

    /// <summary>Whether the camera is easing after the footprint, rather than still.</summary>
    public bool IsEasing => _state == FollowState.Following;

    /// <summary>Centres on position at once.</summary>
    public void SnapTo(Vector2 position)
    {
        Rest();
        camera.CenterOn(position);
    }

    /// <summary>Leaves the camera where it is until the next step.</summary>
    public void Rest() => _state = FollowState.Resting;

    /// <param name="elapsedSeconds">Time since the last call; 0 while nothing moves.</param>
    /// <param name="ground">The footprint as drawn: it starts between tiles mid-step.</param>
    /// <param name="hasStepped">Whether its tile changed since the last call.</param>
    /// <param name="isHeld">Whether the camera is held still.</param>
    public void Update(float elapsedSeconds, TileGround ground, bool hasStepped, bool isHeld)
    {
        _secondsSinceStep = hasStepped ? 0f : _secondsSinceStep + elapsedSeconds;
        if (_state == FollowState.Resting)
        {
            if (!hasStepped)
            {
                return;
            }

            _state = FollowState.Waiting;
            _waitSeconds = options.DelaySeconds;
            _centerPosition = camera.CenterPosition;
            _velocity = Vector2.Zero;
        }
        else if (_state == FollowState.Waiting)
        {
            _waitSeconds -= elapsedSeconds;
        }

        if (isHeld)
        {
            _velocity = Vector2.Zero;
        }
        else if (_state == FollowState.Following || _waitSeconds <= 0f)
        {
            _state = FollowState.Following;
            Ease(elapsedSeconds, camera.ClampedCenter(ground.TopLeft));
        }

        camera.CenterOn(_centerPosition);
        KeepInsideMargin(ground);
    }

    private void Ease(float elapsedSeconds, Vector2 target)
    {
        var distance = _centerPosition - target;
        var step = (_velocity + distance * _springFrequency) * elapsedSeconds;
        var decay = MathF.Exp(-_springFrequency * elapsedSeconds);
        _velocity = (_velocity - step * _springFrequency) * decay;
        _centerPosition = target + (distance + step) * decay;

        if (Vector2.Distance(_centerPosition, target) < SettledTiles && _velocity.Length() < SettledTiles * _springFrequency)
        {
            _centerPosition = target;
            _velocity = Vector2.Zero;
            if (_secondsSinceStep >= options.WalkGapSeconds)
            {
                Rest();
            }
        }
    }

    private void KeepInsideMargin(TileGround ground)
    {
        var (topLeft, bottomRight) = camera.BoundsOf(ground);
        var overshoot = new Vector2(
            OvershootOf(topLeft.X, bottomRight.X, options.MarginTiles * camera.CurrentTileSize.X, camera.ViewSize.X),
            OvershootOf(topLeft.Y, bottomRight.Y, options.MarginTiles * camera.CurrentTileSize.Y, camera.ViewSize.Y));
        if (overshoot != Vector2.Zero)
        {
            _centerPosition = camera.ClampedCenter(_centerPosition + camera.PixelOffsetInTiles(overshoot));
            camera.CenterOn(_centerPosition);
        }
    }

    /// <summary>How far minimum to maximum reaches past margin inside a view of viewLength; negative past its start. Nothing in a view too small to hold both margins.</summary>
    private static float OvershootOf(float minimum, float maximum, float margin, float viewLength)
    {
        if (maximum - minimum > viewLength - margin * 2f)
        {
            return 0f;
        }

        return minimum < margin ? minimum - margin : Math.Max(0f, maximum - (viewLength - margin));
    }
}
