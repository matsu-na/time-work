using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;
using ScriptScheduler.Models;

namespace ScriptScheduler.Services;

/// <summary>每秒检查一次任务是否到期，并负责执行与记录日志。</summary>
internal sealed class SchedulerService
{
    private readonly ObservableCollection<TaskItem> _tasks;
    private readonly ObservableCollection<RunLogEntry> _logs;
    private readonly Action _save;
    private readonly HashSet<Guid> _running = [];
    private readonly DispatcherTimer _timer = new()
    {
        Interval = TimeSpan.FromSeconds(1)
    };

    public SchedulerService(
        ObservableCollection<TaskItem> tasks,
        ObservableCollection<RunLogEntry> logs,
        Action save)
    {
        _tasks = tasks;
        _logs = logs;
        _save = save;
        _timer.Tick += OnTick;
    }

    public bool IsRunning => _timer.IsEnabled;

    public event EventHandler? Tick;

    public void Start() => _timer.Start();

    public void Stop() => _timer.Stop();

    public async Task RunNowAsync(TaskItem task, bool manual = false)
    {
        if (!_running.Add(task.Id))
        {
            Log(task, "警告", "任务正在执行，本次触发已跳过");
            return;
        }

        try
        {
            if (manual)
            {
                Log(task, "信息", "手动触发");
            }

            task.LastRun = DateTime.Now;
            task.RunCount++;
            task.NotifyRefresh();
            _save();

            if (task.Kind == ScheduleKind.Once)
            {
                task.OnceDone = true;
            }

            var result = await ScriptRunner.RunAsync(
                task,
                line => Log(task, "输出", line),
                CancellationToken.None);

            Log(task, result.Success ? "成功" : "错误", result.Message);
            task.NotifyRefresh();
            _save();
        }
        finally
        {
            _running.Remove(task.Id);
        }
    }

    public void LogSystem(string message)
    {
        var entry = new RunLogEntry
        {
            TaskName = "调度器",
            Level = "信息",
            Message = message
        };

        AddLog(entry);
    }

    private void OnTick(object? sender, EventArgs e)
    {
        Tick?.Invoke(this, EventArgs.Empty);

        if (!IsRunning)
        {
            return;
        }

        var now = DateTime.Now;
        foreach (var task in _tasks.ToList())
        {
            if (!task.Enabled || !task.IsDue(now))
            {
                continue;
            }

            _ = RunNowAsync(task);
        }
    }

    private void Log(TaskItem task, string level, string message) =>
        AddLog(new RunLogEntry
        {
            TaskName = task.Name,
            Level = level,
            Message = message
        });

    private void AddLog(RunLogEntry entry)
    {
        void Add()
        {
            _logs.Insert(0, entry);
            while (_logs.Count > 300)
            {
                _logs.RemoveAt(_logs.Count - 1);
            }

            TaskStore.AppendLog(entry);
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            Add();
        }
        else
        {
            dispatcher.Invoke(Add);
        }
    }
}
