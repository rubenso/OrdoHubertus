using System.Globalization;
using System.Windows;
using System.Windows.Input;
using OrdoHuberti.Control.Contracts;

namespace OrdoHuberti.ControlApp;

public partial class OrderWindow : Window
{
    sealed record Row(CatalogItemDto Item)
    {
        public string Display => $"{Item.Name} ({Item.UhulCode}, {Item.AreaHa:N0} ha){(Item.ActivatedInInstance is not null ? " – už v instanci" : "")}";
    }

    public string? ResultMessage { get; private set; }

    public OrderWindow(CatalogRowDto? preselected = null)
    {
        InitializeComponent();
        FromPicker.SelectedDate = DateTime.Today;
        ToPicker.SelectedDate = DateTime.Today.AddYears(1);
        if (preselected is not null)
        {
            Title = "Aktivace honitby – nová licence";
            ChosenList.Items.Add(new Row(new CatalogItemDto(preselected.Id, preselected.UhulCode, preselected.Name, preselected.AreaHa,
                preselected.Region, preselected.District, preselected.Municipality, null)));
            SearchBox.Text = preselected.Name;
            Loaded += (_, _) => CustomerBox.Focus();
        }
    }

    void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Search_Click(sender, e);
    }

    async void Search_Click(object sender, RoutedEventArgs e)
    {
        Info.Text = "";
        try
        {
            var found = await App.Api.CatalogAsync(SearchBox.Text);
            FoundList.ItemsSource = found.Select(i => new Row(i)).ToList();
            if (found.Count == 0) Info.Text = "Nic nenalezeno (zadejte aspoň 2 znaky).";
        }
        catch (ApiException ex) { Info.Text = ex.Message; }
    }

    void Add_Click(object sender, RoutedEventArgs e)
    {
        if (FoundList.SelectedItem is not Row row) return;
        if (ChosenList.Items.Cast<Row>().Any(r => r.Item.Id == row.Item.Id)) return;
        ChosenList.Items.Add(row);
    }

    void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (ChosenList.SelectedItem is Row row) ChosenList.Items.Remove(row);
    }

    static string? Clean(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    static DateOnly? ToDate(DateTime? d) => d is { } v ? DateOnly.FromDateTime(v) : null;

    async void Save_Click(object sender, RoutedEventArgs e)
    {
        Info.Text = "";
        if (string.IsNullOrWhiteSpace(CustomerBox.Text)) { Info.Text = "Zadejte název zákazníka."; return; }
        if (ChosenList.Items.Count == 0) { Info.Text = "Přidejte aspoň jednu honitbu."; return; }

        decimal? price = null;
        if (!string.IsNullOrWhiteSpace(PriceBox.Text))
        {
            if (!decimal.TryParse(PriceBox.Text.Replace(" ", ""), NumberStyles.Number, CultureInfo.CurrentCulture, out var p)) { Info.Text = "Cena není číslo."; return; }
            price = p;
        }

        var honitby = ChosenList.Items.Cast<Row>()
            .Select(r => new NewOrderHonitbaDto(r.Item.Id, r.Item.Name, r.Item.ActivatedInInstance is not null)).ToList();
        if (honitby.Any(h => h.ConfirmDuplicate)
            && MessageBox.Show(this, "Některé honitby už jsou v jiné instanci. Opravdu založit duplicitu?", "Potvrzení", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        var dto = new NewOrderDto(
            CustomerBox.Text.Trim(), Clean(IcoBox.Text), Clean(AddressBox.Text),
            null, Clean(ContactBox.Text), null, Clean(ContactEmailBox.Text), Clean(ContactPhoneBox.Text),
            null, Clean(HospodarBox.Text), null, Clean(HospodarEmailBox.Text), null,
            null, Clean(AdminBox.Text), null, Clean(AdminEmailBox.Text),
            null, ToDate(FromPicker.SelectedDate), ToDate(ToPicker.SelectedDate), price, honitby);

        SaveBtn.IsEnabled = false;
        try
        {
            var result = await App.Api.CreateOrderAsync(dto);
            ResultMessage = result?.Message;
            DialogResult = true;
        }
        catch (ApiException ex) { Info.Text = ex.Message; }
        finally { SaveBtn.IsEnabled = true; }
    }
}
