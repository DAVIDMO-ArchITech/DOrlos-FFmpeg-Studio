using System.Windows;
using System.Windows.Threading;

namespace FFmpegStudio;

public partial class App : Application
{
    public const string AppName = "D.Orlo's FFmpeg Studio";

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnUnhandledException;
        ApplyTheme(Services.AppSettings.Load().Theme);
        base.OnStartup(e);
    }

    public static void ApplyTheme(string theme)
    {
        Current.ThemeMode = theme switch
        {
            "Light" => ThemeMode.Light,
            "Dark" => ThemeMode.Dark,
            _ => ThemeMode.System,
        };
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(MainWindow, $"Something went wrong:\n\n{e.Exception.Message}", AppName,
                        MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
