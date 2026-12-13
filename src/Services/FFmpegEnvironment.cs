using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FFmpegStudio.Services;

/// <summary>Finds ffmpeg/ffprobe, reports which encoders, filters and GPUs work, and can download FFmpeg.</summary>
public sealed partial class FFmpegEnvironment
{
    public static readonly string AppDataDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DOrloFFmpegStudio");
    private static readonly string DownloadDir = Path.Combine(AppDataDir, "ffmpeg");

    public string? FFmpegPath { get; private set; }
    public string? FFprobePath { get; private set; }
    public string Version { get; private set; } = "";
    public bool IsReady => FFmpegPath != null && FFprobePath != null;

    public HashSet<string> Encoders { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> Filters { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Hardware encoders that passed a real test encode, e.g. h264_nvenc.</summary>
    public HashSet<string> WorkingHardwareEncoders { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>"NVIDIA", "Intel", "AMD" or "" — the GPU family used for hardware encoding.</summary>
    public string GpuVendor { get; private set; } = "";

    public bool HasEncoder(string name) => Encoders.Contains(name);
    public bool HasFilter(string name) => Filters.Contains(name);

    /// <summary>Locates the tools (custom path, app folder, downloaded copy, PATH) and reads capabilities.</summary>
    public async Task InitializeAsync(string? customFolder)
    {
        FFmpegPath = FFprobePath = null;
        Version = "";
        Encoders.Clear(); Filters.Clear(); WorkingHardwareEncoders.Clear(); GpuVendor = "";

        foreach (var dir in CandidateFolders(customFolder))
        {
            var ff = Path.Combine(dir, "ffmpeg.exe");
            var fp = Path.Combine(dir, "ffprobe.exe");
            if (File.Exists(ff) && File.Exists(fp)) { FFmpegPath = ff; FFprobePath = fp; break; }
        }
        if (!IsReady) return;

        var versionText = await RunCaptureAsync(FFmpegPath!, "-hide_banner -version");
        var m = VersionRegex().Match(versionText);
        Version = m.Success ? m.Groups[1].Value : "unknown";

        foreach (Match e in EncoderLineRegex().Matches(await RunCaptureAsync(FFmpegPath!, "-hide_banner -encoders")))
            Encoders.Add(e.Groups[1].Value);
        foreach (Match f in FilterLineRegex().Matches(await RunCaptureAsync(FFmpegPath!, "-hide_banner -filters")))
            Filters.Add(f.Groups[1].Value);

        await DetectHardwareAsync();
    }

    private static IEnumerable<string> CandidateFolders(string? customFolder)
    {
        if (!string.IsNullOrWhiteSpace(customFolder)) yield return customFolder;
        var appDir = AppContext.BaseDirectory;
        yield return appDir;
        yield return Path.Combine(appDir, "ffmpeg", "bin");
        yield return Path.Combine(DownloadDir, "bin");
        foreach (var p in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            yield return p.Trim().Trim('"');

        // winget installs (Gyan.FFmpeg / BtbN) live here even when PATH has not been refreshed yet
        var winget = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Packages");
        if (Directory.Exists(winget))
        {
            foreach (var pkg in SafeDirs(winget).Where(d => Path.GetFileName(d).Contains("FFmpeg", StringComparison.OrdinalIgnoreCase)))
                foreach (var build in SafeDirs(pkg))
                    yield return Path.Combine(build, "bin");
        }
    }

    private static string[] SafeDirs(string path)
    {
        try { return Directory.GetDirectories(path); } catch { return Array.Empty<string>(); }
    }

    /// <summary>Encodes 3 black frames with each GPU encoder to see which really work on this PC.</summary>
    private async Task DetectHardwareAsync()
    {
        var families = new (string Vendor, string Suffix)[] { ("NVIDIA", "nvenc"), ("Intel", "qsv"), ("AMD", "amf") };
        foreach (var (vendor, suffix) in families)
        {
            foreach (var codec in new[] { "h264", "hevc", "av1" })
            {
                var enc = $"{codec}_{suffix}";
                if (!HasEncoder(enc)) continue;
                var ok = await RunExitCodeAsync(FFmpegPath!,
                    $"-hide_banner -loglevel error -f lavfi -i color=black:s=256x256:d=0.2 -frames:v 3 -c:v {enc} -f null -", 15000) == 0;
                if (ok) WorkingHardwareEncoders.Add(enc);
            }
            if (WorkingHardwareEncoders.Any(e => e.EndsWith(suffix))) { GpuVendor = vendor; break; }
        }
    }

    /// <summary>Returns the working GPU encoder for a codec ("h264", "hevc", "av1"), or null.</summary>
    public string? HardwareEncoderFor(string codec) =>
        WorkingHardwareEncoders.FirstOrDefault(e => e.StartsWith(codec + "_", StringComparison.OrdinalIgnoreCase));

    // ── Download ─────────────────────────────────────────────────────────

    /// <summary>Downloads the latest release build of FFmpeg (BtbN, GPL, win64) into the app's data folder.</summary>
    public static async Task<string> DownloadAsync(IProgress<(double Fraction, string Text)> progress, CancellationToken token)
    {
        using var http = new HttpClient();
        http.DefaultRequestHeaders.UserAgent.ParseAdd("FFmpegStudio/2.0");

        progress.Report((0, "Finding the latest FFmpeg release…"));
        var url = "https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl.zip";
        try
        {
            var json = await http.GetStringAsync("https://api.github.com/repos/BtbN/FFmpeg-Builds/releases/latest", token);
            using var doc = JsonDocument.Parse(json);
            var release = doc.RootElement.GetProperty("assets").EnumerateArray()
                .Select(a => (Name: a.GetProperty("name").GetString() ?? "", Url: a.GetProperty("browser_download_url").GetString() ?? ""))
                .Where(a => ReleaseAssetRegex().IsMatch(a.Name))
                .OrderByDescending(a => ParseVersion(ReleaseAssetRegex().Match(a.Name).Groups[1].Value))
                .FirstOrDefault();
            if (!string.IsNullOrEmpty(release.Url)) url = release.Url;
        }
        catch when (!token.IsCancellationRequested) { /* fall back to the master build */ }

        Directory.CreateDirectory(AppDataDir);
        var zipPath = Path.Combine(AppDataDir, "ffmpeg-download.zip");
        using (var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token))
        {
            resp.EnsureSuccessStatusCode();
            var total = resp.Content.Headers.ContentLength ?? 0;
            await using var src = await resp.Content.ReadAsStreamAsync(token);
            await using var dst = File.Create(zipPath);
            var buffer = new byte[1 << 16];
            long read = 0;
            int n;
            while ((n = await src.ReadAsync(buffer, token)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, n), token);
                read += n;
                if (total > 0) progress.Report(((double)read / total * 0.9, $"Downloading FFmpeg… {read / 1048576} of {total / 1048576} MB"));
            }
        }

        progress.Report((0.92, "Unpacking…"));
        await Task.Run(() =>
        {
            if (Directory.Exists(DownloadDir)) Directory.Delete(DownloadDir, true);
            var binDir = Path.Combine(DownloadDir, "bin");
            Directory.CreateDirectory(binDir);
            using var zip = ZipFile.OpenRead(zipPath);
            foreach (var entry in zip.Entries)
            {
                var name = Path.GetFileName(entry.FullName);
                if (name is "ffmpeg.exe" or "ffprobe.exe" || entry.FullName.EndsWith("/LICENSE.txt", StringComparison.OrdinalIgnoreCase))
                    entry.ExtractToFile(Path.Combine(name.EndsWith(".exe") ? binDir : DownloadDir, name), true);
            }
        }, token);
        File.Delete(zipPath);
        progress.Report((1, "FFmpeg is ready."));
        return Path.Combine(DownloadDir, "bin");
    }

    private static Version ParseVersion(string s) => System.Version.TryParse(s.Contains('.') ? s : s + ".0", out var v) ? v : new Version(0, 0);

    // ── Process helpers ──────────────────────────────────────────────────

    public static async Task<string> RunCaptureAsync(string exe, string args, int timeoutMs = 20000)
    {
        using var p = Start(exe, args);
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        using var cts = new CancellationTokenSource(timeoutMs);
        try { await p.WaitForExitAsync(cts.Token); } catch { TryKill(p); }
        return await stdout + await stderr;
    }

    private static async Task<int> RunExitCodeAsync(string exe, string args, int timeoutMs)
    {
        using var p = Start(exe, args);
        _ = p.StandardOutput.ReadToEndAsync();
        _ = p.StandardError.ReadToEndAsync();
        using var cts = new CancellationTokenSource(timeoutMs);
        try { await p.WaitForExitAsync(cts.Token); return p.ExitCode; }
        catch { TryKill(p); return -1; }
    }

    private static Process Start(string exe, string args) => Process.Start(new ProcessStartInfo(exe, args)
    {
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
    })!;

    public static void TryKill(Process p)
    {
        try { if (!p.HasExited) p.Kill(true); } catch { }
    }

    [GeneratedRegex(@"version\s+(\S+)")]
    private static partial Regex VersionRegex();

    [GeneratedRegex(@"^\s[VAS][\.F][\.S][\.X][\.B][\.D]\s+(\S+)", RegexOptions.Multiline)]
    private static partial Regex EncoderLineRegex();

    [GeneratedRegex(@"^\s[\.T][\.S][\.C]?\s+(\S+)\s+\S+->\S+", RegexOptions.Multiline)]
    private static partial Regex FilterLineRegex();

    [GeneratedRegex(@"^ffmpeg-n(\d+(?:\.\d+)?)-latest-win64-gpl-[\d.]+\.zip$")]
    private static partial Regex ReleaseAssetRegex();
}
