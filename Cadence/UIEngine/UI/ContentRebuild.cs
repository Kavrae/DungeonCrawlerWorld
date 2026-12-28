using System.Diagnostics;

namespace UIEngine.UI;

/// <summary>Builds an element's children for its content size, and builds them again whenever that size changes, a change the building itself causes included.</summary>
/// <remarks>
/// <para>
/// Filling an element can make it overflow, which shows its scrollbar, which narrows its content and raises ContentResized
/// while the children are still being added. Rebuilding there closes the children, which hides the bar and raises
/// ContentResized again, without end. So a rebuild asked for during one is recorded and served by another pass once
/// that one finishes, and each pass is one layout batch, so the scrollbar settles once per pass and not on every child.
/// </para>
/// <para>
/// Anything that closes and recreates an element's children from its ContentSize goes through this, never through a
/// ContentResized handler of its own. One that only moves or resizes the children it has needs no more than the event.
/// </para>
/// </remarks>
public sealed class ContentRebuild
{
    /// <summary>One pass for each scrollbar that can appear, one for the size that leaves, and one to spare.</summary>
    private const int MaximumPasses = 4;

    private readonly Element _host;
    private readonly Action _build;
    private bool _isRunning;
    private bool _isRequestedWhileRunning;

    /// <param name="host">The element whose children build makes. Its ContentResized is dropped with its other events when it closes.</param>
    /// <param name="build">Closes the host's children and makes them again for its ContentSize now.</param>
    public ContentRebuild(Element host, Action build)
    {
        _host = host;
        _build = build;
        host.ContentResized += _ => Run();
    }

    /// <summary>Builds the children now, or once the pass under way finishes.</summary>
    public void Run()
    {
        if (_isRunning)
        {
            _isRequestedWhileRunning = true;
            return;
        }

        _isRunning = true;
        try
        {
            var passes = 0;
            do
            {
                _isRequestedWhileRunning = false;
                using (_host.BeginLayoutBatch())
                {
                    _build();
                }

                passes++;
            }
            while (_isRequestedWhileRunning && passes < MaximumPasses);

            Debug.Assert(!_isRequestedWhileRunning, "The content size did not settle: each rebuild changed it again.");
        }
        finally
        {
            _isRunning = false;
        }
    }
}
