using System.ComponentModel;
using System.Diagnostics;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Shell;
using FFmpegStudio.Services;
using FFmpegStudio.ViewModels;
using FFmpegStudio.Views;

namespace FFmpegStudio;

public partial class MainWindow : Window
{
    public MainViewModel Vm { get; } = new();
    private readonly Dictionary<string, UserControl> _pages = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = Vm;
        UpdateThemeChecks();
        ShowPage("convert");

        Vm.Queue.PropertyChanged += Queue_PropertyChanged;
        Vm.Queue.AllFinished += OnAllFinished;
        Loaded += async (_, _) =>
        {
            var args = Environment.GetCommandLineArgs().Skip(1).Where(a => File.Exists(a) || Directory.Exists(a)).ToList();
            if (args.Count > 0) Vm.AddPaths(args);
            await Vm.InitializeAsync();
            if (!Vm.Env.IsReady) ShowFFmpegSetup();
        };
        Closing += Window_Closing;
    }

    // ── Pages ──

    private void ShowPage(string key)
    {
        if (!_pages.TryGetValue(key, out var page))
        {
            page = key switch
            {
                "join" => new JoinPage(Vm),
                "audio" => new AddAudioPage(Vm),
                "frames" => new FramesPage(Vm),
                "slideshow" => new SlideshowPage(Vm),
                _ => new ConvertPage { DataContext = Vm },
            };
            _pages[key] = page;
        }
        PageHost.Content = page;
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string key } && PageHost != null) ShowPage(key);
    }

    private void Nav_Menu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: string key }) return;
        var nav = key switch { "join" => NavJoin, "audio" => NavAudio, "frames" => NavFrames, "slideshow" => NavSlideshow, _ => NavConvert };
        nav.IsChecked = true;
    }

    // ── Drag & drop ──

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
        // Tool pages handle their own drops; anything else goes to the Convert list.
        if (PageHost.Content is IDropTarget target && target.HandleDrop(paths)) return;
        NavConvert.IsChecked = true;
        Vm.AddPaths(paths);
    }

    // ── Queue feedback ──

    private void Queue_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(JobQueue.OverallProgress) or nameof(JobQueue.IsBusy))
        {
            Taskbar.ProgressState = Vm.Queue.IsBusy ? TaskbarItemProgressState.Normal : TaskbarItemProgressState.None;
            Taskbar.ProgressValue = Vm.Queue.OverallProgress;
        }
    }

    private void OnAllFinished()
    {
        var finished = Vm.Queue.Jobs.Where(j => j.IsFinished).ToList();
        if (finished.Count == 0) return;
        var failed = finished.Count(j => j.Status == JobStatus.Failed);
        if (failed > 0) SystemSounds.Exclamation.Play(); else SystemSounds.Asterisk.Play();
        FlashTaskbar();
        if (failed > 0)
        {
            ActivityToggle.IsChecked = true;
        }
        else if (Vm.OpenFolderWhenDone && finished.LastOrDefault(j => j.IsDone) is { } last)
        {
            MediaHelpers.OpenInExplorer(last.OutputPath);
        }
    }

    private void FlashTaskbar()
    {
        if (IsActive) return;
        var info = new FLASHWINFO
        {
            cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<FLASHWINFO>(),
            hwnd = new WindowInteropHelper(this).Handle,
            dwFlags = 3 | 12, // FLASHW_ALL | FLASHW_TIMERNOFG
            uCount = 5,
        };
        FlashWindowEx(ref info);
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct FLASHWINFO { public uint cbSize; public IntPtr hwnd; public uint dwFlags; public uint uCount; public uint dwTimeout; }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool FlashWindowEx(ref FLASHWINFO pwfi);

    // ── Activity panel ──

    private void ActivityToggle_Changed(object sender, RoutedEventArgs e)
    {
        bool show = ActivityToggle.IsChecked == true;
        ActivityDetails.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        ShowActivityMenu.IsChecked = show;
    }

    private void ToggleActivity_Click(object sender, RoutedEventArgs e) => ActivityToggle.IsChecked = ShowActivityMenu.IsChecked;
    private void ClearFinished_Click(object sender, RoutedEventArgs e) => Vm.Queue.ClearFinished();
    private void CancelAll_Click(object sender, RoutedEventArgs e) => Vm.Queue.CancelAll();
    private void CancelJob_Click(object sender, RoutedEventArgs e) { if ((sender as FrameworkElement)?.Tag is Job j) Vm.Queue.Cancel(j); }
    private void PlayJob_Click(object sender, RoutedEventArgs e) { if ((sender as FrameworkElement)?.Tag is Job j) MediaHelpers.OpenWithDefaultApp(j.OutputPath); }
    private void ShowJob_Click(object sender, RoutedEventArgs e) { if ((sender as FrameworkElement)?.Tag is Job j) MediaHelpers.OpenInExplorer(j.OutputPath); }

    private void LogJob_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not Job j) return;
        var text = $"Output: {j.OutputPath}\nStatus: {j.StatusText}\n" +
                   (j.ErrorMessage.Length > 0 ? $"\nProblem: {j.ErrorMessage}\n" : "") +
                   $"\nFFmpeg command:\n{j.CommandLines}\n\nLog:\n{j.Log}";
        new LogWindow(j.FileName, text) { Owner = this }.ShowDialog();
    }

    // ── Menu actions ──

    private void OpenOutputFolder_Click(object sender, RoutedEventArgs e)
    {
        var last = Vm.Queue.Jobs.LastOrDefault(j => j.IsDone);
        if (last != null) MediaHelpers.OpenInExplorer(last.OutputPath);
        else if (!Vm.Settings.SaveNextToOriginal && Directory.Exists(Vm.Settings.OutputFolder)) MediaHelpers.OpenInExplorer(Vm.Settings.OutputFolder);
        else if (Vm.Files.FirstOrDefault() is { } f) MediaHelpers.OpenInExplorer(Path.GetDirectoryName(f.Path)!);
    }

    private void OpenPresetsFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(AppSettings.PresetsDir);
        MediaHelpers.OpenInExplorer(AppSettings.PresetsDir);
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => Close();

    private void Theme_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: string theme }) return;
        Vm.App.Theme = theme;
        App.ApplyTheme(theme);
        UpdateThemeChecks();
        Vm.App.Save();
    }

    private void UpdateThemeChecks()
    {
        ThemeSystem.IsChecked = Vm.App.Theme is not ("Light" or "Dark");
        ThemeLight.IsChecked = Vm.App.Theme == "Light";
        ThemeDark.IsChecked = Vm.App.Theme == "Dark";
    }

    private void SetupFFmpeg_Click(object sender, RoutedEventArgs e) => ShowFFmpegSetup();

    public void ShowFFmpegSetup()
    {
        var dlg = new FFmpegSetupWindow(Vm) { Owner = this };
        dlg.ShowDialog();
    }

    private async void Recheck_Click(object sender, RoutedEventArgs e) => await Vm.InitializeAsync();

    private void Link_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string url })
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    private void GettingStarted_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show(this,
            "1.  Drag videos or audio onto the window (or File → Add files).\n" +
            "2.  Pick a preset, for example \"MP4 · H.264 · 1080p\" or \"Under 25 MB\".\n" +
            "3.  Optional: open a section such as Trim or Rotate & crop to make changes.\n" +
            "4.  Click Convert. Progress shows at the bottom; finished files appear next to the originals.\n\n" +
            "Other tools — joining videos, adding music, making pictures — are on the left.\n\n" +
            "Tip: the FFmpeg command for your settings is shown under \"Command\" so you can learn or reuse it.",
            "Getting started", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void About_Click(object sender, RoutedEventArgs e)
    {
        var ver = typeof(App).Assembly.GetName().Version?.ToString(3);
        MessageBox.Show(this,
            $"{App.AppName} {ver}\n\nA free, easy converter and toolbox built on FFmpeg.\n\n" +
            $"FFmpeg: {(Vm.Env.IsReady ? Vm.Env.Version + "\n" + Vm.Env.FFmpegPath : "not found")}\n" +
            $"Hardware encoding: {(Vm.GpuAvailable ? Vm.GpuStatus : "none detected")}\n\n" +
            "FFmpeg is a trademark of Fabrice Bellard, originator of the FFmpeg project. This app is not affiliated with FFmpeg.",
            "About", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (Vm.Queue.IsBusy &&
            MessageBox.Show(this, "Files are still being converted. Stop and close?", App.AppName,
                            MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            e.Cancel = true;
            return;
        }
        Vm.Queue.CancelAll();
        Vm.SaveState();
    }
}

/// <summary>Pages that accept dropped files themselves.</summary>
public interface IDropTarget
{
    bool HandleDrop(string[] paths);
}
