namespace Workshop;

/// <summary>Something a save asks before it goes ahead: a title, a message, the items it is about (one row each), and what OK does -- the save itself, returning what the status line says.</summary>
/// <remarks>Cancel does nothing but show CancelledStatus: whatever was to be saved stays as it was.</remarks>
public sealed record WorkshopQuestion(string Title, string Message, IReadOnlyList<string> Items, Func<string> Confirm)
{
    /// <summary>What the status line says when the question is cancelled.</summary>
    public string CancelledStatus { get; init; } = "Nothing saved.";

    /// <summary>Run once the question is answered, OK or Cancel, before what that answer does.</summary>
    public Action? Answered { get; init; }
}

/// <summary>What a save or publish came to: done, with what the status line says, or a question to answer first (WorkshopQuestionDialog) -- whose OK does it.</summary>
public readonly record struct WorkshopSaveOutcome
{
    /// <summary>What the status line says, when the save is done; null while it asks.</summary>
    public string? Status { get; private init; }

    /// <summary>What must be answered before the save goes ahead; null when it is done.</summary>
    public WorkshopQuestion? Question { get; private init; }

    public static WorkshopSaveOutcome Done(string status) => new() { Status = status };

    public static WorkshopSaveOutcome Asks(WorkshopQuestion question) => new() { Question = question };
}
