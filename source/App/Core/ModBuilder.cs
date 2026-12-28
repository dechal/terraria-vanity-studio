using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace VanityStudio.Core;

public sealed record BuildResult(bool Ok, string? TmodPath, string Log);

public static class ModBuilder
{
    private const int MaxAttempts = 2;
    private const int InstallTries = 10;
    private const int SignatureBytes = 256;
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan InstallPause = TimeSpan.FromMilliseconds(300);

    public static async Task<BuildResult> Build(GamePaths paths, string sourceFolder, string saveDir, Action<string> onLine)
    {
        var tmod = Path.Combine(saveDir, "Mods", Path.GetFileName(sourceFolder) + ".tmod");
        var log = new StringBuilder();
        void Line(string text)
        {
            lock (log) log.AppendLine(text);
            onLine(text);
        }
        for (int attempt = 1; ; attempt++)
        {
            if (File.Exists(tmod)) File.Delete(tmod);
            var (code, explained) = await Run(paths, sourceFolder, saveDir, Line);
            if (IsComplete(tmod))
            {
                if (code != 0) Line($"tModLoader ปิดตัวด้วยรหัส {code} แต่ไฟล์ mod สมบูรณ์ จึงใช้ต่อได้");
                return new BuildResult(true, tmod, log.ToString());
            }
            if (explained || attempt == MaxAttempts)
            {
                if (!explained) Line($"tModLoader ปิดตัวด้วยรหัส {code} โดยไม่ได้สร้างไฟล์ mod และไม่ได้บอกสาเหตุ");
                return new BuildResult(false, null, log.ToString());
            }
            Line($"tModLoader ปิดตัวด้วยรหัส {code} โดยไม่ได้สร้างไฟล์ mod กำลังลองใหม่");
        }
    }

    public static async Task Install(string tmod, string modsFolder)
    {
        Directory.CreateDirectory(modsFolder);
        var target = Path.Combine(modsFolder, Path.GetFileName(tmod));
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                File.Copy(tmod, target, true);
                break;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == InstallTries)
                    throw new ExportException($"Build ผ่านแล้ว แต่วางไฟล์ลงโฟลเดอร์ Mods ไม่ได้ เพราะมีโปรแกรมอื่นใช้ไฟล์อยู่ ลองปิดเกมแล้วกดอีกครั้ง\n\n{ex.Message}");
                await Task.Delay(InstallPause);
            }
        }
        if (!IsComplete(target)) throw new ExportException($"ไฟล์ที่วางใน Mods ไม่สมบูรณ์ ลองกดอีกครั้ง: {target}");
    }

    public static bool Enable(string modsFolder, string mod)
    {
        var file = Path.Combine(modsFolder, "enabled.json");
        try
        {
            var enabled = File.Exists(file) ? JsonSerializer.Deserialize<List<string>>(File.ReadAllText(file)) ?? [] : [];
            if (enabled.Contains(mod)) return true;
            enabled.Add(mod);
            var temp = file + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(enabled, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, file, true);
            return true;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static bool IsComplete(string tmod)
    {
        if (!File.Exists(tmod)) return false;
        try
        {
            using var reader = new BinaryReader(File.OpenRead(tmod));
            if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "TMOD") return false;
            reader.ReadString();
            var hash = reader.ReadBytes(SHA1.HashSizeInBytes);
            reader.ReadBytes(SignatureBytes);
            reader.ReadInt32();
            return SHA1.HashData(reader.BaseStream).SequenceEqual(hash);
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static async Task<(int Code, bool Explained)> Run(GamePaths paths, string sourceFolder, string saveDir, Action<string> line)
    {
        var bundled = Path.Combine(paths.TModLoader, "dotnet", "dotnet.exe");
        var info = new ProcessStartInfo(File.Exists(bundled) ? bundled : "dotnet")
        {
            WorkingDirectory = paths.TModLoader,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = true,
            UseShellExecute = false,
        };
        foreach (var arg in new[] { "tModLoader.dll", "-server", "-build", sourceFolder, "-tmlsavedirectory", saveDir }) info.ArgumentList.Add(arg);

        bool explained = false;
        using var process = new Process { StartInfo = info };
        process.OutputDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data)) line(e.Data);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(e.Data)) return;
            explained = true;
            line(e.Data);
        };
        process.Start();
        process.StandardInput.Close();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        using var cts = new CancellationTokenSource(Timeout);
        try
        {
            await process.WaitForExitAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(true);
            line("Build ใช้เวลานานเกินไปจึงถูกยกเลิก");
            return (-1, true);
        }
        return (process.ExitCode, explained);
    }
}
