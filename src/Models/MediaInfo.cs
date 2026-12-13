using System.Globalization;

namespace FFmpegStudio.Models;

/// <summary>What ffprobe told us about a file. Width/Height are as displayed (rotation applied).</summary>
public sealed class MediaInfo
{
    public double Duration { get; init; }
    public long SizeBytes { get; init; }
    public long BitRate { get; init; }
    public string FormatName { get; init; } = "";

    public bool HasVideo { get; init; }
    public string VideoCodec { get; init; } = "";
    public int Width { get; init; }
    public int Height { get; init; }
    public double Fps { get; init; }
    public string PixelFormat { get; init; } = "";
    public bool IsInterlaced { get; init; }
    public bool IsHdr { get; init; }
    public int Rotation { get; init; }

    public bool HasAudio { get; init; }
    public string AudioCodec { get; init; } = "";
    public int AudioChannels { get; init; }
    public int SampleRate { get; init; }
    public int AudioStreamCount { get; init; }
    public int SubtitleStreamCount { get; init; }

    /// <summary>An image or one-frame video (cover art) is not treated as a video.</summary>
    public bool IsAudioOnly => HasAudio && !HasVideo;
    public bool IsVertical => Height > Width;

    public string ResolutionLabel
    {
        get
        {
            if (!HasVideo) return "";
            int s = Math.Min(Width, Height);
            return s switch
            {
                >= 2100 => "4K",
                >= 1400 => "1440p",
                >= 1000 => "1080p",
                >= 700 => "720p",
                >= 560 => "576p",
                >= 470 => "480p",
                _ => $"{s}p",
            };
        }
    }

    public string Summary
    {
        get
        {
            var parts = new List<string>();
            if (HasVideo)
            {
                parts.Add($"{Width}×{Height}");
                if (Fps > 0) parts.Add($"{Fps.ToString(Fps % 1 == 0 ? "0" : "0.##", CultureInfo.InvariantCulture)} fps");
                parts.Add(PrettyCodec(VideoCodec));
                if (IsHdr) parts.Add("HDR");
            }
            else if (HasAudio)
            {
                parts.Add(PrettyCodec(AudioCodec));
                if (SampleRate > 0) parts.Add($"{SampleRate / 1000.0:0.#} kHz");
                if (AudioChannels > 0) parts.Add(AudioChannels switch { 1 => "mono", 2 => "stereo", 6 => "5.1", 8 => "7.1", var c => $"{c} ch" });
            }
            if (Duration > 0) parts.Add(FormatDuration(Duration));
            if (SizeBytes > 0) parts.Add(FormatSize(SizeBytes));
            return string.Join(" · ", parts);
        }
    }

    public static string PrettyCodec(string c) => c switch
    {
        "h264" => "H.264",
        "hevc" => "H.265",
        "av1" => "AV1",
        "vp9" => "VP9",
        "vp8" => "VP8",
        "prores" => "ProRes",
        "mpeg4" => "MPEG-4",
        "mpeg2video" => "MPEG-2",
        "aac" => "AAC",
        "mp3" => "MP3",
        "opus" => "Opus",
        "flac" => "FLAC",
        "vorbis" => "Vorbis",
        "ac3" => "AC-3",
        "eac3" => "E-AC-3",
        var x when x.StartsWith("pcm_") => "PCM",
        var x => x.ToUpperInvariant(),
    };

    public static string FormatDuration(double seconds)
    {
        var t = TimeSpan.FromSeconds(seconds);
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }

    public static string FormatSize(double bytes) => bytes switch
    {
        < 1024 * 1024 => $"{bytes / 1024:0} KB",
        < 1024L * 1024 * 1024 => $"{bytes / (1024 * 1024):0.#} MB",
        _ => $"{bytes / (1024.0 * 1024 * 1024):0.##} GB",
    };
}
