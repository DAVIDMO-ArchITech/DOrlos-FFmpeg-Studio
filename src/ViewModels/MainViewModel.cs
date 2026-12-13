using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using FFmpegStudio.Models;
using FFmpegStudio.Services;
using Microsoft.Win32;

namespace FFmpegStudio.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly DispatcherTimer _previewTimer;
    private readonly SemaphoreSlim _probeGate = new(3, 3);
    private bool _applyingPreset;

    public FFmpegEnvironment Env { get; } = new();
    public JobQueue Queue { get; }
    public AppSettings App { get; }
    public ConvertSettings Settings { get; } = new();

    public ObservableCollection<MediaItem> Files { get; } = new();
    public ObservableCollection<Preset> PresetList { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelection))] private MediaItem? _selectedFile;
    [ObservableProperty] private Preset? _selectedPreset;
    [ObservableProperty] private string _commandPreview = "";
    [ObservableProperty] private string _previewNotes = "";
    [ObservableProperty] private string _estimateText = "";
    [ObservableProperty] private string _hint = "";
    [ObservableProperty] private string _ffmpegStatus = "Checking FFmpeg…";
    [ObservableProperty] private bool _isFFmpegReady;
    [ObservableProperty] private bool _isCheckingFFmpeg = true;
    [ObservableProperty] private string _gpuStatus = "";
    [ObservableProperty] private bool _gpuAvailable;
    [ObservableProperty] private string _trimInfo = "";
    [ObservableProperty] private bool _openFolderWhenDone;

    public bool HasFiles => Files.Count > 0;
    public bool HasSelection => SelectedFile != null;
    public string ConvertButtonText => Files.Count(f => f.Info != null) switch
    {
        0 => "Convert",
        1 => "Convert 1 file",
        var n => $"Convert {n} files",
    };
    public string QualityLabel => Options.QualityLabels[Math.Clamp(Settings.QualityLevel, 0, 4)];

    public MainViewModel()
    {
        App = AppSettings.Load();
        Queue = new JobQueue(Env);
        OpenFolderWhenDone = App.OpenFolderWhenDone;

        if (App.LastSettings != null) Settings.CopyFrom(App.LastSettings);
        else Presets.Default.ApplyTo(Settings);

        ReloadPresets();
        _selectedPreset = PresetList.FirstOrDefault(p => p.Name == App.LastPreset) ?? Presets.Default;

        _previewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _previewTimer.Tick += (_, _) => { _previewTimer.Stop(); UpdatePreview(); };

        Settings.PropertyChanged += OnSettingChanged;
        Files.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasFiles));
            OnPropertyChanged(nameof(ConvertButtonText));
            SchedulePreview();
        };
    }

    public async Task InitializeAsync()
    {
        IsCheckingFFmpeg = true;
        FfmpegStatus = "Checking FFmpeg…";
        await Env.InitializeAsync(App.FFmpegFolder);
        IsFFmpegReady = Env.IsReady;
        IsCheckingFFmpeg = false;
        if (Env.IsReady)
        {
            FfmpegStatus = $"FFmpeg {ShortVersion(Env.Version)}";
            GpuAvailable = Env.WorkingHardwareEncoders.Count > 0;
            GpuStatus = GpuAvailable
                ? $"{Env.GpuVendor} GPU: " + string.Join(", ", Env.WorkingHardwareEncoders.Select(e => e.Split('_')[0].Replace("hevc", "H.265").Replace("h264", "H.264").Replace("av1", "AV1")))
                : "No GPU encoder — using the CPU";
            if (GpuAvailable && !App.GpuChoiceMade) Settings.UseGpu = true;
            if (!GpuAvailable) Settings.UseGpu = false;
        }
        else
        {
            FfmpegStatus = "FFmpeg not found";
            GpuStatus = "";
        }
        SchedulePreview();
        // Files dropped before FFmpeg was ready
        foreach (var f in Files.Where(f => f.Info == null && !f.HasError).ToList()) _ = LoadItemAsync(f, f == Files[0]);
    }

    private static string ShortVersion(string v)
    {
        var m = System.Text.RegularExpressions.Regex.Match(v, @"^n?(\d+\.\d+(\.\d+)?)");
        return m.Success ? m.Groups[1].Value : v.Split('-')[0];
    }

    // ── Presets ──────────────────────────────────────────────────────────

    public void ReloadPresets()
    {
        var selected = SelectedPreset?.Name;
        PresetList.Clear();
        foreach (var p in Presets.BuiltIn) PresetList.Add(p);
        foreach (var p in AppSettings.LoadUserPresets()) PresetList.Add(p);
        if (selected != null) SelectedPreset = PresetList.FirstOrDefault(p => p.Name == selected);
    }

    partial void OnSelectedPresetChanged(Preset? value)
    {
        if (value == null) return;
        _applyingPreset = true;
        try { value.ApplyTo(Settings); }
        finally { _applyingPreset = false; }
        App.LastPreset = value.Name;
        RefreshOutputNames();
        SchedulePreview();
        OnPropertyChanged(nameof(QualityLabel));
    }

    [RelayCommand]
    private void SavePreset()
    {
        var name = Views.InputDialog.Ask(System.Windows.Application.Current.MainWindow, "Save preset",
            "Name this preset. It will appear under \"My presets\".", SelectedPreset?.IsUserPreset == true ? SelectedPreset.Name : "My preset");
        if (string.IsNullOrWhiteSpace(name)) return;
        AppSettings.SaveUserPreset(name, Settings.Clone());
        ReloadPresets();
        SelectedPreset = PresetList.FirstOrDefault(p => p.IsUserPreset && p.Name == MediaHelpers.SafeName(name.Trim()));
        ShowHint($"Saved preset \"{name.Trim()}\".");
    }

    [RelayCommand]
    private void DeletePreset()
    {
        if (SelectedPreset is not { IsUserPreset: true, FilePath: { } path } p) return;
        if (MessageBox.Show($"Delete the preset \"{p.Name}\"?", "Delete preset", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try { File.Delete(path); } catch { }
        SelectedPreset = Presets.Default;
        ReloadPresets();
    }

    // ── Files ────────────────────────────────────────────────────────────

    [RelayCommand]
    private void AddFiles()
    {
        var dlg = new OpenFileDialog { Multiselect = true, Filter = MediaHelpers.OpenFileFilter, Title = "Add videos or audio" };
        if (Directory.Exists(App.LastFolder)) dlg.InitialDirectory = App.LastFolder;
        if (dlg.ShowDialog() == true) AddPaths(dlg.FileNames);
    }

    [RelayCommand]
    private void AddFolder()
    {
        var dlg = new OpenFolderDialog { Title = "Add every video and audio file in a folder" };
        if (dlg.ShowDialog() == true) AddPaths(new[] { dlg.FolderName });
    }

    public void AddPaths(IEnumerable<string> paths)
    {
        var files = new List<string>();
        foreach (var p in paths)
        {
            if (Directory.Exists(p))
            {
                try { files.AddRange(Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories).Where(MediaHelpers.IsMediaFile).OrderBy(f => f, Comparer<string>.Create(MediaHelpers.NaturalCompare))); }
                catch { }
            }
            else if (File.Exists(p)) files.Add(p);
        }
        bool wasEmpty = Files.Count == 0;
        int added = 0;
        foreach (var f in files)
        {
            if (Files.Any(x => string.Equals(x.Path, f, StringComparison.OrdinalIgnoreCase))) continue;
            var item = new MediaItem(f);
            Files.Add(item);
            _ = LoadItemAsync(item, wasEmpty && added == 0);
            added++;
        }
        if (files.Count > 0) App.LastFolder = Path.GetDirectoryName(files[0]) ?? "";
        if (SelectedFile == null && Files.Count > 0) SelectedFile = Files[0];
        if (added == 0 && files.Count == 0) ShowHint("No video or audio files were found there.");
    }

    private async Task LoadItemAsync(MediaItem item, bool isFirst)
    {
        if (!Env.IsReady) return;
        await _probeGate.WaitAsync();
        try
        {
            item.IsLoading = true;
            item.Info = await Probe.ReadAsync(Env.FFprobePath!, item.Path);
            var sub = CommandBuilder.FindMatchingSubtitle(item.Path);
            item.SubtitleFound = sub != null ? Path.GetFileName(sub) : "";
            if (isFirst) AutoConfigureFor(item);
            RefreshOutputNames();
            OnPropertyChanged(nameof(ConvertButtonText));
            if (item == SelectedFile) { UpdateTrimForSelection(); SchedulePreview(); }
            item.Thumbnail = await MediaHelpers.ThumbnailAsync(Env.FFmpegPath!, item.Path, item.Info);
        }
        catch (Exception ex)
        {
            item.Error = ex.Message;
        }
        finally
        {
            item.IsLoading = false;
            _probeGate.Release();
        }
    }

    /// <summary>Smart defaults from the first file added.</summary>
    private void AutoConfigureFor(MediaItem item)
    {
        var info = item.Info!;
        if (info.IsAudioOnly && Settings.HasVideoOutput)
        {
            SelectedPreset = PresetList.First(p => p.Name.StartsWith("MP3 · 320"));
            ShowHint("This is an audio file, so an audio format (MP3) was picked for you.");
        }
        else if (info.HasVideo && item.SubtitleFound.Length > 0 && Settings.SubtitleMode == SubtitleMode.None)
        {
            Settings.SubtitleMode = SubtitleMode.AutoFind;
            ShowHint($"Found subtitles \"{item.SubtitleFound}\". They'll be added as a subtitle track (change this under Subtitles & watermark).");
        }
        else if (info.IsHdr)
            ShowHint("This video is HDR. It will be converted to normal colors so it looks right on every screen (Speed & effects → HDR).");
        else if (info.IsInterlaced)
            ShowHint("This video is interlaced (older TV footage). It will be de-interlaced automatically for smooth playback.");
    }

    [RelayCommand]
    private void RemoveFile(MediaItem? item)
    {
        if (item == null) return;
        int i = Files.IndexOf(item);
        Files.Remove(item);
        if (SelectedFile == null && Files.Count > 0) SelectedFile = Files[Math.Min(i, Files.Count - 1)];
    }

    [RelayCommand]
    private void ClearFiles()
    {
        Files.Clear();
        SelectedFile = null;
    }

    partial void OnSelectedFileChanged(MediaItem? value)
    {
        UpdateTrimForSelection();
        SchedulePreview();
    }

    private double _lastAutoTrimEnd = -1;

    private void UpdateTrimForSelection()
    {
        var info = SelectedFile?.Info;
        if (info == null || info.Duration <= 0) { TrimInfo = ""; return; }
        // Auto-fill the end time with the file's length unless the user typed their own.
        var current = CommandBuilder.ParseTime(Settings.TrimEnd);
        if (string.IsNullOrWhiteSpace(Settings.TrimEnd) || Math.Abs(current - _lastAutoTrimEnd) < 0.01)
        {
            Settings.TrimEnd = CommandBuilder.FormatTime(info.Duration);
            _lastAutoTrimEnd = CommandBuilder.ParseTime(Settings.TrimEnd);
        }
        UpdateTrimInfo();
    }

    private void UpdateTrimInfo()
    {
        var info = SelectedFile?.Info;
        if (info == null) { TrimInfo = ""; return; }
        var start = CommandBuilder.ParseTime(Settings.TrimStart);
        var end = CommandBuilder.ParseTime(Settings.TrimEnd);
        if (end <= 0) end = info.Duration;
        TrimInfo = end > start
            ? $"Keeps {MediaInfo.FormatDuration(end - start)} of {MediaInfo.FormatDuration(info.Duration)}"
            : "End must be after start";
    }

    [RelayCommand]
    private void ResetTrim()
    {
        Settings.TrimStart = "00:00:00";
        if (SelectedFile?.Info is { } info) Settings.TrimEnd = CommandBuilder.FormatTime(info.Duration);
        _lastAutoTrimEnd = CommandBuilder.ParseTime(Settings.TrimEnd);
    }

    // ── Settings changes ─────────────────────────────────────────────────

    private void OnSettingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ConvertSettings.QualityLevel)) OnPropertyChanged(nameof(QualityLabel));
        if (e.PropertyName is nameof(ConvertSettings.TrimStart) or nameof(ConvertSettings.TrimEnd) or nameof(ConvertSettings.TrimEnabled)) UpdateTrimInfo();
        if (e.PropertyName is nameof(ConvertSettings.UseGpu) && !_applyingPreset) App.GpuChoiceMade = true;
        if (e.PropertyName is nameof(ConvertSettings.Container) or nameof(ConvertSettings.FileSuffix) or nameof(ConvertSettings.SaveNextToOriginal)
                           or nameof(ConvertSettings.OutputFolder) or nameof(ConvertSettings.IfExists))
            RefreshOutputNames();
        SchedulePreview();
    }

    private void RefreshOutputNames()
    {
        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in Files)
        {
            var path = MediaHelpers.ResolveOutputPath(SettingsFor(Settings, f.Path, f.Info), f.Path, reserved);
            f.OutputName = path == null ? "Skipped — output already exists" : Path.GetFileName(path);
        }
    }

    /// <summary>
    /// Audio files in a video batch (e.g. an MP3 next to some videos) can't become a video, so they are saved as
    /// audio instead: M4A (AAC), or Opus when the batch is WebM.
    /// </summary>
    public static ConvertSettings SettingsFor(ConvertSettings s, string path, MediaInfo? info)
    {
        bool audioIn = info?.IsAudioOnly ?? MediaHelpers.AudioExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());
        if (!audioIn || !s.HasVideoOutput) return s;
        var a = s.Clone();
        a.Container = s.Container == "webm" ? "opus" : "m4a";
        a.FixCodecsForContainer();
        a.FileSuffix = "";
        return a;
    }

    private void SchedulePreview()
    {
        _previewTimer.Stop();
        _previewTimer.Start();
    }

    private void UpdatePreview()
    {
        var item = SelectedFile ?? Files.FirstOrDefault(f => f.Info != null);
        var info = item?.Info ?? new MediaInfo
        {
            HasVideo = true, HasAudio = true, Width = 1920, Height = 1080, Fps = 30, Duration = 60,
            VideoCodec = "h264", AudioCodec = "aac", AudioChannels = 2, SampleRate = 48000,
        };
        var input = item?.Path ?? "input.mp4";
        var settings = SettingsFor(Settings, input, item?.Info);
        var output = item != null ? MediaHelpers.ResolveOutputPath(settings, item.Path) ?? "(skipped)" : "output." + settings.Container;
        try
        {
            var r = CommandBuilder.Build(new CommandBuilder.Request(settings, input, info, output, Env,
                settings.RemoveBlackBars ? (info.Width, info.Height, 0, 0) : null));
            CommandPreview = string.Join(Environment.NewLine, r.Steps.Select(s => CommandBuilder.ToCommandLine(s.Args)));
            PreviewNotes = string.Join("  ", r.Notes.Distinct());
            EstimateText = r.EstimatedBytes > 0 ? $"Estimated size: about {MediaInfo.FormatSize(r.EstimatedBytes)}" + (Files.Count > 1 ? " each" : "") : "";
            if (Settings.RemoveBlackBars) PreviewNotes = ("Black bars are measured when converting. " + PreviewNotes).Trim();
        }
        catch (Exception ex)
        {
            CommandPreview = "";
            PreviewNotes = ex.Message;
            EstimateText = "";
        }
    }

    [RelayCommand]
    private void CopyCommand()
    {
        if (string.IsNullOrEmpty(CommandPreview)) return;
        try { Clipboard.SetText(CommandPreview); ShowHint("Command copied to the clipboard."); } catch { }
    }

    // ── Browse buttons ───────────────────────────────────────────────────

    [RelayCommand]
    private void BrowseOutputFolder()
    {
        var dlg = new OpenFolderDialog { Title = "Choose where converted files are saved" };
        if (Directory.Exists(Settings.OutputFolder)) dlg.InitialDirectory = Settings.OutputFolder;
        if (dlg.ShowDialog() == true)
        {
            Settings.OutputFolder = dlg.FolderName;
            Settings.SaveNextToOriginal = false;
        }
    }

    [RelayCommand]
    private void BrowseSubtitle()
    {
        var dlg = new OpenFileDialog { Title = "Choose a subtitle file", Filter = "Subtitles|*.srt;*.ass;*.ssa;*.vtt|All files|*.*" };
        if (dlg.ShowDialog() == true)
        {
            Settings.SubtitlePath = dlg.FileName;
            Settings.SubtitleMode = SubtitleMode.File;
        }
    }

    [RelayCommand]
    private void BrowseWatermark()
    {
        var dlg = new OpenFileDialog { Title = "Choose a logo or image", Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.webp|All files|*.*" };
        if (dlg.ShowDialog() == true)
        {
            Settings.WatermarkPath = dlg.FileName;
            Settings.WatermarkEnabled = true;
        }
    }

    // ── Convert ──────────────────────────────────────────────────────────

    [RelayCommand]
    private void Convert()
    {
        if (!Env.IsReady) { ((MainWindow)System.Windows.Application.Current.MainWindow).ShowFFmpegSetup(); return; }
        var ready = Files.Where(f => f.Info != null && !f.HasError).ToList();
        if (ready.Count == 0)
        {
            ShowHint(Files.Count == 0 ? "Add some files first: drag them onto the window or click Add files." : "The files are still being read. Try again in a moment.");
            return;
        }

        var snapshot = Settings.Clone();
        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Validate with the first file so obvious mistakes show up before anything is queued.
        try
        {
            var first = ready[0];
            var fs = SettingsFor(snapshot, first.Path, first.Info);
            CommandBuilder.Build(new CommandBuilder.Request(fs, first.Path, first.Info!, "test." + fs.Container, Env));
        }
        catch (Exception ex)
        {
            MessageBox.Show(System.Windows.Application.Current.MainWindow, ex.Message, "Check your settings", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        int queued = 0, skipped = 0;
        foreach (var item in ready)
        {
            var itemSettings = SettingsFor(snapshot, item.Path, item.Info);
            var output = MediaHelpers.ResolveOutputPath(itemSettings, item.Path, reserved);
            if (output == null) { skipped++; continue; }
            var info = item.Info!;
            var input = item.Path;
            var job = new Job
            {
                Title = item.FileName,
                OutputPath = output,
                Plan = async token =>
                {
                    (int, int, int, int)? crop = null;
                    if (itemSettings.RemoveBlackBars && itemSettings.CanFilterVideo && info.HasVideo)
                        crop = await MediaHelpers.DetectBlackBarsAsync(Env.FFmpegPath!, input, info, token);
                    var r = CommandBuilder.Build(new CommandBuilder.Request(itemSettings, input, info, output, Env, crop));
                    return new JobPlan { Steps = r.Steps, Duration = r.OutputDuration, FilesToCopy = r.FilesToCopy, Notes = r.Notes };
                },
            };
            item.Job = job;
            Queue.Enqueue(job);
            queued++;
        }

        App.LastSettings = snapshot;
        App.Save();
        ShowHint(skipped > 0 ? $"Converting {queued} files ({skipped} skipped because the output already exists)." : $"Converting {queued} file{(queued == 1 ? "" : "s")}…");
    }

    partial void OnOpenFolderWhenDoneChanged(bool value) => App.OpenFolderWhenDone = value;

    private CancellationTokenSource? _hintCts;

    public async void ShowHint(string text)
    {
        _hintCts?.Cancel();
        var cts = _hintCts = new CancellationTokenSource();
        Hint = text;
        try { await Task.Delay(9000, cts.Token); Hint = ""; } catch (TaskCanceledException) { }
    }

    [RelayCommand]
    private void DismissHint() { _hintCts?.Cancel(); Hint = ""; }

    public void SaveState()
    {
        App.LastSettings = Settings.Clone();
        App.Save();
    }
}
