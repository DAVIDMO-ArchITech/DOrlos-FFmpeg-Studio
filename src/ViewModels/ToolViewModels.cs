using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FFmpegStudio.Models;
using FFmpegStudio.Services;
using Microsoft.Win32;

namespace FFmpegStudio.ViewModels;

/// <summary>Shared plumbing for the tool pages: probing files, naming outputs and queueing jobs.</summary>
public abstract partial class ToolViewModel : ObservableObject
{
    protected static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    public MainViewModel Main { get; }

    [ObservableProperty] private string _outputPath = "";
    [ObservableProperty] private string _message = "";

    /// <summary>True once the user typed their own output path, so we stop auto-filling it.</summary>
    protected bool OutputEdited;
    private bool _settingOutput;

    protected ToolViewModel(MainViewModel main) => Main = main;

    partial void OnOutputPathChanged(string value) { if (!_settingOutput) OutputEdited = true; }

    protected void SuggestOutput(string path)
    {
        if (OutputEdited && OutputPath.Length > 0) return;
        _settingOutput = true;
        OutputPath = Unique(path);
        _settingOutput = false;
    }

    protected async Task LoadAsync(MediaItem item, int thumbWidth = 240)
    {
        if (!Main.Env.IsReady) { item.Error = "FFmpeg is not set up yet."; item.IsLoading = false; return; }
        try
        {
            item.Info = await Probe.ReadAsync(Main.Env.FFprobePath!, item.Path);
            item.Thumbnail = await MediaHelpers.ThumbnailAsync(Main.Env.FFmpegPath!, item.Path, item.Info, thumbWidth);
        }
        catch (Exception ex) { item.Error = ex.Message; }
        finally { item.IsLoading = false; }
    }

    /// <summary>Adds " (2)", " (3)"… so nothing is ever overwritten.</summary>
    protected static string Unique(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) return path;
        var dir = Path.GetDirectoryName(path) ?? "";
        var name = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        for (int i = 2; ; i++)
        {
            var p = Path.Combine(dir, $"{name} ({i}){ext}");
            if (!File.Exists(p) && !Directory.Exists(p)) return p;
        }
    }

    protected bool CheckReady()
    {
        if (Main.Env.IsReady) return true;
        ((MainWindow)Application.Current.MainWindow).ShowFFmpegSetup();
        return Main.Env.IsReady;
    }

    protected void Start(string title, string kind, string output, double duration, Func<JobPlan> plan)
    {
        var job = new Job
        {
            Title = title,
            Kind = kind,
            OutputPath = output,
            Plan = _ => Task.FromResult(plan()),
        };
        Main.Queue.Enqueue(job);
        Message = "Started — progress is shown at the bottom of the window.";
        // The next run gets a fresh, unique name.
        OutputEdited = false;
        SuggestOutput(output);
    }

    protected bool ConfirmOverwrite(string path)
    {
        if (!File.Exists(path)) return true;
        return MessageBox.Show(Application.Current.MainWindow, $"\"{Path.GetFileName(path)}\" already exists. Replace it?",
            App.AppName, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
    }

    protected static string F(double v) => v.ToString("0.###", Inv);

    protected static string? PickFile(string title, string filter, bool multi, out string[] all)
    {
        var dlg = new OpenFileDialog { Title = title, Filter = filter, Multiselect = multi };
        all = dlg.ShowDialog() == true ? dlg.FileNames : Array.Empty<string>();
        return all.FirstOrDefault();
    }

    protected static string? PickSave(string title, string current, string filter)
    {
        var dlg = new SaveFileDialog { Title = title, Filter = filter, FileName = Path.GetFileName(current) };
        var dir = Path.GetDirectoryName(current);
        if (Directory.Exists(dir)) dlg.InitialDirectory = dir;
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    protected static void Move<T>(ObservableCollection<T> list, T? item, int delta)
    {
        if (item == null) return;
        int i = list.IndexOf(item), j = i + delta;
        if (i < 0 || j < 0 || j >= list.Count) return;
        list.Move(i, j);
    }

    /// <summary>The usual "fit inside W×H with black bars" chain.</summary>
    protected static string FitChain(int w, int h, bool fill) => fill
        ? $"scale={w}:{h}:force_original_aspect_ratio=increase:flags=lanczos,crop={w}:{h},setsar=1"
        : $"scale={w}:{h}:force_original_aspect_ratio=decrease:flags=lanczos,pad={w}:{h}:(ow-iw)/2:(oh-ih)/2:color=black,setsar=1";

    /// <summary>A good, widely compatible H.264 encode (GPU when the user enabled it on the Convert page).</summary>
    protected List<string> H264Args()
    {
        var hw = Main.Settings.UseGpu ? Main.Env.HardwareEncoderFor("h264") : null;
        return hw switch
        {
            "h264_nvenc" => new() { "-c:v", hw, "-preset", "p5", "-rc", "vbr", "-cq", "21", "-b:v", "0" },
            "h264_qsv" => new() { "-c:v", hw, "-global_quality", "22" },
            "h264_amf" => new() { "-c:v", hw, "-quality", "balanced", "-rc", "qvbr", "-qvbr_quality_level", "22" },
            _ => new() { "-c:v", "libx264", "-preset", "medium", "-crf", "20" },
        };
    }

    protected static string Pretty(string path) => Path.GetFileName(path);
}

// ═══════════════════════ Join ═══════════════════════

public sealed partial class JoinViewModel : ToolViewModel
{
    public ObservableCollection<MediaItem> Items { get; } = new();
    [ObservableProperty] private MediaItem? _selected;
    [ObservableProperty] private bool _forceReencode;
    [ObservableProperty] private int _resolution; // 0 = like first clip
    [ObservableProperty] private string _modeText = "Add two or more clips.";
    [ObservableProperty] private string _totalText = "";

    public static Opt<int>[] Resolutions { get; } =
    {
        new("Same as the first clip", 0), new("1080p (1920×1080)", 1080), new("720p (1280×720)", 720), new("4K (3840×2160)", 2160),
    };

    public bool HasItems => Items.Count > 0;

    public JoinViewModel(MainViewModel main) : base(main)
    {
        Items.CollectionChanged += (_, _) => { OnPropertyChanged(nameof(HasItems)); Refresh(); };
    }

    partial void OnForceReencodeChanged(bool value) => Refresh();

    public void Add(IEnumerable<string> paths)
    {
        var files = paths.SelectMany<string, string>(p => Directory.Exists(p)
                ? Directory.EnumerateFiles(p).Where(MediaHelpers.IsMediaFile).OrderBy(f => f, Comparer<string>.Create(MediaHelpers.NaturalCompare))
                : File.Exists(p) && MediaHelpers.IsMediaFile(p) ? new[] { p } : Array.Empty<string>()).ToList();
        foreach (var f in files)
        {
            var item = new MediaItem(f);
            Items.Add(item);
            _ = LoadAsync(item).ContinueWith(_ => Application.Current.Dispatcher.Invoke(Refresh));
        }
    }

    [RelayCommand]
    private void AddFiles()
    {
        PickFile("Add clips to join", MediaHelpers.OpenFileFilter, true, out var all);
        Add(all);
    }

    [RelayCommand] private void Remove(MediaItem? item) { if (item != null) Items.Remove(item); }
    [RelayCommand] private void MoveUp(MediaItem? item) => Move(Items, item ?? Selected, -1);
    [RelayCommand] private void MoveDown(MediaItem? item) => Move(Items, item ?? Selected, 1);
    [RelayCommand] private void Clear() { Items.Clear(); OutputEdited = false; }
    [RelayCommand] private void SortByName()
    {
        var sorted = Items.OrderBy(i => i.FileName, Comparer<string>.Create(MediaHelpers.NaturalCompare)).ToList();
        for (int i = 0; i < sorted.Count; i++) Items.Move(Items.IndexOf(sorted[i]), i);
    }

    [RelayCommand]
    private void BrowseOutput()
    {
        var ext = Path.GetExtension(OutputPath).TrimStart('.');
        if (PickSave("Save joined file as", OutputPath, $"{ext.ToUpperInvariant()} file|*.{ext}|All files|*.*") is { } p) OutputPath = p;
    }

    private bool AllAudio => Items.All(i => i.Info?.IsAudioOnly == true);

    /// <summary>Clips can be glued together without re-encoding when every stream matches exactly.</summary>
    private bool CanCopy()
    {
        var infos = Items.Select(i => i.Info).ToList();
        if (infos.Any(i => i == null) || infos.Count < 2) return false;
        var a = infos[0]!;
        var ext = Path.GetExtension(Items[0].Path);
        return infos.All(b =>
            b!.HasVideo == a.HasVideo && b.VideoCodec == a.VideoCodec && b.Width == a.Width && b.Height == a.Height &&
            Math.Abs(b.Fps - a.Fps) < 0.01 && b.PixelFormat == a.PixelFormat && b.Rotation == a.Rotation &&
            b.HasAudio == a.HasAudio && b.AudioCodec == a.AudioCodec && b.SampleRate == a.SampleRate && b.AudioChannels == a.AudioChannels) &&
            Items.All(i => string.Equals(Path.GetExtension(i.Path), ext, StringComparison.OrdinalIgnoreCase));
    }

    private void Refresh()
    {
        if (Items.Count == 0) { ModeText = "Add two or more clips."; TotalText = ""; return; }
        var total = Items.Sum(i => i.Info?.Duration ?? 0);
        TotalText = $"{Items.Count} clips · {MediaInfo.FormatDuration(total)} total";
        if (Items.Any(i => i.IsLoading)) ModeText = "Reading clips…";
        else if (Items.Count < 2) ModeText = "Add at least one more clip.";
        else if (CanCopy() && !ForceReencode) ModeText = "⚡ All clips match, so they'll be joined instantly with no quality loss.";
        else ModeText = AllAudio
            ? "The clips are different formats, so they'll be converted to match (this takes a moment)."
            : "The clips differ in size, frame rate or format, so they'll be re-encoded to match. Different shapes get black bars.";

        var first = Items[0];
        var ext = Path.GetExtension(first.Path).ToLowerInvariant();
        if (!(CanCopy() && !ForceReencode)) ext = AllAudio ? (ext is ".mp3" or ".m4a" or ".flac" or ".wav" ? ext : ".m4a") : ".mp4";
        SuggestOutput(Path.Combine(Path.GetDirectoryName(first.Path)!, Path.GetFileNameWithoutExtension(first.Path) + "_joined" + ext));
    }

    [RelayCommand]
    private void Join()
    {
        if (!CheckReady()) return;
        if (Items.Count < 2) { Message = "Add at least two clips."; return; }
        if (Items.Any(i => i.IsLoading)) { Message = "Still reading the clips — try again in a second."; return; }
        if (Items.FirstOrDefault(i => i.Info == null || i.HasError) is { } bad) { Message = $"\"{bad.FileName}\" can't be read. Remove it and try again."; return; }
        var output = OutputPath.Trim();
        if (output.Length == 0) { Message = "Choose where to save the result."; return; }
        if (Items.Any(i => string.Equals(i.Path, output, StringComparison.OrdinalIgnoreCase))) { Message = "The output can't be one of the clips."; return; }
        if (!ConfirmOverwrite(output)) return;

        var paths = Items.Select(i => i.Path).ToList();
        var infos = Items.Select(i => i.Info!).ToList();
        var total = infos.Sum(i => i.Duration);
        bool copy = CanCopy() && !ForceReencode;
        bool audioOnly = AllAudio;
        int res = Resolution;
        var outExt = Path.GetExtension(output).ToLowerInvariant();

        Start($"Join {paths.Count} clips", "Join", output, total, () =>
        {
            var plan = new JobPlan { Duration = total };
            var args = new List<string>();
            if (copy)
            {
                var sb = new StringBuilder();
                foreach (var p in paths) sb.Append("file '").Append(p.Replace("'", @"'\''")).Append("'\n");
                plan.FilesToWrite.Add(("list.txt", sb.ToString()));
                args.AddRange(new[] { "-f", "concat", "-safe", "0", "-i", "list.txt", "-map", "0:v?", "-map", "0:a?", "-c", "copy" });
            }
            else
            {
                var graph = new StringBuilder();
                var labels = new StringBuilder();
                int w = 0, h = 0; double fps = 30;
                if (!audioOnly)
                {
                    var v = infos.First(i => i.HasVideo);
                    (w, h) = res == 0 ? (v.Width, v.Height) : v.IsVertical ? (res * 9 / 16, res) : (res * 16 / 9, res);
                    w -= w % 2; h -= h % 2;
                    fps = v.Fps is > 1 and < 121 ? v.Fps : 30;
                }
                for (int i = 0; i < paths.Count; i++)
                {
                    args.AddRange(new[] { "-i", paths[i] });
                    var info = infos[i];
                    if (!audioOnly)
                    {
                        if (info.HasVideo)
                            graph.Append($"[{i}:v:0]{FitChain(w, h, false)},fps={F(fps)},format=yuv420p[v{i}];");
                        else
                            graph.Append($"color=c=black:s={w}x{h}:r={F(fps)}:d={F(info.Duration)},format=yuv420p[v{i}];");
                    }
                    if (info.HasAudio)
                        graph.Append($"[{i}:a:0]aformat=sample_rates=48000:channel_layouts=stereo[a{i}];");
                    else
                        graph.Append($"anullsrc=r=48000:cl=stereo,atrim=duration={F(info.Duration)}[a{i}];");
                    if (!audioOnly) labels.Append($"[v{i}]");
                    labels.Append($"[a{i}]");
                }
                graph.Append(labels).Append($"concat=n={paths.Count}:v={(audioOnly ? 0 : 1)}:a=1");
                graph.Append(audioOnly ? "[a]" : "[v][a]");
                plan.FilesToWrite.Add(("graph.txt", graph.ToString()));
                args.AddRange(new[] { "-/filter_complex", "graph.txt" });
                if (!audioOnly) { args.AddRange(new[] { "-map", "[v]" }); args.AddRange(H264Args()); args.AddRange(new[] { "-pix_fmt", "yuv420p" }); }
                args.AddRange(new[] { "-map", "[a]" });
                args.AddRange(outExt switch
                {
                    ".mp3" => new[] { "-c:a", "libmp3lame", "-b:a", "320k" },
                    ".flac" => new[] { "-c:a", "flac" },
                    ".wav" => new[] { "-c:a", "pcm_s16le" },
                    ".webm" or ".opus" => new[] { "-c:a", "libopus", "-b:a", "160k" },
                    _ => new[] { "-c:a", "aac", "-b:a", "192k" },
                });
            }
            if (outExt is ".mp4" or ".m4a" or ".mov") args.AddRange(new[] { "-movflags", "+faststart" });
            args.Add(output);
            plan.Steps.Add(new JobStep(args, 1, "Joining"));
            return plan;
        });
    }
}

// ═══════════════════════ Add / replace audio ═══════════════════════

public enum AudioLength { VideoLength, Loop, Shortest }

public sealed partial class AddAudioViewModel : ToolViewModel
{
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasVideo), nameof(CanMix))] private MediaItem? _video;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasAudio))] private MediaItem? _audio;
    [ObservableProperty] private bool _mix;
    [ObservableProperty] private double _musicVolume = 100;
    [ObservableProperty] private double _originalVolume = 100;
    [ObservableProperty] private AudioLength _length = AudioLength.VideoLength;
    [ObservableProperty] private bool _fadeOut = true;
    [ObservableProperty] private double _startAt;

    public bool HasVideo => Video != null;
    public bool HasAudio => Audio != null;
    public bool CanMix => Video?.Info?.HasAudio ?? true;

    public static Opt<AudioLength>[] Lengths { get; } =
    {
        new("Cut the sound when the video ends", AudioLength.VideoLength),
        new("Repeat the sound until the video ends", AudioLength.Loop),
        new("Stop at whichever is shorter", AudioLength.Shortest),
    };

    public AddAudioViewModel(MainViewModel main) : base(main) { }

    public bool Drop(IEnumerable<string> paths)
    {
        bool any = false;
        foreach (var p in paths.Where(File.Exists))
        {
            var ext = Path.GetExtension(p).ToLowerInvariant();
            if (MediaHelpers.AudioExtensions.Contains(ext)) { SetAudio(p); any = true; }
            else if (MediaHelpers.VideoExtensions.Contains(ext)) { SetVideo(p); any = true; }
        }
        return any;
    }

    private async void SetVideo(string path)
    {
        Video = new MediaItem(path);
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is not (".mp4" or ".mkv" or ".mov" or ".webm")) ext = ".mp4";
        OutputEdited = false;
        SuggestOutput(Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path) + "_with_audio" + ext));
        await LoadAsync(Video);
        OnPropertyChanged(nameof(CanMix));
        if (Video?.Info is { HasAudio: false }) Mix = false;
    }

    private async void SetAudio(string path)
    {
        Audio = new MediaItem(path);
        await LoadAsync(Audio);
    }

    [RelayCommand]
    private void BrowseVideo()
    {
        if (PickFile("Choose the video", "Videos|" + string.Join(";", MediaHelpers.VideoExtensions.Select(e => "*" + e)) + "|All files|*.*", false, out _) is { } p) SetVideo(p);
    }

    [RelayCommand]
    private void BrowseAudio()
    {
        if (PickFile("Choose the music or sound", "Audio and video|" + string.Join(";", MediaHelpers.AudioExtensions.Concat(MediaHelpers.VideoExtensions).Select(e => "*" + e)) + "|All files|*.*", false, out _) is { } p) SetAudio(p);
    }

    [RelayCommand]
    private void BrowseOutput()
    {
        var ext = Path.GetExtension(OutputPath).TrimStart('.');
        if (PickSave("Save video as", OutputPath, $"{ext.ToUpperInvariant()} file|*.{ext}|All files|*.*") is { } p) OutputPath = p;
    }

    [RelayCommand]
    private void Run()
    {
        if (!CheckReady()) return;
        if (Video?.Info is not { HasVideo: true } vi) { Message = "Choose a video first."; return; }
        if (Audio?.Info is not { HasAudio: true } ai) { Message = "Choose a sound or music file that has audio."; return; }
        var output = OutputPath.Trim();
        if (output.Length == 0) { Message = "Choose where to save the result."; return; }
        if (string.Equals(output, Video.Path, StringComparison.OrdinalIgnoreCase)) { Message = "Save to a new file so the original is kept."; return; }
        if (!ConfirmOverwrite(output)) return;

        string vpath = Video.Path, apath = Audio.Path;
        bool mix = Mix && vi.HasAudio;
        double mv = MusicVolume / 100, ov = OriginalVolume / 100, start = Math.Max(0, StartAt);
        var len = Length;
        bool fade = FadeOut;
        double outDur = len == AudioLength.Shortest ? Math.Min(vi.Duration, Math.Max(0, ai.Duration - start)) : vi.Duration;
        var outExt = Path.GetExtension(output).ToLowerInvariant();

        Start($"Add audio to {Pretty(vpath)}", "Audio", output, outDur, () =>
        {
            var args = new List<string> { "-i", vpath };
            if (len == AudioLength.Loop) args.AddRange(new[] { "-stream_loop", "-1" });
            if (start > 0) args.AddRange(new[] { "-ss", F(start) });
            args.AddRange(new[] { "-i", apath });

            var music = $"[1:a:0]volume={F(mv)}";
            if (fade && outDur > 4) music += $",afade=t=out:st={F(outDur - 2)}:d=2";
            string graph = mix
                ? $"{music}[m];[0:a:0]volume={F(ov)}[o];[o][m]amix=inputs=2:duration=first:dropout_transition=0:normalize=0[a]"
                : $"{music}[a]";
            args.AddRange(new[] { "-filter_complex", graph, "-map", "0:v:0", "-map", "[a]", "-c:v", "copy" });
            args.AddRange(outExt == ".webm" ? new[] { "-c:a", "libopus", "-b:a", "160k" } : new[] { "-c:a", "aac", "-b:a", "192k" });
            if (len == AudioLength.Shortest) args.Add("-shortest");
            else args.AddRange(new[] { "-t", F(vi.Duration) });
            if (outExt is ".mp4" or ".mov") args.AddRange(new[] { "-movflags", "+faststart" });
            args.Add(output);
            return new JobPlan { Duration = outDur, Steps = { new JobStep(args, 1, "Adding audio") } };
        });
    }
}

// ═══════════════════════ Frames / pictures from video ═══════════════════════

public enum FrameMode { EveryFrame, PerSecond, EverySeconds, ContactSheet }

public sealed partial class FramesViewModel : ToolViewModel
{
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasVideo))] private MediaItem? _video;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsSheet), nameof(NeedsNumber), nameof(NumberLabel))] private FrameMode _mode = FrameMode.EverySeconds;
    [ObservableProperty] private double _number = 5;
    [ObservableProperty] private bool _jpg = true;
    [ObservableProperty] private int _width; // 0 = original
    [ObservableProperty] private int _columns = 4;
    [ObservableProperty] private int _rows = 4;
    [ObservableProperty] private string _from = "";
    [ObservableProperty] private string _to = "";
    [ObservableProperty] private string _estimate = "";

    public bool HasVideo => Video != null;
    public bool IsSheet => Mode == FrameMode.ContactSheet;
    public bool NeedsNumber => Mode is FrameMode.PerSecond or FrameMode.EverySeconds;
    public string NumberLabel => Mode == FrameMode.PerSecond ? "pictures per second" : "seconds between pictures";

    public static Opt<FrameMode>[] Modes { get; } =
    {
        new("One picture every few seconds", FrameMode.EverySeconds),
        new("A few pictures every second", FrameMode.PerSecond),
        new("Every single frame (lots of files!)", FrameMode.EveryFrame),
        new("One contact sheet (grid of thumbnails)", FrameMode.ContactSheet),
    };

    public static Opt<int>[] Widths { get; } =
    {
        new("Original size", 0), new("1920 px wide", 1920), new("1280 px wide", 1280), new("640 px wide", 640), new("320 px wide", 320),
    };

    public FramesViewModel(MainViewModel main) : base(main)
    {
        PropertyChanged += (_, e) => { if (e.PropertyName is not (nameof(Estimate) or nameof(Message) or nameof(OutputPath))) Refresh(); };
    }

    partial void OnModeChanged(FrameMode value) { OutputEdited = false; if (value == FrameMode.ContactSheet && Width == 0) Width = 1920; }
    partial void OnJpgChanged(bool value) { OutputEdited = false; }

    public bool Drop(IEnumerable<string> paths)
    {
        var p = paths.FirstOrDefault(x => File.Exists(x) && MediaHelpers.VideoExtensions.Contains(Path.GetExtension(x).ToLowerInvariant()));
        if (p == null) return false;
        SetVideo(p);
        return true;
    }

    private async void SetVideo(string path)
    {
        Video = new MediaItem(path);
        OutputEdited = false;
        From = ""; To = "";
        Refresh();
        await LoadAsync(Video, 960);
        Refresh();
    }

    [RelayCommand]
    private void BrowseVideo()
    {
        if (PickFile("Choose a video", "Videos|" + string.Join(";", MediaHelpers.VideoExtensions.Select(e => "*" + e)) + "|All files|*.*", false, out _) is { } p) SetVideo(p);
    }

    [RelayCommand]
    private void BrowseOutput()
    {
        if (IsSheet)
        {
            if (PickSave("Save contact sheet as", OutputPath, Jpg ? "JPEG image|*.jpg" : "PNG image|*.png") is { } p) OutputPath = p;
        }
        else
        {
            var dlg = new OpenFolderDialog { Title = "Choose a folder for the pictures" };
            if (dlg.ShowDialog() == true) OutputPath = dlg.FolderName;
        }
    }

    private (double Start, double Len) Segment()
    {
        var d = Video?.Info?.Duration ?? 0;
        var s = Math.Clamp(CommandBuilder.ParseTime(From), 0, d);
        var e = To.Trim().Length > 0 ? Math.Clamp(CommandBuilder.ParseTime(To), s, d) : d;
        return (s, Math.Max(0, e - s));
    }

    private void Refresh()
    {
        if (Video == null) { Estimate = ""; return; }
        var dir = Path.GetDirectoryName(Video.Path)!;
        var name = Path.GetFileNameWithoutExtension(Video.Path);
        SuggestOutput(IsSheet ? Path.Combine(dir, name + "_contact_sheet" + (Jpg ? ".jpg" : ".png")) : Path.Combine(dir, name + "_frames"));
        if (Video.Info is not { } info) { Estimate = "Reading video…"; return; }
        var (_, len) = Segment();
        double count = Mode switch
        {
            FrameMode.EveryFrame => len * (info.Fps > 0 ? info.Fps : 30),
            FrameMode.PerSecond => len * Math.Max(0.01, Number),
            FrameMode.EverySeconds => len / Math.Max(0.01, Number),
            _ => 1,
        };
        Estimate = IsSheet ? $"One image with {Columns * Rows} thumbnails spread across {MediaInfo.FormatDuration(len)}."
                           : $"About {Math.Max(1, Math.Ceiling(count)):N0} pictures from {MediaInfo.FormatDuration(len)} of video.";
    }

    [RelayCommand]
    private void Run()
    {
        if (!CheckReady()) return;
        if (Video?.Info is not { HasVideo: true } info) { Message = "Choose a video first."; return; }
        var output = OutputPath.Trim();
        if (output.Length == 0) { Message = "Choose where to save the pictures."; return; }
        var (start, len) = Segment();
        if (len <= 0) { Message = "The start and end times leave nothing to capture."; return; }
        if (IsSheet && !ConfirmOverwrite(output)) return;

        string input = Video.Path, name = MediaHelpers.SafeName(Path.GetFileNameWithoutExtension(input));
        var mode = Mode; double n = Math.Max(0.01, Number); bool jpg = Jpg; int width = Width, cols = Math.Clamp(Columns, 1, 20), rows = Math.Clamp(Rows, 1, 20);

        Start(IsSheet ? $"Contact sheet of {Pretty(input)}" : $"Pictures from {Pretty(input)}", "Frames", output, len, () =>
        {
            var args = new List<string>();
            if (start > 0) args.AddRange(new[] { "-ss", F(start) });
            args.AddRange(new[] { "-i", input, "-t", F(len) });
            var filters = new List<string>();
            string target;
            if (mode == FrameMode.ContactSheet)
            {
                int count = cols * rows;
                int tileW = Math.Max(64, (width > 0 ? width : 1920) / cols);
                filters.Add($"fps={F(count / Math.Max(0.1, len))}");
                filters.Add($"scale={tileW}:-2:flags=lanczos");
                filters.Add($"tile={cols}x{rows}:padding=6:margin=6:color=0x202020");
                args.AddRange(new[] { "-vf", string.Join(",", filters), "-frames:v", "1", "-update", "1" });
                target = output;
            }
            else
            {
                Directory.CreateDirectory(output);
                if (mode == FrameMode.PerSecond) filters.Add($"fps={F(n)}");
                else if (mode == FrameMode.EverySeconds) filters.Add($"fps=1/{F(n)}");
                if (width > 0) filters.Add($"scale='min({width},iw)':-2:flags=lanczos");
                if (filters.Count > 0) args.AddRange(new[] { "-vf", string.Join(",", filters) });
                if (mode == FrameMode.EveryFrame) args.AddRange(new[] { "-fps_mode", "passthrough" });
                target = Path.Combine(output, $"{name}_%05d.{(jpg ? "jpg" : "png")}");
            }
            if (jpg) args.AddRange(new[] { "-q:v", "2" });
            args.AddRange(new[] { "-an", "-sn", target });
            return new JobPlan { Duration = len, Steps = { new JobStep(args, 1, "Saving pictures") } };
        });
    }
}

// ═══════════════════════ Slideshow ═══════════════════════

public sealed partial class SlideItem : ObservableObject
{
    public SlideItem(string path) => Path = path;
    public string Path { get; }
    public string FileName => System.IO.Path.GetFileName(Path);
    [ObservableProperty] private ImageSource? _thumbnail;
}

public sealed partial class SlideshowViewModel : ToolViewModel
{
    public ObservableCollection<SlideItem> Images { get; } = new();
    [ObservableProperty] private SlideItem? _selected;
    [ObservableProperty] private double _secondsPerImage = 3;
    [ObservableProperty] private string _size = "1920x1080";
    [ObservableProperty] private bool _fill;
    [ObservableProperty] private bool _fades = true;
    [ObservableProperty] private bool _zoom;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasMusic), nameof(MusicName))] private string _musicPath = "";
    [ObservableProperty] private bool _fitToMusic;
    [ObservableProperty] private string _totalText = "";
    private double _musicDuration;

    public bool HasImages => Images.Count > 0;
    public bool HasMusic => MusicPath.Length > 0;
    public string MusicName => Path.GetFileName(MusicPath);

    public static Opt<string>[] Sizes { get; } =
    {
        new("1080p landscape (1920×1080)", "1920x1080"), new("720p landscape (1280×720)", "1280x720"),
        new("4K landscape (3840×2160)", "3840x2160"), new("Vertical for phones / Reels (1080×1920)", "1080x1920"),
        new("Square (1080×1080)", "1080x1080"),
    };

    public SlideshowViewModel(MainViewModel main) : base(main)
    {
        Images.CollectionChanged += (_, _) => { OnPropertyChanged(nameof(HasImages)); Refresh(); };
    }

    partial void OnSecondsPerImageChanged(double value) => Refresh();
    partial void OnFitToMusicChanged(bool value) => Refresh();

    public bool Drop(IEnumerable<string> paths)
    {
        var list = paths.ToList();
        var images = list.SelectMany<string, string>(p => Directory.Exists(p)
                ? Directory.EnumerateFiles(p).Where(IsImage).OrderBy(f => f, Comparer<string>.Create(MediaHelpers.NaturalCompare))
                : IsImage(p) ? new[] { p } : Array.Empty<string>()).ToList();
        var music = list.FirstOrDefault(p => File.Exists(p) && MediaHelpers.AudioExtensions.Contains(Path.GetExtension(p).ToLowerInvariant()));
        foreach (var i in images) AddImage(i);
        if (music != null) SetMusic(music);
        return images.Count > 0 || music != null;
    }

    private static bool IsImage(string p) => File.Exists(p) && MediaHelpers.ImageExtensions.Contains(Path.GetExtension(p).ToLowerInvariant());

    private void AddImage(string path)
    {
        if (Images.Any(i => string.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase))) return;
        var item = new SlideItem(path);
        Images.Add(item);
        Task.Run(() =>
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 200;
                bmp.UriSource = new Uri(path);
                bmp.EndInit();
                bmp.Freeze();
                return (ImageSource)bmp;
            }
            catch { return null; }
        }).ContinueWith(t => Application.Current.Dispatcher.Invoke(() => item.Thumbnail = t.Result));
    }

    private async void SetMusic(string path)
    {
        MusicPath = path;
        _musicDuration = 0;
        if (Main.Env.IsReady)
            try { _musicDuration = (await Probe.ReadAsync(Main.Env.FFprobePath!, path)).Duration; } catch { }
        Refresh();
    }

    [RelayCommand]
    private void AddImages()
    {
        PickFile("Add pictures", "Pictures|" + string.Join(";", MediaHelpers.ImageExtensions.Select(e => "*" + e)) + "|All files|*.*", true, out var all);
        Drop(all);
    }

    [RelayCommand]
    private void AddFolder()
    {
        var dlg = new OpenFolderDialog { Title = "Add every picture in a folder" };
        if (dlg.ShowDialog() == true) Drop(new[] { dlg.FolderName });
    }

    [RelayCommand]
    private void BrowseMusic()
    {
        if (PickFile("Choose background music", "Audio|" + string.Join(";", MediaHelpers.AudioExtensions.Select(e => "*" + e)) + "|All files|*.*", false, out _) is { } p) SetMusic(p);
    }

    [RelayCommand] private void RemoveMusic() { MusicPath = ""; _musicDuration = 0; FitToMusic = false; Refresh(); }
    [RelayCommand] private void Remove(SlideItem? item) { if (item != null) Images.Remove(item); }
    [RelayCommand] private void MoveUp(SlideItem? item) => Move(Images, item ?? Selected, -1);
    [RelayCommand] private void MoveDown(SlideItem? item) => Move(Images, item ?? Selected, 1);
    [RelayCommand] private void Clear() { Images.Clear(); OutputEdited = false; }
    [RelayCommand] private void SortByName()
    {
        var sorted = Images.OrderBy(i => i.FileName, Comparer<string>.Create(MediaHelpers.NaturalCompare)).ToList();
        for (int i = 0; i < sorted.Count; i++) Images.Move(Images.IndexOf(sorted[i]), i);
    }

    [RelayCommand]
    private void BrowseOutput()
    {
        if (PickSave("Save slideshow as", OutputPath, "MP4 video|*.mp4") is { } p) OutputPath = p;
    }

    private double PerImage => FitToMusic && _musicDuration > 0 && Images.Count > 0
        ? Math.Max(0.5, _musicDuration / Images.Count)
        : Math.Clamp(SecondsPerImage, 0.2, 600);

    private void Refresh()
    {
        if (Images.Count == 0) { TotalText = ""; return; }
        TotalText = $"{Images.Count} pictures × {PerImage:0.#} s = {MediaInfo.FormatDuration(Images.Count * PerImage)} video";
        var first = Images[0].Path;
        SuggestOutput(Path.Combine(Path.GetDirectoryName(first)!, new DirectoryInfo(Path.GetDirectoryName(first)!).Name + " slideshow.mp4"));
    }

    [RelayCommand]
    private void Run()
    {
        if (!CheckReady()) return;
        if (Images.Count == 0) { Message = "Add some pictures first."; return; }
        var output = OutputPath.Trim();
        if (output.Length == 0) { Message = "Choose where to save the video."; return; }
        if (!output.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase)) output += ".mp4";
        if (!ConfirmOverwrite(output)) return;

        var images = Images.Select(i => i.Path).ToList();
        var parts = Size.Split('x');
        int w = int.Parse(parts[0], Inv), h = int.Parse(parts[1], Inv);
        double per = PerImage, total = per * images.Count;
        bool fill = Fill, fades = Fades, zoom = Zoom;
        string music = MusicPath;
        const int fps = 30;

        Start($"Slideshow of {images.Count} pictures", "Slideshow", output, total, () =>
        {
            var plan = new JobPlan { Duration = total };
            var args = new List<string>();
            var graph = new StringBuilder();
            var labels = new StringBuilder();
            double fd = Math.Min(0.5, per / 4);
            int frames = (int)Math.Round(per * fps);
            for (int i = 0; i < images.Count; i++)
            {
                args.AddRange(new[] { "-framerate", fps.ToString(Inv), "-loop", "1", "-t", F(per), "-i", images[i] });
                graph.Append($"[{i}:v]");
                if (zoom)
                {
                    // Gentle "Ken Burns" push-in: scale up, then zoompan slowly over the picture.
                    graph.Append($"{FitChain(w * 2, h * 2, fill)},zoompan=z='min(1+0.0015*on,1.15)':x='iw/2-(iw/zoom/2)':y='ih/2-(ih/zoom/2)':d={frames}:s={w}x{h}:fps={fps},");
                }
                else graph.Append($"{FitChain(w, h, fill)},fps={fps},");
                if (fades) graph.Append($"fade=t=in:st=0:d={F(fd)},fade=t=out:st={F(per - fd)}:d={F(fd)},");
                graph.Append($"format=yuv420p,trim=duration={F(per)},setpts=PTS-STARTPTS[v{i}];");
                labels.Append($"[v{i}]");
            }
            graph.Append(labels).Append($"concat=n={images.Count}:v=1:a=0[v]");
            if (music.Length > 0)
                graph.Append($";[{images.Count}:a:0]afade=t=in:st=0:d=1,afade=t=out:st={F(Math.Max(0, total - 3))}:d=3,atrim=duration={F(total)}[a]");
            plan.FilesToWrite.Add(("graph.txt", graph.ToString()));
            if (music.Length > 0) args.AddRange(new[] { "-stream_loop", "-1", "-i", music });
            args.AddRange(new[] { "-/filter_complex", "graph.txt", "-map", "[v]" });
            if (music.Length > 0) args.AddRange(new[] { "-map", "[a]", "-c:a", "aac", "-b:a", "192k" });
            args.AddRange(H264Args());
            args.AddRange(new[] { "-pix_fmt", "yuv420p", "-r", fps.ToString(Inv), "-t", F(total), "-movflags", "+faststart", output });
            plan.Steps.Add(new JobStep(args, 1, "Making slideshow"));
            return plan;
        });
    }
}
