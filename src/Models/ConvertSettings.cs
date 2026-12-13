namespace FFmpegStudio.Models;

public enum VideoCodec { H264, H265, AV1, VP9, ProRes, Copy }
public enum AudioCodec { AAC, MP3, Opus, FLAC, WAV, Copy }
public enum QualityMode { Quality, TargetSize, Bitrate }
public enum AutoOnOff { Auto, On, Off }
public enum SubtitleMode { None, AutoFind, File }
public enum Corner { BottomRight, BottomLeft, TopRight, TopLeft, Center }
public enum IfExists { AddNumber, Overwrite, Skip }

/// <summary>Every option on the Convert page. Saved as JSON for "remember last settings" and user presets.</summary>
public sealed partial class ConvertSettings : ObservableObject
{
    // ── Output ──
    [ObservableProperty] private string _container = "mp4";
    [ObservableProperty] private bool _saveNextToOriginal = true;
    [ObservableProperty] private string _outputFolder = "";
    [ObservableProperty] private string _fileSuffix = "_converted";
    [ObservableProperty] private IfExists _ifExists = IfExists.AddNumber;

    // ── Video ──
    [ObservableProperty] private VideoCodec _videoCodec = VideoCodec.H264;
    [ObservableProperty] private bool _useGpu;
    /// <summary>0 = same as source, otherwise the short side in pixels (1080 = 1080p). -1 = custom.</summary>
    [ObservableProperty] private int _resolution = 1080;
    [ObservableProperty] private int _customWidth = 1280;
    [ObservableProperty] private int _customHeight;
    [ObservableProperty] private bool _noUpscale = true;
    /// <summary>0 = same as source.</summary>
    [ObservableProperty] private double _frameRate;
    [ObservableProperty] private QualityMode _qualityMode = QualityMode.Quality;
    /// <summary>0 smallest … 4 best.</summary>
    [ObservableProperty] private int _qualityLevel = 2;
    [ObservableProperty] private double _targetSizeMb = 25;
    [ObservableProperty] private int _videoBitrateKbps = 5000;
    /// <summary>0 faster, 1 balanced, 2 smaller file.</summary>
    [ObservableProperty] private int _speedPreset = 1;

    // ── Audio ──
    [ObservableProperty] private bool _removeAudio;
    [ObservableProperty] private AudioCodec _audioCodec = AudioCodec.AAC;
    [ObservableProperty] private int _audioBitrateKbps = 192;
    /// <summary>0 = same as source, 1 = mono, 2 = stereo.</summary>
    [ObservableProperty] private int _audioChannels;
    [ObservableProperty] private double _volumeDb;
    [ObservableProperty] private bool _normalizeLoudness;

    // ── Trim ──
    [ObservableProperty] private bool _trimEnabled;
    [ObservableProperty] private string _trimStart = "00:00:00";
    [ObservableProperty] private string _trimEnd = "";

    // ── Rotate, flip, crop ──
    /// <summary>0, 90 (clockwise), 180, 270 (= 90 counter-clockwise).</summary>
    [ObservableProperty] private int _rotate;
    [ObservableProperty] private bool _flipHorizontal;
    [ObservableProperty] private bool _flipVertical;
    /// <summary>"" = no crop, otherwise "16:9", "9:16", "1:1", "4:5", "4:3".</summary>
    [ObservableProperty] private string _cropAspect = "";
    [ObservableProperty] private bool _removeBlackBars;

    // ── Speed & effects ──
    [ObservableProperty] private double _speed = 1.0;
    [ObservableProperty] private bool _reverse;
    [ObservableProperty] private bool _fadeIn;
    [ObservableProperty] private bool _fadeOut;
    [ObservableProperty] private AutoOnOff _deinterlace = AutoOnOff.Auto;
    [ObservableProperty] private AutoOnOff _hdrToSdr = AutoOnOff.Auto;

    // ── Subtitles & watermark ──
    [ObservableProperty] private SubtitleMode _subtitleMode = SubtitleMode.None;
    [ObservableProperty] private string _subtitlePath = "";
    [ObservableProperty] private bool _burnSubtitles;
    [ObservableProperty] private bool _watermarkEnabled;
    [ObservableProperty] private string _watermarkPath = "";
    [ObservableProperty] private Corner _watermarkPosition = Corner.BottomRight;
    [ObservableProperty] private int _watermarkSizePercent = 15;
    [ObservableProperty] private double _watermarkOpacity = 0.85;

    // ── Advanced ──
    [ObservableProperty] private bool _fastStart = true;
    [ObservableProperty] private bool _keepMetadata = true;
    [ObservableProperty] private string _extraArgs = "";

    // ── Derived (not saved) ──
    public static readonly string[] AudioContainers = { "mp3", "m4a", "wav", "flac", "opus" };
    [System.Text.Json.Serialization.JsonIgnore] public bool IsAudioOnly => AudioContainers.Contains(Container);
    [System.Text.Json.Serialization.JsonIgnore] public bool IsGif => Container == "gif";
    [System.Text.Json.Serialization.JsonIgnore] public bool HasVideoOutput => !IsAudioOnly;
    [System.Text.Json.Serialization.JsonIgnore] public bool HasAudioOutput => !IsGif && !RemoveAudio;
    [System.Text.Json.Serialization.JsonIgnore] public bool IsVideoCopy => VideoCodec == VideoCodec.Copy && !IsGif && !IsAudioOnly;
    /// <summary>Filters (crop, resize…) need re-encoding; they are disabled when copying.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool CanFilterVideo => HasVideoOutput && !IsVideoCopy;
    [System.Text.Json.Serialization.JsonIgnore] public bool ShowVideoQuality => HasVideoOutput && !IsVideoCopy && !IsGif;
    [System.Text.Json.Serialization.JsonIgnore] public bool CanChooseAudioCodec => !IsGif && !RemoveAudio;

    partial void OnContainerChanged(string value)
    {
        FixCodecsForContainer();
        RaiseDerived();
    }

    partial void OnVideoCodecChanged(VideoCodec value)
    {
        // Pick a container that can hold the chosen codec.
        if (value == VideoCodec.ProRes && Container != "mov" && Container != "mkv") Container = "mov";
        if (value == VideoCodec.VP9 && Container is "mp4" or "mov") Container = "webm";
        RaiseDerived();
    }

    partial void OnRemoveAudioChanged(bool value) => RaiseDerived();

    /// <summary>Auto-selects codecs that the chosen container supports, so the user can't build a broken file.</summary>
    public void FixCodecsForContainer()
    {
        switch (Container)
        {
            case "webm":
                if (VideoCodec is not (VideoCodec.VP9 or VideoCodec.AV1 or VideoCodec.Copy)) VideoCodec = VideoCodec.VP9;
                if (AudioCodec is not (AudioCodec.Opus or AudioCodec.Copy)) AudioCodec = AudioCodec.Opus;
                break;
            case "mp4":
                if (VideoCodec is VideoCodec.ProRes or VideoCodec.VP9) VideoCodec = VideoCodec.H264;
                if (AudioCodec is AudioCodec.WAV) AudioCodec = AudioCodec.AAC;
                break;
            case "mov":
                if (VideoCodec is VideoCodec.VP9 or VideoCodec.AV1) VideoCodec = VideoCodec.H264;
                if (AudioCodec is AudioCodec.Opus) AudioCodec = AudioCodec.AAC;
                break;
            case "mp3": AudioCodec = AudioCodec.MP3; break;
            case "m4a": AudioCodec = AudioCodec.AAC; break;
            case "wav": AudioCodec = AudioCodec.WAV; break;
            case "flac": AudioCodec = AudioCodec.FLAC; break;
            case "opus": AudioCodec = AudioCodec.Opus; break;
        }
    }

    public void RaiseDerived()
    {
        foreach (var n in new[] { nameof(IsAudioOnly), nameof(IsGif), nameof(HasVideoOutput), nameof(HasAudioOutput),
                                  nameof(IsVideoCopy), nameof(CanFilterVideo), nameof(ShowVideoQuality), nameof(CanChooseAudioCodec) })
            OnPropertyChanged(n);
    }

    public ConvertSettings Clone()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(this);
        return System.Text.Json.JsonSerializer.Deserialize<ConvertSettings>(json)!;
    }

    /// <summary>Copies every saved value from another settings object (used when applying presets).</summary>
    public void CopyFrom(ConvertSettings other)
    {
        foreach (var p in typeof(ConvertSettings).GetProperties())
        {
            if (!p.CanWrite || !p.CanRead || p.GetCustomAttributes(typeof(System.Text.Json.Serialization.JsonIgnoreAttribute), false).Length > 0)
                continue;
            p.SetValue(this, p.GetValue(other));
        }
        RaiseDerived();
    }
}
