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
    private void OnImportPng(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "PNG|*.png", Title = $"นำเข้า sprite sheet {LayerNames[layer]}" };
        if (dialog.ShowDialog(this) != true) return;
        var imported = new Sheet(layer);
        Imaging.ImportPng(dialog.FileName, imported);
        Remember();
        ActiveSheet.CopyFrom(imported);
        RefreshAll();
        Say("นำเข้าแล้ว ทุกเฟรมถูกตั้งเป็นแบบวาดเอง");
    }

    private void OnExportPng(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "เลือกโฟลเดอร์สำหรับ sprite sheet", InitialDirectory = Existing(settings.ExportFolder) };
        if (dialog.ShowDialog(this) != true) return;
        CommitFocus();
        var files = Enum.GetValues<Layer>().Where(Current.IsOn)
            .Select(l => ($"{Current.Name}{l}_{l}.png", (Func<byte[]>)(() => Imaging.SheetPng(Current.Sheet(l))))).ToList();
        if (files.Count == 0)
        {
            Say("ชุดนี้ไม่ได้เปิดใช้ชิ้นไหนเลย จึงไม่มีภาพให้ export");
            return;
        }
        var existing = files.Select(f => f.Item1).Where(n => File.Exists(Path.Combine(dialog.FolderName, n))).ToList();
        if (existing.Count > 0 && !Ask($"มีไฟล์ {string.Join(", ", existing)} อยู่แล้ว เขียนทับไหม?")) return;
        Guarded(() => WriteExports("Export PNG ", dialog.FolderName, files));
    }

    private void OnExportActions(object sender, RoutedEventArgs e)
    {
        CommitFocus();
        var options = new ActionWindow(color, settings) { Owner = this };
        if (options.ShowDialog() != true) return;
        var folder = new OpenFolderDialog { Title = "เลือกโฟลเดอร์สำหรับ GIF / ภาพท่า", InitialDirectory = Existing(settings.ExportFolder) };
        if (folder.ShowDialog(this) != true) return;
        Guarded(() =>
        {
            var files = ActionExporter.Files(renderer, Current, look, PreviewFlip.ScaleX < 0, options.Options);
            var existing = files.Select(f => f.Name).Where(n => File.Exists(Path.Combine(folder.FolderName, n))).ToList();
            if (existing.Count > 0 && !Ask($"มีไฟล์ {string.Join(", ", existing)} อยู่แล้ว เขียนทับไหม?")) return;
            WriteExports("Export ท่าทาง", folder.FolderName, files);
        });
    }

    private void OnExportSource(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "เลือกโฟลเดอร์ที่จะวางซอร์ส mod", InitialDirectory = Directory.Exists(paths.ModSources) ? paths.ModSources : null };
        if (dialog.ShowDialog(this) != true) return;
        CommitFocus();
        Guarded(() =>
        {
            var folder = Path.Combine(dialog.FolderName, project.ModName);
            if (WriteSource(folder)) Say($"Export ซอร์สแล้ว: {folder}");
        });
    }

    private bool WriteSource(string folder)
    {
        ModExporter.Validate(project);
        if (!ModExporter.IsForeign(folder))
        {
            var edited = ModExporter.EditedByHand(folder);
            if (edited.Count > 0 && !Ask($"ไฟล์โค้ดเหล่านี้ถูกแก้เองหลัง export ครั้งก่อน และจะถูกเขียนทับ:\n{string.Join("\n", edited)}\n\nทำต่อไหม?")) return false;
        }
        ModExporter.Write(project, folder, settings.AuthorOrUser);
        return true;
    }

    private async void OnInstall(object sender, RoutedEventArgs e)
    {
        CommitFocus();
        await GuardedAsync(async () =>
        {
            ModExporter.Validate(project);
            var folder = Path.Combine(paths.ModSources, project.ModName);
            var target = Path.Combine(paths.Mods, project.ModName + ".tmod");
            if (File.Exists(target) && !File.Exists(Path.Combine(folder, ModExporter.Marker)) && !ModExporter.IsForeign(folder)
                && !Ask($"มี {project.ModName}.tmod ในโฟลเดอร์ Mods อยู่แล้ว และไม่ได้มาจากโปรแกรมนี้ เขียนทับไหม?")) return;
            if (!WriteSource(folder)) return;
            await RunBuild(folder, async tmod =>
            {
                await ModBuilder.Install(tmod, paths.Mods);
                bool enabled = ModBuilder.Enable(paths.Mods, project.ModName);
                Say($"ติดตั้งแล้ว เปิด tModLoader หรือกด Reload Mods ได้เลย{(enabled ? "" : " แต่ต้องเปิดใช้ mod ในเกมเอง")}: {target}");
            });
        });
    }

    private async void OnExportTmod(object sender, RoutedEventArgs e)
    {
        CommitFocus();
        await GuardedAsync(async () =>
        {
            ModExporter.Validate(project);
            var dialog = new OpenFolderDialog { Title = $"เลือกโฟลเดอร์สำหรับ {project.ModName}.tmod", InitialDirectory = Existing(settings.ExportFolder) };
            if (dialog.ShowDialog(this) != true) return;
            var target = Path.Combine(dialog.FolderName, project.ModName + ".tmod");
            if (File.Exists(target) && !Ask($"มี {Path.GetFileName(target)} อยู่แล้ว เขียนทับไหม?")) return;
            var work = Directory.CreateTempSubdirectory("VanityStudio");
            try
            {
                var folder = Path.Combine(work.FullName, "ModSources", project.ModName);
                ModExporter.Write(project, folder, settings.AuthorOrUser);
                await RunBuild(folder, async tmod =>
                {
                    await ModBuilder.Install(tmod, dialog.FolderName);
                    Say($"Export แล้ว: {target}");
                });
            }
            finally
            {
                DeleteWork(work);
            }
        });
    }

    private async Task RunBuild(string folder, Func<string, Task> deliver)
    {
        var work = Directory.CreateTempSubdirectory("VanityStudioBuild");
        LogBox.Clear();
        LogPanel.Visibility = Visibility.Visible;
        Say("กำลัง build ด้วย tModLoader...");
        InstallButton.IsEnabled = BuildButton.IsEnabled = false;
        try
        {
            var result = await ModBuilder.Build(paths, folder, work.FullName, line => Dispatcher.BeginInvoke(() =>
            {
                LogBox.AppendText(line + "\n");
                LogBox.ScrollToEnd();
            }));
            if (result.Ok) await deliver(result.TmodPath!);
            else Say("Build ไม่ผ่าน สาเหตุอยู่ในช่อง log ด้านล่าง ไฟล์ mod เดิมในเกมยังอยู่ครบ");
        }
        finally
        {
            DeleteWork(work);
            InstallButton.IsEnabled = BuildButton.IsEnabled = true;
        }
    }

    private static void DeleteWork(DirectoryInfo work)
    {
        try
        {
            work.Delete(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine(ex.Message);
        }
    }

    private void SetIcon(byte[]? image)
    {
        project.IconPng = image is null ? null : Convert.ToBase64String(Imaging.FitIcon(image, Imaging.WorkshopIconSize));
        ShowIcon();
    }

    private void ShowIcon() => Guarded(() => IconView.Source = BitmapFrame.Create(
        new MemoryStream(Imaging.ProjectIcon(project, Imaging.ModIconSize)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad));

    private void OnIconFile(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "รูปภาพ|*.png;*.jpg;*.jpeg;*.bmp", Title = "เลือกรูป thumbnail" };
        if (dialog.ShowDialog(this) == true) Guarded(() => SetIcon(File.ReadAllBytes(dialog.FileName)));
    }

    private void OnIconCharacter(object sender, RoutedEventArgs e)
    {
        const int side = Sheet.CellH;
        var figure = renderer.Render(Current, look, 0, 0);
        var square = new uint[side * side];
        Array.Fill(square, IconSky);
        for (int i = 0; i < figure.Length; i++)
        {
            int at = i / Sheet.CellW * side + (side - Sheet.CellW) / 2 + i % Sheet.CellW;
            square[at] = Argb.Over(figure[i], IconSky);
        }
        const int scale = Imaging.WorkshopIconSize / side;
        SetIcon(Imaging.Png(Imaging.Upscale(square, side, side, scale), side * scale, side * scale));
    }

    private void OnIconAuto(object sender, RoutedEventArgs e) => SetIcon(null);

    private void OnModText(object sender, TextChangedEventArgs e)
    {
        int letters = ModText.Text.Count(char.IsLetterOrDigit), missing = ModExporter.WorkshopDescriptionLetters - letters;
        ModTextNote.Text = missing > 0 ? $"ถ้าจะลง Steam Workshop ต้องเขียนเพิ่มอีก {missing} ตัวอักษร" : "ยาวพอสำหรับ Steam Workshop แล้ว";
    }

    private void OnCloseLog(object sender, RoutedEventArgs e) => LogPanel.Visibility = Visibility.Collapsed;
}
