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
    /// Модальне вікно створення нового замовлення-наряду.
    /// Після успішного створення заповнює CreatedOrderId та встановлює DialogResult = true.
    /// </summary>
    public partial class NewWorkOrderWindow : Window
    {
        private readonly DatabaseService _db;
        private readonly List<Vehicle> _allVehicles;
        private readonly bool _isReady;

        /// <summary>Ідентифікатор щойно створеного замовлення-наряду.</summary>
        public int CreatedOrderId { get; private set; }

        public NewWorkOrderWindow(DatabaseService db)
        {
            InitializeComponent();

            _db = db ?? throw new ArgumentNullException(nameof(db));

            _allVehicles = _db.GetVehicles();
            var mechanics = _db.GetMechanics(onlyActive: true);

            VehicleBox.ItemsSource = _allVehicles;
            if (_allVehicles.Count > 0)
                VehicleBox.SelectedIndex = 0;

            MechanicBox.ItemsSource = mechanics;
            if (mechanics.Count > 0)
                MechanicBox.SelectedIndex = 0;

            _isReady = true;
            UpdateMechanicRateHint();

            if (_allVehicles.Count == 0)
                ShowError("У базі немає жодного автомобіля. Спочатку додайте клієнта та його авто в розділі «Клієнти та авто».");
            else if (mechanics.Count == 0)
                ShowError("Немає жодного активного майстра. Додайте або активуйте майстра в розділі «Майстри та послуги».");
        }

        private void VehicleSearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isReady) return;

            string query = VehicleSearchBox.Text.Trim();
            int? keepId = VehicleBox.SelectedValue as int?;

            List<Vehicle> filtered;
            if (query.Length == 0)
            {
                filtered = _allVehicles;
            }
            else
            {
                filtered = _allVehicles.Where(v =>
                    v.CarWithOwner.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    v.VinCode.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            VehicleBox.ItemsSource = filtered;
            if (keepId.HasValue && filtered.Any(v => v.Id == keepId.Value))
                VehicleBox.SelectedValue = keepId.Value;
            else if (filtered.Count > 0)
                VehicleBox.SelectedIndex = 0;
        }

        private void MechanicBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isReady) return;
            UpdateMechanicRateHint();
        }

        private void UpdateMechanicRateHint()
        {
            if (MechanicBox.SelectedItem is Mechanic m)
            {
                RatePreviewText.Text = $"Ставка обраного майстра: {m.HourlyRate.ToString("N2", CultureInfo.CurrentCulture)} грн / нормо-год";
                RatePreviewBorder.Visibility = Visibility.Visible;
            }
            else
            {
                RatePreviewBorder.Visibility = Visibility.Collapsed;
            }
        }

        private void BtnCreate_Click(object sender, RoutedEventArgs e)
        {
            HideError();

            if (VehicleBox.SelectedValue is not int vehicleId)
            {
                Fail("Оберіть автомобіль клієнта.", VehicleBox);
                return;
            }

            if (MechanicBox.SelectedValue is not int mechanicId)
            {
                Fail("Оберіть відповідального майстра.", MechanicBox);
                return;
            }

            string complaint = ComplaintBox.Text.Trim();

            try
            {
                CreatedOrderId = _db.CreateWorkOrder(vehicleId, mechanicId, complaint);
                DialogResult = true;
            }
            catch (Exception ex)
            {
                ShowError("Не вдалося створити замовлення-наряд: " + ex.Message);
            }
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
