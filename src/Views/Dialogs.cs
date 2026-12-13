using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FFmpegStudio.Services;
using FFmpegStudio.ViewModels;
using Microsoft.Win32;

namespace FFmpegStudio.Views;

/// <summary>Small dialogs built in code so they pick up the Fluent theme without extra XAML files.</summary>
internal static class DialogUi
{
    public static Window MakeWindow(Window? owner, string title, double width)
    {
        var w = new Window
        {
            Title = title,
            Width = width,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            ShowInTaskbar = false,
            Owner = owner,
        };
        w.SetResourceReference(Control.BackgroundProperty, "ApplicationBackgroundBrush");
        w.SetResourceReference(Control.ForegroundProperty, "TextFillColorPrimaryBrush");
        return w;
    }

    public static Button Primary(string text, bool isDefault = true)
    {
        var b = new Button { Content = text, IsDefault = isDefault, MinWidth = 96, Margin = new Thickness(8, 0, 0, 0) };
        b.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryButton");
        return b;
    }

    public static Button Secondary(string text, bool isCancel = false) =>
        new() { Content = text, IsCancel = isCancel, MinWidth = 96, Margin = new Thickness(8, 0, 0, 0) };

    public static TextBlock Text(string text, double size = 14, bool bold = false) => new()
    {
        Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
    };
}

/// <summary>Asks for one line of text, e.g. a preset name.</summary>
public static class InputDialog
{
    public static string? Ask(Window? owner, string title, string prompt, string defaultValue = "")
    {
        var w = DialogUi.MakeWindow(owner, title, 420);
        var box = new TextBox { Text = defaultValue, Margin = new Thickness(0, 10, 0, 0) };
        var ok = DialogUi.Primary("OK");
        var cancel = DialogUi.Secondary("Cancel", true);
        ok.Click += (_, _) => { if (box.Text.Trim().Length > 0) w.DialogResult = true; };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        var root = new StackPanel { Margin = new Thickness(24) };
        root.Children.Add(DialogUi.Text(prompt));
        root.Children.Add(box);
        root.Children.Add(buttons);
        w.Content = root;
        w.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        return w.ShowDialog() == true ? box.Text.Trim() : null;
    }
}

/// <summary>Shows a job's command and FFmpeg output.</summary>
public sealed class LogWindow : Window
{
    public LogWindow(string title, string text)
    {
        Title = "Details — " + title;
        Width = 820;
        Height = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        SetResourceReference(BackgroundProperty, "ApplicationBackgroundBrush");

        var box = new TextBox
        {
            Text = text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            FontSize = 12, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, AcceptsReturn = true,
        };
        var copy = DialogUi.Secondary("Copy all");
        copy.Click += (_, _) => { try { Clipboard.SetText(text); copy.Content = "Copied ✓"; } catch { } };
        var close = DialogUi.Primary("Close");
        close.IsCancel = true;
        close.Click += (_, _) => Close();

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(copy);
        buttons.Children.Add(close);
        var grid = new Grid { Margin = new Thickness(16) };
        grid.RowDefinitions.Add(new RowDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(box);
        Grid.SetRow(buttons, 1);
        grid.Children.Add(buttons);
        Content = grid;
    }
}

/// <summary>Helps people who don't have FFmpeg yet: one-click download, or point at an existing copy.</summary>
public sealed class FFmpegSetupWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly TextBlock _status;
    private readonly ProgressBar _progress;
    private readonly Button _download, _browse, _close;
    private CancellationTokenSource? _cts;

    public FFmpegSetupWindow(MainViewModel vm)
    {
        _vm = vm;
        Title = "Set up FFmpeg";
        Width = 560;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        SetResourceReference(BackgroundProperty, "ApplicationBackgroundBrush");

        var root = new StackPanel { Margin = new Thickness(28, 24, 28, 24) };
        var icon = new TextBlock { Text = "", FontSize = 30, Margin = new Thickness(0, 0, 0, 10) };
        icon.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        icon.SetResourceReference(TextBlock.ForegroundProperty, "BrandBrush");
        root.Children.Add(icon);
        root.Children.Add(DialogUi.Text(vm.Env.IsReady ? "FFmpeg is ready" : "One quick step: get FFmpeg", 20, true));
        root.Children.Add(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Opacity = 0.85,
            Text = vm.Env.IsReady
                ? $"Using FFmpeg {vm.Env.Version}\n{vm.Env.FFmpegPath}\n\nYou can switch to a newer copy below."
                : "FFmpeg is the free engine that does the actual converting. It isn't installed on this PC yet.\n\n" +
                  "Download it now (about 190 MB, one time) and it's stored just for this app — nothing else on your PC changes. " +
                  "Or, if you already have FFmpeg, point to ffmpeg.exe.",
        });

        _progress = new ProgressBar { Height = 6, Maximum = 1, Margin = new Thickness(0, 18, 0, 0), Visibility = Visibility.Collapsed };
        root.Children.Add(_progress);
        _status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), FontSize = 12 };
        _status.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        root.Children.Add(_status);

        _download = DialogUi.Primary(vm.Env.IsReady ? "Download latest" : "Download FFmpeg", !vm.Env.IsReady);
        _download.Margin = new Thickness(0);
        _download.Click += Download_Click;
        _browse = DialogUi.Secondary("I have it — browse…");
        _browse.Click += Browse_Click;
        _close = DialogUi.Secondary(vm.Env.IsReady ? "Close" : "Later", true);
        _close.Click += (_, _) => { _cts?.Cancel(); Close(); };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 22, 0, 0) };
        buttons.Children.Add(_download);
        buttons.Children.Add(_browse);
        var right = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(buttons, Dock.Left);
        DockPanel.SetDock(_close, Dock.Right);
        right.Children.Add(buttons);
        _close.VerticalAlignment = VerticalAlignment.Bottom;
        right.Children.Add(_close);
        root.Children.Add(right);

        root.Children.Add(new TextBlock
        {
            Text = "Downloads the official Windows build from github.com/BtbN/FFmpeg-Builds (GPL). FFmpeg is a trademark of Fabrice Bellard.",
            TextWrapping = TextWrapping.Wrap, FontSize = 11, Opacity = 0.6, Margin = new Thickness(0, 18, 0, 0),
        });
        Content = root;
        Closing += (_, _) => _cts?.Cancel();
    }

    private async void Download_Click(object sender, RoutedEventArgs e)
    {
        _cts = new CancellationTokenSource();
        _download.IsEnabled = _browse.IsEnabled = false;
        _close.Content = "Cancel";
        _progress.Visibility = Visibility.Visible;
        var progress = new Progress<(double Fraction, string Text)>(p =>
        {
            _progress.IsIndeterminate = p.Fraction < 0;
            if (p.Fraction >= 0) _progress.Value = p.Fraction;
            _status.Text = p.Text;
        });
        try
        {
            var folder = await FFmpegEnvironment.DownloadAsync(progress, _cts.Token);
            _vm.App.FFmpegFolder = folder;
            _vm.App.Save();
            _status.Text = "Checking…";
            await _vm.InitializeAsync();
            if (_vm.Env.IsReady)
            {
                _status.Text = $"All set — FFmpeg {_vm.Env.Version} is ready.";
                _progress.Value = 1;
                _close.Content = "Start converting";
                _close.SetResourceReference(StyleProperty, "PrimaryButton");
            }
            else _status.Text = "Downloaded, but FFmpeg didn't start. Try again or browse to ffmpeg.exe.";
        }
        catch (OperationCanceledException)
        {
            _status.Text = "Download cancelled.";
        }
        catch (Exception ex)
        {
            _status.Text = "The download didn't work: " + ex.Message + "\nCheck your internet connection, or get FFmpeg from ffmpeg.org and use Browse.";
        }
        finally
        {
            _download.IsEnabled = _browse.IsEnabled = true;
            if (!_vm.Env.IsReady) _close.Content = "Later";
            _progress.IsIndeterminate = false;
        }
    }

    private async void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "Find ffmpeg.exe", Filter = "ffmpeg.exe|ffmpeg.exe|Programs|*.exe", FileName = "ffmpeg.exe" };
        if (dlg.ShowDialog(this) != true) return;
        var folder = Path.GetDirectoryName(dlg.FileName)!;
        if (!File.Exists(Path.Combine(folder, "ffprobe.exe")))
        {
            _status.Text = "ffprobe.exe must be in the same folder as ffmpeg.exe (it comes with every FFmpeg download).";
            return;
        }
        _vm.App.FFmpegFolder = folder;
        _vm.App.Save();
        _status.Text = "Checking…";
        await _vm.InitializeAsync();
        _status.Text = _vm.Env.IsReady ? $"All set — using FFmpeg {_vm.Env.Version}." : "That copy of FFmpeg didn't start. Try another one.";
        if (_vm.Env.IsReady) _close.Content = "Done";
    }
}
