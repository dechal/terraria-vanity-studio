using System.IO;
using System.Text.Json;

namespace VanityStudio.Core;

public sealed class AppSettings
{
    public const uint DefaultCanvas = 0xFF7C7C7C;

    public string? Terraria { get; set; }
    public string? TModLoader { get; set; }
    public string Author { get; set; } = "";
    public string? ProjectFolder { get; set; }
    public string? ExportFolder { get; set; }
    public uint Canvas { get; set; } = DefaultCanvas;
    public bool Grid { get; set; } = true;
    public bool Ghost { get; set; } = true;
    public bool GhostHiddenSkin { get; set; } = true;
    public bool GifEach { get; set; } = true;
    public bool GifAll { get; set; } = true;
    public bool PngEach { get; set; }
    public bool PngAll { get; set; }
    public int Scale { get; set; } = 8;
    public int ExportGap { get; set; }
    public bool ExportHideLegSkin { get; set; }
    public uint ExportBackground { get; set; }
    public int AutosaveMinutes { get; set; }

    public string AuthorOrUser => Author.Trim().Length > 0 ? Author.Trim() : Environment.UserName;

    public static AppSettings Load(string file)
    {
        if (!File.Exists(file)) return new AppSettings();
        try
        {
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(file)) ?? new AppSettings();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new AppSettings();
        }
    }

    public void Save(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temp = file + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this));
        File.Move(temp, file, true);
    }
}
