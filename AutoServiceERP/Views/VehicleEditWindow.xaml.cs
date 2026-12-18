#nullable enable
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using AutoServiceERP.Data;
using AutoServiceERP.Models;

namespace AutoServiceERP.Views
{
    /// <summary>
    /// Модальне вікно додавання / редагування автомобіля.
    /// Зберігає зміни в БД самостійно; DialogResult = true означає, що дані змінено.
    /// </summary>
    public partial class VehicleEditWindow : Window
    {
        private const int MinYear = 1950;

        private readonly DatabaseService _db;
        private readonly Vehicle? _vehicle;

        public VehicleEditWindow(DatabaseService db, int clientId, Vehicle? vehicle = null)
        {
            InitializeComponent();

            _db = db ?? throw new ArgumentNullException(nameof(db));
            _vehicle = vehicle;

            ClientBox.ItemsSource = _db.GetClients();
            ClientBox.SelectedValue = clientId;

            if (vehicle == null)
            {
                Title = "Новий автомобіль";
                HeaderText.Text = "Новий автомобіль";
                return;
            }

            Title = "Редагування автомобіля";
            HeaderText.Text = "Редагування автомобіля";
            SubHeaderText.Text = $"{vehicle.Brand} {vehicle.Model} · {vehicle.LicensePlate}";

            // Працюємо зі значеннями, а не з самим об'єктом, щоб «Скасувати» не змінював рядок у таблиці.
            ClientBox.SelectedValue = vehicle.ClientId;
            BrandBox.Text = vehicle.Brand;
            ModelBox.Text = vehicle.Model;
            YearBox.Text = vehicle.Year.ToString(CultureInfo.InvariantCulture);
            PlateBox.Text = vehicle.LicensePlate;
            VinBox.Text = vehicle.VinCode;
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            HideError();

            if (ClientBox.SelectedValue is not int clientId)
            {
                Fail("Оберіть власника автомобіля.", ClientBox);
                return;
            }

            string brand = BrandBox.Text.Trim();
            string model = ModelBox.Text.Trim();
            string plate = PlateBox.Text.Trim().ToUpperInvariant();
            string vin = VinBox.Text.Trim().ToUpperInvariant();

            if (brand.Length == 0) { Fail("Вкажіть марку автомобіля.", BrandBox); return; }
            if (model.Length == 0) { Fail("Вкажіть модель автомобіля.", ModelBox); return; }

            int maxYear = DateTime.Now.Year + 1;
            if (!int.TryParse(YearBox.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int year)
                || year < MinYear || year > maxYear)
            {
                Fail($"Рік випуску має бути числом від {MinYear} до {maxYear}.", YearBox);
                return;
            }

            if (plate.Length == 0) { Fail("Вкажіть державний номер.", PlateBox); return; }

            if (vin.Length != 0 && vin.Length != 17)
            {
                Fail($"VIN-код має містити рівно 17 символів (зараз {vin.Length}) або бути порожнім.", VinBox);
                return;
            }

            var result = new Vehicle
            {
                Id = _vehicle?.Id ?? 0,
                ClientId = clientId,
                Brand = brand,
                Model = model,
                Year = year,
                LicensePlate = plate,
                VinCode = vin
            };

            try
            {
                if (_vehicle == null) _db.AddVehicle(result);
                else _db.UpdateVehicle(result);

                DialogResult = true;
            }
            catch (Exception ex)
            {
                ShowError("Не вдалося зберегти автомобіль: " + ex.Message);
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
