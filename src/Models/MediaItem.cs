using System.Windows.Media;
using FFmpegStudio.Services;

namespace FFmpegStudio.Models;

/// <summary>One file in the Convert list.</summary>
public sealed partial class MediaItem : ObservableObject
{
    public MediaItem(string path) => Path = path;

    public string Path { get; }
    public string FileName => System.IO.Path.GetFileName(Path);

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Summary), nameof(IsAudioOnly), nameof(Glyph))]
    private MediaInfo? _info;
    [ObservableProperty] private ImageSource? _thumbnail;
    [ObservableProperty] private bool _isLoading = true;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Summary), nameof(HasError))]
    private string _error = "";
    [ObservableProperty] private string _outputName = "";
    [ObservableProperty] private string _subtitleFound = "";
    [ObservableProperty] private Job? _job;

    public bool HasError => Error.Length > 0;
    public bool IsAudioOnly => Info?.IsAudioOnly ?? false;
    public string Glyph => IsAudioOnly ? "" : "";
    public string Summary => HasError ? Error : Info?.Summary ?? "Reading file…";
}

public sealed record Opt<T>(string Label, T Value)
{
    public override string ToString() => Label;
}

public static class Options
{
    public static readonly Opt<string>[] Containers =
    {
        new("MP4 — video, plays everywhere", "mp4"),
        new("MKV — video, holds anything", "mkv"),
        new("MOV — video, Apple & editing", "mov"),
        new("WebM — video for websites", "webm"),
        new("MP3 — audio", "mp3"),
        new("M4A — audio (AAC)", "m4a"),
        new("WAV — audio, uncompressed", "wav"),
        new("FLAC — audio, lossless", "flac"),
        new("Opus — audio, very small", "opus"),
        new("GIF — animation", "gif"),
    };

    public static readonly Opt<VideoCodec>[] VideoCodecs =
    {
        new("H.264 — most compatible", VideoCodec.H264),
        new("H.265 / HEVC — half the size", VideoCodec.H265),
        new("AV1 — smallest, slower", VideoCodec.AV1),
        new("VP9 — for the web", VideoCodec.VP9),
        new("ProRes 422 — for editing", VideoCodec.ProRes),
        new("Copy — keep original, no re-encode", VideoCodec.Copy),
    };

    public static readonly Opt<int>[] Resolutions =
    {
        new("Same as original", 0),
        new("4K (2160p)", 2160),
        new("1440p", 1440),
        new("1080p Full HD", 1080),
        new("720p HD", 720),
        new("540p", 540),
        new("480p", 480),
        new("360p", 360),
        new("Custom size…", -1),
    };

    public static readonly Opt<double>[] FrameRates =
    {
        new("Same as original", 0),
        new("60 fps", 60), new("50 fps", 50), new("30 fps", 30), new("29.97 fps", 29.97),
        new("25 fps", 25), new("24 fps (film)", 24), new("23.976 fps", 23.976), new("15 fps", 15), new("10 fps", 10),
    };

    public static readonly Opt<QualityMode>[] QualityModes =
    {
        new("Quality slider", QualityMode.Quality),
        new("Target file size", QualityMode.TargetSize),
        new("Exact bitrate", QualityMode.Bitrate),
    };

    public static readonly string[] QualityLabels = { "Smallest file", "Small", "Balanced", "High", "Best quality" };

    public static readonly Opt<int>[] SpeedPresets =
    {
        new("Faster encoding", 0),
        new("Balanced", 1),
        new("Smaller file (slower)", 2),
    };

    public static readonly Opt<AudioCodec>[] AudioCodecs =
    {
        new("AAC — standard", AudioCodec.AAC),
        new("MP3", AudioCodec.MP3),
        new("Opus — efficient", AudioCodec.Opus),
        new("FLAC — lossless", AudioCodec.FLAC),
        new("WAV / PCM — uncompressed", AudioCodec.WAV),
        new("Copy — keep original", AudioCodec.Copy),
    };

    public static readonly Opt<int>[] AudioBitrates =
    {
        new("64 kbps", 64), new("96 kbps", 96), new("128 kbps", 128), new("160 kbps", 160),
        new("192 kbps", 192), new("256 kbps", 256), new("320 kbps", 320),
    };

    public static readonly Opt<int>[] Channels =
    {
        new("Same as original", 0), new("Stereo", 2), new("Mono", 1),
    };

    public static readonly Opt<int>[] Rotations =
    {
        new("No rotation", 0), new("90° clockwise", 90), new("90° counter-clockwise", 270), new("180° (upside down)", 180),
    };

    public static readonly Opt<string>[] CropAspects =
    {
        new("No crop", ""), new("16:9 widescreen", "16:9"), new("9:16 vertical (phones)", "9:16"),
        new("1:1 square", "1:1"), new("4:5 portrait (Instagram)", "4:5"), new("4:3 classic TV", "4:3"), new("21:9 cinema", "21:9"),
    };

    public static readonly Opt<double>[] Speeds =
    {
        new("0.25× (very slow motion)", 0.25), new("0.5× (slow motion)", 0.5), new("0.75×", 0.75), new("1× normal speed", 1.0),
        new("1.25×", 1.25), new("1.5×", 1.5), new("2× (double speed)", 2.0), new("3×", 3.0), new("4× (time-lapse)", 4.0),
    };

    public static readonly Opt<AutoOnOff>[] AutoOnOffs =
    {
        new("Automatic", AutoOnOff.Auto), new("Always", AutoOnOff.On), new("Never", AutoOnOff.Off),
    };

    public static readonly Opt<SubtitleMode>[] SubtitleModes =
    {
        new("No subtitles", SubtitleMode.None),
        new("Find automatically (same name as video)", SubtitleMode.AutoFind),
        new("Choose a subtitle file…", SubtitleMode.File),
    };

    public static readonly Opt<Corner>[] Corners =
    {
        new("Bottom right", Corner.BottomRight), new("Bottom left", Corner.BottomLeft),
        new("Top right", Corner.TopRight), new("Top left", Corner.TopLeft), new("Center", Corner.Center),
    };

    public static readonly Opt<IfExists>[] IfExistsOptions =
    {
        new("Keep both", IfExists.AddNumber),
        new("Replace it", IfExists.Overwrite),
        new("Skip the file", IfExists.Skip),
    };
}
