using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace VanityStudio.Core;

public enum SyncChoice { Local, Drive, Later }

public enum SyncResult { Off, NoDrive, Nothing, Same, Sent, Received, Later }

public sealed record SyncConflict(string Name, DateTime LocalTime, DateTime DriveTime);

public sealed class DriveSync
{
    public const string FolderName = "Terraria Vanity Studio";
    public const string ExportFolder = "Exports";

    private static readonly string[] RootNames = ["My Drive", "ไดรฟ์ของฉัน"];

    private sealed record Link(string Name, string Hash);

    private sealed class State
    {
        public bool Enabled { get; set; } = true;
        public Dictionary<string, Link> Links { get; set; } = [];
    }

    private readonly string stateFile;
    private readonly string backupFolder;
    private readonly Func<string?> findRoot;
    private readonly State state;

    public DriveSync(string dataFolder, Func<string?> findRoot)
    {
        stateFile = Path.Combine(dataFolder, "sync.json");
        backupFolder = Path.Combine(dataFolder, "backup");
        this.findRoot = findRoot;
        state = LoadState();
    }

    public bool Enabled
    {
        get => state.Enabled;
        set
        {
            state.Enabled = value;
            SaveState();
        }
    }

    public string? Folder => findRoot() is { } root ? Path.Combine(root, FolderName) : null;

    public static string? FindMyDrive()
    {
        var homes = DriveInfo.GetDrives().Where(d => d.IsReady && d.VolumeLabel.StartsWith("Google Drive", StringComparison.OrdinalIgnoreCase))
            .Select(d => d.RootDirectory.FullName).Append(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        return homes.SelectMany(h => RootNames.Select(n => Path.Combine(h, n))).FirstOrDefault(Directory.Exists);
    }

    public bool IsInside(string path) =>
        Folder is { } folder && Path.GetFullPath(path).StartsWith(Path.GetFullPath(folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    public string? LocalCopyOf(string name) =>
        state.Links.Where(l => l.Value.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && File.Exists(l.Key)).Select(l => l.Key).FirstOrDefault();

    public SyncResult Sync(string local, string name, Func<SyncConflict, SyncChoice> choose, Action<string> validate)
    {
        if (!Enabled) return SyncResult.Off;
        if (Folder is not { } folder) return SyncResult.NoDrive;
        local = Path.GetFullPath(local);
        var remote = Path.Combine(folder, name);
        if (local.Equals(Path.GetFullPath(remote), StringComparison.OrdinalIgnoreCase)) return SyncResult.Same;

        byte[]? mine = Read(local), theirs = Read(remote);
        if (mine is null && theirs is null) return SyncResult.Nothing;
        if (theirs is null) return Send(local, name, mine!, folder);
        if (mine is null) return Receive(local, name, theirs, validate);
        if (Hash(mine) == Hash(theirs))
        {
            Remember(local, name, mine);
            return SyncResult.Same;
        }
        bool untouched = state.Links.TryGetValue(local, out var link) && link.Name == name && link.Hash == Hash(theirs);
        if (untouched) return Send(local, name, mine, folder);

        switch (choose(new SyncConflict(name, File.GetLastWriteTime(local), File.GetLastWriteTime(remote))))
        {
            case SyncChoice.Local:
                Backup(name, theirs);
                return Send(local, name, mine, folder);
            case SyncChoice.Drive:
                Backup(name, mine);
                return Receive(local, name, theirs, validate);
            default:
                return SyncResult.Later;
        }
    }

    public SyncResult Upload(string local, string name)
    {
        if (!Enabled) return SyncResult.Off;
        if (Folder is not { } folder) return SyncResult.NoDrive;
        local = Path.GetFullPath(local);
        var remote = Path.GetFullPath(Path.Combine(folder, name));
        if (local.Equals(remote, StringComparison.OrdinalIgnoreCase)) return SyncResult.Same;
        var data = File.ReadAllBytes(local);
        if (Read(remote) is { } theirs)
        {
            var old = Hash(theirs);
            if (old == Hash(data))
            {
                Remember(local, name, data);
                return SyncResult.Same;
            }
            if (!state.Links.TryGetValue(local, out var link) || link.Name != name || link.Hash != old) Backup(name, theirs);
        }
        return Send(local, name, data, folder);
    }

    private SyncResult Send(string local, string name, byte[] data, string folder)
    {
        var remote = Path.Combine(folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(remote)!);
        File.WriteAllBytes(remote, data);
        Remember(local, name, data);
        return SyncResult.Sent;
    }

    private SyncResult Receive(string local, string name, byte[] data, Action<string> validate)
    {
        try
        {
            using var reader = new StreamReader(new MemoryStream(data));
            validate(reader.ReadToEnd());
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidDataException)
        {
            throw new InvalidDataException($"ไฟล์ {name} ใน Drive อ่านไม่ได้ จึงไม่ได้เอามาใช้");
        }
        Directory.CreateDirectory(Path.GetDirectoryName(local)!);
        var temp = local + ".tmp";
        File.WriteAllBytes(temp, data);
        File.Move(temp, local, true);
        Remember(local, name, data);
        return SyncResult.Received;
    }

    private void Backup(string name, byte[] data)
    {
        Directory.CreateDirectory(backupFolder);
        File.WriteAllBytes(Path.Combine(backupFolder, $"{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Path.GetFileName(name)}"), data);
    }

    private void Remember(string local, string name, byte[] data)
    {
        var link = new Link(name, Hash(data));
        if (state.Links.TryGetValue(local, out var old) && old == link) return;
        state.Links[local] = link;
        SaveState();
    }

    private State LoadState()
    {
        if (!File.Exists(stateFile)) return new State();
        try
        {
            var loaded = JsonSerializer.Deserialize<State>(File.ReadAllText(stateFile)) ?? new State();
            loaded.Links = new Dictionary<string, Link>(loaded.Links, StringComparer.OrdinalIgnoreCase);
            return loaded;
        }
        catch (JsonException)
        {
            return new State();
        }
    }

    private void SaveState()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(stateFile)!);
        var temp = stateFile + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(state));
        File.Move(temp, stateFile, true);
    }

    private static byte[]? Read(string path) => File.Exists(path) ? File.ReadAllBytes(path) : null;

    private static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data));
}
