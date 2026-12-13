using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using SDL3;

namespace Workshop.Files;

/// <summary>The system's file picker, opened through SDL: one or more files of one type, chosen while the IDE keeps running, collected on the main thread (TryTakeChosen).</summary>
/// <remarks>
/// SDL calls back on a thread of its own once the picker closes, so the choice waits in a queue until the caller's next
/// update takes it. The filter's strings and the callback stay held until then -- SDL reads them while the picker is open --
/// and are freed by the take, on the main thread; SDL's thread only hands the choice over, through the queue.
/// </remarks>
public sealed class FileOpenDialog
{
    private static readonly SDL.SDL_DialogFileCallback Callback = OnChosen;

    private readonly ConcurrentQueue<IReadOnlyList<string>> _chosen = new();
    private readonly SDL.SDL_DialogFileFilter[] _filters;
    private readonly IntPtr _filterName;
    private readonly IntPtr _filterPattern;
    private GCHandle _pinnedFilters;
    private GCHandle _self;

    private FileOpenDialog(string filterName, string filterPattern)
    {
        _filterName = Marshal.StringToCoTaskMemUTF8(filterName);
        _filterPattern = Marshal.StringToCoTaskMemUTF8(filterPattern);
        unsafe
        {
            _filters = [new SDL.SDL_DialogFileFilter { name = (byte*)_filterName, pattern = (byte*)_filterPattern }];
        }
    }

    /// <summary>Whether the picker's choice hasn't been taken yet (TryTakeChosen): still open, or closed with its choice waiting. Main thread only.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>Opens the picker at defaultFolder, showing only files filterPattern matches ("png"; several separated by ';'), under filterName ("PNG images").</summary>
    public static FileOpenDialog Open(string filterName, string filterPattern, string defaultFolder, bool allowsMany)
    {
        var dialog = new FileOpenDialog(filterName, filterPattern);
        dialog._pinnedFilters = GCHandle.Alloc(dialog._filters, GCHandleType.Pinned);
        dialog._self = GCHandle.Alloc(dialog);
        dialog.IsOpen = true;
        SDL.SDL_ShowOpenFileDialog(Callback, GCHandle.ToIntPtr(dialog._self), IntPtr.Zero, dialog._filters, dialog._filters.Length, defaultFolder, allowsMany);
        return dialog;
    }

    /// <summary>The files chosen, once the picker has closed: empty when it was cancelled or failed. True only once; what SDL was handed is freed then, on the caller's thread.</summary>
    public bool TryTakeChosen(out IReadOnlyList<string> files)
    {
        if (_chosen.TryDequeue(out var chosen))
        {
            Release();
            files = chosen;
            return true;
        }

        files = [];
        return false;
    }

    private static unsafe void OnChosen(IntPtr userData, IntPtr fileList, int filter)
    {
        var handle = GCHandle.FromIntPtr(userData);
        if (handle.Target is not FileOpenDialog dialog)
        {
            return;
        }

        var files = new List<string>();
        if (fileList != IntPtr.Zero)
        {
            for (var entry = (byte**)fileList; *entry != null; entry++)
            {
                if (Marshal.PtrToStringUTF8((IntPtr)(*entry)) is { Length: > 0 } file)
                {
                    files.Add(file);
                }
            }
        }

        dialog._chosen.Enqueue(files);
    }

    private void Release()
    {
        IsOpen = false;
        _pinnedFilters.Free();
        Marshal.ZeroFreeCoTaskMemUTF8(_filterName);
        Marshal.ZeroFreeCoTaskMemUTF8(_filterPattern);
        _self.Free();
    }
}
