namespace Engine.Content;

/// <summary>What every table of one read of the content shares: the layers, the content types, the failures so far and whether one of them stops the build, and the one lock records are decoded under.</summary>
/// <remarks>
/// <para>
/// The lock is one for all the tables because decoding nests: a record decodes the records it names, in tables of their
/// own, before it is finished. A lock per table would deadlock two threads whose records name each other's tables.
/// </para>
/// <para>
/// A read that throws on failure stops when the failure is in a master or mod layer, which must load whole; a save's
/// failing record is left out and kept in Failures. One that doesn't throw collects every failure.
/// </para>
/// </remarks>
public sealed class ContentReadState(ContentLayers layers, ContentTypeRegistry types, bool throwsOnFailure)
{
    private readonly List<ContentFailure> _failures = [];
    private bool _hasStoppingFailure;

    /// <summary>The layers read across, lowest first.</summary>
    public ContentLayers Layers { get; } = layers;

    public ContentTypeRegistry Types { get; } = types;

    /// <summary>Every record that couldn't be indexed or loaded so far, each with its layer.</summary>
    public IReadOnlyList<ContentFailure> Failures
    {
        get
        {
            lock (_failures)
            {
                return [.. _failures];
            }
        }
    }

    internal Lock LoadLock { get; } = new();

    /// <summary>Keeps failures, noting whether any of them stops the build, so a lookup checks one flag rather than every failure.</summary>
    public void AddFailures(IReadOnlyList<ContentFailure> failures)
    {
        if (failures.Count == 0)
        {
            return;
        }

        lock (_failures)
        {
            _failures.AddRange(failures);
        }

        if (failures.Any(StopsTheBuild))
        {
            Volatile.Write(ref _hasStoppingFailure, true);
        }
    }

    /// <summary>In a read that throws on failure, throws when a record read so far failed in a layer that must load whole.</summary>
    public void ThrowIfStopping()
    {
        if (throwsOnFailure && Volatile.Read(ref _hasStoppingFailure))
        {
            ThrowIfFailed(Failures);
        }
    }

    /// <summary>Throws when any of failures is in a layer that must load whole: master or a mod.</summary>
    public void ThrowIfFailed(IReadOnlyList<ContentFailure> failures)
    {
        var stopping = failures.Where(StopsTheBuild).ToList();
        if (stopping.Count > 0)
        {
            throw new InvalidOperationException($"The content has records that can't be loaded:{Environment.NewLine}{string.Join(Environment.NewLine, stopping)}");
        }
    }

    private bool StopsTheBuild(ContentFailure failure) =>
        failure.Layer is null || !Layers.TryGetLayer(failure.Layer, out var layer) || layer.Kind is ContentLayerKind.Master or ContentLayerKind.Mod;
}
