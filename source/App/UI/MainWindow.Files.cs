using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using VanityStudio.Core;
using Path = System.IO.Path;

namespace VanityStudio.UI;

public partial class MainWindow
{
    private void SaveLibrary()
    {
        Guarded(library.Save);
        ShowColorPlace();
        QueueSettingsSync();
    }

    private void UseSettings()
    {
        Canvas.SetBackground(settings.Canvas);
        autosave.Stop();
        if (settings.AutosaveMinutes > 0)
        {
            autosave.Interval = TimeSpan.FromMinutes(settings.AutosaveMinutes);
            autosave.Start();
        }
        ShowAuthorNote();
    }

    private void OnSettings(object sender, RoutedEventArgs e)
    {
        CommitFocus();
        var window = new SettingsWindow(settings, paths, settings.ProjectFolder ?? ProjectFolder, drive.Enabled) { Owner = this };
        if (window.ShowDialog() != true) return;
        Guarded(() => settings.Save(SettingsPath));
        UseSettings();
        Say("บันทึกการตั้งค่าแล้ว");
        if (window.DriveOn != drive.Enabled) SetDrive(window.DriveOn);
    }

    private void Autosave()
    {
        if (Canvas.IsDrawing || project.ToJson() == savedJson) return;
        try
        {
            if (projectPath is null)
            {
                Directory.CreateDirectory(DataFolder);
                project.Save(RecoveryPath);
                return;
            }
            autosaving = true;
            WriteProject(projectPath, $"บันทึกอัตโนมัติแล้ว {DateTime.Now:HH:mm}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Say($"บันทึกอัตโนมัติไม่สำเร็จ: {ex.Message}");
        }
        finally
        {
            autosaving = false;
        }
    }

    private void OfferRecovery()
    {
        if (!File.Exists(RecoveryPath)) return;
        try
        {
            var found = VanityProject.Load(RecoveryPath);
            if (Ask("พบงานที่ยังไม่ได้บันทึกจากครั้งก่อน เปิดต่อไหม?"))
            {
                LoadProject(found, null);
                savedJson = "";
                return;
            }
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Say($"อ่านงานสำรองไม่ได้: {ex.Message}");
        }
        DropRecovery();
    }

    private static void DropRecovery()
    {
        try
        {
            File.Delete(RecoveryPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine(ex.Message);
        }
    }

    private void ShowAuthorNote()
    {
        var name = AuthorBox.Text.Trim();
        AuthorNote.Text = name.Length > 0 ? "ใช้ชื่อนี้เฉพาะโปรเจกต์นี้" : $"เว้นว่างอยู่ จะใช้ชื่อจากหน้าตั้งค่า: {settings.AuthorOrUser}";
        AuthorDefault.Visibility = Shown(name.Length > 0 && name != settings.AuthorOrUser);
    }

    private void OnAuthorText(object sender, TextChangedEventArgs e) => ShowAuthorNote();

    private void OnAuthorDefault(object sender, RoutedEventArgs e)
    {
        settings.Author = AuthorBox.Text.Trim();
        Guarded(() => settings.Save(SettingsPath));
        ShowAuthorNote();
        Say($"ตั้งชื่อผู้สร้างเริ่มต้นเป็น {settings.Author} แล้ว");
    }

    private void QueueSettingsSync()
    {
        settingsSync.Stop();
        settingsSync.Start();
    }

    private void SyncSettings()
    {
        settingsSync.Stop();
        var colors = SyncFile(LibraryPath, LibraryName, "คลังสี", json => JsonSerializer.Deserialize<List<ColorSet>>(json));
        if (colors == SyncResult.Received)
        {
            Guarded(() => library.Load());
            Library.Show(library);
            ShowColorPlace();
        }
        var character = SyncFile(LookPath, "look.json", "ตัวละคร", json => JsonSerializer.Deserialize<CharacterLook>(json));
        if (character != SyncResult.Received) return;
        look.CopyFrom(LookStore.Load(LookPath));
        look.Hair = Math.Clamp(look.Hair, 1, renderer.HairCount);
        Check(GenderPanel, look.Male);
        RefreshAll();
    }

    private void SyncProject()
    {
        if (projectPath is not { } path) return;
        var name = Path.GetFileName(path);
        if (SyncFile(path, name, $"โปรเจกต์ {name} ", json => VanityProject.FromJson(json)) == SyncResult.Received)
            LoadProject(VanityProject.Load(path), path);
    }

    private SyncResult? SyncFile(string path, string name, string title, Action<string> validate)
    {
        try
        {
            var result = drive.Sync(path, name, conflict => AskSync(title, conflict), validate);
            if (result == SyncResult.Later) unsynced[path] = $"{title.Trim()} ยังไม่ sync";
            else unsynced.Remove(path);
            ShowDriveStatus(result);
            return result;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            unsynced[path] = DriveStatus.Text = $"{title.Trim()} sync ไม่สำเร็จ";
            Say($"Sync ไม่สำเร็จ งานในเครื่องยังอยู่ครบ: {ex.Message}");
            return null;
        }
    }

    private void ShowDriveStatus(SyncResult result) => DriveStatus.Text = result switch
    {
        SyncResult.Off => "",
        SyncResult.NoDrive => "ไม่พบ Google Drive ในเครื่อง",
        _ when unsynced.Count > 0 => unsynced.Values.First(),
        SyncResult.Nothing => DriveStatus.Text,
        _ => $"ตรงกับโฟลเดอร์ Drive แล้ว {DateTime.Now:HH:mm}",
    };

    private void WriteExports(string title, string folder, IReadOnlyList<(string Name, Func<byte[]> Data)> files)
    {
        foreach (var (name, data) in files) File.WriteAllBytes(Path.Combine(folder, name), data());
        Say($"{title}แล้ว {files.Count} ไฟล์: {folder}{SendExports([.. files.Select(f => Path.Combine(folder, f.Name))])}");
    }

    private string SendExports(IReadOnlyList<string> files)
    {
        var name = projectPath is { } path ? Path.GetFileNameWithoutExtension(path) : project.ModName;
        name = string.Concat(name.Split(Path.GetInvalidFileNameChars())).Trim('.', ' ');
        var target = Path.Combine(DriveSync.ExportFolder, name.Length > 0 ? name : UnnamedExports);
        try
        {
            var result = files.Select(f => drive.Upload(f, Path.Combine(target, Path.GetFileName(f)))).ToList().Last();
            unsynced.Remove(DriveSync.ExportFolder);
            ShowDriveStatus(result);
            return result switch
            {
                SyncResult.Off => "",
                SyncResult.NoDrive => " แต่ไม่พบ Google Drive จึงยังไม่ได้ส่งขึ้น",
                _ => $" และส่งไปที่ Drive แล้ว: {DriveSync.FolderName}\\{target}",
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            unsynced[DriveSync.ExportFolder] = DriveStatus.Text = "ไฟล์ export ส่งขึ้น Drive ไม่สำเร็จ";
            return $" แต่ส่งขึ้น Drive ไม่สำเร็จ: {ex.Message}";
        }
    }

    private SyncChoice AskSync(string title, SyncConflict conflict)
    {
        if (autosaving) return SyncChoice.Later;
        if (Chooser is { } chooser) return chooser(conflict);
        var window = new SyncWindow(title, conflict) { Owner = this };
        window.ShowDialog();
        return window.Choice;
    }

    public static Func<SyncConflict, SyncChoice>? Chooser { get; set; }

    private void SetDrive(bool on)
    {
        Guarded(() => drive.Enabled = on);
        SyncSettings();
        SyncProject();
    }

    private void OnOpenFromDrive(object sender, RoutedEventArgs e)
    {
        if (drive.Folder is not { } folder)
        {
            Say("ไม่พบ Google Drive ในเครื่อง ลองเปิดโปรแกรม Google Drive ก่อน");
            return;
        }
        if (!Directory.Exists(folder))
        {
            Say("ยังไม่มีโปรเจกต์ใน Drive กดบันทึกโปรเจกต์ก่อนหนึ่งครั้ง");
            return;
        }
        PickProject(folder);
    }

    private void PickProject(string? folder)
    {
        if (!ConfirmDiscard()) return;
        var dialog = new OpenFileDialog { Filter = $"Vanity Studio|*{VanityProject.Extension}", InitialDirectory = folder ?? Existing(settings.ProjectFolder) };
        if (dialog.ShowDialog(this) == true) Guarded(() => OpenProject(dialog.FileName));
    }

    private void OpenProject(string path)
    {
        if (drive.Enabled && drive.IsInside(path))
        {
            var name = Path.GetFileName(path);
            var local = drive.LocalCopyOf(name) ?? Path.Combine(settings.ProjectFolder ?? ProjectFolder, name);
            if (!File.Exists(local) && SyncFile(local, name, name, json => VanityProject.FromJson(json)) != SyncResult.Received) return;
            path = local;
        }
        LoadProject(VanityProject.Load(path), path);
        Say($"เปิดแล้ว: {path}");
        SyncProject();
    }

    private void OnAddSet(object sender, RoutedEventArgs e)
    {
        int n = 2;
        while (project.Sets.Any(s => s.Name == $"Vanity{n}")) n++;
        project.Sets.Add(Templates.Starter($"Vanity{n}"));
        ReloadSets(project.Sets.Count - 1);
    }

    private void OnRemoveSet(object sender, RoutedEventArgs e)
    {
        if (project.Sets.Count == 1)
        {
            Say("ต้องมีอย่างน้อยหนึ่งชุด");
            return;
        }
        if (!Ask($"ลบชุด {Current.Name} ออกจากโปรเจกต์? ย้อนกลับไม่ได้")) return;
        var gone = Current;
        undo.RemoveAll(m => m.Set == gone);
        redo.RemoveAll(m => m.Set == gone);
        project.Sets.Remove(gone);
        ReloadSets(0);
    }

    private bool ConfirmDiscard()
    {
        CommitFocus();
        if (project is null || project.ToJson() == savedJson) return true;
        var answer = MessageBox.Show(this, "บันทึกงานที่แก้ไว้ก่อนไหม?", AppTitle, MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        return answer == MessageBoxResult.No || (answer == MessageBoxResult.Yes && SaveProject());
    }

    private void CommitFocus()
    {
        if (Keyboard.FocusedElement is TextBox box) box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    }

    private bool SaveProject()
    {
        CommitFocus();
        if (projectPath is null)
        {
            var dialog = new SaveFileDialog { Filter = $"Vanity Studio|*{VanityProject.Extension}", FileName = project.ModName, InitialDirectory = Existing(settings.ProjectFolder) };
            if (dialog.ShowDialog(this) != true) return false;
            projectPath = dialog.FileName;
        }
        WriteProject(projectPath, $"บันทึกแล้ว: {projectPath}");
        return true;
    }

    private void WriteProject(string path, string message)
    {
        project.Save(path);
        savedJson = project.ToJson();
        DropRecovery();
        Title = $"{Path.GetFileName(path)} - {AppTitle}";
        Say(message);
        SyncProject();
    }

    private static string? Existing(string? folder) => Directory.Exists(folder) ? folder : null;

    private void OnSave(object sender, RoutedEventArgs e) => SaveProject();

    private void OnNew(object sender, RoutedEventArgs e)
    {
        if (ConfirmDiscard()) LoadProject(NewProject(), null);
    }

    private void OnOpen(object sender, RoutedEventArgs e) => PickProject(null);
}
