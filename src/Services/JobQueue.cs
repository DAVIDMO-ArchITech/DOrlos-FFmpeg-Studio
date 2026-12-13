using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Windows;

namespace FFmpegStudio.Services;

public enum JobStatus { Waiting, Running, Done, Failed, Cancelled, Skipped }

/// <summary>What a job will run, worked out just before it starts.</summary>
public sealed class JobPlan
{
    public List<JobStep> Steps { get; init; } = new();
    public double Duration { get; init; }
    public List<(string Source, string Name)> FilesToCopy { get; init; } = new();
    /// <summary>Text files to create in the work folder (e.g. a concat list).</summary>
    public List<(string Name, string Content)> FilesToWrite { get; init; } = new();
    public List<string> Notes { get; init; } = new();
}

public sealed partial class Job : ObservableObject
{
    public required string Title { get; init; }
    public required string OutputPath { get; init; }
    public string Kind { get; init; } = "Convert";
    /// <summary>Builds the plan when the job starts (so slow checks like black-bar detection don't block the UI).</summary>
    public required Func<CancellationToken, Task<JobPlan>> Plan { get; init; }

    [ObservableProperty] private JobStatus _status = JobStatus.Waiting;
    [ObservableProperty] private double _progress;
    [ObservableProperty] private string _statusText = "Waiting";
    [ObservableProperty] private string _errorMessage = "";

    public StringBuilder Log { get; } = new();
    public string CommandLines { get; set; } = "";
    internal CancellationTokenSource Cts { get; } = new();

    public bool IsFinished => Status is JobStatus.Done or JobStatus.Failed or JobStatus.Cancelled or JobStatus.Skipped;
    public bool IsActive => Status is JobStatus.Waiting or JobStatus.Running;
    public bool IsDone => Status == JobStatus.Done;
    public bool IsFailed => Status == JobStatus.Failed;
    public string FileName => Path.GetFileName(OutputPath);

    partial void OnStatusChanged(JobStatus value)
    {
        OnPropertyChanged(nameof(IsFinished));
        OnPropertyChanged(nameof(IsActive));
        OnPropertyChanged(nameof(IsDone));
        OnPropertyChanged(nameof(IsFailed));
    }
}

/// <summary>Runs jobs one at a time and reports progress parsed from ffmpeg's -progress output.</summary>
public sealed partial class JobQueue : ObservableObject
{
    private readonly FFmpegEnvironment _env;
    private bool _running;

    public ObservableCollection<Job> Jobs { get; } = new();

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private double _overallProgress;
    [ObservableProperty] private string _summary = "Ready";
    [ObservableProperty] private Job? _currentJob;

    public event Action<Job>? JobFinished;
    public event Action? AllFinished;

    public JobQueue(FFmpegEnvironment env) => _env = env;

    public void Enqueue(Job job)
    {
        Jobs.Add(job);
        UpdateSummary();
        if (!_running) _ = RunLoopAsync();
    }

    public void Cancel(Job job)
    {
        if (job.Status == JobStatus.Waiting)
        {
            job.Status = JobStatus.Cancelled;
            job.StatusText = "Cancelled";
            UpdateSummary();
        }
        else if (job.Status == JobStatus.Running) job.Cts.Cancel();
    }

    public void CancelAll()
    {
        foreach (var j in Jobs.Where(j => j.IsActive).ToList()) Cancel(j);
    }

    public void ClearFinished()
    {
        foreach (var j in Jobs.Where(j => j.IsFinished).ToList()) Jobs.Remove(j);
        UpdateSummary();
    }

    private async Task RunLoopAsync()
    {
        _running = true;
        IsBusy = true;
        try
        {
            while (Jobs.FirstOrDefault(j => j.Status == JobStatus.Waiting) is { } job)
            {
                CurrentJob = job;
                await RunJobAsync(job);
                JobFinished?.Invoke(job);
                UpdateSummary();
            }
        }
        finally
        {
            CurrentJob = null;
            _running = false;
            IsBusy = false;
            UpdateSummary();
            AllFinished?.Invoke();
        }
    }

    private async Task RunJobAsync(Job job)
    {
        job.Status = JobStatus.Running;
        job.StatusText = "Preparing…";
        var token = job.Cts.Token;
        var workDir = Path.Combine(Path.GetTempPath(), "FFmpegStudio", Guid.NewGuid().ToString("N")[..12]);

        try
        {
            if (!_env.IsReady) throw new InvalidOperationException("FFmpeg was not found. Use Help → Set up FFmpeg.");

            var plan = await job.Plan(token);
            Directory.CreateDirectory(workDir);
            foreach (var (src, name) in plan.FilesToCopy) File.Copy(src, Path.Combine(workDir, name), true);
            foreach (var (name, content) in plan.FilesToWrite) await File.WriteAllTextAsync(Path.Combine(workDir, name), content, new UTF8Encoding(false), token);
            foreach (var n in plan.Notes) job.Log.AppendLine("Note: " + n);

            var outDir = Path.GetDirectoryName(job.OutputPath);
            if (!string.IsNullOrEmpty(outDir) && !job.OutputPath.EndsWith("%04d.png") ) Directory.CreateDirectory(outDir);
            job.CommandLines = string.Join(Environment.NewLine, plan.Steps.Select(s => CommandBuilder.ToCommandLine(s.Args)));

            double totalWeight = plan.Steps.Sum(s => s.Weight);
            double done = 0;
            var started = DateTime.Now;
            foreach (var step in plan.Steps)
            {
                await RunStepAsync(job, step, plan.Duration, workDir, token, fraction =>
                {
                    var overall = (done + fraction * step.Weight) / totalWeight;
                    job.Progress = overall;
                    var elapsed = DateTime.Now - started;
                    var eta = overall > 0.02 ? TimeSpan.FromSeconds(elapsed.TotalSeconds / overall * (1 - overall)) : (TimeSpan?)null;
                    var label = plan.Steps.Count > 1 ? step.Label + " · " : "";
                    job.StatusText = $"{label}{overall:P0}" + (eta is { } e ? $" · {FormatEta(e)} left" : "");
                    UpdateSummary();
                });
                done += step.Weight;
            }

            job.Progress = 1;
            job.Status = JobStatus.Done;
            job.StatusText = File.Exists(job.OutputPath)
                ? $"Done · {Models.MediaInfo.FormatSize(new FileInfo(job.OutputPath).Length)}"
                : "Done";
        }
        catch (OperationCanceledException)
        {
            job.Status = JobStatus.Cancelled;
            job.StatusText = "Cancelled";
            TryDelete(job.OutputPath);
        }
        catch (Exception ex)
        {
            job.Status = JobStatus.Failed;
            job.ErrorMessage = ex.Message;
            job.StatusText = "Failed — " + FirstLine(ex.Message);
            job.Log.AppendLine("Error: " + ex.Message);
            TryDelete(job.OutputPath);
        }
        finally
        {
            try { if (Directory.Exists(workDir)) Directory.Delete(workDir, true); } catch { }
        }
    }

    private async Task RunStepAsync(Job job, JobStep step, double duration, string workDir, CancellationToken token, Action<double> report)
    {
        var psi = new ProcessStartInfo(_env.FFmpegPath!)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            WorkingDirectory = workDir,
            StandardErrorEncoding = Encoding.UTF8,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var a in new[] { "-hide_banner", "-y", "-loglevel", "warning", "-progress", "pipe:1", "-nostats" }) psi.ArgumentList.Add(a);
        foreach (var a in step.Args) psi.ArgumentList.Add(a);

        job.Log.AppendLine("> " + CommandBuilder.ToCommandLine(step.Args));
        using var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var errorLines = new List<string>();
        p.ErrorDataReceived += (_, e) =>
        {
            if (e.Data == null) return;
            lock (errorLines) { errorLines.Add(e.Data); if (errorLines.Count > 200) errorLines.RemoveAt(0); }
        };
        if (!p.Start()) throw new InvalidOperationException("FFmpeg could not be started.");
        p.BeginErrorReadLine();

        using var reg = token.Register(() =>
        {
            try { p.StandardInput.Write('q'); p.StandardInput.Flush(); } catch { }
            Task.Delay(1500).ContinueWith(_ => FFmpegEnvironment.TryKill(p));
        });

        var dispatcher = Application.Current.Dispatcher;
        string? line;
        var lastReport = DateTime.MinValue;
        while ((line = await p.StandardOutput.ReadLineAsync()) != null)
        {
            if (line.StartsWith("out_time_us=") || line.StartsWith("out_time_ms="))
            {
                if (!long.TryParse(line[(line.IndexOf('=') + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var us) || us < 0) continue;
                if (duration <= 0 || (DateTime.Now - lastReport).TotalMilliseconds < 250) continue;
                lastReport = DateTime.Now;
                var f = Math.Clamp(us / 1_000_000.0 / duration, 0, 1);
                dispatcher.Invoke(() => report(f));
            }
        }
        await p.WaitForExitAsync();

        lock (errorLines) foreach (var l in errorLines) job.Log.AppendLine(l);
        token.ThrowIfCancellationRequested();
        if (p.ExitCode != 0)
        {
            string msg;
            lock (errorLines)
                msg = errorLines.LastOrDefault(l => !string.IsNullOrWhiteSpace(l) && !l.StartsWith("  ")) ?? $"FFmpeg exited with code {p.ExitCode}";
            throw new InvalidOperationException(Explain(msg));
        }
        dispatcher.Invoke(() => report(1));
    }

    /// <summary>Turns common ffmpeg errors into plain language.</summary>
    private static string Explain(string msg)
    {
        if (msg.Contains("Permission denied", StringComparison.OrdinalIgnoreCase))
            return "The output file is open in another program or the folder is read-only. " + msg;
        if (msg.Contains("No such file", StringComparison.OrdinalIgnoreCase))
            return "A file could not be found. " + msg;
        if (msg.Contains("Invalid data found", StringComparison.OrdinalIgnoreCase))
            return "The file looks damaged or isn't a supported media file. " + msg;
        if (msg.Contains("No space left", StringComparison.OrdinalIgnoreCase))
            return "The disk is full. " + msg;
        return msg;
    }

    private void UpdateSummary()
    {
        var active = Jobs.Where(j => j.Status is JobStatus.Waiting or JobStatus.Running).ToList();
        var batch = Jobs.Where(j => j.Status != JobStatus.Skipped).ToList();
        if (active.Count == 0)
        {
            OverallProgress = 0;
            int done = Jobs.Count(j => j.Status == JobStatus.Done), failed = Jobs.Count(j => j.Status == JobStatus.Failed);
            Summary = Jobs.Count == 0 ? "Ready" :
                failed > 0 ? $"Finished: {done} done, {failed} failed" : $"Finished: {done} done";
            return;
        }
        // Progress across the jobs that are still part of the current run.
        var run = Jobs.Where(j => j.Status is JobStatus.Waiting or JobStatus.Running || (j.IsFinished && j.Progress > 0)).ToList();
        OverallProgress = run.Count == 0 ? 0 : run.Average(j => j.IsFinished ? 1 : j.Progress);
        var cur = CurrentJob;
        Summary = cur != null
            ? $"{active.Count} left · {cur.FileName}: {cur.StatusText}"
            : $"{active.Count} waiting";
    }

    private static string FormatEta(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{(int)t.TotalHours}h {t.Minutes}m" : t.TotalMinutes >= 1 ? $"{(int)t.TotalMinutes}m {t.Seconds:00}s" : $"{t.Seconds}s";

    private static string FirstLine(string s) => s.Split('\n')[0].Trim();

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
