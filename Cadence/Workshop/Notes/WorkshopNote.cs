using Engine.Text;

namespace Workshop.Notes;

/// <summary>A note someone wrote, or the Workshop wrote for them, and the day it was written.</summary>
/// <remarks>General: a TODO mark holds notes first (TodoMarks); anything else that keeps notes holds them as these.</remarks>
public sealed record WorkshopNote(string Text, DateOnly Written)
{
    /// <summary>The note as a tooltip line: its date in bold, then its text, never read as markup.</summary>
    public FormattedText Line
    {
        get
        {
            var date = Written.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            return FormattedText.Format($"[b]{date}[/b]: {Text}");
        }
    }
}
