using SDL3;

namespace UIEngine.UI;

/// <summary>The system clipboard's text, read and written through one seam a test replaces, so a test never reads or replaces the user's.</summary>
public interface IClipboard
{
    /// <summary>The text on the clipboard; null when it holds none.</summary>
    string? GetText();

    void SetText(string text);

    bool HasText();
}

/// <summary>The OS clipboard, through SDL.</summary>
public sealed class SystemClipboard : IClipboard
{
    public static SystemClipboard Instance { get; } = new();

    private SystemClipboard()
    {
    }

    public string? GetText() => SDL.SDL_GetClipboardText();

    public void SetText(string text) => SDL.SDL_SetClipboardText(text);

    public bool HasText() => SDL.SDL_HasClipboardText();
}

/// <summary>A clipboard held in memory, for tests.</summary>
public sealed class MemoryClipboard : IClipboard
{
    public string? Text { get; set; }

    public string? GetText() => Text;

    public void SetText(string text) => Text = text;

    public bool HasText() => !string.IsNullOrEmpty(Text);
}
