using System.Collections;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VanityStudio.Core;

public sealed class VanitySet : INotifyPropertyChanged
{
    private string name = "MyVanity";

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Name
    {
        get => name;
        set
        {
            name = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
        }
    }

    public bool HeadOn { get; set; } = true;
    public bool BodyOn { get; set; } = true;
    public bool LegsOn { get; set; } = true;
    public string HeadName { get; set; } = "My Hood";
    public string BodyName { get; set; } = "My Hoodie";
    public string LegsName { get; set; } = "My Pants";
    public string HeadTooltip { get; set; } = "";
    public string BodyTooltip { get; set; } = "";
    public string LegsTooltip { get; set; } = "";
    public HairMode Hair { get; set; } = HairMode.HatHair;
    public bool ShowHands { get; set; } = true;
    public bool HideTopSkin { get; set; }
    public bool HideLegSkin { get; set; }
    public LegStyle LegStyle { get; set; } = LegStyle.Pants;
    public bool? LegAuto { get; set; }

    [JsonIgnore]
    public LegStyle LegChoice
    {
        get => LegAuto == false ? LegStyle : LegStyle.Auto;
        set
        {
            LegAuto = value == LegStyle.Auto;
            if (value != LegStyle.Auto) LegStyle = value;
        }
    }

    public string Ingredient { get; set; } = "Silk";
    public int IngredientCount { get; set; } = 10;
    public string Station { get; set; } = "Loom";
    public string Rarity { get; set; } = "Blue";

    [JsonConverter(typeof(SheetConverter))] public Sheet Head { get; set; } = new(Layer.Head);
    [JsonConverter(typeof(SheetConverter))] public Sheet Body { get; set; } = new(Layer.Body);
    [JsonConverter(typeof(SheetConverter))] public Sheet Legs { get; set; } = new(Layer.Legs);

    public Sheet Sheet(Layer layer) => layer switch { Layer.Head => Head, Layer.Body => Body, _ => Legs };

    public bool IsOn(Layer layer) => layer switch { Layer.Head => HeadOn, Layer.Body => BodyOn, _ => LegsOn };

    public string DisplayName(Layer layer) => layer switch { Layer.Head => HeadName, Layer.Body => BodyName, _ => LegsName };

    public string Tooltip(Layer layer) => layer switch { Layer.Head => HeadTooltip, Layer.Body => BodyTooltip, _ => LegsTooltip };
}

public sealed class VanityProject
{
    public const string Extension = ".tvs";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public string ModName { get; set; } = "MyVanityMod";
    public string DisplayName { get; set; } = "My Vanity Mod";
    public string Author { get; set; } = "Me";
    public string Version { get; set; } = "1.0";
    public string Description { get; set; } = "A vanity set with matching head, body and leg pieces, made with Terraria Vanity Studio.";
    public string? IconPng { get; set; }
    public List<VanitySet> Sets { get; set; } = [];

    public string ToJson()
    {
        foreach (var set in Sets) set.LegAuto ??= true;
        return JsonSerializer.Serialize(this, Json);
    }

    public static VanityProject FromJson(string json)
    {
        var project = JsonSerializer.Deserialize<VanityProject>(json, Json) ?? throw new InvalidDataException("empty project");
        if (project.Sets.Count == 0) throw new InvalidDataException("project has no vanity set");
        foreach (var set in project.Sets) set.LegAuto ??= set.LegStyle == LegStyle.Pants;
        return project;
    }

    public void Save(string path)
    {
        var temp = path + ".tmp";
        File.WriteAllText(temp, ToJson());
        File.Move(temp, path, true);
    }

    public static VanityProject Load(string path) => FromJson(File.ReadAllText(path));
}

public sealed class SheetConverter : JsonConverter<Sheet>
{
    private sealed record Data(Layer Layer, string Pixels, int[] Custom, string? Own = null);

    public override Sheet Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        var d = JsonSerializer.Deserialize<Data>(ref reader, options) ?? throw new JsonException("missing sheet");
        var sheet = new Sheet(d.Layer);
        var bytes = Convert.FromBase64String(d.Pixels);
        if (bytes.Length != sheet.Pixels.Length * 4) throw new JsonException("sheet has the wrong size");
        MemoryMarshal.Cast<byte, uint>(bytes).CopyTo(sheet.Pixels);
        if (d.Own is not null)
        {
            var bits = new BitArray(Convert.FromBase64String(d.Own));
            if (bits.Length < sheet.Own.Length) throw new JsonException("sheet has the wrong size");
            for (int i = 0; i < sheet.Own.Length; i++) sheet.Own[i] = bits[i];
            return sheet;
        }
        foreach (var c in sheet.Cells().Where((_, i) => d.Custom.Contains(i))) sheet.Freeze(c);
        return sheet;
    }

    public override void Write(Utf8JsonWriter writer, Sheet value, JsonSerializerOptions options)
    {
        var pixels = Convert.ToBase64String(MemoryMarshal.AsBytes(value.Pixels.AsSpan()));
        var frames = value.Custom;
        var custom = Enumerable.Range(0, frames.Length).Where(i => frames[i]).ToArray();
        var own = new byte[(value.Own.Length + 7) / 8];
        new BitArray(value.Own).CopyTo(own, 0);
        JsonSerializer.Serialize(writer, new Data(value.Layer, pixels, custom, Convert.ToBase64String(own)), options);
    }
}
