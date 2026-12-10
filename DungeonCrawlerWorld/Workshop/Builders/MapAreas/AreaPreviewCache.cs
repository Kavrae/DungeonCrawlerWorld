using Builders.Editing;
using Engine.Content;
using Game.Areas;
using Game.Bootstrap;
using Game.World;

namespace Builders.MapAreas;

/// <summary>The Map tab's preview builds: each area's by area and seed, and the most recent neighborhood builds, which are large and built on a worker.</summary>
/// <remarks>
/// Each is built over the session's content with the workspace's held edits on top (ContentWorkspace.HeldEditsFiles), so
/// a preview shows an edit before it is saved, as every other tab's does: when the edits change, every kept build is
/// dropped and Generation moves (FollowHeldEdits). A neighborhood build holds a whole neighborhood's population, so only
/// NeighborhoodBuildsKept are kept. Every member is called on the UI thread: a neighborhood is built on a worker (a build
/// shares nothing with another, so it may run beside the UI), and whoever waits on it hands the finished build back with
/// KeepNeighborhood.
/// </remarks>
/// <param name="buildSession">Builds a game session over a map with the IDE session's content and a Drafts layer on top.</param>
/// <param name="workspace">The held records whose edits the previews show.</param>
public sealed class AreaPreviewCache(Func<Map, ContentLayer?, GameSession> buildSession, ContentWorkspace workspace)
{
    public const int NeighborhoodBuildsKept = 2;

    private readonly Dictionary<(Guid AreaId, ulong Seed), AreaPreviewBuild> _builds = [];
    private readonly List<(NeighborhoodPreviewKey Key, NeighborhoodPreviewBuild Build)> _neighborhoodBuilds = [];
    /// <summary>The one worker build per neighborhood, with the Generation it was started for: a stale one is left to finish, and the next build of its neighborhood waits for it, so edits never stack builds of one neighborhood.</summary>
    private readonly Dictionary<NeighborhoodPreviewKey, (Task<NeighborhoodPreviewBuild> Task, int Generation)> _neighborhoodBuildsRunning = [];

    private int? _heldEditsVersion;
    private IReadOnlyDictionary<string, string> _heldEditsFiles = new Dictionary<string, string>();
    private ContentLayer? _heldEdits;

    /// <summary>Moves each time the kept builds are dropped for edits made since: a window showing one builds it again.</summary>
    public int Generation { get; private set; }

    /// <summary>Drops every kept build when the held edits differ from those the builds were made with; a build still running then finishes unkept, and the next build of its neighborhood starts once it has.</summary>
    public void FollowHeldEdits()
    {
        var version = workspace.TablesVersion;
        if (version == _heldEditsVersion)
        {
            return;
        }

        _heldEditsVersion = version;
        var files = workspace.HeldEditsFiles();
        if (files.Count == _heldEditsFiles.Count && files.All(pair => _heldEditsFiles.TryGetValue(pair.Key, out var text) && text == pair.Value))
        {
            return;
        }

        _heldEditsFiles = files;
        _heldEdits = files.Count == 0 ? null : ContentLayer.FromText(ContentWorkspace.HeldEditsLayerName, ContentLayerKind.Drafts, files);
        _builds.Clear();
        _neighborhoodBuilds.Clear();
        Generation++;
    }

    public AreaPreviewBuild Get(AreaDefinition area, ulong seed)
    {
        FollowHeldEdits();
        if (!_builds.TryGetValue((area.Id, seed), out var build))
        {
            var heldEdits = _heldEdits;
            build = AreaPreviewBuild.Build(area, seed, map => buildSession(map, heldEdits));
            _builds[(area.Id, seed)] = build;
        }

        return build;
    }

    /// <summary>The neighborhood build for key if one is kept, made the most recently used.</summary>
    public bool TryGetNeighborhood(NeighborhoodPreviewKey key, out NeighborhoodPreviewBuild build)
    {
        FollowHeldEdits();
        var index = _neighborhoodBuilds.FindIndex(entry => entry.Key == key);
        if (index < 0)
        {
            build = null!;
            return false;
        }

        var kept = _neighborhoodBuilds[index];
        _neighborhoodBuilds.RemoveAt(index);
        _neighborhoodBuilds.Add(kept);
        build = kept.Build;
        return true;
    }

    /// <summary>Builds key's neighborhood on a worker, or hands back the build already running for it with the current edits; a build started before them is waited for first.</summary>
    public Task<NeighborhoodPreviewBuild> BuildNeighborhoodAsync(NeighborhoodPreviewKey key)
    {
        if (_neighborhoodBuildsRunning.TryGetValue(key, out var running) && running.Generation == Generation)
        {
            return running.Task;
        }

        var heldEdits = _heldEdits;
        NeighborhoodPreviewBuild Build() => NeighborhoodPreviewBuild.Build(key.WorldSeed, key.CellX, key.CellY, map => buildSession(map, heldEdits));
        var task = running.Task is { IsCompleted: false } stale
            ? stale.ContinueWith(_ => Build(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default)
            : Task.Run(Build);
        _neighborhoodBuildsRunning[key] = (task, Generation);
        return task;
    }

    /// <summary>A finished worker build: kept as the most recently used, the oldest dropped past NeighborhoodBuildsKept -- unless it was started before the kept builds were last dropped.</summary>
    public void KeepNeighborhood(NeighborhoodPreviewKey key, NeighborhoodPreviewBuild build)
    {
        if (!_neighborhoodBuildsRunning.TryGetValue(key, out var running) || running.Generation != Generation || !running.Task.IsCompleted || running.Task.Result != build)
        {
            return;
        }

        _neighborhoodBuildsRunning.Remove(key);
        if (_neighborhoodBuilds.Any(entry => entry.Key == key))
        {
            return;
        }

        _neighborhoodBuilds.Add((key, build));
        if (_neighborhoodBuilds.Count > NeighborhoodBuildsKept)
        {
            _neighborhoodBuilds.RemoveAt(0);
        }
    }

    /// <summary>A worker build that failed: the next ask builds again.</summary>
    public void ForgetFailedNeighborhood(NeighborhoodPreviewKey key) => _neighborhoodBuildsRunning.Remove(key);
}

/// <summary>Which neighborhood preview: the world seed and the starting-window cell.</summary>
public readonly record struct NeighborhoodPreviewKey(int WorldSeed, int CellX, int CellY);
