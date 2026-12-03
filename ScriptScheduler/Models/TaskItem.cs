using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace ScriptScheduler.Models;

/// <summary>任务的触发方式。</summary>
public enum ScheduleKind
{
    /// <summary>在指定日期时间执行一次。</summary>
    Once,

    /// <summary>每天在指定时刻执行。</summary>
    Daily,

    /// <summary>每周的指定星期在指定时刻执行。</summary>
    Weekly,

    /// <summary>每隔固定秒数执行。</summary>
    Interval,

    /// <summary>只在每天的指定时间段内按固定间隔执行。</summary>
    DailyWindow
}

public sealed class TaskItem : INotifyPropertyChanged
{
    private string _name = "新任务";
    private string _scriptPath = string.Empty;
    private string _arguments = string.Empty;
    private string _workingDirectory = string.Empty;
    private bool _enabled = true;
    private bool _hideWindow = true;
    private ScheduleKind _kind = ScheduleKind.Daily;
    private DateTime _runAt = DateTime.Today.AddHours(9);
    private TimeSpan _timeOfDay = new(9, 0, 0);
    private int _weekdays = 0x7E; // 周一至周五
    private int _intervalSeconds = 300;
    private TimeSpan _windowStart = new(9, 0, 0);
    private TimeSpan _windowEnd = new(18, 0, 0);
    private int _timeoutMinutes = 30;
    private DateTime? _lastRun;
    private bool _onceDone;
    private int _runCount;

    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name
    {
        get => _name;
        set => Set(ref _name, value);
    }

    public string ScriptPath
    {
        get => _scriptPath;
        set => Set(ref _scriptPath, value);
    }

    public string Arguments
    {
        get => _arguments;
        set => Set(ref _arguments, value);
    }

    public string WorkingDirectory
    {
        get => _workingDirectory;
        set => Set(ref _workingDirectory, value);
    }

    public bool Enabled
    {
        get => _enabled;
        set => Set(ref _enabled, value);
    }

    public bool HideWindow
    {
        get => _hideWindow;
        set => Set(ref _hideWindow, value);
    }

    public ScheduleKind Kind
    {
        get => _kind;
        set
        {
            if (Set(ref _kind, value))
            {
                OnPropertyChanged(nameof(ScheduleSummary));
                OnPropertyChanged(nameof(NextRunText));
            }
        }
    }

    public DateTime RunAt
    {
        get => _runAt;
        set
        {
            if (Set(ref _runAt, value))
            {
                OnPropertyChanged(nameof(ScheduleSummary));
                OnPropertyChanged(nameof(NextRunText));
            }
        }
    }

    public TimeSpan TimeOfDay
    {
        get => _timeOfDay;
        set
        {
            if (Set(ref _timeOfDay, value))
            {
                OnPropertyChanged(nameof(ScheduleSummary));
                OnPropertyChanged(nameof(NextRunText));
            }
        }
    }

    /// <summary>位掩码：bit0=周日，bit1=周一，...，bit6=周六。</summary>
    public int Weekdays
    {
        get => _weekdays;
        set
        {
            if (Set(ref _weekdays, value))
            {
                OnPropertyChanged(nameof(ScheduleSummary));
                OnPropertyChanged(nameof(NextRunText));
            }
        }
    }

    public int IntervalSeconds
    {
        get => _intervalSeconds;
        set
        {
            if (Set(ref _intervalSeconds, value))
            {
                OnPropertyChanged(nameof(ScheduleSummary));
                OnPropertyChanged(nameof(NextRunText));
            }
        }
    }

    public TimeSpan WindowStart
    {
        get => _windowStart;
        set
        {
            if (Set(ref _windowStart, value))
            {
                OnPropertyChanged(nameof(ScheduleSummary));
                OnPropertyChanged(nameof(NextRunText));
            }
        }
    }

    public TimeSpan WindowEnd
    {
        get => _windowEnd;
        set
        {
            if (Set(ref _windowEnd, value))
            {
                OnPropertyChanged(nameof(ScheduleSummary));
                OnPropertyChanged(nameof(NextRunText));
            }
        }
    }

    public int TimeoutMinutes
    {
        get => _timeoutMinutes;
        set => Set(ref _timeoutMinutes, value);
    }

    public DateTime? LastRun
    {
        get => _lastRun;
        set
        {
            if (Set(ref _lastRun, value))
            {
                OnPropertyChanged(nameof(NextRunText));
            }
        }
    }

    public bool OnceDone
    {
        get => _onceDone;
        set
        {
            if (Set(ref _onceDone, value))
            {
                OnPropertyChanged(nameof(NextRunText));
            }
        }
    }

    public int RunCount
    {
        get => _runCount;
        set => Set(ref _runCount, value);
    }

    [JsonIgnore]
    public string ScheduleSummary => Kind switch
    {
        ScheduleKind.Once => $"一次性 · {RunAt:yyyy-MM-dd HH:mm}",
        ScheduleKind.Daily => $"每天 · {TimeOfDay:hh\\:mm}",
        ScheduleKind.Weekly => $"每周 · {WeekdayText} {TimeOfDay:hh\\:mm}",
        ScheduleKind.Interval => $"每 {IntervalSeconds} 秒",
        ScheduleKind.DailyWindow => $"{WindowStart:hh\\:mm}-{WindowEnd:hh\\:mm} · 每 {IntervalSeconds} 秒",
        _ => string.Empty
    };

    [JsonIgnore]
    public string NextRunText => GetNextRunText(DateTime.Now);

    [JsonIgnore]
    public string StatusText => !Enabled ? "已停用" : OnceDone && Kind == ScheduleKind.Once ? "已完成" : "等待中";

    public bool IsDue(DateTime now)
    {
        switch (Kind)
        {
            case ScheduleKind.Once:
                return !OnceDone && now >= RunAt;

            case ScheduleKind.Daily:
                return now.TimeOfDay >= TimeOfDay && LastRun?.Date != now.Date;

            case ScheduleKind.Weekly:
                return HasWeekday(now.DayOfWeek)
                       && now.TimeOfDay >= TimeOfDay
                       && LastRun?.Date != now.Date;

            case ScheduleKind.Interval:
                return LastRun is null || (now - LastRun.Value).TotalSeconds >= Math.Max(1, IntervalSeconds);

            case ScheduleKind.DailyWindow:
                if (!IsInWindow(now.TimeOfDay))
                {
                    return false;
                }

                return LastRun is null || (now - LastRun.Value).TotalSeconds >= Math.Max(1, IntervalSeconds);

            default:
                return false;
        }
    }

    public bool HasWeekday(DayOfWeek day) => (Weekdays & (1 << (int)day)) != 0;

    public bool IsInWindow(TimeSpan time)
    {
        if (WindowStart <= WindowEnd)
        {
            return time >= WindowStart && time < WindowEnd;
        }

        // 跨午夜，例如 22:00-06:00
        return time >= WindowStart || time < WindowEnd;
    }

    public string GetNextRunText(DateTime now)
    {
        if (!Enabled)
        {
            return "已停用";
        }

        switch (Kind)
        {
            case ScheduleKind.Once:
                return OnceDone ? "已完成" : RunAt.ToString("yyyy-MM-dd HH:mm:ss");

            case ScheduleKind.Daily:
            {
                var next = now.Date.Add(TimeOfDay);
                if (next <= now)
                {
                    next = next.AddDays(1);
                }

                return next.ToString("MM-dd HH:mm:ss");
            }

            case ScheduleKind.Weekly:
            {
                for (var i = 0; i < 7; i++)
                {
                    var date = now.Date.AddDays(i);
                    if (!HasWeekday(date.DayOfWeek))
                    {
                        continue;
                    }

                    var next = date.Add(TimeOfDay);
                    if (next > now)
                    {
                        return next.ToString("MM-dd HH:mm:ss");
                    }
                }

                return "无有效日期";
            }

            case ScheduleKind.Interval:
                return LastRun is null
                    ? "启用后立即执行"
                    : LastRun.Value.AddSeconds(Math.Max(1, IntervalSeconds)).ToString("MM-dd HH:mm:ss");

            case ScheduleKind.DailyWindow:
            {
                if (IsInWindow(now.TimeOfDay))
                {
                    return LastRun is null
                        ? "即将执行"
                        : LastRun.Value.AddSeconds(Math.Max(1, IntervalSeconds)).ToString("MM-dd HH:mm:ss");
                }

                var next = now.Date.Add(WindowStart);
                if (next <= now)
                {
                    next = next.AddDays(1);
                }

                return next.ToString("MM-dd HH:mm:ss");
            }

            default:
                return "-";
        }
    }

    private string WeekdayText
    {
        get
        {
            string[] names = ["日", "一", "二", "三", "四", "五", "六"];
            var selected = new List<string>();
            for (var i = 0; i < names.Length; i++)
            {
                if ((Weekdays & (1 << i)) != 0)
                {
                    selected.Add(names[i]);
                }
            }

            return selected.Count == 0 ? "未选择" : string.Join(",", selected);
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>通知界面刷新由运行时状态派生的显示字段。</summary>
    public void NotifyRefresh()
    {
        OnPropertyChanged(nameof(NextRunText));
        OnPropertyChanged(nameof(LastRun));
        OnPropertyChanged(nameof(RunCount));
        OnPropertyChanged(nameof(StatusText));
    }

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged(string? propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName ?? string.Empty));
}
