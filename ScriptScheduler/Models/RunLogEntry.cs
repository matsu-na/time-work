namespace ScriptScheduler.Models;

public sealed class RunLogEntry
{
    public DateTime Time { get; init; } = DateTime.Now;

    public string TaskName { get; init; } = string.Empty;

    public string Level { get; init; } = "信息";

    public string Message { get; init; } = string.Empty;

    public string DisplayTime => Time.ToString("HH:mm:ss");
}
