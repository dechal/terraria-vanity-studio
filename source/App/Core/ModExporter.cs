using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace VanityStudio.Core;

public sealed class ExportException(string message) : Exception(message);

public static class ModExporter
{
    public const string Marker = ".vanitystudio";
    public static readonly string[] Ingredients = ["(ไม่มีสูตรคราฟต์)", "Silk", "Wood", "DirtBlock", "Gel", "Cobweb", "Leather", "Feather", "IronBar", "GoldBar", "FallenStar"];
    public static readonly string[] Stations = ["(มือเปล่า)", "WorkBenches", "Loom", "Anvils", "Sawmill", "TinkerersWorkbench"];
    public static readonly string[] Rarities = ["White", "Blue", "Green", "Orange", "LightRed", "Pink", "LightPurple", "Lime", "Yellow", "Cyan", "Red", "Purple"];

    public const int WorkshopDescriptionLetters = 50;

    private static readonly string[] ReservedMods = ["Terraria", "ModLoader", "System", "Microsoft", "ReLogic", "Content"];
    private static readonly Layer[] Layers = [Layer.Head, Layer.Body, Layer.Legs];

    public static void Validate(VanityProject p)
    {
        if (!IsName(p.ModName) || ReservedMods.Contains(p.ModName))
            throw new ExportException("ชื่อ mod ต้องเป็นอังกฤษ/ตัวเลข ขึ้นต้นด้วยตัวพิมพ์ใหญ่ ไม่มีเว้นวรรค และไม่ใช่ชื่อสงวน เช่น MyVanityMod");
        if (!Regex.IsMatch(p.Version, @"^\d+(\.\d+){1,3}$"))
            throw new ExportException("เวอร์ชันต้องเป็นตัวเลขคั่นด้วยจุด เช่น 1.0");
        var classes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { p.ModName };
        foreach (var set in p.Sets)
        {
            if (!IsName(set.Name))
                throw new ExportException($"ชื่อชุด \"{set.Name}\" ต้องเป็นอังกฤษ/ตัวเลข ขึ้นต้นด้วยตัวพิมพ์ใหญ่ และไม่มีเว้นวรรค");
            foreach (var layer in Layers.Where(set.IsOn))
                if (!classes.Add(set.Name + layer))
                    throw new ExportException($"ชื่อ {set.Name}{layer} ซ้ำกัน ลองเปลี่ยนชื่อชุด");
        }
        if (classes.Count == 1) throw new ExportException("ยังไม่ได้เปิดใช้ชิ้นส่วนไหนเลย");
    }

    public static Dictionary<string, byte[]> Generate(VanityProject p, string defaultAuthor = "")
    {
        Validate(p);
        var files = new Dictionary<string, byte[]>();
        void Text(string path, string body) => files[path] = new UTF8Encoding(false).GetBytes(body.ReplaceLineEndings("\n"));

        Text("build.txt", $"displayName = {OneLine(p.DisplayName)}\nauthor = {OneLine(p.Author.Trim().Length > 0 ? p.Author : defaultAuthor)}\nversion = {p.Version}\n");
        Text("description.txt", p.Description);
        Text($"{p.ModName}.cs", $$"""
            using Terraria.ModLoader;

            namespace {{p.ModName}};

            public class {{p.ModName}} : Mod
            {
            }

            """);
        Text($"{p.ModName}.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <Import Project="..\tModLoader.targets" />
            </Project>

            """);
        files["icon.png"] = Imaging.ProjectIcon(p, Imaging.ModIconSize);
        files["icon_workshop.png"] = Imaging.ProjectIcon(p, Imaging.WorkshopIconSize);

        var hjson = new StringBuilder("Items: {\n");
        foreach (var set in p.Sets)
            foreach (var layer in Layers.Where(set.IsOn))
            {
                string name = set.Name + layer, dir = $"Items/{set.Name}/";
                Text($"{dir}{name}.cs", ItemCode(p.ModName, set, layer));
                files[$"{dir}{name}_{layer}.png"] = Imaging.SheetPng(set.Sheet(layer));
                var (px, w, h) = Imaging.Icon(set, layer);
                files[$"{dir}{name}.png"] = Imaging.Png(Imaging.Upscale(px, w, h, Imaging.GameScale), w * Imaging.GameScale, h * Imaging.GameScale);
                hjson.Append($"\t{name}: {{\n\t\tDisplayName: {Quote(set.DisplayName(layer))}\n\t\tTooltip: {Quote(set.Tooltip(layer))}\n\t}}\n");
            }
        Text($"Localization/en-US_Mods.{p.ModName}.hjson", hjson.Append("}\n").ToString());
        return files;
    }

    public static bool IsForeign(string folder) =>
        Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any() && !File.Exists(Path.Combine(folder, Marker));

    public static List<string> EditedByHand(string folder)
    {
        return ReadMarker(folder)
            .Where(e => e.Key.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            .Where(e => File.Exists(Path.Combine(folder, e.Key)) && Hash(File.ReadAllBytes(Path.Combine(folder, e.Key))) != e.Value)
            .Select(e => e.Key).ToList();
    }

    public static void Write(VanityProject p, string folder, string defaultAuthor = "")
    {
        var files = Generate(p, defaultAuthor);
        if (IsForeign(folder))
            throw new ExportException($"โฟลเดอร์ {folder} มี mod อื่นอยู่แล้ว โปรแกรมจะไม่เขียนทับ ลองเปลี่ยนชื่อ mod");
        Directory.CreateDirectory(folder);
        foreach (var old in ReadMarker(folder).Keys.Except(files.Keys))
        {
            var path = Path.GetFullPath(Path.Combine(folder, old));
            if (path.StartsWith(Path.GetFullPath(folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) File.Delete(path);
        }
        File.WriteAllText(Path.Combine(folder, Marker), JsonSerializer.Serialize(files.ToDictionary(f => f.Key, f => Hash(f.Value))));
        foreach (var (name, data) in files)
        {
            var path = Path.Combine(folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, data);
        }
    }

    private static Dictionary<string, string> ReadMarker(string folder)
    {
        var path = Path.Combine(folder, Marker);
        return File.Exists(path) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? [] : [];
    }

    private static string ItemCode(string mod, VanitySet set, Layer layer)
    {
        string name = set.Name + layer;
        var flags = Flags(set, layer).Select(f => $"        ArmorIDs.{f};").ToList();
        string statics = flags.Count == 0 ? "" : $$"""
                public override void SetStaticDefaults()
                {
            {{string.Join("\n", flags)}}
                }


            """;
        bool craft = Ingredients.Skip(1).Contains(set.Ingredient);
        string tile = Stations.Skip(1).Contains(set.Station) ? $"\n            .AddTile(TileID.{set.Station})" : "";
        string recipe = !craft ? "" : $$"""


                public override void AddRecipes()
                {
                    CreateRecipe()
                        .AddIngredient(ItemID.{{set.Ingredient}}, {{Math.Clamp(set.IngredientCount, 1, 999)}}){{tile}}
                        .Register();
                }
            """;
        string rarity = Rarities.Contains(set.Rarity) ? set.Rarity : "White";
        return $$"""
            using Terraria;
            using Terraria.ID;
            using Terraria.ModLoader;

            namespace {{mod}}.Items.{{set.Name}};

            [AutoloadEquip(EquipType.{{layer}})]
            public class {{name}} : ModItem
            {
            {{statics}}    public override void SetDefaults()
                {
                    Item.width = 20;
                    Item.height = 20;
                    Item.rare = ItemRarityID.{{rarity}};
                    Item.value = Item.sellPrice(silver: 10);
                    Item.vanity = true;
                }{{recipe}}
            }

            """;
    }

    private static IEnumerable<string> Flags(VanitySet set, Layer layer)
    {
        switch (layer)
        {
            case Layer.Head:
                if (set.Hair == HairMode.HideHead) yield return "Head.Sets.DrawHead[Item.headSlot] = false";
                if (set.Hair == HairMode.FullHair) yield return "Head.Sets.DrawFullHair[Item.headSlot] = true";
                if (set.Hair == HairMode.HatHair) yield return "Head.Sets.DrawHatHair[Item.headSlot] = true";
                break;
            case Layer.Body:
                yield return $"Body.Sets.HidesHands[Item.bodySlot] = {(set.ShowHands ? "false" : "true")}";
                if (set.HideTopSkin) yield return "Body.Sets.HidesTopSkin[Item.bodySlot] = true";
                break;
            default:
                if (set.HideLegSkin) yield return "Legs.Sets.HidesBottomSkin[Item.legSlot] = true";
                break;
        }
    }

    private static bool IsName(string s) => Regex.IsMatch(s, "^[A-Z][A-Za-z0-9]{1,49}$");

    private static string OneLine(string s) => s.ReplaceLineEndings(" ").Trim();

    private static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").ReplaceLineEndings("\\n") + "\"";

    private static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data));
}
