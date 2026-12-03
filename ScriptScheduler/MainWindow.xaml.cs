using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using ScriptScheduler.Models;
using ScriptScheduler.Services;

namespace ScriptScheduler;

public partial class MainWindow
{
    private readonly SchedulerService _scheduler;
    private bool _isLoadingForm;
    private TaskItem? _selected;

    public ObservableCollection<TaskItem> Tasks { get; }

    public ObservableCollection<RunLogEntry> Logs { get; }

    public MainWindow()
    {
        InitializeComponent();

        Tasks = TaskStore.Load();
        Logs = [];
        DataContext = this;

        foreach (var task in Tasks)
        {
            HookTask(task);
        }

        _scheduler = new SchedulerService(Tasks, Logs, SaveTasks);
        _scheduler.Tick += (_, _) => RefreshStatus();

        ConfigPathText.Text = TaskStore.TasksPath;
        ConfigPathText.ToolTip = TaskStore.TasksPath;
        SettingsConfigPathText.Text = TaskStore.TasksPath;
        SettingsConfigPathText.ToolTip = TaskStore.TasksPath;
        SettingsLogPathText.Text = TaskStore.LogPath;
        SettingsLogPathText.ToolTip = TaskStore.LogPath;
        Loaded += MainWindow_Loaded;
        Closing += (_, _) => SaveTasks();
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (Tasks.Count == 0)
        {
            var sample = new TaskItem
            {
                Name = "示例任务（请修改或删除）",
                ScriptPath = "notepad.exe",
                Kind = ScheduleKind.Daily,
                TimeOfDay = new TimeSpan(9, 0, 0),
                Enabled = false
            };
            AddTask(sample, select: false);
        }

        TasksList.SelectedItem = Tasks.FirstOrDefault();
        ShowPage(0);
        _scheduler.Start();
        _scheduler.LogSystem("调度器已启动，每秒检查任务");
        RefreshStatus();
    }


    private void HookTask(TaskItem task)
    {
        task.PropertyChanged -= Task_PropertyChanged;
        task.PropertyChanged += Task_PropertyChanged;
    }

    private void Task_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TaskItem.Enabled) && sender is TaskItem task)
        {
            SaveTasks();
            _scheduler.LogSystem($"任务“{task.Name}”已{(task.Enabled ? "启用" : "停用")}");
        }
    }

    private void SaveTasks() => TaskStore.Save(Tasks);

    private void AddTask(TaskItem task, bool select = true)
    {
        HookTask(task);
        Tasks.Add(task);
        SaveTasks();
        if (select)
        {
            TasksList.SelectedItem = task;
        }
    }

    private void RefreshStatus()
    {
        ClockText.Text = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        foreach (var task in Tasks)
        {
            task.NotifyRefresh();
        }

        if (_selected is not null)
        {
            NextRunBox.Text = _selected.NextRunText;
        }

        StatusText.Text = _scheduler.IsRunning ? "调度器运行中" : "调度器已暂停";
        SidebarStatusText.Text = StatusText.Text;
        SettingsStatusText.Text = _scheduler.IsRunning ? "调度器运行中，每秒检查任务" : "调度器已暂停";
        SettingsClockText.Text = ClockText.Text;

        var dotBrush = _scheduler.IsRunning
            ? ThemeBrush("SystemFillColorSuccessBrush", Color.FromRgb(76, 194, 255))
            : ThemeBrush("SystemFillColorCautionBrush", Color.FromRgb(255, 176, 32));
        StatusDot.Fill = dotBrush;
        SidebarStatusDot.Fill = dotBrush;
    }

    private Brush ThemeBrush(string resourceKey, Color fallback) =>
        TryFindResource(resourceKey) as Brush ?? new SolidColorBrush(fallback);

    private void ShowPage(int index)
    {
        TasksPage.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        LogsPage.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
        SettingsPage.Visibility = index == 2 ? Visibility.Visible : Visibility.Collapsed;

        NavTasks.IsChecked = index == 0;
        NavLogs.IsChecked = index == 1;
        NavSettings.IsChecked = index == 2;
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.RadioButton { Tag: string tag } && int.TryParse(tag, out var index))
        {
            ShowPage(index);
        }
    }

    private void LoadForm(TaskItem? task)
    {
        _isLoadingForm = true;

        NameBox.Text = task?.Name ?? string.Empty;
        ScriptPathBox.Text = task?.ScriptPath ?? string.Empty;
        ArgumentsBox.Text = task?.Arguments ?? string.Empty;
        WorkingDirectoryBox.Text = task?.WorkingDirectory ?? string.Empty;
        HideWindowSwitch.IsChecked = task?.HideWindow ?? true;
        TimeoutBox.Value = task?.TimeoutMinutes ?? 30;

        var kind = task?.Kind ?? ScheduleKind.Daily;
        KindBox.SelectedIndex = (int)kind;

        var runAt = task?.RunAt ?? DateTime.Today.AddHours(9);
        RunDateBox.Text = runAt.ToString("yyyy-MM-dd");
        RunTimeBox.Text = runAt.ToString("HH:mm:ss");

        var time = task?.TimeOfDay ?? new TimeSpan(9, 0, 0);
        DailyTimeBox.Text = time.ToString(@"hh\:mm\:ss");
        WeeklyTimeBox.Text = time.ToString(@"hh\:mm\:ss");

        var weekdays = task?.Weekdays ?? 0x7E;
        for (var i = 0; i < 7; i++)
        {
            GetDayToggle(i).IsChecked = (weekdays & (1 << i)) != 0;
        }

        IntervalBox.Value = task?.IntervalSeconds ?? 300;
        WindowStartBox.Text = (task?.WindowStart ?? new TimeSpan(9, 0, 0)).ToString(@"hh\:mm");
        WindowEndBox.Text = (task?.WindowEnd ?? new TimeSpan(18, 0, 0)).ToString(@"hh\:mm");
        WindowIntervalBox.Value = task?.IntervalSeconds ?? 300;
        NextRunBox.Text = task?.NextRunText ?? "-";

        UpdateKindPanels();
        _isLoadingForm = false;
    }

    private ToggleButton GetDayToggle(int index) => index switch
    {
        0 => Day0,
        1 => Day1,
        2 => Day2,
        3 => Day3,
        4 => Day4,
        5 => Day5,
        _ => Day6
    };

    private void UpdateKindPanels()
    {
        var kind = (ScheduleKind)Math.Max(0, KindBox.SelectedIndex);
        OncePanel.Visibility = kind == ScheduleKind.Once ? Visibility.Visible : Visibility.Collapsed;
        DailyPanel.Visibility = kind == ScheduleKind.Daily ? Visibility.Visible : Visibility.Collapsed;
        WeeklyPanel.Visibility = kind == ScheduleKind.Weekly ? Visibility.Visible : Visibility.Collapsed;
        IntervalPanel.Visibility = kind == ScheduleKind.Interval ? Visibility.Visible : Visibility.Collapsed;
        WindowPanel.Visibility = kind == ScheduleKind.DailyWindow ? Visibility.Visible : Visibility.Collapsed;
    }

    private static bool TryParseTime(string? text, out TimeSpan time)
    {
        if (TimeSpan.TryParse(text, out time) && time >= TimeSpan.Zero && time < TimeSpan.FromDays(1))
        {
            return true;
        }

        time = TimeSpan.Zero;
        return false;
    }

    private void TasksList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoadingForm)
        {
            return;
        }

        _selected = TasksList.SelectedItem as TaskItem;
        LoadForm(_selected);
    }

    private void RefreshHeader_Click(object sender, RoutedEventArgs e) => RefreshStatus();

    private void KindBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isLoadingForm)
        {
            UpdateKindPanels();
        }
    }

    private void AddTask_Click(object sender, RoutedEventArgs e)
    {
        var task = new TaskItem
        {
            Name = "新任务",
            Kind = ScheduleKind.Daily,
            TimeOfDay = DateTime.Now.AddMinutes(1).TimeOfDay
        };
        AddTask(task);
        NameBox.Focus();
        NameBox.SelectAll();
    }

    private void SaveTask_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NameBox.Text))
        {
            System.Windows.MessageBox.Show("请输入任务名称。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (string.IsNullOrWhiteSpace(ScriptPathBox.Text))
        {
            System.Windows.MessageBox.Show("请选择要执行的脚本或程序。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var kind = (ScheduleKind)Math.Max(0, KindBox.SelectedIndex);
        var task = _selected;
        var isNew = task is null;
        if (isNew)
        {
            task = new TaskItem();
        }

        task!.Name = NameBox.Text.Trim();
        task.ScriptPath = ScriptPathBox.Text.Trim();
        task.Arguments = ArgumentsBox.Text.Trim();
        task.WorkingDirectory = WorkingDirectoryBox.Text.Trim();
        task.HideWindow = HideWindowSwitch.IsChecked ?? true;
        task.TimeoutMinutes = (int)Math.Clamp(TimeoutBox.Value ?? 30, 1, 1440);
        task.Kind = kind;

        switch (kind)
        {
            case ScheduleKind.Once:
            {
                if (!TryParseTime(RunTimeBox.Text, out var time))
                {
                    System.Windows.MessageBox.Show("请填写正确的一次性执行时间，格式为 HH:mm:ss。", "提示");
                    return;
                }

                if (!DateTime.TryParse(RunDateBox.Text, out var date))
                {
                    System.Windows.MessageBox.Show("请填写正确的执行日期，格式为 yyyy-MM-dd。", "提示");
                    return;
                }

                task.RunAt = date.Date.Add(time);
                task.OnceDone = false;
                break;
            }
            case ScheduleKind.Daily:
            {
                if (!TryParseTime(DailyTimeBox.Text, out var time))
                {
                    System.Windows.MessageBox.Show("请填写正确的每天执行时间，格式为 HH:mm:ss。", "提示");
                    return;
                }

                task.TimeOfDay = time;
                task.LastRun = null;
                break;
            }
            case ScheduleKind.Weekly:
            {
                if (!TryParseTime(WeeklyTimeBox.Text, out var time))
                {
                    System.Windows.MessageBox.Show("请填写正确的每周执行时间，格式为 HH:mm:ss。", "提示");
                    return;
                }

                task.TimeOfDay = time;

                var mask = 0;
                for (var i = 0; i < 7; i++)
                {
                    if (GetDayToggle(i).IsChecked == true)
                    {
                        mask |= 1 << i;
                    }
                }

                if (mask == 0)
                {
                    System.Windows.MessageBox.Show("请至少选择一个星期几。", "提示");
                    return;
                }

                task.Weekdays = mask;
                task.LastRun = null;
                break;
            }
            case ScheduleKind.Interval:
            {
                task.IntervalSeconds = (int)Math.Clamp(IntervalBox.Value ?? 300, 1, 86400);
                if (isNew)
                {
                    task.LastRun = DateTime.Now;
                }

                break;
            }
            case ScheduleKind.DailyWindow:
            {
                if (!TryParseTime(WindowStartBox.Text, out var start) ||
                    !TryParseTime(WindowEndBox.Text, out var end))
                {
                    System.Windows.MessageBox.Show("请填写正确的时间段，格式为 HH:mm。", "提示");
                    return;
                }

                if (start == end)
                {
                    System.Windows.MessageBox.Show("时间段开始和结束不能相同。", "提示");
                    return;
                }

                task.WindowStart = start;
                task.WindowEnd = end;
                task.IntervalSeconds = (int)Math.Clamp(WindowIntervalBox.Value ?? 300, 1, 86400);
                task.LastRun = null;
                break;
            }
        }

        if (isNew)
        {
            AddTask(task);
        }
        else
        {
            task.NotifyRefresh();
            SaveTasks();
        }

        _scheduler.LogSystem($"任务“{task.Name}”已保存");
        LoadForm(task);
        RefreshStatus();
    }

    private void DeleteTask_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is null)
        {
            return;
        }

        var result = System.Windows.MessageBox.Show(
            $"确定删除任务“{_selected.Name}”吗？", "删除任务",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes)
        {
            return;
        }

        var name = _selected.Name;
        Tasks.Remove(_selected);
        _selected = null;
        SaveTasks();
        LoadForm(null);
        _scheduler.LogSystem($"任务“{name}”已删除");
        RefreshStatus();
    }

    private void RunNow_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is null)
        {
            System.Windows.MessageBox.Show("请先选择或新建一个任务。", "提示");
            return;
        }

        _ = _scheduler.RunNowAsync(_selected, manual: true);
    }

    private void BrowseScript_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择脚本或程序",
            Filter = "脚本或程序|*.ps1;*.bat;*.cmd;*.exe;*.vbs;*.js;*.py;*.*|所有文件|*.*",
            CheckFileExists = true
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        ScriptPathBox.Text = dialog.FileName;
        if (string.IsNullOrWhiteSpace(WorkingDirectoryBox.Text))
        {
            WorkingDirectoryBox.Text = Path.GetDirectoryName(dialog.FileName) ?? string.Empty;
        }
    }

    private void BrowseDirectory_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "选择工作目录"
        };
        if (dialog.ShowDialog() == true)
        {
            WorkingDirectoryBox.Text = dialog.FolderName;
        }
    }

    private void ToggleScheduler_Click(object sender, RoutedEventArgs e)
    {
        if (_scheduler.IsRunning)
        {
            _scheduler.Stop();
            _scheduler.LogSystem("调度器已暂停");
        }
        else
        {
            _scheduler.Start();
            _scheduler.LogSystem("调度器已恢复运行");
        }

        var label = _scheduler.IsRunning ? "暂停调度" : "恢复调度";
        ToggleSchedulerButton.Content = label;
        SettingsSchedulerButton.Content = label;
        RefreshStatus();
    }

    private void ClearLogs_Click(object sender, RoutedEventArgs e)
    {
        Logs.Clear();
        _scheduler.LogSystem("界面日志已清空（历史日志文件仍保留）");
    }

    private void OpenLogFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = TaskStore.ConfigDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"无法打开日志目录：{ex.Message}", "错误");
        }
    }

}
