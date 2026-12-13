using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FFmpegStudio.Models;

namespace FFmpegStudio.Services;

public static partial class MediaHelpers
{
    public static readonly string[] VideoExtensions =
        { ".mp4", ".mkv", ".mov", ".avi", ".wmv", ".flv", ".webm", ".m4v", ".mpg", ".mpeg", ".ts", ".mts", ".m2ts", ".3gp", ".ogv", ".vob", ".mxf", ".gif", ".divx", ".asf" };
    public static readonly string[] AudioExtensions =
        { ".mp3", ".wav", ".flac", ".m4a", ".aac", ".ogg", ".opus", ".wma", ".aiff", ".aif", ".alac", ".ac3", ".amr" };
    public static readonly string[] ImageExtensions = { ".png", ".jpg", ".jpeg", ".bmp", ".webp", ".tif", ".tiff" };

    public static bool IsMediaFile(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return VideoExtensions.Contains(ext) || AudioExtensions.Contains(ext);
    }

    public static string OpenFileFilter =>
        "Video and audio|" + string.Join(";", VideoExtensions.Concat(AudioExtensions).Select(e => "*" + e)) +
        "|Video|" + string.Join(";", VideoExtensions.Select(e => "*" + e)) +
        "|Audio|" + string.Join(";", AudioExtensions.Select(e => "*" + e)) +
        "|All files|*.*";

    /// <summary>Works out where a converted file goes. Returns null if it exists and the rule is "skip".</summary>
    public static string? ResolveOutputPath(ConvertSettings s, string input, ISet<string>? reserved = null)
    {
        var folder = s.SaveNextToOriginal || string.IsNullOrWhiteSpace(s.OutputFolder)
            ? Path.GetDirectoryName(input) ?? ""
            : s.OutputFolder;
        var stem = Path.GetFileNameWithoutExtension(input);
        var suffix = SafeName(s.FileSuffix ?? "");
        var path = Path.Combine(folder, stem + suffix + "." + s.Container);

        // Never overwrite the source file.
        if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(input), StringComparison.OrdinalIgnoreCase))
            path = Path.Combine(folder, stem + (suffix.Length > 0 ? suffix : "_converted") + "." + s.Container);

        bool taken(string p) => File.Exists(p) || (reserved?.Contains(p) ?? false);
        if (taken(path))
        {
            if (s.IfExists == IfExists.Skip && File.Exists(path)) return null;
            if (s.IfExists == IfExists.AddNumber || (reserved?.Contains(path) ?? false))
            {
                var baseName = Path.Combine(folder, Path.GetFileNameWithoutExtension(path));
                for (int i = 2; ; i++)
                {
                    var p = $"{baseName} ({i}).{s.Container}";
                    if (!taken(p)) { path = p; break; }
                }
            }
        }
        reserved?.Add(path);
        return path;
    }

    public static string SafeName(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name;
    }

    /// <summary>Samples three points of the video with cropdetect to find black bars.</summary>
    public static async Task<(int W, int H, int X, int Y)?> DetectBlackBarsAsync(string ffmpeg, string input, MediaInfo info, CancellationToken token)
    {
        var found = new Dictionary<(int, int, int, int), int>();
        foreach (var at in new[] { 0.2, 0.5, 0.8 })
        {
            token.ThrowIfCancellationRequested();
            var t = (info.Duration * at).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            var output = await FFmpegEnvironment.RunCaptureAsync(ffmpeg,
                $"-hide_banner -ss {t} -i \"{input}\" -t 2 -vf cropdetect=limit=24:round=2:reset=0 -an -f null -", 60000);
            var matches = CropRegex().Matches(output);
            if (matches.Count == 0) continue;
            var m = matches[^1];
            var key = (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value), int.Parse(m.Groups[4].Value));
            found[key] = found.GetValueOrDefault(key) + 1;
        }
        if (found.Count == 0) return null;
        // The largest area seen is safest (dark scenes can look like bars).
        var best = found.Keys.OrderByDescending(k => k.Item1 * k.Item2).First();
        return best;
    }

    [GeneratedRegex(@"crop=(\d+):(\d+):(\d+):(\d+)")]
    private static partial Regex CropRegex();

    /// <summary>Grabs one frame (10% in) as a small picture for the file list.</summary>
    public static async Task<ImageSource?> ThumbnailAsync(string ffmpeg, string input, MediaInfo info, int width = 240)
    {
        if (!info.HasVideo) return null;
        var at = info.Duration > 2 ? (info.Duration * 0.1).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) : "0";
        var psi = new ProcessStartInfo(ffmpeg)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var a in new[] { "-hide_banner", "-loglevel", "error", "-ss", at, "-i", input, "-frames:v", "1",
                                  "-vf", $"scale={width}:-2", "-f", "image2pipe", "-c:v", "mjpeg", "-q:v", "4", "-" })
            psi.ArgumentList.Add(a);

        using var p = Process.Start(psi)!;
        _ = p.StandardError.ReadToEndAsync();
        using var ms = new MemoryStream();
        var copy = p.StandardOutput.BaseStream.CopyToAsync(ms);
        using var cts = new CancellationTokenSource(20000);
        try { await p.WaitForExitAsync(cts.Token); await copy; }
        catch { FFmpegEnvironment.TryKill(p); return null; }
        if (ms.Length == 0) return null;

        ms.Position = 0;
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.StreamSource = ms;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    /// <summary>Sorts "img2.png" before "img10.png".</summary>
    public static int NaturalCompare(string? a, string? b)
    {
        a ??= ""; b ??= "";
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
            {
                int si = i, sj = j;
                while (i < a.Length && char.IsDigit(a[i])) i++;
                while (j < b.Length && char.IsDigit(b[j])) j++;
                var na = a[si..i].TrimStart('0'); var nb = b[sj..j].TrimStart('0');
                int c = na.Length != nb.Length ? na.Length.CompareTo(nb.Length) : string.CompareOrdinal(na, nb);
                if (c != 0) return c;
            }
            else
            {
                int c = char.ToLowerInvariant(a[i]).CompareTo(char.ToLowerInvariant(b[j]));
                if (c != 0) return c;
                i++; j++;
            }
        }
        return (a.Length - i).CompareTo(b.Length - j);
    }

    public static void OpenInExplorer(string path)
    {
        try
        {
            if (File.Exists(path)) Process.Start("explorer.exe", $"/select,\"{path}\"");
            else if (Directory.Exists(path)) Process.Start("explorer.exe", $"\"{path}\"");
        }
        catch { }
    }

    public static void OpenWithDefaultApp(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
    }
}
