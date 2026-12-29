using System.Windows;
using OrdoHuberti.Control.Contracts;

namespace OrdoHuberti.ControlApp;

public partial class CopyWindow : Window
{
    readonly InstanceDetailDto source;
    readonly HonitbaDto honitba;

    public string? ResultMessage { get; private set; }

    public CopyWindow(InstanceDetailDto source, HonitbaDto honitba, IEnumerable<InstanceSummaryDto> instances)
    {
        InitializeComponent();
        this.source = source;
        this.honitba = honitba;
        SourceText.Text = $"Zdroj: {honitba.Name} ({source.Summary.Customer})";
        NameBox.Text = honitba.Name;
        TargetBox.ItemsSource = instances.Where(i => i.Id != source.Summary.Id && i.Provisioned).ToList();
        if (TargetBox.Items.Count > 0) TargetBox.SelectedIndex = 0;
    }

    void Target_Changed(object sender, RoutedEventArgs e)
    {
        if (NewPanel is null) return;
        var isNew = NewRadio.IsChecked == true;
        NewPanel.Visibility = isNew ? Visibility.Visible : Visibility.Collapsed;
        ExistingPanel.Visibility = isNew ? Visibility.Collapsed : Visibility.Visible;
    }

    void Data_Changed(object sender, RoutedEventArgs e)
    {
        ConfirmCheck.IsEnabled = DataCheck.IsChecked == true;
        if (!ConfirmCheck.IsEnabled) ConfirmCheck.IsChecked = false;
    }

    static string? Clean(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    async void Copy_Click(object sender, RoutedEventArgs e)
    {
        Info.Text = "";
        if (string.IsNullOrWhiteSpace(NameBox.Text)) { Info.Text = "Zadejte název nové honitby."; return; }

        Guid? target = null;
        NewCustomerDto? newCustomer = null;
        if (NewRadio.IsChecked == true)
        {
            if (string.IsNullOrWhiteSpace(CustomerBox.Text)) { Info.Text = "Zadejte organizaci nového zákazníka."; return; }
            newCustomer = new NewCustomerDto(CustomerBox.Text.Trim(), Clean(IcoBox.Text), Clean(HospodarBox.Text), Clean(HospodarEmailBox.Text), null, null);
        }
        else
        {
            if (TargetBox.SelectedItem is not InstanceSummaryDto t) { Info.Text = "Vyberte cílovou instanci (musí být založená)."; return; }
            target = t.Id;
        }
        if (DataCheck.IsChecked == true && ConfirmCheck.IsChecked != true) { Info.Text = "Kopii dat je nutné potvrdit."; return; }

        CopyBtn.IsEnabled = false;
        Info.Text = "Kopíruji…";
        try
        {
            var result = await App.Api.CopyHonitbaAsync(new CopyHonitbaDto(
                source.Summary.Id, honitba.Id, target, NameBox.Text.Trim(),
                DataCheck.IsChecked == true, ConfirmCheck.IsChecked == true, OverwriteCheck.IsChecked == true, newCustomer));
            ResultMessage = result?.Message;
            DialogResult = true;
        }
        catch (ApiException ex) { Info.Text = ex.Message; }
        finally { CopyBtn.IsEnabled = true; }
    }
}
