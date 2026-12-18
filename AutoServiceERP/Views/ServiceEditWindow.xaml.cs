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
    /// Модальне вікно додавання / редагування послуги з довідника.
    /// Зберігає зміни в БД самостійно; DialogResult = true означає, що дані змінено.
    /// </summary>
    public partial class ServiceEditWindow : Window
    {
        private const decimal MaxHours = 200m;

        private readonly DatabaseService _db;
        private readonly ServiceItem? _service;

        public ServiceEditWindow(DatabaseService db, ServiceItem? service = null)
        {
            InitializeComponent();

            _db = db ?? throw new ArgumentNullException(nameof(db));
            _service = service;

            if (service == null)
            {
                Title = "Нова послуга";
                HeaderText.Text = "Нова послуга";
                return;
            }

            Title = "Редагування послуги";
            HeaderText.Text = "Редагування послуги";
            SubHeaderText.Text = service.Name;

            // Копіюємо значення, а не редагуємо об'єкт із таблиці — «Скасувати» нічого не змінює.
            NameBox.Text = service.Name;
            CategoryBox.Text = service.Category;
            HoursBox.Text = service.DefaultNormHours.ToString("0.0#", CultureInfo.CurrentCulture);
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            HideError();

            string name = NameBox.Text.Trim();
            if (name.Length == 0) { Fail("Вкажіть назву послуги.", NameBox); return; }

            if (!TryParseDecimal(HoursBox.Text, out decimal hours) || hours <= 0 || hours > MaxHours)
            {
                Fail($"Норма має бути додатним числом нормо-годин, не більше {MaxHours:0} (наприклад, 1,5).", HoursBox);
                return;
            }

            var result = new ServiceItem
            {
                Id = _service?.Id ?? 0,
                Name = name,
                Category = CategoryBox.Text.Trim(),
                DefaultNormHours = Math.Round(hours, 2)
            };

            try
            {
                if (_service == null) _db.AddService(result);
                else _db.UpdateService(result);

                DialogResult = true;
            }
            catch (Exception ex)
            {
                ShowError("Не вдалося зберегти послугу: " + ex.Message);
            }
        }

        private static bool TryParseDecimal(string? text, out decimal value)
        {
            value = 0m;
            if (string.IsNullOrWhiteSpace(text)) return false;

            // Дозволяємо і кому, і крапку; пробіли (в т.ч. нерозривні) ігноруємо.
            string normalized = text.Trim()
                .Replace("\u00A0", string.Empty)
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
