namespace Workshop;

/// <summary>What the shell's status line says now, and how strongly: the latest message until it has faded, else the running job's.</summary>
/// <remarks>
/// A message stays at full strength for HoldTime, fades over FadeTime and clears. While a job is running (RunningJob), its
/// text never fades: another message shows over it for HoldTime, then the job's text returns.
/// </remarks>
public sealed class WorkshopStatusLine
{
    /// <summary>How long a message stays at full strength before it starts to fade.</summary>
    public static readonly TimeSpan HoldTime = TimeSpan.FromSeconds(5);

    /// <summary>How long a message takes to fade out once its hold is over.</summary>
    public static readonly TimeSpan FadeTime = TimeSpan.FromSeconds(1);

    private string _message = string.Empty;
    private TimeSpan _messageAge;

    /// <summary>What a job that is running now says of itself ("Building..."); null while none is.</summary>
    public string? RunningJob { get; private set; }

    public string Text => _message.Length > 0 ? _message : RunningJob ?? string.Empty;

    /// <summary>1 at full strength, falling to 0 as a message fades.</summary>
    public float Opacity => _message.Length == 0 || _messageAge < HoldTime ? 1f : 1f - (float)((_messageAge - HoldTime) / FadeTime);

    public void Show(string message)
    {
        _message = message;
        _messageAge = TimeSpan.Zero;
    }

    /// <summary>Sets RunningJob; a message still showing a job's own text goes with that job.</summary>
    public void SetRunningJob(string? text)
    {
        if (text == RunningJob)
        {
            return;
        }

        if (_message == RunningJob)
        {
            _message = string.Empty;
        }

        RunningJob = text;
    }

    public void Update(TimeSpan elapsed)
    {
        if (_message.Length == 0)
        {
            return;
        }

        _messageAge += elapsed;
        if (_messageAge >= (RunningJob is null ? HoldTime + FadeTime : HoldTime))
        {
            _message = string.Empty;
        }
    }
}
