using System.IO;
using System.Text.Json;

namespace VanityStudio.Core;

public sealed class ColorGroup
{
    public string Name { get; set; } = "";
    public List<uint> Colors { get; set; } = [];
    public Dictionary<uint, string> Notes { get; set; } = [];

    public string NoteOf(uint color) => Notes.GetValueOrDefault(color, "");

    public bool Put(uint color, string note)
    {
        bool added = !Colors.Contains(color);
        if (added) Colors.Add(color);
        if (note.Length > 0) Notes[color] = note;
        return added;
    }

    public void Describe(uint color, string note)
    {
        if (note.Length > 0) Notes[color] = note;
        else Notes.Remove(color);
    }

    public void Remove(uint color)
    {
        Colors.Remove(color);
        Notes.Remove(color);
    }

    public void SortByLight() => Colors = [.. Colors.OrderBy(c => Argb.R(Argb.Grey(c)))];
}

public sealed class ColorSet
{
    public string Name { get; set; } = "";
    public List<ColorGroup> Groups { get; set; } = [];

    public ColorGroup Group(string name)
    {
        var found = Groups.FirstOrDefault(g => g.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (found is null) Groups.Add(found = new ColorGroup { Name = name });
        return found;
    }
}

public sealed class ColorLibrary(string file, string? oldFile = null)
{
    public const string FirstGroup = "ทั่วไป";
    private const double ToneStep = 0.12;

    private sealed record OldPalette(string Name, List<uint> Colors, Dictionary<uint, string>? Notes);

    public List<ColorSet> Items { get; private set; } = [];

    public string? Load()
    {
        if (File.Exists(file)) return Read<List<ColorSet>>(file, sets => Items = sets);
        if (oldFile is null || !File.Exists(oldFile)) return null;
        var broken = Read<List<OldPalette>>(oldFile, old => Items = [.. old.Select(p => new ColorSet
        {
            Name = p.Name,
            Groups = [new ColorGroup { Name = FirstGroup, Colors = p.Colors, Notes = p.Notes ?? [] }],
        })]);
        if (broken is null) Save();
        return broken;
    }

    public ColorSet Set(string name)
    {
        var found = Items.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (found is null) Items.Add(found = new ColorSet { Name = name });
        return found;
    }

    public string FreeName()
    {
        int n = 1;
        while (Items.Any(s => s.Name == $"ชุดสี {n}")) n++;
        return $"ชุดสี {n}";
    }

    public IEnumerable<(ColorSet Set, ColorGroup Group)> WhereIs(uint color) =>
        Items.SelectMany(s => s.Groups.Where(g => g.Colors.Contains(color)).Select(g => (s, g)));

    public static List<uint> Tones(uint color) =>
        [.. new[] { -2, -1, 0, 1, 2 }.Select(i => i == 0 ? color : Argb.Shade(color, i * ToneStep)).Distinct()];

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temp = file + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(Items));
        File.Move(temp, file, true);
    }

    private static string? Read<T>(string path, Action<T> use)
    {
        try
        {
            if (JsonSerializer.Deserialize<T>(File.ReadAllText(path)) is { } data) use(data);
            return null;
        }
        catch (JsonException)
        {
            var kept = $"{path}.{DateTime.Now:yyyyMMddHHmmss}.broken";
            File.Move(path, kept);
            return kept;
        }
    }
}
