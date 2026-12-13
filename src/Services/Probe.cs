using System.Globalization;
using System.Text.Json;
using FFmpegStudio.Models;

namespace FFmpegStudio.Services;

/// <summary>Reads file details with ffprobe.</summary>
public static class Probe
{
    public static async Task<MediaInfo> ReadAsync(string ffprobe, string file)
    {
        var json = await FFmpegEnvironment.RunCaptureAsync(ffprobe,
            $"-v quiet -print_format json -show_format -show_streams \"{file}\"", 30000);
        var start = json.IndexOf('{');
        if (start < 0) throw new InvalidDataException("This file could not be read. It may not be a media file.");
        using var doc = JsonDocument.Parse(json[start..]);
        var root = doc.RootElement;

        double duration = 0; long size = 0, bitrate = 0; string formatName = "";
        if (root.TryGetProperty("format", out var fmt))
        {
            duration = D(fmt, "duration");
            size = (long)D(fmt, "size");
            bitrate = (long)D(fmt, "bit_rate");
            formatName = S(fmt, "format_name");
        }

        JsonElement? video = null, audio = null;
        int audioCount = 0, subCount = 0;
        if (root.TryGetProperty("streams", out var streams))
        {
            foreach (var st in streams.EnumerateArray())
            {
                var type = S(st, "codec_type");
                bool attachedPic = st.TryGetProperty("disposition", out var disp) &&
                                   disp.TryGetProperty("attached_pic", out var ap) && ap.GetInt32() == 1;
                if (type == "video" && !attachedPic && video == null) video = st;
                else if (type == "audio") { audioCount++; audio ??= st; }
                else if (type == "subtitle") subCount++;
            }
        }

        int w = 0, h = 0, rotation = 0;
        double fps = 0;
        bool interlaced = false, hdr = false;
        string vcodec = "", pix = "";
        if (video is { } v)
        {
            vcodec = S(v, "codec_name");
            w = (int)D(v, "width");
            h = (int)D(v, "height");
            pix = S(v, "pix_fmt");
            fps = ParseRate(S(v, "avg_frame_rate"));
            if (fps <= 0 || fps > 240) fps = ParseRate(S(v, "r_frame_rate"));
            var field = S(v, "field_order");
            interlaced = field is "tt" or "bb" or "tb" or "bt";
            var trc = S(v, "color_transfer");
            hdr = trc is "smpte2084" or "arib-std-b67";
            rotation = ReadRotation(v);
            if (duration <= 0) duration = D(v, "duration");
        }
        // Phones store portrait video as landscape + a rotation flag; ffmpeg rotates automatically.
        if (Math.Abs(rotation) % 180 == 90) (w, h) = (h, w);

        string acodec = ""; int channels = 0, rate = 0;
        if (audio is { } a)
        {
            acodec = S(a, "codec_name");
            channels = (int)D(a, "channels");
            rate = (int)D(a, "sample_rate");
            if (duration <= 0) duration = D(a, "duration");
        }

        // A single still image (e.g. .png) reports as "video" with no real duration.
        bool isStill = video != null && duration <= 0.05 && formatName.Contains("image2", StringComparison.Ordinal);

        if (size <= 0) try { size = new FileInfo(file).Length; } catch { }

        return new MediaInfo
        {
            Duration = duration,
            SizeBytes = size,
            BitRate = bitrate,
            FormatName = formatName,
            HasVideo = video != null && !isStill,
            VideoCodec = vcodec,
            Width = w,
            Height = h,
            Fps = Math.Round(fps, 3),
            PixelFormat = pix,
            IsInterlaced = interlaced,
            IsHdr = hdr,
            Rotation = rotation,
            HasAudio = audio != null,
            AudioCodec = acodec,
            AudioChannels = channels,
            SampleRate = rate,
            AudioStreamCount = audioCount,
            SubtitleStreamCount = subCount,
        };
    }

    private static int ReadRotation(JsonElement v)
    {
        if (v.TryGetProperty("side_data_list", out var sdl))
            foreach (var sd in sdl.EnumerateArray())
                if (sd.TryGetProperty("rotation", out var r) && r.TryGetDouble(out var rot))
                    return (int)rot;
        if (v.TryGetProperty("tags", out var tags) && tags.TryGetProperty("rotate", out var t) &&
            int.TryParse(t.GetString(), out var tr))
            return tr;
        return 0;
    }

    private static double ParseRate(string r)
    {
        var parts = r.Split('/');
        if (parts.Length == 2 && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var n) &&
            double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d > 0)
            return n / d;
        return double.TryParse(r, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : 0;
    }

    private static string S(JsonElement e, string name) =>
        e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() ?? "" : "";

    private static double D(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var p)) return 0;
        if (p.ValueKind == JsonValueKind.Number) return p.GetDouble();
        return p.ValueKind == JsonValueKind.String &&
               double.TryParse(p.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0;
    }
}
