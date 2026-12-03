using System.Diagnostics;
using System.IO;
using ScriptScheduler.Models;

namespace ScriptScheduler.Services;

internal sealed record ScriptResult(bool Success, string Message);

/// <summary>按脚本类型选择解释器并执行，收集标准输出和错误输出。</summary>
internal static class ScriptRunner
{
    public static async Task<ScriptResult> RunAsync(
        TaskItem task,
        Action<string> output,
        CancellationToken cancellationToken)
    {
        var path = task.ScriptPath.Trim();
        if (string.IsNullOrWhiteSpace(path))
        {
            return new ScriptResult(false, "未设置脚本路径");
        }

        var extension = Path.GetExtension(path).ToLowerInvariant();
        var arguments = task.Arguments?.Trim() ?? string.Empty;
        ProcessStartInfo startInfo;

        if (extension is ".ps1" or ".psm1")
        {
            startInfo = new ProcessStartInfo("powershell.exe")
            {
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{path}\" {arguments}"
            };
        }
        else if (extension is ".bat" or ".cmd")
        {
            startInfo = new ProcessStartInfo("cmd.exe")
            {
                Arguments = $"/c \"\"{path}\" {arguments}\""
            };
        }
        else if (extension == ".vbs" || extension == ".js")
        {
            startInfo = new ProcessStartInfo("cscript.exe")
            {
                Arguments = $"//nologo \"{path}\" {arguments}"
            };
        }
        else if (File.Exists(path))
        {
            startInfo = new ProcessStartInfo(path)
            {
                Arguments = arguments
            };
        }
        else
        {
            // 允许填写 PATH 中的命令，例如 python、node。
            startInfo = new ProcessStartInfo(path)
            {
                Arguments = arguments
            };
        }

        startInfo.UseShellExecute = false;
        startInfo.CreateNoWindow = task.HideWindow;
        startInfo.RedirectStandardOutput = true;
        startInfo.RedirectStandardError = true;

        if (!string.IsNullOrWhiteSpace(task.WorkingDirectory) && Directory.Exists(task.WorkingDirectory))
        {
            startInfo.WorkingDirectory = task.WorkingDirectory;
        }

        using var process = new Process { StartInfo = startInfo };
        process.OutputDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
            {
                output(Truncate(e.Data));
            }
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
            {
                output("[错误] " + Truncate(e.Data));
            }
        };

        try
        {
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var timeout = Math.Max(1, task.TimeoutMinutes);
            timeoutSource.CancelAfter(TimeSpan.FromMinutes(timeout));

            try
            {
                await process.WaitForExitAsync(timeoutSource.Token);
            }
            catch (OperationCanceledException) when (timeoutSource.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (Exception)
                {
                    // 进程可能已退出。
                }

                await process.WaitForExitAsync(cancellationToken);
                return new ScriptResult(false, $"执行超时（{timeout} 分钟），已终止进程");
            }

            return process.ExitCode == 0
                ? new ScriptResult(true, $"执行完成，退出码 {process.ExitCode}")
                : new ScriptResult(false, $"退出码 {process.ExitCode}");
        }
        catch (Exception ex)
        {
            return new ScriptResult(false, $"启动失败：{ex.Message}");
        }
    }

    private static string Truncate(string text) =>
        text.Length <= 500 ? text : text[..500] + "…";
}
