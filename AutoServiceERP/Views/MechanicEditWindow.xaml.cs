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
    /// Модальне вікно додавання / редагування майстра.
    /// Зберігає зміни в БД самостійно; DialogResult = true означає, що дані змінено.
    /// </summary>
    public partial class MechanicEditWindow : Window
    {
        private const decimal MaxRate = 100_000m;

        private readonly DatabaseService _db;
        private readonly Mechanic? _mechanic;

        public MechanicEditWindow(DatabaseService db, Mechanic? mechanic = null)
        {
            InitializeComponent();

            _db = db ?? throw new ArgumentNullException(nameof(db));
            _mechanic = mechanic;

            if (mechanic == null)
            {
                Title = "Новий майстер";
                HeaderText.Text = "Новий майстер";
                return;
            }

            Title = "Редагування майстра";
            HeaderText.Text = "Редагування майстра";
            SubHeaderText.Text = mechanic.FullName;
            RateHintText.Visibility = Visibility.Visible;

            // Копіюємо значення, а не редагуємо об'єкт із таблиці — «Скасувати» нічого не змінює.
            NameBox.Text = mechanic.FullName;
            SpecBox.Text = mechanic.Specialization;
            RateBox.Text = mechanic.HourlyRate.ToString("0.##", CultureInfo.CurrentCulture);
            PhoneBox.Text = mechanic.Phone;
            ActiveCheck.IsChecked = mechanic.IsActive;
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            HideError();

            string name = NameBox.Text.Trim();
            if (name.Length == 0) { Fail("Вкажіть ПІБ майстра.", NameBox); return; }

            if (!TryParseDecimal(RateBox.Text, out decimal rate) || rate <= 0 || rate > MaxRate)
            {
                Fail("Ставка має бути додатним числом, грн за нормо-годину (наприклад, 850).", RateBox);
                return;
            }

            var result = new Mechanic
            {
                Id = _mechanic?.Id ?? 0,
                FullName = name,
                Specialization = SpecBox.Text.Trim(),
                HourlyRate = Math.Round(rate, 2),
                Phone = PhoneBox.Text.Trim(),
                IsActive = ActiveCheck.IsChecked == true
            };

            try
            {
                if (_mechanic == null) _db.AddMechanic(result);
                else _db.UpdateMechanic(result);

                DialogResult = true;
            }
            catch (Exception ex)
            {
                ShowError("Не вдалося зберегти майстра: " + ex.Message);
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
