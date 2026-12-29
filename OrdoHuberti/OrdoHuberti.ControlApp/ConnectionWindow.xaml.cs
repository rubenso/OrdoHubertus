using System.Windows;
using System.Windows.Media;

namespace OrdoHuberti.ControlApp;

public partial class ConnectionWindow : Window
{
    public ConnectionWindow()
    {
        InitializeComponent();
        UrlBox.Text = App.Settings.BaseUrl;
        KeyBox.Password = App.Settings.ApiKey;
    }

    async void Test_Click(object sender, RoutedEventArgs e)
    {
        Info.Foreground = Brushes.Black;
        Info.Text = "Zkouším…";
        try
        {
            using var client = new ApiClient(UrlBox.Text, KeyBox.Password);
            var status = await client.StatusAsync();
            Info.Foreground = Brushes.DarkGreen;
            Info.Text = "Připojeno: " + status?.Message;
        }
        catch (Exception ex) when (ex is ApiException or UriFormatException)
        {
            Info.Foreground = Brushes.Firebrick;
            Info.Text = ex.Message;
        }
    }

    void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!Uri.TryCreate(UrlBox.Text.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            Info.Foreground = Brushes.Firebrick;
            Info.Text = "Zadejte platnou adresu (http:// nebo https://).";
            return;
        }
        if (uri.Scheme == "http" && !uri.IsLoopback)
        {
            Info.Foreground = Brushes.Firebrick;
            Info.Text = "Pro vzdálený Control použijte https, klíč by jinak putoval nešifrovaně.";
            return;
        }
        App.Settings.BaseUrl = UrlBox.Text.Trim();
        App.Settings.ApiKey = KeyBox.Password.Trim();
        App.Settings.Save();
        App.Reconnect();
        DialogResult = true;
    }
}
