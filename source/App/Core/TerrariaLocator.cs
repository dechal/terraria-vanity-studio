using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace VanityStudio.Core;

public sealed record GamePaths(string Terraria, string TModLoader)
{
    public string Images => Path.Combine(Terraria, "Content", "Images");
    public string FnaDll => Directory.EnumerateFiles(Path.Combine(TModLoader, "Libraries"), "FNA.dll", SearchOption.AllDirectories).First();
    public string SaveDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games", "Terraria", "tModLoader");
    public string ModSources => Path.Combine(SaveDir, "ModSources");
    public string Mods => Path.Combine(SaveDir, "Mods");
}

public static class TerrariaLocator
{
    public static GamePaths? Find()
    {
        var common = Libraries().Select(l => Path.Combine(l, "steamapps", "common")).ToList();
        var terraria = common.Select(c => Path.Combine(c, "Terraria")).FirstOrDefault(IsTerraria);
        var tml = common.Select(c => Path.Combine(c, "tModLoader")).FirstOrDefault(IsTModLoader);
        return terraria is null || tml is null ? null : new GamePaths(terraria, tml);
    }

    public static bool IsTerraria(string dir) => File.Exists(Path.Combine(dir, "Content", "Images", "Player_0_0.xnb"));

    public static bool IsTModLoader(string dir) => File.Exists(Path.Combine(dir, "tModLoader.dll"));

    private static IEnumerable<string> Libraries()
    {
        if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) is not string steam) yield break;
        steam = Path.GetFullPath(steam);
        yield return steam;
        var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(vdf)) yield break;
        foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"(.+?)\""))
            yield return m.Groups[1].Value.Replace(@"\\", @"\");
    }
}
