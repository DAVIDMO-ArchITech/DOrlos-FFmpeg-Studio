namespace FFmpegStudio.Models;

/// <summary>A one-click starting point. Built-in presets only change format and quality, never your edits (trim, crop…).</summary>
public sealed class Preset
{
    public required string Name { get; init; }
    public required string Group { get; init; }
    public string Description { get; init; } = "";
    public string Glyph { get; init; } = "";
    public Action<ConvertSettings>? Apply { get; init; }
    /// <summary>For user presets: the full saved settings.</summary>
    public ConvertSettings? Saved { get; init; }
    public bool IsUserPreset => Saved != null;
    public string? FilePath { get; init; }

    public void ApplyTo(ConvertSettings s)
    {
        if (Saved != null)
        {
            var keepFolder = (s.SaveNextToOriginal, s.OutputFolder);
            s.CopyFrom(Saved);
            (s.SaveNextToOriginal, s.OutputFolder) = keepFolder;
            return;
        }
        // Reset the format/quality part, keep edits.
        s.Container = "mp4";
        s.VideoCodec = VideoCodec.H264;
        s.Resolution = 0;
        s.CustomWidth = 1280; s.CustomHeight = 0;
        s.NoUpscale = true;
        s.FrameRate = 0;
        s.QualityMode = QualityMode.Quality;
        s.QualityLevel = 2;
        s.SpeedPreset = 1;
        s.RemoveAudio = false;
        s.AudioCodec = AudioCodec.AAC;
        s.AudioBitrateKbps = 192;
        s.AudioChannels = 0;
        s.CropAspect = "";
        s.FastStart = true;
        Apply?.Invoke(s);
        s.RaiseDerived();
    }

    public override string ToString() => Name;
}

public static class Presets
{
    public const string Recommended = "Recommended";
    public const string Devices = "Devices & social media";
    public const string SizeLimits = "Fit a size limit";
    public const string Quality = "Quality & editing";
    public const string AudioOnly = "Audio only";
    public const string Fun = "Fun";
    public const string Mine = "My presets";

    public static readonly Preset Default = new()
    {
        Name = "MP4 · H.264 · 1080p — plays everywhere",
        Group = Recommended,
        Glyph = "",
        Description = "The safe choice. Plays on every phone, TV, browser and editor. Larger videos are shrunk to 1080p; smaller ones keep their size.",
        Apply = s => { s.Resolution = 1080; s.FileSuffix = "_1080p"; },
    };

    public static IReadOnlyList<Preset> BuiltIn { get; } = new List<Preset>
    {
        Default,
        new() { Name = "Same quality, smaller file (H.265)", Group = Recommended, Glyph = "",
            Description = "Keeps the resolution and roughly halves the file size. Plays on phones and TVs from about 2016 onwards.",
            Apply = s => { s.VideoCodec = VideoCodec.H265; s.FileSuffix = "_small"; } },
        new() { Name = "Change format only — instant, no quality loss", Group = Recommended, Glyph = "",
            Description = "Copies the video and audio into a new container without re-encoding. Takes seconds. Pick the format below (e.g. MKV → MP4).",
            Apply = s => { s.VideoCodec = VideoCodec.Copy; s.AudioCodec = AudioCodec.Copy; s.FileSuffix = "_remux"; } },

        new() { Name = "Phone & tablet (iPhone, Android)", Group = Devices, Glyph = "",
            Description = "H.264 1080p with AAC audio. Plays in every phone's photo or gallery app.",
            Apply = s => { s.Resolution = 1080; s.FileSuffix = "_phone"; } },
        new() { Name = "Smart TV & USB stick", Group = Devices, Glyph = "",
            Description = "H.264 1080p, stereo AAC. The format TVs and media players read from a USB stick most reliably.",
            Apply = s => { s.Resolution = 1080; s.AudioChannels = 2; s.FileSuffix = "_tv"; } },
        new() { Name = "YouTube upload (high quality)", Group = Devices, Glyph = "",
            Description = "High-quality H.264 at the source resolution. Gives YouTube a clean master to work from.",
            Apply = s => { s.QualityLevel = 4; s.AudioBitrateKbps = 320; s.FileSuffix = "_youtube"; } },
        new() { Name = "Vertical 9:16 — TikTok, Reels, Shorts", Group = Devices, Glyph = "",
            Description = "Crops the middle of the frame to vertical 9:16 and sizes it to 1080×1920.",
            Apply = s => { s.CropAspect = "9:16"; s.Resolution = 1080; s.FrameRate = 30; s.FileSuffix = "_vertical"; } },
        new() { Name = "Square 1:1 — Instagram feed", Group = Devices, Glyph = "",
            Description = "Crops the middle of the frame to a 1080×1080 square.",
            Apply = s => { s.CropAspect = "1:1"; s.Resolution = 1080; s.FrameRate = 30; s.FileSuffix = "_square"; } },
        new() { Name = "Web page (WebM · VP9)", Group = Devices, Glyph = "",
            Description = "Small, high-quality video for websites, playable in every modern browser.",
            Apply = s => { s.Container = "webm"; s.VideoCodec = VideoCodec.VP9; s.AudioCodec = AudioCodec.Opus; s.AudioBitrateKbps = 128; s.Resolution = 1080; s.FileSuffix = "_web"; } },

        new() { Name = "Under 10 MB — Discord", Group = SizeLimits, Glyph = "",
            Description = "Picks the bitrate for you so the file lands just under 10 MB. Long videos get smaller dimensions automatically.",
            Apply = s => { s.QualityMode = QualityMode.TargetSize; s.TargetSizeMb = 9.5; s.Resolution = 720; s.AudioBitrateKbps = 96; s.FileSuffix = "_10MB"; } },
        new() { Name = "Under 25 MB — email attachment", Group = SizeLimits, Glyph = "",
            Description = "Fits Gmail and Outlook's 25 MB attachment limit.",
            Apply = s => { s.QualityMode = QualityMode.TargetSize; s.TargetSizeMb = 24; s.Resolution = 1080; s.AudioBitrateKbps = 128; s.FileSuffix = "_25MB"; } },
        new() { Name = "Under 100 MB", Group = SizeLimits, Glyph = "",
            Description = "Good for messaging apps and file-sharing limits.",
            Apply = s => { s.QualityMode = QualityMode.TargetSize; s.TargetSizeMb = 98; s.Resolution = 1080; s.FileSuffix = "_100MB"; } },
        new() { Name = "Custom file size…", Group = SizeLimits, Glyph = "",
            Description = "Type the size you need under Video → Quality → Target file size.",
            Apply = s => { s.QualityMode = QualityMode.TargetSize; s.TargetSizeMb = 50; s.FileSuffix = "_resized"; } },

        new() { Name = "4K · H.265 · high quality", Group = Quality, Glyph = "",
            Description = "Keeps up to 2160p with H.265. Great for 4K TVs and archives.",
            Apply = s => { s.VideoCodec = VideoCodec.H265; s.Resolution = 2160; s.QualityLevel = 3; s.FileSuffix = "_4k"; } },
        new() { Name = "720p — smaller file", Group = Quality, Glyph = "",
            Description = "Shrinks to 720p for quick sharing and older devices.",
            Apply = s => { s.Resolution = 720; s.AudioBitrateKbps = 128; s.FileSuffix = "_720p"; } },
        new() { Name = "AV1 — smallest file", Group = Quality, Glyph = "",
            Description = "The most efficient modern codec. Very small files, but slower to encode and needs a newer device to play.",
            Apply = s => { s.VideoCodec = VideoCodec.AV1; s.Container = "mp4"; s.AudioCodec = AudioCodec.Opus; s.AudioBitrateKbps = 128; s.FileSuffix = "_av1"; } },
        new() { Name = "Archive — best quality", Group = Quality, Glyph = "",
            Description = "Near-lossless H.265 at the original resolution and frame rate, using a slow encoder setting. For keeping masters.",
            Apply = s => { s.VideoCodec = VideoCodec.H265; s.QualityLevel = 4; s.SpeedPreset = 2; s.Container = "mkv"; s.AudioCodec = AudioCodec.FLAC; s.FileSuffix = "_archive"; } },
        new() { Name = "Editing — ProRes 422 (MOV)", Group = Quality, Glyph = "",
            Description = "Huge files, but smooth to scrub in Premiere, DaVinci Resolve and Final Cut.",
            Apply = s => { s.Container = "mov"; s.VideoCodec = VideoCodec.ProRes; s.AudioCodec = AudioCodec.WAV; s.FileSuffix = "_prores"; } },

        new() { Name = "MP3 · 320 kbps (best)", Group = AudioOnly, Glyph = "",
            Description = "Takes the soundtrack out of a video, or converts audio. Plays everywhere.",
            Apply = s => { s.Container = "mp3"; s.AudioBitrateKbps = 320; s.FileSuffix = ""; } },
        new() { Name = "MP3 · 192 kbps", Group = AudioOnly, Glyph = "",
            Description = "Smaller MP3, still good quality for music and podcasts.",
            Apply = s => { s.Container = "mp3"; s.AudioBitrateKbps = 192; s.FileSuffix = ""; } },
        new() { Name = "M4A · AAC 256 kbps (Apple)", Group = AudioOnly, Glyph = "",
            Description = "The iTunes / Apple Music format. Better than MP3 at the same size.",
            Apply = s => { s.Container = "m4a"; s.AudioBitrateKbps = 256; s.FileSuffix = ""; } },
        new() { Name = "WAV — uncompressed", Group = AudioOnly, Glyph = "",
            Description = "Lossless and universal. For audio editors and CDs. Large files.",
            Apply = s => { s.Container = "wav"; s.FileSuffix = ""; } },
        new() { Name = "FLAC — lossless, compressed", Group = AudioOnly, Glyph = "",
            Description = "Perfect quality at about half the size of WAV.",
            Apply = s => { s.Container = "flac"; s.FileSuffix = ""; } },
        new() { Name = "Opus · 96 kbps (voice & podcasts)", Group = AudioOnly, Glyph = "",
            Description = "Very small files that still sound clear. Ideal for voice notes and spoken word.",
            Apply = s => { s.Container = "opus"; s.AudioBitrateKbps = 96; s.FileSuffix = ""; } },

        new() { Name = "Animated GIF", Group = Fun, Glyph = "",
            Description = "480 pixels wide at 15 fps, with an optimized color palette. Tip: use Trim to keep it short.",
            Apply = s => { s.Container = "gif"; s.Resolution = -1; s.CustomWidth = 480; s.CustomHeight = 0; s.FrameRate = 15; s.FileSuffix = ""; } },
    };
}
