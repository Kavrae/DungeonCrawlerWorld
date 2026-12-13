using Microsoft.Xna.Framework;
using UIEngine.UI;

namespace Builders.Sprites;

/// <summary>A preview drawn among a details window's rows: a bordered element of a set height, a small gap above it.</summary>
internal static class DetailsPreviewRow
{
    private const float PreviewGap = 6f;

    public static TPreview Build<TPreview>(ElementPoolService elementPool, Window host, float width, float height, Action<TPreview> configure)
        where TPreview : Element
    {
        var row = elementPool.CreateElement<Window>(host, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = new Vector2(width, height + PreviewGap), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
        });
        row.ContentPadding = Vector2.Zero;
        var preview = elementPool.CreateElement<TPreview>(row, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0f, PreviewGap), Size = new Vector2(width, height), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = false, CanUserFocus = false },
        });
        configure(preview);
        row.AddChild(preview);
        host.AddChild(row);
        return preview;
    }
}
