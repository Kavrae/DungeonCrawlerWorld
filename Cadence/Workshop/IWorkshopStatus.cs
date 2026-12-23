namespace Workshop;

/// <summary>The shell's status line, on the tab strip: one short message at a time, on one line, replaced by the next, faded out after a few seconds; a running build's stays until it ends (WorkshopStatusLine).</summary>
public interface IWorkshopStatus
{
    void Show(string message);
}
