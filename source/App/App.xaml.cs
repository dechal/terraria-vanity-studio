using System.Windows;

namespace VanityStudio;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(args.Exception.Message, "Terraria Vanity Studio", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = MainWindow is { IsLoaded: true };
        };
        base.OnStartup(e);
    }
}
