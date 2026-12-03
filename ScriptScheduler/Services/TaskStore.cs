using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using ScriptScheduler.Models;

namespace ScriptScheduler.Services;

/// <summary>负责把任务和日志保存在用户目录，不依赖安装目录的写权限。</summary>
internal static class TaskStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static string ConfigDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "ScriptScheduler");

    public static string TasksPath => Path.Combine(ConfigDirectory, "tasks.json");

    public static string LogPath => Path.Combine(ConfigDirectory, "history.log");

    public static ObservableCollection<TaskItem> Load()
    {
        try
        {
            if (!File.Exists(TasksPath))
            {
                return [];
            }

            var json = File.ReadAllText(TasksPath);
            var tasks = JsonSerializer.Deserialize<List<TaskItem>>(json, JsonOptions) ?? [];
            return new ObservableCollection<TaskItem>(tasks);
        }
        catch (Exception)
        {
            // 配置损坏时不阻止程序启动，用户可重新添加任务。
            return [];
        }
    }

    public static void Save(IEnumerable<TaskItem> tasks)
    {
        try
        {
            Directory.CreateDirectory(ConfigDirectory);
            var json = JsonSerializer.Serialize(tasks, JsonOptions);
            File.WriteAllText(TasksPath, json);
        }
        catch (Exception ex)
        {
            File.AppendAllText(Path.Combine(ConfigDirectory, "error.log"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} 保存配置失败: {ex.Message}{Environment.NewLine}");
        }
    }

    public static void AppendLog(RunLogEntry entry)
    {
        try
        {
            Directory.CreateDirectory(ConfigDirectory);
            File.AppendAllText(LogPath,
                $"{entry.Time:yyyy-MM-dd HH:mm:ss} [{entry.Level}] {entry.TaskName}: {entry.Message}{Environment.NewLine}");
        }
        catch (Exception)
        {
            // 日志写入失败不影响调度。
        }
    }
}
