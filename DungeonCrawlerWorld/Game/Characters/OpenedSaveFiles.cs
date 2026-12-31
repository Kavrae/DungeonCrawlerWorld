using Engine.Persistence;

namespace Game.Characters;

/// <summary>A game's files as they are at one moment, to copy while the game goes on writing to them.</summary>
/// <remarks>
/// A definitions table only ever has lines added to its end, so it is held open and read up to the length it has now. Anything
/// else, such as a draft, may be written anew, which Windows refuses while a file is open: it is read into memory instead.
/// </remarks>
internal sealed class OpenedSaveFiles : IDisposable
{
    private readonly List<(string Path, Stream Content, long ByteCount)> _files = [];

    /// <param name="paths">Under directory, with '/' between folders.</param>
    /// <exception cref="IOException">One can't be opened, and none is left open; UnauthorizedAccessException likewise.</exception>
    public OpenedSaveFiles(string directory, IReadOnlyList<string> paths)
    {
        try
        {
            foreach (var path in paths)
            {
                var fullPath = CharacterSaves.FullPathOf(directory, path);
                Stream content = path.StartsWith(SaveFolder.DefinitionsDirectoryName + "/", StringComparison.Ordinal)
                    ? new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)
                    : new MemoryStream(File.ReadAllBytes(fullPath));
                _files.Add((path, content, content.Length));
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public IReadOnlyList<(string Path, Stream Content, long ByteCount)> Files => _files;

    public void Dispose()
    {
        foreach (var file in _files)
        {
            file.Content.Dispose();
        }
    }
}
