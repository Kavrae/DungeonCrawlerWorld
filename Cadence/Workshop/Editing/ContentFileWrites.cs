using Engine.Utilities;

namespace Workshop.Editing;

/// <summary>The files one table's save writes or deletes, written together: every new text staged in a temporary file beside its target first, then each moved over its target.</summary>
/// <remarks>
/// A save stages every table's writes before it moves any, so a disk that refuses a write changes nothing at all; a
/// move that fails leaves its target as it was, puts back every target already replaced or deleted, and takes back every
/// temporary file still waiting. A temporary file is never left behind.
/// </remarks>
public sealed class ContentFileWrites
{
    private const string TemporarySuffix = ".tmp";

    private readonly List<(string Path, string? Text)> _writes = [];
    private readonly List<string> _staged = [];

    public bool IsEmpty => _writes.Count == 0;

    /// <summary>Writes text to path, UTF-8 with no byte order mark.</summary>
    public void Write(string path, string text) => _writes.Add((path, text));

    /// <summary>Deletes path, when it exists.</summary>
    public void Delete(string path) => _writes.Add((path, null));

    /// <summary>Writes every text to its temporary file; on a failure, takes back what it staged and rethrows.</summary>
    public void Stage()
    {
        try
        {
            foreach (var (path, text) in _writes)
            {
                if (text is null)
                {
                    continue;
                }

                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
                var temporaryPath = path + TemporarySuffix;
                _staged.Add(temporaryPath);
                FileReplacement.WriteTemporary(temporaryPath, text);
            }
        }
        catch
        {
            Discard();
            throw;
        }
    }

    /// <summary>Moves each staged file over its target and deletes each deleted one, in order; on a failure, puts back what it had already changed, takes back the temporary files not yet moved, and rethrows.</summary>
    /// <exception cref="IOException">A target couldn't be replaced; its message also names any that couldn't be put back.</exception>
    public void Commit()
    {
        var changed = new List<(string Path, byte[]? Original)>();
        try
        {
            foreach (var (path, text) in _writes)
            {
                var original = File.Exists(path) ? File.ReadAllBytes(path) : null;
                if (text is null)
                {
                    if (original is not null)
                    {
                        File.Delete(path);
                        changed.Add((path, original));
                    }

                    continue;
                }

                var temporaryPath = path + TemporarySuffix;
                FileReplacement.Replace(temporaryPath, path);
                _staged.Remove(temporaryPath);
                changed.Add((path, original));
            }
        }
        catch (Exception exception)
        {
            Discard();
            var notPutBack = PutBack(changed);
            if (notPutBack.Count > 0)
            {
                throw new IOException($"{exception.Message} {string.Join(", ", notPutBack.Select(Path.GetFileName))} had already been written and couldn't be put back.", exception);
            }

            throw;
        }
    }

    /// <summary>Puts each file of changed back as it was, the last changed first; returns those that couldn't be.</summary>
    private static List<string> PutBack(List<(string Path, byte[]? Original)> changed)
    {
        var notPutBack = new List<string>();
        foreach (var (path, original) in Enumerable.Reverse(changed))
        {
            try
            {
                if (original is null)
                {
                    File.Delete(path);
                    continue;
                }

                var temporaryPath = path + TemporarySuffix;
                FileReplacement.WriteTemporary(temporaryPath, original);
                FileReplacement.Replace(temporaryPath, path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                notPutBack.Add(path);
            }
        }

        return notPutBack;
    }

    /// <summary>Deletes every temporary file staged and not moved.</summary>
    public void Discard()
    {
        foreach (var temporaryPath in _staged)
        {
            try
            {
                File.Delete(temporaryPath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }

        _staged.Clear();
    }
}
