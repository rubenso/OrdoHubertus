using System.Windows;
using System.Windows.Threading;

namespace OrdoHuberti.ControlApp;

public partial class App : Application
{
    public static AppSettings Settings { get; set; } = AppSettings.Load();
    public static ApiClient Api { get; private set; } = new(Settings.BaseUrl, Settings.ApiKey);

    public static void Reconnect()
    {
        Api.Dispose();
        Api = new ApiClient(Settings.BaseUrl, Settings.ApiKey);
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(args.Exception.Message, "Neočekávaná chyba", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };
        base.OnStartup(e);
    }
}
