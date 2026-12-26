using Engine.Math;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using UIEngine.TileMaps;

namespace Presentation.MapRendering;

/// <summary>Where each entity is drawn while it steps: a one-tile step slides from the old tile to the new one over the step's time (IMPLEMENTATION-NOTES "Steps slide and the camera follows").</summary>
/// <remarks>
/// <para>
/// Presentation only: Game moves a whole tile at once, and every rule reads the tile. Update reads the last simulated frame's
/// moves; time is simulation frames, so a paused game holds every slide where it is.
/// </para>
/// <para>
/// A slide lasts its step's whole movement cooldown, however long a wound makes it, so steps taken back to back are one steady movement. If that cooldown
/// changes on the way, the rest of the slide follows it from where the entity is drawn.
/// </para>
/// <para>
/// Only a step the player sees both ends of slides. A teleport, a spawn and any longer move go straight to the new tile. A
/// dodge's step slides DodgeSpeedup times as fast as an ordinary step of its length. A step taken mid-slide, as a dodge can be, slides
/// from where its entity is drawn. A slide counts only while its entity stands on the tile it slides to, so whatever moves
/// the entity on, or gives its id to another, ends it with nobody telling this.
/// </para>
/// </remarks>
public sealed class MapEntityMotion(IEntityStepView steps)
{
    /// <summary>1 s of simulation frames: the longest step a dodge's slide is timed from, so a badly wounded dodger is still drawn darting aside.</summary>
    public const int MaximumDodgeStepFrames = 60;

    /// <summary>How many times as fast as an ordinary step a dodge slides.</summary>
    public const float DodgeSpeedup = 2.5f;

    /// <summary>How far outside the view, in tiles, a step still slides: past the tallest sprite's reach into it.</summary>
    private const int ViewMarginTiles = 10;

    private readonly Dictionary<int, EntitySlide> _slides = [];
    private long _lastFrameRead;

    /// <summary>Nothing ever slides: a tool that shows a map it never simulates.</summary>
    public static MapEntityMotion None { get; } = new(new NoSteps());

    public bool IsAnythingSliding => _slides.Count > 0;

    /// <summary>The simulation frame slides are drawn at, which what else moves with the world is timed by, so it all holds still while the game is paused.</summary>
    public long CurrentFrame => steps.CurrentFrame;

    /// <summary>Whether the last Update found the simulation had run since the one before.</summary>
    public bool HasSimulationAdvanced { get; private set; }

    /// <summary>Starts a slide for each step the last simulated frame took near the view, and drops the ones that are over. Once a frame, after the simulation.</summary>
    public void Update(IMapSight sight, TileMapCamera camera)
    {
        var currentFrame = steps.CurrentFrame;
        HasSimulationAdvanced = currentFrame != _lastFrameRead;
        if (!HasSimulationAdvanced)
        {
            return;
        }

        _lastFrameRead = currentFrame;
        foreach (var move in steps.LastFrameMoves)
        {
            if (IsOneStep(move) && camera.IsNearView(new Vector2(move.NewPosition.X, move.NewPosition.Y), ViewMarginTiles) &&
                sight.SeesAnyOf(move.OldPosition, move.Size) && sight.CanSee(move.EntityId))
            {
                var isDodge = steps.IsDodgeStep(move.EntityId);
                var stepFrames = isDodge ? steps.StepFramesOf(move) : steps.StepFramesRemaining(move.EntityId);
                var slideFrames = isDodge
                    ? (int)MathF.Ceiling(Math.Clamp(stepFrames, 1, MaximumDodgeStepFrames) / DodgeSpeedup)
                    : Math.Max(stepFrames, 1);

                var startOffset = new Vector2(move.OldPosition.X - move.NewPosition.X, move.OldPosition.Y - move.NewPosition.Y) + OffsetOf(move.EntityId, move.OldPosition);
                _slides[move.EntityId] = new EntitySlide(move.NewPosition, startOffset, currentFrame, slideFrames, StepEndsAtFrame: isDodge ? null : currentFrame + stepFrames);
            }
            else if (_slides.Count > 0)
            {
                _slides.Remove(move.EntityId);
            }
        }

        foreach (var (entityId, slide) in _slides)
        {
            var followed = Follow(entityId, slide, currentFrame);
            if (currentFrame >= followed.LastFrame)
            {
                _slides.Remove(entityId);
            }
            else if (followed != slide)
            {
                _slides[entityId] = followed;
            }
        }
    }

    /// <summary>slide, or the rest of it retimed from where it is drawn when its step now ends on another frame.</summary>
    private EntitySlide Follow(int entityId, in EntitySlide slide, long currentFrame)
    {
        if (slide.StepEndsAtFrame is not { } stepEndsAtFrame ||
            steps.StepFramesRemaining(entityId) is not (> 0 and var remaining) ||
            currentFrame + remaining == stepEndsAtFrame)
        {
            return slide;
        }

        return slide with { StartOffset = slide.OffsetAt(currentFrame - 1), StartFrame = currentFrame, Frames = remaining, StepEndsAtFrame = currentFrame + remaining };
    }

    /// <summary>How far from position, the tile entityId stands on, it is drawn now, in tiles; zero unless it is sliding there.</summary>
    public Vector2 OffsetOf(int entityId, Vector3Int position) =>
        _slides.Count > 0 && _slides.TryGetValue(entityId, out var slide) && slide.To == position ? slide.OffsetAt(steps.CurrentFrame) : Vector2.Zero;

    /// <summary>Whether entityId is sliding to position, the tile it stands on, by a dodge's step.</summary>
    public bool IsDodgingTo(int entityId, Vector3Int position) =>
        _slides.TryGetValue(entityId, out var slide) && slide.To == position && slide.StepEndsAtFrame is null;

    private static bool IsOneStep(in EntityMovedEvent move)
    {
        var columns = Math.Abs(move.NewPosition.X - move.OldPosition.X);
        var rows = Math.Abs(move.NewPosition.Y - move.OldPosition.Y);
        return move.NewPosition.Z == move.OldPosition.Z && move.OldSize == move.Size && Math.Max(columns, rows) == 1;
    }

    /// <summary>One step being drawn; it moves the first part of its way on the frame of the step, so steps taken back to back run at one speed.</summary>
    /// <param name="StepEndsAtFrame">When the step's cooldown was last known to end, or null for a dodge's, which follows none.</param>
    private readonly record struct EntitySlide(Vector3Int To, Vector2 StartOffset, long StartFrame, int Frames, long? StepEndsAtFrame)
    {
        /// <summary>The frame it is drawn on its new tile.</summary>
        public long LastFrame => StartFrame + Frames - 1;

        public Vector2 OffsetAt(long frame)
        {
            var remaining = Math.Clamp((LastFrame - frame) / (float)Frames, 0f, 1f);
            return StartOffset * remaining;
        }
    }

    private sealed class NoSteps : IEntityStepView
    {
        public long CurrentFrame => 0;

        public ReadOnlySpan<EntityMovedEvent> LastFrameMoves => [];

        public int StepFramesRemaining(int entityId) => 0;

        public int StepFramesOf(in EntityMovedEvent move) => 0;

        public bool IsDodgeStep(int entityId) => false;
    }
}
