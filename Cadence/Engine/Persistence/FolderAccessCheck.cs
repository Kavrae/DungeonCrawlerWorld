namespace Engine.Persistence;

/// <summary>Finds out whether a program can keep files in a folder, by doing there what it will do: create, write, read back, rename and delete one.</summary>
/// <remarks>Doing it finds what a folder's permissions don't tell: a read-only drive, a full one, a policy, a network folder that stopped answering. A network folder can take seconds to fail, so a window runs this on a worker.</remarks>
public static class FolderAccessCheck
{
    private const string ProbeFileNamePrefix = ".access-check-";

    private static readonly byte[] ProbeContent = "access check"u8.ToArray();

    /// <summary>Why files can't be kept in folder and those of subfolders that exist in it; null when they can.</summary>
    /// <param name="folder">A full path.</param>
    /// <param name="createsFolder">Whether to make folder when it doesn't exist; otherwise that is the problem. A folder it made stays only when the check passes.</param>
    public static string? ProblemWith(string folder, IEnumerable<string> subfolders, bool createsFolder)
    {
        var madeFolders = new List<string>();
        string? problem = null;
        try
        {
            if (!Directory.Exists(folder))
            {
                if (!createsFolder)
                {
                    return "The folder doesn't exist.";
                }

                CreateFolder(folder, madeFolders);
            }

            Probe(folder);
            foreach (var subfolder in subfolders.Select(name => Path.Combine(folder, name)).Where(Directory.Exists))
            {
                Probe(subfolder);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            problem = $"Can't write to this folder: {exception.Message}";
        }

        if (problem is not null)
        {
            RemoveFolders(madeFolders);
        }

        return problem;
    }

    /// <summary>Makes folder and the parents it lacks, adding each to madeFolders, outermost first.</summary>
    private static void CreateFolder(string folder, List<string> madeFolders)
    {
        var missingFolders = new Stack<string>();
        for (var current = folder; current is not null && !Directory.Exists(current); current = Path.GetDirectoryName(current))
        {
            missingFolders.Push(current);
        }

        foreach (var missingFolder in missingFolders)
        {
            Directory.CreateDirectory(missingFolder);
            madeFolders.Add(missingFolder);
        }
    }

    private static void Probe(string folder)
    {
        var path = Path.Combine(folder, $"{ProbeFileNamePrefix}{Guid.NewGuid():N}.tmp");
        var renamedPath = path + ".renamed";
        try
        {
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
            {
                stream.Write(ProbeContent);
            }

            if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(ProbeContent))
            {
                throw new IOException("A file written there didn't read back the same.");
            }

            File.Move(path, renamedPath);
            File.Delete(renamedPath);
        }
        catch
        {
            TryDeleteFile(path);
            TryDeleteFile(renamedPath);
            throw;
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static void RemoveFolders(List<string> madeFolders)
    {
        for (var index = madeFolders.Count - 1; index >= 0; index--)
        {
            try
            {
                Directory.Delete(madeFolders[index]);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return;
            }
        }
    }
}
