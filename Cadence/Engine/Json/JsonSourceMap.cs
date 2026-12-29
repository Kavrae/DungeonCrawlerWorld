using System.Text;
using System.Text.Json;

namespace Engine.Json;

/// <summary>Where each value of a JSON file starts, by path: property names and list indices joined by '/' ("lay/Ground/3", "ent/0/x"); the root value is "".</summary>
/// <remarks>For a message that names the line and column of what is wrong in a file a person edits.</remarks>
public sealed class JsonSourceMap
{
    private readonly Dictionary<string, (int Line, int Column)> _positionsByPath;

    private JsonSourceMap(string file, Dictionary<string, (int Line, int Column)> positionsByPath)
    {
        File = file;
        _positionsByPath = positionsByPath;
    }

    /// <summary>What the map's file is called in a message.</summary>
    public string File { get; }

    /// <summary>Where every value of the JSON in bytes starts; file names it. Comments are skipped.</summary>
    /// <exception cref="JsonException">bytes isn't JSON.</exception>
    public static JsonSourceMap Of(byte[] bytes, string file)
    {

        var positions = new Dictionary<string, (int Line, int Column)>(StringComparer.Ordinal);
        var containers = new List<PathFrame>();
        var line = 1;
        var column = 1;
        var positionedOffset = 0;
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip });
        while (reader.Read())
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.PropertyName:
                    containers[^1].PropertyName = reader.GetString()!;
                    continue;
                case JsonTokenType.EndObject:
                case JsonTokenType.EndArray:
                    containers.RemoveAt(containers.Count - 1);
                    AdvanceArrayIndex(containers);
                    continue;
            }

            var offset = (int)reader.TokenStartIndex;
            Advance(bytes.AsSpan(positionedOffset, offset - positionedOffset), ref line, ref column);
            positionedOffset = offset;
            positions[PathOf(containers)] = (line, column);
            if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
            {
                containers.Add(new PathFrame(reader.TokenType == JsonTokenType.StartArray));
                continue;
            }

            AdvanceArrayIndex(containers);
        }

        return new JsonSourceMap(file, positions);
    }

    /// <summary>The 1-based line and column path's value starts at; false for a path the file doesn't hold.</summary>
    public bool TryGetPosition(string path, out int line, out int column)
    {
        if (_positionsByPath.TryGetValue(path, out var position))
        {
            (line, column) = position;
            return true;
        }

        line = 0;
        column = 0;
        return false;
    }

    /// <summary>The line path's value starts on, or the line of the nearest enclosing value the file holds.</summary>
    public int LineOf(string path)
    {
        var current = path;
        while (true)
        {
            if (_positionsByPath.TryGetValue(current, out var position))
            {
                return position.Line;
            }

            if (current.Length == 0)
            {
                return 1;
            }

            var separator = current.LastIndexOf('/');
            current = separator < 0 ? string.Empty : current[..separator];
        }
    }

    private static void AdvanceArrayIndex(List<PathFrame> containers)
    {
        if (containers.Count > 0 && containers[^1].IsArray)
        {
            containers[^1].Index++;
        }
    }

    private static string PathOf(List<PathFrame> containers)
    {
        if (containers.Count == 0)
        {
            return string.Empty;
        }

        var path = new StringBuilder();
        foreach (var container in containers)
        {
            if (path.Length > 0)
            {
                path.Append('/');
            }

            if (container.IsArray)
            {
                path.Append(container.Index);
            }
            else
            {
                path.Append(container.PropertyName);
            }
        }

        return path.ToString();
    }

    /// <summary>Moves line and column past bytes, a column being a character, as an editor counts them.</summary>
    private static void Advance(ReadOnlySpan<byte> bytes, ref int line, ref int column)
    {
        for (var lineBreak = bytes.IndexOf((byte)'\n'); lineBreak >= 0; lineBreak = bytes.IndexOf((byte)'\n'))
        {
            line++;
            column = 1;
            bytes = bytes[(lineBreak + 1)..];
        }

        column += Encoding.UTF8.GetCharCount(bytes);
    }

    private sealed class PathFrame(bool isArray)
    {
        public bool IsArray { get; } = isArray;

        public string PropertyName { get; set; } = string.Empty;

        public int Index { get; set; }
    }
}
