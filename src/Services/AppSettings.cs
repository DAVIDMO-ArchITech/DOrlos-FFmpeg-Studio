using System.Text.Json;
using FFmpegStudio.Models;

namespace FFmpegStudio.Services;

public sealed class AppSettings
{
    private static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DOrloFFmpegStudio");
    private static readonly string FilePath = Path.Combine(Dir, "settings.json");
    public static readonly string PresetsDir = Path.Combine(Dir, "presets");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>"System", "Light" or "Dark".</summary>
    public string Theme { get; set; } = "System";
    public string? FFmpegFolder { get; set; }
    public string LastPreset { get; set; } = Presets.Default.Name;
    public ConvertSettings? LastSettings { get; set; }
    public bool OpenFolderWhenDone { get; set; }
    public bool GpuChoiceMade { get; set; }
    public string LastFolder { get; set; } = "";

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
        }
        catch { /* start fresh if the file is damaged */ }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
        }
        catch { }
    }

    public static IEnumerable<Preset> LoadUserPresets()
    {
        if (!Directory.Exists(PresetsDir)) yield break;
        foreach (var file in Directory.EnumerateFiles(PresetsDir, "*.json").OrderBy(f => f))
        {
            ConvertSettings? s = null;
            try { s = JsonSerializer.Deserialize<ConvertSettings>(File.ReadAllText(file)); } catch { }
            if (s != null)
                yield return new Preset
                {
                    Name = Path.GetFileNameWithoutExtension(file),
                    Group = Presets.Mine,
                    Glyph = "",
                    Description = "Your saved settings.",
                    Saved = s,
                    FilePath = file,
                };
        }
    }

    public static string SaveUserPreset(string name, ConvertSettings s)
    {
        Directory.CreateDirectory(PresetsDir);
        var path = Path.Combine(PresetsDir, MediaHelpers.SafeName(name.Trim()) + ".json");
        File.WriteAllText(path, JsonSerializer.Serialize(s, Json));
        return path;
    }
}
