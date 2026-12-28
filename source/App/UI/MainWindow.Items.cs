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
    private void OnFlip(object sender, RoutedEventArgs e) => PreviewFlip.ScaleX *= -1;

    private void SetLegStyle(LegStyle style)
    {
        if (Current.LegChoice == style) return;
        Remember();
        Current.LegChoice = style;
        RefreshAll();
    }

    private void SetGender(bool male)
    {
        look.Male = male;
        KeepLook();
    }

    private void OnPrevHair(object sender, RoutedEventArgs e) => ChangeHair(-1);

    private void OnNextHair(object sender, RoutedEventArgs e) => ChangeHair(1);

    private void ChangeHair(int step)
    {
        look.Hair = (look.Hair - 1 + step + renderer.HairCount) % renderer.HairCount + 1;
        KeepLook();
    }

    private void OnHairColor(object sender, RoutedEventArgs e)
    {
        if (!HasSolidColor()) return;
        look.HairColor = color;
        KeepLook();
    }

    private void OnSkinColor(object sender, RoutedEventArgs e)
    {
        if (!HasSolidColor()) return;
        look.Skin = color;
        KeepLook();
    }

    private void KeepLook()
    {
        RefreshAll();
        Guarded(() => LookStore.Save(LookPath, look));
        QueueSettingsSync();
    }
}
