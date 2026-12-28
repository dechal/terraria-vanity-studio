using System.Windows;
using VanityStudio.Core;

namespace VanityStudio.UI;

public partial class SyncWindow : Window
{
    private const string TimeFormat = "d/M/yyyy HH:mm";

    public SyncChoice Choice { get; private set; } = SyncChoice.Later;

    public SyncWindow(string title, SyncConflict conflict)
    {
        InitializeComponent();
        Question.Text = $"จะใช้{title}อันไหน?";
        LocalInfo.Text = $"เครื่องนี้: แก้ล่าสุด {conflict.LocalTime.ToString(TimeFormat)}";
        DriveInfo.Text = $"ใน Drive: แก้ล่าสุด {conflict.DriveTime.ToString(TimeFormat)}";
    }

    private void OnLocal(object sender, RoutedEventArgs e) => Finish(SyncChoice.Local);

    private void OnDrive(object sender, RoutedEventArgs e) => Finish(SyncChoice.Drive);

    private void Finish(SyncChoice choice)
    {
        Choice = choice;
        DialogResult = true;
    }
}
