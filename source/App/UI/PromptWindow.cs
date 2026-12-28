using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VanityStudio.UI;

public sealed class PromptWindow : Window
{
    private readonly TextBox box = new();

    public PromptWindow(string title, string text)
    {
        Title = title;
        Width = 340;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)FindResource("Bg");
        Foreground = (Brush)FindResource("Ink");
        FontFamily = new FontFamily("Leelawadee UI, Segoe UI");
        FontSize = 13;
        UseLayoutRounding = true;
        var ok = new Button { Content = "ตกลง", IsDefault = true, Style = (Style)FindResource("Primary"), Margin = new Thickness(0, 0, 0, 5) };
        ok.Click += (_, _) => DialogResult = true;
        box.Text = text;
        box.TextChanged += (_, _) => ok.IsEnabled = Value.Length > 0;
        ok.IsEnabled = Value.Length > 0;
        Content = new StackPanel
        {
            Margin = new Thickness(18, 16, 18, 12),
            Children =
            {
                box,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 14, 0, 0),
                    Children = { new Button { Content = "ยกเลิก", IsCancel = true }, ok },
                },
            },
        };
        Loaded += (_, _) =>
        {
            box.Focus();
            box.SelectAll();
        };
    }

    public string Value => box.Text.Trim();
}
