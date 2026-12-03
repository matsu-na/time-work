using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using ScriptScheduler.Services;
using Wpf.Ui.Appearance;

namespace ScriptScheduler;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            File.AppendAllText(
                Path.Combine(TaskStore.ConfigDirectory, "error.log"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} 未处理异常: {args.Exception}{Environment.NewLine}");
            args.Handled = true;
        };

        ApplicationThemeManager.Apply(ApplicationTheme.Light);
        ApplyWorkBuddyPalette();

        MainWindow = new MainWindow();
        MainWindow.Show();
    }

    /// <summary>
    /// WorkBuddy 风格浅色侧边栏配色。
    /// </summary>
    private static void ApplyWorkBuddyPalette()
    {
        Current.Resources["SidebarBackgroundBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EFF5FC"));
        Current.Resources["SidebarHoverBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E3EDF9"));
        Current.Resources["SidebarSelectedBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#D5E5F7"));
        Current.Resources["SidebarPillBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E5EEFA"));
        Current.Resources["SidebarSeparatorBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#DFE8F4"));
    }
}
