using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using OrdoHuberti.Control.Contracts;

namespace OrdoHuberti.ControlApp;

public partial class MainWindow : Window
{
    List<InstanceSummaryDto> instances = [];
    InstanceDetailDto? detail;
    bool loadingDetail;

    public MainWindow()
    {
        InitializeComponent();
    }

    async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(App.Settings.ApiKey)) new ConnectionWindow { Owner = this }.ShowDialog();
        await RefreshAsync();
    }

    async void Tabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.OriginalSource != sender) return;
        if (AuditTab.IsSelected) await LoadAuditAsync();
        else if (HonitbyTab.IsSelected) await LoadHonitbyAsync();
        else if (DemosTab.IsSelected) await LoadDemosAsync();
    }

    sealed record DemoRow(DemoDto Demo)
    {
        public Guid Id => Demo.Id;
        public string TenantName => Demo.TenantName;
        public string Email => Demo.Email;
        public string? UhulCode => Demo.UhulCode;
        public DateTime CreatedAt => Demo.CreatedAt.ToLocalTime();
        public DateTime ExpiresAt => Demo.ExpiresAt.ToLocalTime();
        public int DaysLeft => Demo.DaysLeft;
        public string StateText => Demo.Locked ? "Skončilo" : "Aktivní";
    }

    async Task LoadDemosAsync()
    {
        SetStatus("Načítám dema…");
        try
        {
            var list = await App.Api.DemosAsync();
            DemosGrid.ItemsSource = list.Select(d => new DemoRow(d)).ToList();
            DemosCount.Text = $"Dem: {list.Count} · aktivních: {list.Count(d => !d.Locked)} · skončilých: {list.Count(d => d.Locked)}";
            SetStatus("Dema načtena.");
        }
        catch (ApiException ex) { SetStatus(ex.Message); DemosCount.Text = ex.Message; DemosGrid.ItemsSource = null; }
    }

    async void DemosRefresh_Click(object sender, RoutedEventArgs e) => await LoadDemosAsync();

    void DemosGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var any = DemosGrid.SelectedItem is DemoRow;
        DemoExtendBtn.IsEnabled = any;
        DemoDeleteBtn.IsEnabled = any;
        DemoConvertBtn.IsEnabled = any;
    }

    async void DemoConvert_Click(object sender, RoutedEventArgs e)
    {
        if (DemosGrid.SelectedItem is not DemoRow row) return;
        if (MessageBox.Show(this, $"Převést demo „{row.TenantName}“ ({row.Email}) na zkušební instanci i s daty, která v ní zájemce má? Demo zůstane, smažete ho ručně.", "Potvrzení", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        SetStatus("Přenáším demo na instanci…");
        try { SetStatus((await App.Api.ConvertDemoAsync(row.Id))?.Message ?? "Hotovo."); }
        catch (ApiException ex) { ShowError(ex); }
    }

    async void DemoExtend_Click(object sender, RoutedEventArgs e)
    {
        if (DemosGrid.SelectedItem is not DemoRow row) return;
        try { SetStatus((await App.Api.ExtendDemoAsync(row.Id, 30))?.Message ?? "Hotovo."); }
        catch (ApiException ex) { ShowError(ex); }
        await LoadDemosAsync();
    }

    async void DemoDelete_Click(object sender, RoutedEventArgs e)
    {
        if (DemosGrid.SelectedItem is not DemoRow row) return;
        if (MessageBox.Show(this, $"Smazat demo „{row.TenantName}“ ({row.Email}) i s ukázkovými daty? Nelze vrátit.", "Potvrzení", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        try { SetStatus((await App.Api.DeleteDemoAsync(row.Id))?.Message ?? "Hotovo."); }
        catch (ApiException ex) { ShowError(ex); }
        await LoadDemosAsync();
    }

    async Task LoadHonitbyAsync()
    {
        if (HonitbyGrid is null) return;
        var filter = FilterActive.IsChecked == true ? "active" : FilterPending.IsChecked == true ? "pending" : FilterInactive.IsChecked == true ? "inactive" : "all";
        SetStatus("Načítám honitby…");
        try
        {
            var list = await App.Api.HonitbyAsync(filter, HonitbySearch.Text);
            HonitbyGrid.ItemsSource = list.Items;
            HonitbyCount.Text = $"Zobrazeno: {list.Items.Count:N0} · celkem v katalogu: {list.Total:N0} · aktivní: {list.Active:N0} · probíhá aktivace: {list.Pending:N0} · neaktivní: {list.Inactive:N0}";
            SetStatus("Honitby načteny.");
        }
        catch (ApiException ex) { SetStatus(ex.Message); HonitbyCount.Text = ex.Message; }
    }

    async void HonitbyFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (IsLoaded && HonitbyTab.IsSelected) await LoadHonitbyAsync();
    }

    async void HonitbySearch_Click(object sender, RoutedEventArgs e) => await LoadHonitbyAsync();

    void HonitbyGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var row = HonitbyGrid.SelectedItem as CatalogRowDto;
        ActivateBtn.IsEnabled = row is { State: "Inactive" };
        GoInstanceBtn.IsEnabled = row?.InstanceId is not null;
    }

    void HonitbyGrid_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (HonitbyGrid.SelectedItem is not CatalogRowDto row) return;
        if (row.State == "Inactive") ActivateHonitba_Click(sender, e);
        else GoInstance_Click(sender, e);
    }

    // Aktivace honitby = zadat novou objednávku (licenci) s předvybranou honitbou.
    async void ActivateHonitba_Click(object sender, RoutedEventArgs e)
    {
        if (HonitbyGrid.SelectedItem is not CatalogRowDto row || row.State != "Inactive") return;
        var dlg = new OrderWindow(row) { Owner = this };
        if (dlg.ShowDialog() != true) return;
        SetStatus(dlg.ResultMessage ?? "Objednávka zadána.");
        await RefreshAsync();
        await LoadHonitbyAsync();
    }

    async void GoInstance_Click(object sender, RoutedEventArgs e)
    {
        if (HonitbyGrid.SelectedItem is not CatalogRowDto { InstanceId: { } id }) return;
        MainTabs.SelectedIndex = 0;
        await RefreshAsync();
        InstancesGrid.SelectedItem = instances.FirstOrDefault(i => i.Id == id);
        InstancesGrid.ScrollIntoView(InstancesGrid.SelectedItem);
    }

    async void HonitbySearch_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter) await LoadHonitbyAsync();
    }

    void SetStatus(string text) => StatusText.Text = text;

    void ShowError(Exception ex)
    {
        SetStatus(ex.Message);
        MessageBox.Show(this, ex.Message, "Chyba", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    async Task RefreshAsync()
    {
        var selected = (InstancesGrid.SelectedItem as InstanceSummaryDto)?.Id;
        SetStatus("Načítám…");
        try
        {
            instances = await App.Api.InstancesAsync();
            InstancesGrid.ItemsSource = instances;
            if (selected is { } id) InstancesGrid.SelectedItem = instances.FirstOrDefault(i => i.Id == id);
            SetStatus($"Instancí: {instances.Count}");
            if (HonitbyTab.IsSelected) await LoadHonitbyAsync();
        }
        catch (ApiException ex)
        {
            instances = [];
            InstancesGrid.ItemsSource = null;
            SetStatus(ex.Message);
        }
    }

    async Task LoadAuditAsync()
    {
        try { AuditGrid.ItemsSource = await App.Api.AuditAsync(); }
        catch (ApiException ex) { SetStatus(ex.Message); }
    }

    async void Instances_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (InstancesGrid.SelectedItem is not InstanceSummaryDto s) { detail = null; DetailPanel.IsEnabled = false; return; }
        await LoadDetailAsync(s.Id);
    }

    async Task LoadDetailAsync(Guid id)
    {
        try
        {
            detail = await App.Api.InstanceAsync(id);
        }
        catch (ApiException ex) { ShowError(ex); return; }
        if (detail is null) return;

        loadingDetail = true;
        var s = detail.Summary;
        DetailPanel.IsEnabled = true;
        DetailTitle.Text = s.Customer;
        DetailInfo.Text = $"Stav: {s.StatusText}\nLicence: {s.LicenseText}\nObjednávka: {s.OrderNumber}\n"
            + $"Hospodář: {detail.Hospodar ?? "—"}\nSprávce: {detail.Admin ?? "—"}\nKontakt: {detail.ContactName ?? "—"} {detail.ContactEmail}";
        HonitbyList.ItemsSource = detail.Honitby;
        if (detail.Honitby.Count > 0) HonitbyList.SelectedIndex = 0;
        ProvisionBtn.IsEnabled = !s.Provisioned;
        LicensePanel.IsEnabled = !s.IsRegisteredExisting;
        LicenseHint.Visibility = s.IsRegisteredExisting ? Visibility.Visible : Visibility.Collapsed;
        FromPicker.SelectedDate = detail.ValidFrom.ToDateTime(TimeOnly.MinValue);
        ToPicker.SelectedDate = s.ValidTo?.ToDateTime(TimeOnly.MinValue);
        PaidPicker.SelectedDate = s.PaidOn?.ToDateTime(TimeOnly.MinValue);
        PriceBox.Text = s.PriceCzk?.ToString("0.##", CultureInfo.CurrentCulture) ?? "";
        InvoiceBox.Text = detail.InvoiceNumber ?? "";
        NoteBox.Text = detail.Note ?? "";
        StatusBox.SelectedItem = StatusBox.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == s.Status);
        loadingDetail = false;
    }

    async Task RunAsync(Func<Task<ApiResultDto?>> action)
    {
        if (detail is null || loadingDetail) return;
        var id = detail.Summary.Id;
        try
        {
            var result = await action();
            SetStatus(result?.Message ?? "Hotovo.");
        }
        catch (ApiException ex) { ShowError(ex); }
        await RefreshAsync();
        await LoadDetailAsync(id);
    }

    static DateOnly? ToDate(DateTime? d) => d is { } v ? DateOnly.FromDateTime(v) : null;

    async void SaveLicense_Click(object sender, RoutedEventArgs e)
    {
        if (detail is null) return;
        if (FromPicker.SelectedDate is null) { MessageBox.Show(this, "Zadejte začátek platnosti."); return; }
        decimal? price = null;
        if (!string.IsNullOrWhiteSpace(PriceBox.Text))
        {
            if (!decimal.TryParse(PriceBox.Text.Replace(" ", ""), NumberStyles.Number, CultureInfo.CurrentCulture, out var p)) { MessageBox.Show(this, "Cena není číslo."); return; }
            price = p;
        }
        var dto = new LicenseUpdateDto(ToDate(FromPicker.SelectedDate)!.Value, ToDate(ToPicker.SelectedDate), price,
            InvoiceBox.Text, ToDate(PaidPicker.SelectedDate), NoteBox.Text);
        await RunAsync(() => App.Api.UpdateLicenseAsync(detail.Summary.Id, dto));
    }

    async void Extend_Click(object sender, RoutedEventArgs e)
    {
        if (detail is null) return;
        await RunAsync(() => App.Api.ExtendLicenseAsync(detail.Summary.Id));
    }

    async void ChangeStatus_Click(object sender, RoutedEventArgs e)
    {
        if (detail is null || StatusBox.SelectedItem is not ComboBoxItem item) return;
        await RunAsync(() => App.Api.ChangeStatusAsync(detail.Summary.Id, (string)item.Tag));
    }

    async void Provision_Click(object sender, RoutedEventArgs e)
    {
        if (detail is null) return;
        if (MessageBox.Show(this, $"Založit instanci pro „{detail.Summary.Customer}“?", "Potvrzení", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        await RunAsync(() => App.Api.ProvisionAsync(detail.Summary.Id));
    }

    async void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (detail is null) return;
        if (HonitbyList.SelectedItem is not HonitbaDto h) { MessageBox.Show(this, "Vyberte honitbu."); return; }
        if (!detail.Summary.Provisioned) { MessageBox.Show(this, "Zdrojová instance není založená."); return; }
        var dlg = new CopyWindow(detail, h, instances) { Owner = this };
        if (dlg.ShowDialog() != true) return;
        SetStatus(dlg.ResultMessage ?? "Zkopírováno.");
        await RefreshAsync();
    }

    async void NewOrder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OrderWindow { Owner = this };
        if (dlg.ShowDialog() != true) return;
        SetStatus(dlg.ResultMessage ?? "Objednávka zadána.");
        await RefreshAsync();
    }

    async void Connection_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new ConnectionWindow { Owner = this };
        if (dlg.ShowDialog() == true) await RefreshAsync();
    }

    async void Backup_Click(object sender, RoutedEventArgs e)
    {
        SetStatus("Zálohuji…");
        try
        {
            var result = await App.Api.BackupAsync();
            SetStatus(result?.Message ?? "Záloha vytvořena.");
        }
        catch (ApiException ex) { ShowError(ex); }
    }

    async void Refresh_Click(object sender, RoutedEventArgs e) => await RefreshAsync();
}
