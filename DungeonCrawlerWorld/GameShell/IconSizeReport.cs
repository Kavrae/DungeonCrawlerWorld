using UIEngine.Rendering;

namespace DungeonCrawlerWorld;

/// <summary>With "--icon-sizes", writes every size the game draws icons at, and which it had to resize a picture for, to Log/diagnostics/icon-sizes.txt.</summary>
/// <remarks>Written again every few seconds while something new has been drawn, and once more as the game closes; each run starts it afresh.</remarks>
public sealed class IconSizeReport : IDisposable
{
    public const string Argument = "--icon-sizes";

    private const string FileName = "icon-sizes.txt";
    private static readonly TimeSpan WriteInterval = TimeSpan.FromSeconds(5);

    private readonly IconSizeRecorder _recorder = new();
    private readonly SpriteSheetService _spriteSheetService;
    private readonly string _path;
    private readonly IDisposable _subscription;
    private TimeSpan _lastWritten;

    /// <param name="directory">The folder the report is written in, made when it isn't there.</param>
    public IconSizeReport(SpriteSheetService spriteSheetService, string directory)
    {
        _spriteSheetService = spriteSheetService;
        _path = Path.Combine(directory, FileName);
        _subscription = IconDraws.Channel.Subscribe(_recorder);
    }

    public static bool IsAskedFor(IEnumerable<string> args) => args.Contains(Argument, StringComparer.OrdinalIgnoreCase);

    /// <summary>Writes the report when the interval has passed since the last and something new was drawn.</summary>
    public void FrameDrawn(TimeSpan totalTime)
    {
        if (_recorder.HasNews && totalTime - _lastWritten >= WriteInterval)
        {
            _lastWritten = totalTime;
            Write();
        }
    }

    public void Dispose()
    {
        _subscription.Dispose();
        Write();
    }

    /// <summary>Writes the report; a file that can't be written is one error line, never the end of the game.</summary>
    private void Write()
    {
        var report = _recorder.Report(_spriteSheetService.Sprites);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, report);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"[Diagnostics] Couldn't write the icon sizes: {exception.Message}");
        }
    }
}
