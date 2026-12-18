#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using AutoServiceERP.Data;
using AutoServiceERP.Models;

namespace AutoServiceERP.Views
{
    /// <summary>
    /// Модальне вікно додавання послуги (роботи) до відкритого замовлення-наряду.
    /// </summary>
    public partial class AddOrderServiceWindow : Window
    {
        private const decimal MaxHours = 200m;

        private readonly DatabaseService _db;
        private readonly WorkOrder _order;
        private readonly List<ServiceItem> _allServices;
        private readonly bool _isReady;

        public AddOrderServiceWindow(DatabaseService db, WorkOrder order)
        {
            InitializeComponent();

            _db = db ?? throw new ArgumentNullException(nameof(db));
            _order = order ?? throw new ArgumentNullException(nameof(order));

            OrderInfoText.Text = $"Наряд {order.OrderNumber} · Майстер: {order.MechanicName}";
            RateReadOnlyBox.Text = $"{order.MechanicHourlyRate.ToString("N2", CultureInfo.CurrentCulture)} грн/год";

            _allServices = _db.GetServices();
            ServiceBox.ItemsSource = _allServices;

            _isReady = true;

            if (_allServices.Count > 0)
            {
                ServiceBox.SelectedIndex = 0;
                ApplySelectedServiceNorm();
            }
            else
            {
                ShowError("Довідник послуг порожній. Додайте послуги в розділі «Майстри та послуги».");
            }
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isReady) return;

            string query = SearchBox.Text.Trim();
            int? keepId = ServiceBox.SelectedValue as int?;

            var filtered = query.Length == 0
                ? _allServices
                : _allServices.Where(s =>
                    s.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    s.Category.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();

            ServiceBox.ItemsSource = filtered;
            if (keepId.HasValue && filtered.Any(s => s.Id == keepId.Value))
                ServiceBox.SelectedValue = keepId.Value;
            else if (filtered.Count > 0)
                ServiceBox.SelectedIndex = 0;
            else
                UpdateCostPreview();
        }

        private void ServiceBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isReady) return;
            ApplySelectedServiceNorm();
        }

        private void ApplySelectedServiceNorm()
        {
            if (ServiceBox.SelectedItem is ServiceItem item)
            {
                HoursBox.Text = item.DefaultNormHours.ToString("0.0#", CultureInfo.CurrentCulture);
            }
            UpdateCostPreview();
        }

        private void HoursBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isReady) return;
            HideError();
            UpdateCostPreview();
        }

        private void UpdateCostPreview()
        {
            if (ServiceBox.SelectedItem is not ServiceItem ||
                !TryParseDecimal(HoursBox.Text, out decimal hours) ||
                hours <= 0 || hours > MaxHours)
            {
                CostPreviewBorder.Visibility = Visibility.Collapsed;
                return;
            }

            decimal total = Math.Round(hours * _order.MechanicHourlyRate, 2);
            CostPreviewText.Text =
                $"Розрахункова вартість: {hours.ToString("0.##", CultureInfo.CurrentCulture)} н-год × " +
                $"{_order.MechanicHourlyRate.ToString("N2", CultureInfo.CurrentCulture)} грн/год = " +
                $"{total.ToString("N2", CultureInfo.CurrentCulture)} грн";
            CostPreviewBorder.Visibility = Visibility.Visible;
        }

        private void BtnAdd_Click(object sender, RoutedEventArgs e)
        {
            HideError();

            if (ServiceBox.SelectedItem is not ServiceItem service)
            {
                Fail("Оберіть послугу зі списку.", ServiceBox);
                return;
            }

            if (!TryParseDecimal(HoursBox.Text, out decimal hours) || hours <= 0 || hours > MaxHours)
            {
                Fail($"Вкажіть додатну кількість нормо-годин, не більше {MaxHours:0} (наприклад, 1,5).", HoursBox);
                return;
            }

            try
            {
                var result = _db.AddServiceToOrder(_order.Id, service.Id, Math.Round(hours, 2));
                if (!result.Success)
                {
                    ShowError(result.Message);
                    return;
                }

                DialogResult = true;
            }
            catch (Exception ex)
            {
                ShowError("Не вдалося додати послугу: " + ex.Message);
            }
        }

        private static bool TryParseDecimal(string? text, out decimal value)
        {
            value = 0m;
            if (string.IsNullOrWhiteSpace(text)) return false;

            string normalized = text.Trim()
                .Replace(" ", string.Empty)
                .Replace(" ", string.Empty)
                .Replace(',', '.');

            return decimal.TryParse(normalized, NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out value);
        }

        private void Fail(string message, Control field)
        {
            ShowError(message);
            field.Focus();
        }

        private void ShowError(string message)
        {
            ErrorText.Text = message;
            ErrorText.Visibility = Visibility.Visible;
        }

        private void HideError()
        {
            ErrorText.Text = string.Empty;
            ErrorText.Visibility = Visibility.Collapsed;
        }
    }
}
