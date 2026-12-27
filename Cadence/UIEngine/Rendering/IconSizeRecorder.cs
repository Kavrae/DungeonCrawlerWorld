using System.Text;
using Microsoft.Xna.Framework;

namespace UIEngine.Rendering;

/// <summary>Gathers every size each sprite was drawn at as an icon, where, and from which picture, and writes them as a readable report.</summary>
/// <remarks>Recording a draw already seen allocates nothing.</remarks>
public sealed class IconSizeRecorder : IIconDrawListener
{
    private const string NoWindowName = "(no window)";

    private readonly record struct SpriteKey(string SheetPath, Rectangle Source);

    private readonly record struct DrawKey(SpriteKey Sprite, int Pixels, Type? WindowType);

    private readonly record struct DrawnFrom(int Pixels, bool IsPixelForPixel);

    private readonly Dictionary<DrawKey, DrawnFrom> _draws = [];
    private Type? _windowType;

    /// <summary>Whether a draw unlike any before has been recorded since the last report.</summary>
    public bool HasNews { get; private set; }

    public void WindowDrawing(Type? windowType) => _windowType = windowType;

    public void IconDrawn(in SpriteView sprite, int pixels, in SpriteView drawnFrom, bool isPixelForPixel)
    {
        var key = new DrawKey(new SpriteKey(sprite.Sheet.RelativePath, sprite.SourceRectangle), pixels, _windowType);
        if (_draws.TryAdd(key, new DrawnFrom(LongerEdgeOf(drawnFrom), isPixelForPixel)))
        {
            HasNews = true;
        }
    }

    /// <summary>The report so far: each size asked for and what answered it, then each sprite that was resized. Sprites are named from sprites.</summary>
    public string Report(SpriteManifestResolver sprites)
    {
        HasNews = false;
        var names = NamesOf(sprites);
        var text = new StringBuilder();
        text.AppendLine("Icon sizes asked for, in pixels. \"exact\" was drawn pixel for pixel; \"from 44\" was resized from that picture.");
        text.AppendLine();
        text.AppendLine("By size");
        foreach (var size in _draws.GroupBy(static draw => draw.Key.Pixels).OrderBy(static size => size.Key))
        {
            foreach (var answer in size.GroupBy(static draw => draw.Value).OrderBy(static answer => answer.Key.Pixels))
            {
                var spriteCount = answer.Select(static draw => draw.Key.Sprite).Distinct().Count();
                text.AppendLine($"  {size.Key,4}  {TextOf(answer.Key),-9}  {spriteCount,3} {(spriteCount == 1 ? "sprite " : "sprites")}  {string.Join(", ", answer.Select(static draw => draw.Key.WindowType?.Name ?? NoWindowName).Distinct().Order(StringComparer.Ordinal))}");
            }
        }

        text.AppendLine();
        text.AppendLine("Resized, by sprite");
        foreach (var (name, draws) in _draws.Where(static draw => !draw.Value.IsPixelForPixel)
            .GroupBy(static draw => draw.Key.Sprite)
            .Select(sprite => (Name: names.GetValueOrDefault(sprite.Key, $"{sprite.Key.SheetPath} {sprite.Key.Source}"), Draws: sprite))
            .OrderBy(static sprite => sprite.Name, StringComparer.Ordinal))
        {
            var sizes = draws.Select(static draw => (draw.Key.Pixels, From: draw.Value)).Distinct().OrderBy(static size => size.Pixels);
            text.AppendLine($"  {name}: {string.Join(", ", sizes.Select(static size => $"{size.Pixels} {TextOf(size.From)}"))}");
        }

        return text.ToString();
    }

    private static string TextOf(DrawnFrom drawnFrom) => drawnFrom.IsPixelForPixel ? "exact" : $"from {drawnFrom.Pixels}";

    private static int LongerEdgeOf(in SpriteView sprite) => Math.Max(sprite.SourceRectangle.Width, sprite.SourceRectangle.Height);

    /// <summary>Each sprite's name by the cell icons draw it from, sprites sharing a cell named together.</summary>
    private static Dictionary<SpriteKey, string> NamesOf(SpriteManifestResolver sprites)
    {
        var names = new Dictionary<SpriteKey, string>();
        foreach (var entry in sprites.Entries)
        {
            if (sprites.TryGetFirst(entry.Id, out var sprite))
            {
                var key = new SpriteKey(sprite.Sheet.RelativePath, sprite.SourceRectangle);
                names[key] = names.TryGetValue(key, out var others) ? $"{others} / {entry.Name}" : entry.Name;
            }
        }

        return names;
    }
}
