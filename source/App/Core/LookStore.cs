using System.IO;
using System.Text.Json;

namespace VanityStudio.Core;

public static class LookStore
{
    public static CharacterLook Load(string file)
    {
        if (!File.Exists(file)) return new CharacterLook();
        try
        {
            return JsonSerializer.Deserialize<CharacterLook>(File.ReadAllText(file)) ?? new CharacterLook();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new CharacterLook();
        }
    }

    public static void Save(string file, CharacterLook look)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temp = file + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(look));
        File.Move(temp, file, true);
    }
}
