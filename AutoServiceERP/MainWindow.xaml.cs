#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AutoServiceERP.Data;
using AutoServiceERP.Models;
using AutoServiceERP.Services;
using AutoServiceERP.Views;
using Microsoft.Win32;

namespace AutoServiceERP
{
    public partial class MainWindow : Window
    {
        private static readonly CultureInfo Uk = CreateCulture();

        private readonly DatabaseService _db;
        private readonly ExcelReportService _excel = new ExcelReportService();

        private bool _isReady;
        private bool _suppressFilterEvents;
        private WorkOrder? _currentOrder;

        public MainWindow()
        {
            InitializeComponent();
            _db = App.Db;
            TodayText.Text = DateTime.Now.ToString("dddd, d MMMM yyyy", Uk);
        }

        private static CultureInfo CreateCulture()
        {
            try { return new CultureInfo("uk-UA"); }
            catch (CultureNotFoundException) { return CultureInfo.CurrentCulture; }
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            _isReady = true;
            RefreshAll();
            ShowPage("Orders");
        }

        // =====================================================================
        //  НАВІГАЦІЯ
        // =====================================================================

        private void Nav_Checked(object sender, RoutedEventArgs e)
        {
            if (!_isReady) return;
            if (sender is RadioButton rb && rb.Tag is string page)
                ShowPage(page);
        }

        private void ShowPage(string page)
        {
            PageOrders.Visibility = page == "Orders" ? Visibility.Visible : Visibility.Collapsed;
            PageParts.Visibility = page == "Parts" ? Visibility.Visible : Visibility.Collapsed;
            PageClients.Visibility = page == "Clients" ? Visibility.Visible : Visibility.Collapsed;
            PageStaff.Visibility = page == "Staff" ? Visibility.Visible : Visibility.Collapsed;
            PageAlerts.Visibility = page == "Alerts" ? Visibility.Visible : Visibility.Collapsed;

            switch (page)
            {
                case "Orders":
                    PageTitleText.Text = "Замовлення-наряди";
                    PageSubtitleText.Text = "Приймання авто, облік робіт і запчастин, закриття нарядів та акти виконаних робіт";
                    break;
                case "Parts":
                    PageTitleText.Text = "Склад запчастин";
                    PageSubtitleText.Text = "Залишки, оприбуткування та контроль мінімального рівня";
                    break;
                case "Clients":
                    PageTitleText.Text = "Клієнти та авто";
                    PageSubtitleText.Text = "Довідник клієнтів і автомобілів, що їм належать";
                    break;
                case "Staff":
                    PageTitleText.Text = "Майстри та послуги";
                    PageSubtitleText.Text = "Ставки нормо-години та довідник послуг із нормативами";
                    break;
                case "Alerts":
                    PageTitleText.Text = "Сповіщення складу";
                    PageSubtitleText.Text = "Деталі, які закінчилися або досягли критичного залишку";
                    break;
            }
        }

        // =====================================================================
        //  ЗАГАЛЬНЕ ОНОВЛЕННЯ ДАНИХ
        // =====================================================================

        private void RefreshAll(int? selectOrderId = null)
        {
            LoadOrders(selectOrderId);
            LoadParts();
            LoadClients();
            LoadMechanics();
            LoadCatalogServices();
            LoadAlerts();
            RefreshKpis();
        }

        private void RefreshKpis()
        {
            var orders = _db.GetWorkOrders();
            var parts = _db.GetParts();

            int inProgress = orders.Count(o => o.IsInProgress);
            int newCount = orders.Count(o => o.IsNew);
            var closed = orders.Where(o => o.IsClosed).ToList();
            decimal revenue = closed.Sum(o => o.TotalAmount);

            decimal stockValue = parts.Sum(p => p.StockValue);
            var deficit = parts.Where(p => p.IsDeficit).ToList();
            int outOfStock = parts.Count(p => p.StockState == StockStates.OutOfStock);

            KpiOrdersValue.Text = inProgress.ToString(Uk);
            KpiOrdersSub.Text = $"Нових: {newCount} · усього нарядів: {orders.Count}";

            KpiRevenueValue.Text = revenue.ToString("N2", Uk);
            KpiRevenueSub.Text = $"Закритих нарядів: {closed.Count}";

            KpiPartsValue.Text = parts.Count.ToString(Uk);
            KpiPartsSub.Text = $"Вартість залишків: {stockValue.ToString("N0", Uk)} грн";

            KpiDeficitValue.Text = deficit.Count.ToString(Uk);
            if (outOfStock > 0)
            {
                KpiDeficitStripe.Background = MakeBrush("#DC2626");
                KpiDeficitValue.Foreground = MakeBrush("#DC2626");
                KpiDeficitSub.Text = $"Немає в наявності: {outOfStock}";
            }
            else if (deficit.Count > 0)
            {
                KpiDeficitStripe.Background = MakeBrush("#F59E0B");
                KpiDeficitValue.Foreground = MakeBrush("#D97706");
                KpiDeficitSub.Text = "Потребують поповнення";
            }
            else
            {
                KpiDeficitStripe.Background = MakeBrush("#16A34A");
                KpiDeficitValue.Foreground = MakeBrush("#18181B");
                KpiDeficitSub.Text = "Дефіциту немає";
            }
        }

        private static SolidColorBrush MakeBrush(string hex)
        {
            var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
            brush.Freeze();
            return brush;
        }

        // =====================================================================
        //  ДОПОМІЖНІ МЕТОДИ ДІАЛОГІВ
        // =====================================================================

        private bool ShowModal(Window dialog)
        {
            dialog.Owner = this;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            return dialog.ShowDialog() == true;
        }

        private bool Confirm(string text, string title = "Підтвердження") =>
            MessageBox.Show(this, text, title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

        private void Warn(string text, string title = "Увага") =>
            MessageBox.Show(this, text, title, MessageBoxButton.OK, MessageBoxImage.Warning);

        private void Info(string text, string title = "AutoService ERP") =>
            MessageBox.Show(this, text, title, MessageBoxButton.OK, MessageBoxImage.Information);

        /// <summary>Перевіряє, що подвійний клік був саме по рядку (а не по заголовку чи порожній зоні).</summary>
        private static bool IsOnRow(object? originalSource)
        {
            var d = originalSource as DependencyObject;
            while (d != null)
            {
                if (d is DataGridRow) return true;
                d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return false;
        }

        // =====================================================================
        //  1. ЗАМОВЛЕННЯ-НАРЯДИ
        // =====================================================================

        private void LoadOrders(int? selectId = null)
        {
            int? keep = selectId ?? (OrdersGrid.SelectedItem as WorkOrder)?.Id;

            string? status = null;
            if (OrdersStatusFilter.SelectedIndex > 0 && OrdersStatusFilter.SelectedItem is ComboBoxItem item)
                status = item.Content?.ToString();

            string? search = string.IsNullOrWhiteSpace(OrdersSearchBox.Text) ? null : OrdersSearchBox.Text;

            var list = _db.GetWorkOrders(status, search);
            OrdersGrid.ItemsSource = list;

            var selected = keep.HasValue ? list.FirstOrDefault(o => o.Id == keep.Value) : null;
            if (selected != null)
            {
                OrdersGrid.SelectedItem = selected;
                OrdersGrid.ScrollIntoView(selected);
                ShowOrderDetails(selected);
            }
            else
            {
                ShowOrderDetails(null);
            }
        }

        private void ResetOrderFilters()
        {
            _suppressFilterEvents = true;
            OrdersSearchBox.Text = string.Empty;
            OrdersStatusFilter.SelectedIndex = 0;
            _suppressFilterEvents = false;
        }

        private void OrdersSearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isReady || _suppressFilterEvents) return;
            LoadOrders();
        }

        private void OrdersStatusFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isReady || _suppressFilterEvents) return;
            LoadOrders();
        }

        private void OrdersGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isReady) return;
            ShowOrderDetails(OrdersGrid.SelectedItem as WorkOrder);
        }

        /// <summary>Оновлює нижню панель деталей (Detail) для обраного наряду.</summary>
        private void ShowOrderDetails(WorkOrder? order)
        {
            _currentOrder = order;

            if (order == null)
            {
                DetailRoot.DataContext = null;
                DetailRoot.Visibility = Visibility.Collapsed;
                DetailPlaceholder.Visibility = Visibility.Visible;
                OrderServicesGrid.ItemsSource = null;
                OrderPartsGrid.ItemsSource = null;
                return;
            }

            DetailRoot.DataContext = order;
            DetailRoot.Visibility = Visibility.Visible;
            DetailPlaceholder.Visibility = Visibility.Collapsed;

            OrderServicesGrid.ItemsSource = _db.GetOrderServices(order.Id);
            OrderPartsGrid.ItemsSource = _db.GetOrderParts(order.Id);

            bool open = !order.IsClosed;

            OrderServicesGrid.IsReadOnly = !open;
            OrderPartsGrid.IsReadOnly = !open;

            BtnStartOrder.IsEnabled = order.IsNew;
            BtnCloseOrder.IsEnabled = open;
            BtnDeleteOrder.IsEnabled = open;
            BtnExportAct.IsEnabled = true;

            BtnAddService.IsEnabled = open;
            BtnRemoveService.IsEnabled = open;
            BtnAddOrderPart.IsEnabled = open;
            BtnRemoveOrderPart.IsEnabled = open;
        }

        private void BtnNewOrder_Click(object sender, RoutedEventArgs e)
        {
            var window = new NewWorkOrderWindow(_db);
            if (!ShowModal(window)) return;

            ResetOrderFilters();
            RefreshAll(window.CreatedOrderId > 0 ? window.CreatedOrderId : (int?)null);
        }

        private void BtnStartOrder_Click(object sender, RoutedEventArgs e)
        {
            if (_currentOrder == null) return;

            var result = _db.SetWorkOrderStatus(_currentOrder.Id, OrderStatuses.InProgress);
            if (!result.Success)
            {
                Warn(result.Message);
                return;
            }
            RefreshAll(_currentOrder.Id);
        }

        private void BtnCloseOrder_Click(object sender, RoutedEventArgs e)
        {
            var order = _currentOrder;
            if (order == null) return;

            if (!Confirm($"Закрити наряд {order.OrderNumber}?\n\nВикористані запчастини буде списано зі складу, " +
                         "після закриття змінювати склад наряду буде неможливо."))
                return;

            var result = _db.CloseWorkOrder(order.Id);
            if (!result.Success)
            {
                MessageBox.Show(this, result.Message, "Наряд не закрито", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var text = new StringBuilder(result.Message);
            if (result.HasLowStockWarning)
            {
                text.AppendLine().AppendLine();
                text.AppendLine("⚠ Після списання критичний залишок мають деталі:");
                foreach (var part in result.LowStockParts)
                {
                    text.AppendLine($"• «{part.Name}» ({part.Sku}): залишок {part.StockQuantity} шт., мінімум {part.MinStockLevel} шт. — {part.StockStatusText.ToLower(Uk)}");
                }
            }

            MessageBox.Show(this, text.ToString().TrimEnd(), "Наряд закрито",
                MessageBoxButton.OK, result.HasLowStockWarning ? MessageBoxImage.Warning : MessageBoxImage.Information);

            RefreshAll(order.Id);
        }

        private void BtnExportAct_Click(object sender, RoutedEventArgs e)
        {
            if (_currentOrder == null) return;

            var order = _db.GetWorkOrderById(_currentOrder.Id) ?? _currentOrder;
            var services = _db.GetOrderServices(order.Id);
            var parts = _db.GetOrderParts(order.Id);

            string safeNumber = string.Concat(order.OrderNumber.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

            var dialog = new SaveFileDialog
            {
                Title = "Експорт акту виконаних робіт",
                Filter = "Книга Excel (*.xlsx)|*.xlsx",
                DefaultExt = ".xlsx",
                AddExtension = true,
                FileName = $"Akt_{safeNumber}.xlsx",
                OverwritePrompt = true
            };

            if (dialog.ShowDialog(this) != true) return;

            try
            {
                _excel.ExportWorkOrderAct(order, services, parts, dialog.FileName);
            }
            catch (IOException ex)
            {
                Warn("Не вдалося записати файл. Можливо, він відкритий в Excel — закрийте його та повторіть.\n\n" + ex.Message,
                    "Помилка експорту");
                return;
            }
            catch (Exception ex)
            {
                Warn("Помилка під час формування акту:\n\n" + ex.Message, "Помилка експорту");
                return;
            }

            if (Confirm($"Акт збережено:\n{dialog.FileName}\n\nВідкрити файл зараз?", "Експорт завершено"))
            {
                try
                {
                    Process.Start(new ProcessStartInfo(dialog.FileName) { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    Warn("Не вдалося відкрити файл:\n\n" + ex.Message);
                }
            }
        }

        private void BtnDeleteOrder_Click(object sender, RoutedEventArgs e)
        {
            var order = _currentOrder;
            if (order == null) return;

            if (!Confirm($"Видалити наряд {order.OrderNumber} разом із усіма роботами та запчастинами?\nЦю дію не можна скасувати."))
                return;

            var result = _db.DeleteWorkOrder(order.Id);
            if (!result.Success)
            {
                Warn(result.Message);
                return;
            }
            RefreshAll();
        }

        // --- Роботи у наряді ---

        private void BtnAddService_Click(object sender, RoutedEventArgs e)
        {
            if (_currentOrder == null) return;
            var order = _currentOrder;

            if (ShowModal(new AddOrderServiceWindow(_db, order)))
                RefreshAll(order.Id);
        }

        private void BtnRemoveService_Click(object sender, RoutedEventArgs e)
        {
            if (_currentOrder == null) return;
            if (OrderServicesGrid.SelectedItem is not OrderServiceItem line)
            {
                Info("Оберіть рядок роботи, який потрібно видалити.");
                return;
            }

            var result = _db.RemoveServiceFromOrder(line.Id);
            if (!result.Success) Warn(result.Message);
            RefreshAll(_currentOrder.Id);
        }

        private void OrderServicesGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            if (e.EditAction != DataGridEditAction.Commit) return;
            if (e.Row.Item is not OrderServiceItem line) return;

            int lineId = line.Id;
            int orderId = line.WorkOrderId;

            // Значення потрапляє в об'єкт після завершення події — тому обробляємо відкладено.
            Dispatcher.BeginInvoke(new Action(() =>
            {
                var result = _db.UpdateOrderServiceHours(lineId, line.NormHours);
                if (!result.Success) Warn(result.Message);
                RefreshAll(orderId);
            }), DispatcherPriority.Background);
        }

        // --- Запчастини у наряді ---

        private void BtnAddOrderPart_Click(object sender, RoutedEventArgs e)
        {
            if (_currentOrder == null) return;
            var order = _currentOrder;

            if (ShowModal(new AddOrderPartWindow(_db, order)))
                RefreshAll(order.Id);
        }

        private void BtnRemoveOrderPart_Click(object sender, RoutedEventArgs e)
        {
            if (_currentOrder == null) return;
            if (OrderPartsGrid.SelectedItem is not OrderPartItem line)
            {
                Info("Оберіть рядок запчастини, який потрібно видалити.");
                return;
            }

            var result = _db.RemovePartFromOrder(line.Id);
            if (!result.Success) Warn(result.Message);
            RefreshAll(_currentOrder.Id);
        }

        private void OrderPartsGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            if (e.EditAction != DataGridEditAction.Commit) return;
            if (e.Row.Item is not OrderPartItem line) return;

            int lineId = line.Id;
            int orderId = line.WorkOrderId;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                var result = _db.UpdateOrderPartQuantity(lineId, line.Quantity);
                if (!result.Success) Warn(result.Message);
                RefreshAll(orderId);
            }), DispatcherPriority.Background);
        }

        // =====================================================================
        //  2. СКЛАД ЗАПЧАСТИН
        // =====================================================================

        private void LoadParts()
        {
            int? keep = (PartsGrid.SelectedItem as Part)?.Id;

            string? search = string.IsNullOrWhiteSpace(PartsSearchBox.Text) ? null : PartsSearchBox.Text;
            var list = _db.GetParts(search);
            if (DeficitOnlyToggle.IsChecked == true)
                list = list.Where(p => p.IsDeficit).ToList();

            PartsGrid.ItemsSource = list;

            if (keep.HasValue)
            {
                var selected = list.FirstOrDefault(p => p.Id == keep.Value);
                if (selected != null) PartsGrid.SelectedItem = selected;
            }

            UpdatePartsBanner(_db.GetPartsWithDeficit());
        }

        private void UpdatePartsBanner(List<Part> deficit)
        {
            if (deficit.Count == 0)
            {
                PartsBanner.Visibility = Visibility.Collapsed;
                return;
            }

            int outOfStock = deficit.Count(p => p.StockState == StockStates.OutOfStock);
            string names = string.Join(", ", deficit.Take(4).Select(p => "«" + p.Name + "»"));
            if (deficit.Count > 4) names += " та ін.";

            var text = new StringBuilder();
            text.Append($"Увага! Позицій нижче критичного рівня: {deficit.Count}");
            if (outOfStock > 0) text.Append($" (з них немає в наявності: {outOfStock})");
            text.Append($". {names}");

            PartsBannerText.Text = text.ToString();

            if (outOfStock > 0)
            {
                PartsBanner.Background = MakeBrush("#FEE2E2");
                PartsBanner.BorderBrush = MakeBrush("#FCA5A5");
                PartsBannerText.Foreground = MakeBrush("#991B1B");
            }
            else
            {
                PartsBanner.Background = MakeBrush("#FEF3C7");
                PartsBanner.BorderBrush = MakeBrush("#FCD34D");
                PartsBannerText.Foreground = MakeBrush("#92400E");
            }

            PartsBanner.Visibility = Visibility.Visible;
        }

        private void PartsSearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isReady) return;
            LoadParts();
        }

        private void DeficitOnlyToggle_Changed(object sender, RoutedEventArgs e)
        {
            if (!_isReady) return;
            LoadParts();
        }

        private void BtnAddPart_Click(object sender, RoutedEventArgs e)
        {
            if (ShowModal(new PartEditWindow(_db)))
                RefreshAll();
        }

        private void BtnEditPart_Click(object sender, RoutedEventArgs e)
        {
            if (PartsGrid.SelectedItem is not Part part)
            {
                Info("Оберіть деталь у таблиці.");
                return;
            }

            if (ShowModal(new PartEditWindow(_db, part)))
                RefreshAll();
        }

        private void BtnRestockPart_Click(object sender, RoutedEventArgs e)
        {
            if (PartsGrid.SelectedItem is not Part part)
            {
                Info("Оберіть деталь, яку потрібно оприбуткувати.");
                return;
            }

            if (ShowModal(new RestockWindow(_db, part)))
                RefreshAll();
        }

        private void BtnDeletePart_Click(object sender, RoutedEventArgs e)
        {
            if (PartsGrid.SelectedItem is not Part part)
            {
                Info("Оберіть деталь у таблиці.");
                return;
            }

            if (!Confirm($"Видалити деталь «{part.Name}» ({part.Sku})?")) return;

            var result = _db.DeletePart(part.Id);
            if (!result.Success) Warn(result.Message);
            RefreshAll();
        }

        // =====================================================================
        //  3. КЛІЄНТИ ТА АВТО
        // =====================================================================

        private void LoadClients()
        {
            int? keep = (ClientsGrid.SelectedItem as Client)?.Id;

            string? search = string.IsNullOrWhiteSpace(ClientsSearchBox.Text) ? null : ClientsSearchBox.Text;
            var list = _db.GetClients(search);
            ClientsGrid.ItemsSource = list;

            var selected = keep.HasValue ? list.FirstOrDefault(c => c.Id == keep.Value) : null;
            if (selected != null)
                ClientsGrid.SelectedItem = selected;

            UpdateClientDetails();
        }

        private void ClientsSearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isReady) return;
            LoadClients();
        }

        private void ClientsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isReady) return;
            UpdateClientDetails();
        }

        /// <summary>Оновлює праву частину Master-Detail: нотатки клієнта та його автомобілі.</summary>
        private void UpdateClientDetails()
        {
            int? keepVehicle = (VehiclesGrid.SelectedItem as Vehicle)?.Id;

            if (ClientsGrid.SelectedItem is not Client client)
            {
                ClientNotesText.Text = string.Empty;
                VehiclesTitleText.Text = "Автомобілі — оберіть клієнта зліва";
                VehiclesGrid.ItemsSource = null;
                BtnAddVehicle.IsEnabled = false;
                return;
            }

            ClientNotesText.Text = string.IsNullOrWhiteSpace(client.Notes) ? string.Empty : "Нотатки: " + client.Notes;
            VehiclesTitleText.Text = $"Автомобілі клієнта: {client.FullName}";
            BtnAddVehicle.IsEnabled = true;

            var vehicles = _db.GetVehicles(client.Id);
            VehiclesGrid.ItemsSource = vehicles;

            if (keepVehicle.HasValue)
            {
                var selected = vehicles.FirstOrDefault(v => v.Id == keepVehicle.Value);
                if (selected != null) VehiclesGrid.SelectedItem = selected;
            }
        }

        private void BtnAddClient_Click(object sender, RoutedEventArgs e)
        {
            if (ShowModal(new ClientEditWindow(_db)))
                RefreshAll();
        }

        private void BtnEditClient_Click(object sender, RoutedEventArgs e)
        {
            if (ClientsGrid.SelectedItem is not Client client)
            {
                Info("Оберіть клієнта у таблиці.");
                return;
            }

            if (ShowModal(new ClientEditWindow(_db, client)))
                RefreshAll();
        }

        private void BtnDeleteClient_Click(object sender, RoutedEventArgs e)
        {
            if (ClientsGrid.SelectedItem is not Client client)
            {
                Info("Оберіть клієнта у таблиці.");
                return;
            }

            if (!Confirm($"Видалити клієнта «{client.FullName}»?")) return;

            var result = _db.DeleteClient(client.Id);
            if (!result.Success) Warn(result.Message);
            RefreshAll();
        }

        private void BtnAddVehicle_Click(object sender, RoutedEventArgs e)
        {
            if (ClientsGrid.SelectedItem is not Client client)
            {
                Info("Спочатку оберіть клієнта.");
                return;
            }

            if (ShowModal(new VehicleEditWindow(_db, client.Id)))
                RefreshAll();
        }

        private void BtnEditVehicle_Click(object sender, RoutedEventArgs e)
        {
            if (VehiclesGrid.SelectedItem is not Vehicle vehicle)
            {
                Info("Оберіть автомобіль у таблиці.");
                return;
            }

            if (ShowModal(new VehicleEditWindow(_db, vehicle.ClientId, vehicle)))
                RefreshAll();
        }

        private void BtnDeleteVehicle_Click(object sender, RoutedEventArgs e)
        {
            if (VehiclesGrid.SelectedItem is not Vehicle vehicle)
            {
                Info("Оберіть автомобіль у таблиці.");
                return;
            }

            if (!Confirm($"Видалити автомобіль {vehicle.Brand} {vehicle.Model} ({vehicle.LicensePlate})?")) return;

            var result = _db.DeleteVehicle(vehicle.Id);
            if (!result.Success) Warn(result.Message);
            RefreshAll();
        }

        // =====================================================================
        //  4. МАЙСТРИ ТА ПОСЛУГИ
        // =====================================================================

        private void LoadMechanics()
        {
            int? keep = (MechanicsGrid.SelectedItem as Mechanic)?.Id;
            var list = _db.GetMechanics();
            MechanicsGrid.ItemsSource = list;

            var selected = keep.HasValue ? list.FirstOrDefault(m => m.Id == keep.Value) : null;
            if (selected != null) MechanicsGrid.SelectedItem = selected;
        }

        private void LoadCatalogServices()
        {
            int? keep = (ServicesCatalogGrid.SelectedItem as ServiceItem)?.Id;
            var list = _db.GetServices();
            ServicesCatalogGrid.ItemsSource = list;

            var selected = keep.HasValue ? list.FirstOrDefault(s => s.Id == keep.Value) : null;
            if (selected != null) ServicesCatalogGrid.SelectedItem = selected;
        }

        private void BtnAddMechanic_Click(object sender, RoutedEventArgs e)
        {
            if (ShowModal(new MechanicEditWindow(_db)))
                RefreshAll();
        }

        private void BtnEditMechanic_Click(object sender, RoutedEventArgs e)
        {
            if (MechanicsGrid.SelectedItem is not Mechanic mechanic)
            {
                Info("Оберіть майстра у таблиці.");
                return;
            }

            if (ShowModal(new MechanicEditWindow(_db, mechanic)))
                RefreshAll();
        }

        private void BtnDeleteMechanic_Click(object sender, RoutedEventArgs e)
        {
            if (MechanicsGrid.SelectedItem is not Mechanic mechanic)
            {
                Info("Оберіть майстра у таблиці.");
                return;
            }

            if (!Confirm($"Видалити майстра «{mechanic.FullName}»?")) return;

            var result = _db.DeleteMechanic(mechanic.Id);
            if (!result.Success) Warn(result.Message);
            RefreshAll();
        }

        private void BtnAddCatalogService_Click(object sender, RoutedEventArgs e)
        {
            if (ShowModal(new ServiceEditWindow(_db)))
                RefreshAll();
        }

        private void BtnEditCatalogService_Click(object sender, RoutedEventArgs e)
        {
            if (ServicesCatalogGrid.SelectedItem is not ServiceItem service)
            {
                Info("Оберіть послугу у таблиці.");
                return;
            }

            if (ShowModal(new ServiceEditWindow(_db, service)))
                RefreshAll();
        }

        private void BtnDeleteCatalogService_Click(object sender, RoutedEventArgs e)
        {
            if (ServicesCatalogGrid.SelectedItem is not ServiceItem service)
            {
                Info("Оберіть послугу у таблиці.");
                return;
            }

            if (!Confirm($"Видалити послугу «{service.Name}» з довідника?")) return;

            var result = _db.DeleteService(service.Id);
            if (!result.Success) Warn(result.Message);
            RefreshAll();
        }

        // =====================================================================
        //  5. СПОВІЩЕННЯ СКЛАДУ
        // =====================================================================

        private void LoadAlerts()
        {
            int? keep = (AlertsGrid.SelectedItem as Part)?.Id;
            var list = _db.GetPartsWithDeficit();
            AlertsGrid.ItemsSource = list;

            var selected = keep.HasValue ? list.FirstOrDefault(p => p.Id == keep.Value) : null;
            if (selected != null) AlertsGrid.SelectedItem = selected;

            AlertsEmptyText.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            AlertBadge.Visibility = list.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            AlertBadgeText.Text = list.Count.ToString(Uk);
        }

        private void BtnRestockAlert_Click(object sender, RoutedEventArgs e)
        {
            if (AlertsGrid.SelectedItem is not Part part)
            {
                Info("Оберіть деталь у таблиці, яку потрібно оприбуткувати.");
                return;
            }

            if (ShowModal(new RestockWindow(_db, part)))
                RefreshAll();
        }

        // =====================================================================
        //  ПОДВІЙНИЙ КЛІК ПО РЯДКУ = РЕДАГУВАННЯ
        // =====================================================================

        private void EditableGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (!IsOnRow(e.OriginalSource)) return;

            if (ReferenceEquals(sender, PartsGrid))
                BtnEditPart_Click(sender, e);
            else if (ReferenceEquals(sender, ClientsGrid))
                BtnEditClient_Click(sender, e);
            else if (ReferenceEquals(sender, VehiclesGrid))
                BtnEditVehicle_Click(sender, e);
            else if (ReferenceEquals(sender, MechanicsGrid))
                BtnEditMechanic_Click(sender, e);
            else if (ReferenceEquals(sender, ServicesCatalogGrid))
                BtnEditCatalogService_Click(sender, e);
            else if (ReferenceEquals(sender, AlertsGrid))
                BtnRestockAlert_Click(sender, e);
        }
    }
}
