using System.Globalization;
using System.Text;
using FFmpegStudio.Models;

namespace FFmpegStudio.Services;

public sealed record JobStep(List<string> Args, double Weight, string Label);

public sealed class BuildResult
{
    public List<JobStep> Steps { get; } = new();
    public double OutputDuration { get; set; }
    public List<string> Notes { get; } = new();
    /// <summary>Files copied into the job's work folder before running (source, simple name).</summary>
    public List<(string Source, string Name)> FilesToCopy { get; } = new();
    public long EstimatedBytes { get; set; }
}

/// <summary>Turns ConvertSettings + one input file into ffmpeg arguments.</summary>
public static class CommandBuilder
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static string F(double v) => v.ToString("0.###", Inv);

    public static readonly string[] SubtitleExtensions = { ".srt", ".ass", ".ssa", ".vtt" };

    public sealed record Request(
        ConvertSettings S,
        string Input,
        MediaInfo Info,
        string Output,
        FFmpegEnvironment Env,
        (int W, int H, int X, int Y)? DetectedCrop = null);

    public static BuildResult Build(Request r)
    {
        var s = r.S;
        var info = r.Info;
        var env = r.Env;
        var result = new BuildResult();

        if (!s.IsAudioOnly && !info.HasVideo)
            throw new InvalidOperationException("This file has no video picture. Choose an audio format (e.g. MP3) for it.");
        if (s.IsAudioOnly && !info.HasAudio)
            throw new InvalidOperationException("This file has no sound to save as audio.");

        // ── Timing ──
        double start = 0, end = info.Duration;
        if (s.TrimEnabled)
        {
            start = Math.Max(0, ParseTime(s.TrimStart));
            var e = ParseTime(s.TrimEnd);
            if (e > 0) end = info.Duration > 0 ? Math.Min(e, info.Duration) : e;
            if (end <= start) throw new InvalidOperationException("The trim end time must be after the start time.");
        }
        double segment = Math.Max(0.05, end - start);
        bool trimmed = s.TrimEnabled && (start > 0 || end < info.Duration - 0.05);
        double speed = s.CanFilterVideo || s.IsAudioOnly ? Math.Clamp(s.Speed, 0.25, 4) : 1;
        if (s.IsVideoCopy) speed = 1;
        double outDur = segment / speed;
        result.OutputDuration = outDur;

        // ── Subtitles ──
        string? subFile = null;
        if (s.HasVideoOutput && !s.IsGif)
        {
            if (s.SubtitleMode == SubtitleMode.File && File.Exists(s.SubtitlePath)) subFile = s.SubtitlePath;
            else if (s.SubtitleMode == SubtitleMode.AutoFind) subFile = FindMatchingSubtitle(r.Input);
        }
        bool burnSubs = subFile != null && s.BurnSubtitles && s.CanFilterVideo;
        bool softSubs = subFile != null && !burnSubs;
        if (subFile != null)
            result.FilesToCopy.Add((subFile, "subs" + Path.GetExtension(subFile).ToLowerInvariant()));
        string subName = subFile != null ? "subs" + Path.GetExtension(subFile).ToLowerInvariant() : "";

        bool copyTs = burnSubs && start > 0;
        bool watermark = s.WatermarkEnabled && s.CanFilterVideo && File.Exists(s.WatermarkPath);

        // ── Inputs ──
        var input = new List<string>();
        void AddSeek()
        {
            if (start > 0) input.AddRange(new[] { "-ss", F(start) });
            if (trimmed) input.AddRange(new[] { "-t", F(segment) });
        }
        if (copyTs) input.Add("-copyts");
        AddSeek();
        input.AddRange(new[] { "-i", r.Input });
        int nextInput = 1;
        int wmIndex = -1, subIndex = -1;
        if (watermark) { input.AddRange(new[] { "-i", s.WatermarkPath }); wmIndex = nextInput++; }
        if (softSubs)
        {
            if (start > 0) input.AddRange(new[] { "-ss", F(start) });
            input.AddRange(new[] { "-i", subName });
            subIndex = nextInput++;
        }

        // ── Video ──
        var video = new List<string>();
        string? videoMap = null;
        var filterComplex = new List<string>();
        string encoder = "";
        bool twoPass = false;
        int finalW = info.Width, finalH = info.Height;

        if (s.HasVideoOutput)
        {
            var vc = s.VideoCodec;
            if (vc == VideoCodec.Copy && !s.IsGif && !CanCopyVideo(info.VideoCodec, s.Container))
            {
                result.Notes.Add($"{MediaInfo.PrettyCodec(info.VideoCodec)} video can't be copied into .{s.Container}, so it will be converted to H.264.");
                vc = VideoCodec.H264;
            }
            bool filtering = s.IsGif || vc != VideoCodec.Copy;

            if (!filtering)
            {
                video.AddRange(new[] { "-c:v", "copy" });
                videoMap = "0:v:0";
            }
            else
            {
                // Choose encoder (GPU when available and asked for, except for exact target sizes).
                string? hw = null;
                bool targetMode = s.QualityMode == QualityMode.TargetSize;
                if (s.UseGpu && !s.IsGif && vc is VideoCodec.H264 or VideoCodec.H265 or VideoCodec.AV1)
                {
                    hw = env.HardwareEncoderFor(vc switch { VideoCodec.H264 => "h264", VideoCodec.H265 => "hevc", _ => "av1" });
                    if (hw != null && targetMode)
                    {
                        result.Notes.Add("Exact file sizes use the CPU's 2-pass mode for accuracy, so the GPU is not used for this file.");
                        hw = null;
                    }
                }
                encoder = s.IsGif ? "gif" : hw ?? vc switch
                {
                    VideoCodec.H264 => "libx264",
                    VideoCodec.H265 => "libx265",
                    VideoCodec.AV1 => env.HasEncoder("libsvtav1") ? "libsvtav1" : "libaom-av1",
                    VideoCodec.VP9 => "libvpx-vp9",
                    VideoCodec.ProRes => "prores_ks",
                    _ => "libx264",
                };
                if (!s.IsGif && !env.HasEncoder(encoder))
                    throw new InvalidOperationException($"Your FFmpeg build has no {encoder} encoder. Pick another video codec, or use Help → Download FFmpeg.");

                // HDR handling
                bool tonemap = info.IsHdr && (s.HdrToSdr == AutoOnOff.On ||
                               (s.HdrToSdr == AutoOnOff.Auto && (vc is VideoCodec.H264 or VideoCodec.ProRes || s.IsGif)));
                if (tonemap && !env.HasFilter("zscale"))
                {
                    result.Notes.Add("This FFmpeg build can't convert HDR to SDR (no zscale filter); colors may look washed out.");
                    tonemap = false;
                }
                bool keepHdr = info.IsHdr && !tonemap && vc is VideoCodec.H265 or VideoCodec.AV1 or VideoCodec.VP9;

                // ── Filter chain ──
                var vf = new List<string>();
                int w = info.Width, h = info.Height;

                if (s.Deinterlace == AutoOnOff.On || (s.Deinterlace == AutoOnOff.Auto && info.IsInterlaced))
                    vf.Add("bwdif=mode=send_frame");
                if (tonemap)
                    vf.Add("zscale=t=linear:npl=100,format=gbrpf32le,zscale=p=bt709,tonemap=tonemap=hable:desat=0,zscale=t=bt709:m=bt709:r=tv,format=yuv420p");

                if (s.RemoveBlackBars && r.DetectedCrop is { } dc && (dc.W < w || dc.H < h))
                {
                    vf.Add($"crop={dc.W}:{dc.H}:{dc.X}:{dc.Y}");
                    (w, h) = (dc.W, dc.H);
                }
                if (TryParseAspect(s.CropAspect, out var ar) && w > 0 && h > 0)
                {
                    double cur = (double)w / h;
                    int cw = w, ch = h;
                    if (cur > ar) cw = Even(h * ar); else ch = Even(w / ar);
                    if (cw != w || ch != h) { vf.Add($"crop={cw}:{ch}"); (w, h) = (cw, ch); }
                }

                switch (s.Rotate)
                {
                    case 90: vf.Add("transpose=1"); (w, h) = (h, w); break;
                    case 270: vf.Add("transpose=2"); (w, h) = (h, w); break;
                    case 180: vf.Add("transpose=2,transpose=2"); break;
                }
                if (s.FlipHorizontal) vf.Add("hflip");
                if (s.FlipVertical) vf.Add("vflip");

                double fps = s.FrameRate > 0 ? s.FrameRate : (info.Fps > 0 ? info.Fps : 30);
                double audioKbps = s.HasAudioOutput && info.HasAudio ? AudioKbpsEstimate(s) : 0;
                double videoKbps = 0;
                if (s.QualityMode == QualityMode.TargetSize && !s.IsGif)
                {
                    double totalKbits = s.TargetSizeMb * 8 * 1024 * 0.96;   // leave room for the container
                    videoKbps = Math.Max(60, totalKbits / Math.Max(outDur, 0.5) - audioKbps);
                    result.EstimatedBytes = (long)(s.TargetSizeMb * 1024 * 1024 * 0.97);
                }
                else if (s.QualityMode == QualityMode.Bitrate && !s.IsGif)
                {
                    videoKbps = s.VideoBitrateKbps;
                    result.EstimatedBytes = (long)((videoKbps + audioKbps) * 1000 / 8 * outDur);
                }

                // Resize
                var (tw, th) = TargetSize(s, w, h);
                // For tight size limits, step the resolution down until the picture has enough bits.
                if (videoKbps > 0 && s.QualityMode == QualityMode.TargetSize)
                {
                    bool reduced = false;
                    foreach (var shortSide in new[] { 1080, 720, 540, 480, 360 })
                    {
                        double bpp = videoKbps * 1000 / (tw * (double)th * fps);
                        if (bpp >= 0.045 || Math.Min(tw, th) <= 360) break;
                        if (shortSide >= Math.Min(tw, th)) continue;
                        (tw, th) = ScaleShortSide(w, h, shortSide);
                        reduced = true;
                    }
                    if (reduced) result.Notes.Add($"To fit {F(s.TargetSizeMb)} MB the picture is reduced to {tw}×{th}.");
                }
                if (tw != w || th != h)
                {
                    vf.Add($"scale={tw}:{th}:flags=lanczos,setsar=1");
                    (w, h) = (tw, th);
                }
                // AMD's AV1 encoder pads heights that aren't a multiple of 16 (1080 → 1082), leaving a thin line.
                if (encoder == "av1_amf" && h % 16 != 0)
                {
                    encoder = env.HasEncoder("libsvtav1") ? "libsvtav1" : "libaom-av1";
                    result.Notes.Add($"AMD's AV1 GPU encoder can't do exactly {h} lines, so the CPU is used for this file.");
                }

                if (burnSubs)
                {
                    vf.Add($"subtitles={subName}");
                    if (copyTs) vf.Add("setpts=PTS-STARTPTS");
                }
                if (Math.Abs(speed - 1) > 0.001) vf.Add($"setpts=PTS/{F(speed)}");
                if (s.Reverse) vf.Add("reverse");
                // Keep a steady frame rate: the chosen one, or the original's when speed/subtitle timing changed it.
                if (s.FrameRate > 0) vf.Add($"fps={F(s.FrameRate)}");
                else if ((Math.Abs(speed - 1) > 0.001 || copyTs) && info.Fps > 0) vf.Add($"fps={F(info.Fps)}");
                if (s.FadeIn) vf.Add($"fade=t=in:st=0:d={F(Math.Min(1, outDur / 3))}");
                if (s.FadeOut && outDur > 1.5) vf.Add($"fade=t=out:st={F(outDur - 1)}:d=1");
                finalW = w; finalH = h;

                string pixFmt = encoder switch
                {
                    "prores_ks" => "yuv422p10le",
                    "gif" => "",
                    var e when e.EndsWith("_qsv") || e.EndsWith("_amf") => keepHdr ? "p010le" : "nv12",
                    _ => keepHdr ? "yuv420p10le" : "yuv420p",
                };

                string chain = string.Join(",", vf);
                if (s.IsGif)
                {
                    var pre = chain.Length > 0 ? chain + "," : "";
                    filterComplex.Add($"[0:v:0]{pre}split[g1][g2];[g1]palettegen=stats_mode=diff[pal];[g2][pal]paletteuse=dither=bayer:bayer_scale=5:diff_mode=rectangle[v]");
                }
                else if (watermark)
                {
                    int wmW = Even(Math.Max(16, w * s.WatermarkSizePercent / 100.0));
                    int m = Math.Max(10, (int)(w * 0.025));
                    var pos = s.WatermarkPosition switch
                    {
                        Corner.TopLeft => $"{m}:{m}",
                        Corner.TopRight => $"main_w-overlay_w-{m}:{m}",
                        Corner.BottomLeft => $"{m}:main_h-overlay_h-{m}",
                        Corner.Center => "(main_w-overlay_w)/2:(main_h-overlay_h)/2",
                        _ => $"main_w-overlay_w-{m}:main_h-overlay_h-{m}",
                    };
                    var basePart = chain.Length > 0 ? $"[0:v:0]{chain}[base]" : "[0:v:0]null[base]";
                    filterComplex.Add($"{basePart};[{wmIndex}:v]scale={wmW}:-1,format=rgba,colorchannelmixer=aa={F(s.WatermarkOpacity)}[wm];[base][wm]overlay={pos}:format=auto,format={(pixFmt.Length > 0 ? pixFmt : "yuv420p")}[v]");
                    pixFmt = "";
                }
                else
                {
                    if (pixFmt.Length > 0) { chain = chain.Length > 0 ? $"{chain},format={pixFmt}" : $"format={pixFmt}"; pixFmt = ""; }
                    filterComplex.Add($"[0:v:0]{chain}[v]");
                }
                videoMap = "[v]";

                // ── Encoder options ──
                if (s.IsGif)
                {
                    video.AddRange(new[] { "-loop", "0" });
                }
                else
                {
                    video.AddRange(new[] { "-c:v", encoder });
                    int q = Math.Clamp(s.QualityLevel, 0, 4);
                    int sp = Math.Clamp(s.SpeedPreset, 0, 2);
                    bool rateMode = videoKbps > 0;
                    string kb(double k) => $"{Math.Round(k)}k";

                    switch (encoder)
                    {
                        case "libx264":
                            video.AddRange(new[] { "-preset", new[] { "veryfast", "medium", "slow" }[sp] });
                            if (rateMode) { video.AddRange(new[] { "-b:v", kb(videoKbps) }); twoPass = s.QualityMode == QualityMode.TargetSize; }
                            else video.AddRange(new[] { "-crf", new[] { "30", "26", "23", "20", "17" }[q] });
                            break;
                        case "libx265":
                            video.AddRange(new[] { "-preset", new[] { "fast", "medium", "slow" }[sp] });
                            if (rateMode) { video.AddRange(new[] { "-b:v", kb(videoKbps) }); twoPass = s.QualityMode == QualityMode.TargetSize; }
                            else video.AddRange(new[] { "-crf", new[] { "32", "29", "26", "23", "20" }[q] });
                            if (s.Container is "mp4" or "mov") video.AddRange(new[] { "-tag:v", "hvc1" });
                            break;
                        case "libsvtav1":
                            video.AddRange(new[] { "-preset", new[] { "10", "8", "6" }[sp] });
                            if (rateMode) video.AddRange(new[] { "-b:v", kb(videoKbps) });
                            else video.AddRange(new[] { "-crf", new[] { "42", "37", "32", "27", "22" }[q] });
                            break;
                        case "libaom-av1":
                            video.AddRange(new[] { "-cpu-used", new[] { "8", "6", "4" }[sp], "-row-mt", "1" });
                            if (rateMode) video.AddRange(new[] { "-b:v", kb(videoKbps) });
                            else video.AddRange(new[] { "-crf", new[] { "42", "37", "32", "27", "22" }[q], "-b:v", "0" });
                            break;
                        case "libvpx-vp9":
                            video.AddRange(new[] { "-deadline", "good", "-cpu-used", new[] { "4", "2", "1" }[sp], "-row-mt", "1" });
                            if (rateMode) { video.AddRange(new[] { "-b:v", kb(videoKbps) }); twoPass = s.QualityMode == QualityMode.TargetSize; }
                            else video.AddRange(new[] { "-crf", new[] { "41", "37", "33", "29", "24" }[q], "-b:v", "0" });
                            break;
                        case "prores_ks":
                            video.AddRange(new[] { "-profile:v", "2", "-vendor", "apl0" });
                            break;
                        default: // GPU encoders
                            if (encoder.EndsWith("_nvenc"))
                            {
                                video.AddRange(new[] { "-preset", new[] { "p3", "p5", "p7" }[sp] });
                                video.AddRange(rateMode
                                    ? new[] { "-rc", "vbr", "-b:v", kb(videoKbps), "-maxrate", kb(videoKbps * 1.5), "-bufsize", kb(videoKbps * 2) }
                                    : new[] { "-rc", "vbr", "-cq", new[] { "33", "29", "26", "23", "20" }[q], "-b:v", "0" });
                            }
                            else if (encoder.EndsWith("_qsv"))
                            {
                                video.AddRange(new[] { "-preset", new[] { "veryfast", "medium", "slow" }[sp] });
                                video.AddRange(rateMode
                                    ? new[] { "-b:v", kb(videoKbps), "-maxrate", kb(videoKbps * 1.5) }
                                    : new[] { "-global_quality", new[] { "32", "28", "25", "22", "19" }[q] });
                            }
                            else if (encoder.EndsWith("_amf"))
                            {
                                video.AddRange(new[] { "-quality", new[] { "speed", "balanced", "quality" }[sp] });
                                if (rateMode)
                                    video.AddRange(new[] { "-rc", "vbr_peak", "-b:v", kb(videoKbps), "-maxrate", kb(videoKbps * 1.5) });
                                else
                                {
                                    var qp = new[] { 32, 28, 25, 22, 19 }[q];
                                    video.AddRange(new[] { "-rc", "cqp", "-qp_i", $"{qp}", "-qp_p", $"{qp + 2}" });
                                    if (!encoder.StartsWith("h264")) video.AddRange(new[] { "-qp_b", $"{qp + 4}" });
                                }
                            }
                            if (encoder.StartsWith("hevc") && s.Container is "mp4" or "mov") video.AddRange(new[] { "-tag:v", "hvc1" });
                            break;
                    }
                    if (keepHdr)
                        video.AddRange(new[] { "-color_primaries", "bt2020", "-color_trc", "smpte2084", "-colorspace", "bt2020nc" });
                }
            }
        }

        // ── Audio ──
        var audio = new List<string>();
        string? audioMap = null;
        if (s.HasAudioOutput && info.HasAudio)
        {
            var af = new List<string>();
            if (copyTs) af.Add("asetpts=PTS-STARTPTS");
            if (Math.Abs(speed - 1) > 0.001) af.Add(AtempoChain(speed));
            if (s.Reverse && (s.CanFilterVideo || s.IsAudioOnly)) af.Add("areverse");
            if (s.FadeIn) af.Add($"afade=t=in:st=0:d={F(Math.Min(1, outDur / 3))}");
            if (s.FadeOut && outDur > 1.5) af.Add($"afade=t=out:st={F(outDur - 1)}:d=1");
            if (Math.Abs(s.VolumeDb) > 0.05) af.Add($"volume={F(s.VolumeDb)}dB");
            if (s.NormalizeLoudness) af.Add("loudnorm=I=-16:TP=-1.5:LRA=11");

            var ac = s.AudioCodec;
            if (ac == AudioCodec.Copy && (af.Count > 0 || !CanCopyAudio(info.AudioCodec, s.Container)))
            {
                ac = DefaultAudioFor(s.Container);
                if (af.Count == 0)
                    result.Notes.Add($"{MediaInfo.PrettyCodec(info.AudioCodec)} audio can't be copied into .{s.Container}, so it will be converted.");
            }

            if (af.Count > 0)
            {
                filterComplex.Add($"[0:a:0]{string.Join(",", af)}[a]");
                audioMap = "[a]";
            }
            else audioMap = ac == AudioCodec.Copy && s.IsVideoCopy ? "0:a?" : "0:a:0";

            switch (ac)
            {
                case AudioCodec.Copy: audio.AddRange(new[] { "-c:a", "copy" }); break;
                case AudioCodec.AAC: audio.AddRange(new[] { "-c:a", "aac", "-b:a", $"{s.AudioBitrateKbps}k" }); break;
                case AudioCodec.MP3: audio.AddRange(new[] { "-c:a", "libmp3lame", "-b:a", $"{s.AudioBitrateKbps}k" }); break;
                case AudioCodec.Opus: audio.AddRange(new[] { "-c:a", "libopus", "-b:a", $"{Math.Min(s.AudioBitrateKbps, 510)}k" }); break;
                case AudioCodec.FLAC: audio.AddRange(new[] { "-c:a", "flac" }); break;
                case AudioCodec.WAV: audio.AddRange(new[] { "-c:a", "pcm_s16le" }); break;
            }
            if (ac != AudioCodec.Copy && s.AudioChannels is 1 or 2) audio.AddRange(new[] { "-ac", s.AudioChannels.ToString() });
            if (s.IsAudioOnly && result.EstimatedBytes == 0 && ac is AudioCodec.MP3 or AudioCodec.AAC or AudioCodec.Opus)
                result.EstimatedBytes = (long)(s.AudioBitrateKbps * 1000 / 8.0 * outDur);
        }

        // ── Output options ──
        var output = new List<string>();
        if (filterComplex.Count > 0) output.AddRange(new[] { "-filter_complex", string.Join(";", filterComplex) });
        if (videoMap != null) output.AddRange(new[] { "-map", videoMap });
        else output.Add("-vn");
        if (audioMap != null) output.AddRange(new[] { "-map", audioMap });
        else output.Add("-an");
        output.AddRange(video);
        output.AddRange(audio);
        if (softSubs)
        {
            var subCodec = s.Container switch
            {
                "mp4" or "mov" => "mov_text",
                "webm" => "webvtt",
                _ => subName.EndsWith(".ass") || subName.EndsWith(".ssa") ? "ass" : "srt",
            };
            output.AddRange(new[] { "-map", $"{subIndex}:s:0", "-c:s", subCodec });
        }
        else output.Add("-sn");
        if (copyTs) output.AddRange(new[] { "-avoid_negative_ts", "make_zero" });
        output.AddRange(new[] { "-map_metadata", s.KeepMetadata ? "0" : "-1" });
        if (s.FastStart && s.Container is "mp4" or "mov" or "m4a") output.AddRange(new[] { "-movflags", "+faststart" });
        if (!string.IsNullOrWhiteSpace(s.ExtraArgs)) output.AddRange(SplitArgs(s.ExtraArgs));

        // ── Steps ──
        if (twoPass)
        {
            var passArgs = encoder == "libx265"
                ? (p1: new[] { "-x265-params", "pass=1:stats=x265pass.log" }, p2: new[] { "-x265-params", "pass=2:stats=x265pass.log" })
                : (p1: new[] { "-pass", "1", "-passlogfile", "ffpass" }, p2: new[] { "-pass", "2", "-passlogfile", "ffpass" });

            var pass1 = new List<string>(input);
            pass1.AddRange(output.Where((_, i) => true));
            // Pass 1 only analyses video: drop audio and write nothing.
            pass1 = RemoveAudioArgs(pass1);
            pass1.AddRange(passArgs.p1);
            pass1.AddRange(new[] { "-f", "null", "NUL" });
            result.Steps.Add(new JobStep(pass1, 0.45, "Analysing (pass 1 of 2)"));

            var pass2 = new List<string>(input);
            pass2.AddRange(output);
            pass2.AddRange(passArgs.p2);
            pass2.Add(r.Output);
            result.Steps.Add(new JobStep(pass2, 0.55, "Encoding (pass 2 of 2)"));
        }
        else
        {
            var args = new List<string>(input);
            args.AddRange(output);
            args.Add(r.Output);
            result.Steps.Add(new JobStep(args, 1, "Converting"));
        }
        return result;
    }

    private static List<string> RemoveAudioArgs(List<string> args)
    {
        var res = new List<string>();
        for (int i = 0; i < args.Count; i++)
        {
            var a = args[i];
            if (a is "-c:a" or "-b:a" or "-ac") { i++; continue; }
            if (a == "-map" && i + 1 < args.Count && (args[i + 1].Contains(":a") || args[i + 1] == "[a]")) { i++; continue; }
            if (a == "-movflags") { i++; continue; }
            res.Add(a);
        }
        // Keep the audio filter graph valid by discarding its output.
        int fc = res.IndexOf("-filter_complex");
        if (fc >= 0 && res[fc + 1].Contains("[a]"))
            res[fc + 1] = string.Join(";", res[fc + 1].Split(';').Where(p => !p.EndsWith("[a]")));
        res.Add("-an");
        return res;
    }

    // ── Helpers ──────────────────────────────────────────────────────────

    public static (int W, int H) TargetSize(ConvertSettings s, int w, int h)
    {
        if (w <= 0 || h <= 0) return (w, h);
        int tw = w, th = h;
        if (s.Resolution == -1)
        {
            int cw = Math.Max(0, s.CustomWidth), ch = Math.Max(0, s.CustomHeight);
            if (cw > 0 && ch > 0)
            {
                double k = Math.Min((double)cw / w, (double)ch / h);
                tw = Even(w * k); th = Even(h * k);
            }
            else if (cw > 0) { tw = Even(cw); th = Even((double)h * cw / w); }
            else if (ch > 0) { th = Even(ch); tw = Even((double)w * ch / h); }
            if (s.NoUpscale && (tw > w || th > h)) (tw, th) = (Even(w), Even(h));
        }
        else if (s.Resolution > 0)
        {
            if (!(s.NoUpscale && s.Resolution >= Math.Min(w, h)))
                (tw, th) = ScaleShortSide(w, h, s.Resolution);
        }
        // Most encoders need even dimensions.
        if (tw % 2 != 0 || th % 2 != 0) (tw, th) = (Even(tw), Even(th));
        return (tw, th);
    }

    private static (int, int) ScaleShortSide(int w, int h, int shortSide) =>
        w >= h ? (Even((double)w * shortSide / h), Even(shortSide)) : (Even(shortSide), Even((double)h * shortSide / w));

    private static int Even(double v) => Math.Max(2, (int)Math.Round(v / 2) * 2);

    private static bool TryParseAspect(string s, out double ratio)
    {
        ratio = 0;
        var p = (s ?? "").Split(':');
        return p.Length == 2 && double.TryParse(p[0], NumberStyles.Float, Inv, out var a) &&
               double.TryParse(p[1], NumberStyles.Float, Inv, out var b) && b > 0 && (ratio = a / b) > 0;
    }

    private static string AtempoChain(double speed)
    {
        var parts = new List<string>();
        double r = speed;
        while (r > 2.0) { parts.Add("atempo=2.0"); r /= 2.0; }
        while (r < 0.5) { parts.Add("atempo=0.5"); r /= 0.5; }
        parts.Add($"atempo={F(r)}");
        return string.Join(",", parts);
    }

    private static double AudioKbpsEstimate(ConvertSettings s) => s.AudioCodec switch
    {
        AudioCodec.FLAC => 800,
        AudioCodec.WAV => 1411,
        AudioCodec.Copy => 192,
        _ => s.AudioBitrateKbps,
    };

    private static bool CanCopyVideo(string codec, string container) => container switch
    {
        "webm" => codec is "vp8" or "vp9" or "av1",
        "mp4" or "mov" => codec is "h264" or "hevc" or "av1" or "mpeg4" or "prores" or "vp9" or "mjpeg" or "mpeg2video",
        _ => true,
    };

    private static bool CanCopyAudio(string codec, string container) => container switch
    {
        "webm" => codec is "opus" or "vorbis",
        "mp4" or "m4a" => codec is "aac" or "mp3" or "ac3" or "eac3" or "opus" or "flac" or "alac",
        "mov" => codec is "aac" or "mp3" or "alac" or "ac3" || codec.StartsWith("pcm_"),
        "mp3" => codec == "mp3",
        "flac" => codec == "flac",
        "wav" => codec.StartsWith("pcm_"),
        "opus" => codec == "opus",
        _ => true,
    };

    private static AudioCodec DefaultAudioFor(string container) => container switch
    {
        "webm" or "opus" => AudioCodec.Opus,
        "mp3" => AudioCodec.MP3,
        "flac" => AudioCodec.FLAC,
        "wav" => AudioCodec.WAV,
        _ => AudioCodec.AAC,
    };

    public static string? FindMatchingSubtitle(string videoPath)
    {
        var dir = Path.GetDirectoryName(videoPath) ?? "";
        var stem = Path.GetFileNameWithoutExtension(videoPath);
        foreach (var ext in SubtitleExtensions)
        {
            var p = Path.Combine(dir, stem + ext);
            if (File.Exists(p)) return p;
        }
        // Also accept "movie.en.srt" style names.
        try
        {
            return Directory.EnumerateFiles(dir, stem + ".*")
                .FirstOrDefault(f => SubtitleExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()));
        }
        catch { return null; }
    }

    /// <summary>Accepts "90", "1:30", "01:02:03.5" and returns seconds (0 if blank or invalid).</summary>
    public static double ParseTime(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        double total = 0;
        foreach (var part in text.Trim().Split(':'))
        {
            if (!double.TryParse(part.Replace(',', '.'), NumberStyles.Float, Inv, out var v)) return 0;
            total = total * 60 + v;
        }
        return total;
    }

    public static string FormatTime(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return t.Milliseconds > 0
            ? $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}.{t.Milliseconds / 100}"
            : $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";
    }

    public static List<string> SplitArgs(string text)
    {
        var list = new List<string>();
        var sb = new StringBuilder();
        bool quoted = false;
        foreach (var c in text)
        {
            if (c == '"') { quoted = !quoted; continue; }
            if (char.IsWhiteSpace(c) && !quoted)
            {
                if (sb.Length > 0) { list.Add(sb.ToString()); sb.Clear(); }
                continue;
            }
            sb.Append(c);
        }
        if (sb.Length > 0) list.Add(sb.ToString());
        return list;
    }

    /// <summary>Formats arguments as a command line you can paste into a terminal.</summary>
    public static string ToCommandLine(IEnumerable<string> args)
    {
        var sb = new StringBuilder("ffmpeg");
        foreach (var a in args)
        {
            sb.Append(' ');
            sb.Append(a.Length == 0 || a.IndexOfAny(new[] { ' ', '"', ';', '[', '&', '|', '(', ')', ',' }) >= 0
                ? "\"" + a.Replace("\"", "\\\"") + "\""
                : a);
        }
        return sb.ToString();
    }
}
