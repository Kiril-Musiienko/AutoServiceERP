#nullable enable
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AutoServiceERP.Data;
using AutoServiceERP.Models;

namespace AutoServiceERP.Views
{
    /// <summary>
    /// Модальне вікно додавання / редагування запчастини.
    /// Зберігає зміни в БД самостійно; DialogResult = true означає, що дані змінено.
    /// </summary>
    public partial class PartEditWindow : Window
    {
        private const decimal MaxPrice = 10_000_000m;

        private readonly DatabaseService _db;
        private readonly Part? _part;
        private readonly bool _isReady;

        public PartEditWindow(DatabaseService db, Part? part = null)
        {
            InitializeComponent();

            _db = db ?? throw new ArgumentNullException(nameof(db));
            _part = part;

            if (part == null)
            {
                Title = "Нова запчастина";
                HeaderText.Text = "Нова запчастина";
                StockBox.Text = "0";
                MinBox.Text = "0";
            }
            else
            {
                Title = "Редагування запчастини";
                HeaderText.Text = "Редагування запчастини";
                SubHeaderText.Text = part.DisplayName;

                // Копіюємо значення, а не редагуємо об'єкт із таблиці — «Скасувати» нічого не змінює.
                SkuBox.Text = part.Sku;
                NameBox.Text = part.Name;
                CategoryBox.Text = part.Category;
                PriceBox.Text = part.UnitPrice.ToString("0.00", CultureInfo.CurrentCulture);
                StockBox.Text = part.StockQuantity.ToString(CultureInfo.InvariantCulture);
                MinBox.Text = part.MinStockLevel.ToString(CultureInfo.InvariantCulture);
            }

            _isReady = true;
            UpdateStatusPreview();
        }

        // --- Живий попередній перегляд статусу залишку ---

        private void StockFields_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isReady) return;
            UpdateStatusPreview();
        }

        private void UpdateStatusPreview()
        {
            if (!TryParseNonNegativeInt(StockBox.Text, out int stock) ||
                !TryParseNonNegativeInt(MinBox.Text, out int min))
            {
                StatusPreview.Visibility = Visibility.Collapsed;
                return;
            }

            var preview = new Part { StockQuantity = stock, MinStockLevel = min };

            string background, foreground;
            switch (preview.StockState)
            {
                case StockStates.OutOfStock:
                    background = "#FEE2E2"; foreground = "#991B1B";
                    break;
                case StockStates.LowStock:
                    background = "#FEF3C7"; foreground = "#92400E";
                    break;
                default:
                    background = "#DCFCE7"; foreground = "#166534";
                    break;
            }

            StatusPreview.Background = (Brush)new BrushConverter().ConvertFromString(background)!;
            StatusPreviewText.Foreground = (Brush)new BrushConverter().ConvertFromString(foreground)!;
            StatusPreviewText.Text = "Статус на складі: " + preview.StockStatusText;
            StatusPreview.Visibility = Visibility.Visible;
        }

        // --- Збереження ---

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            HideError();

            string sku = SkuBox.Text.Trim();
            string name = NameBox.Text.Trim();
            string category = CategoryBox.Text.Trim();

            if (sku.Length == 0) { Fail("Вкажіть артикул (він має бути унікальним).", SkuBox); return; }
            if (name.Length == 0) { Fail("Вкажіть назву запчастини.", NameBox); return; }

            if (!TryParseDecimal(PriceBox.Text, out decimal price) || price <= 0 || price > MaxPrice)
            {
                Fail("Ціна має бути додатним числом (наприклад, 1250 або 1250,50).", PriceBox);
                return;
            }

            if (!TryParseNonNegativeInt(StockBox.Text, out int stock))
            {
                Fail("Залишок має бути цілим невід'ємним числом.", StockBox);
                return;
            }

            if (!TryParseNonNegativeInt(MinBox.Text, out int min))
            {
                Fail("Мінімальний рівень має бути цілим невід'ємним числом.", MinBox);
                return;
            }

            var result = new Part
            {
                Id = _part?.Id ?? 0,
                Sku = sku,
                Name = name,
                Category = category,
                UnitPrice = Math.Round(price, 2),
                StockQuantity = stock,
                MinStockLevel = min
            };

            try
            {
                if (_part == null) _db.AddPart(result);
                else _db.UpdatePart(result);

                DialogResult = true;
            }
            catch (InvalidOperationException ex)
            {
                // Дублікат артикула або порушення обмежень — повідомлення вже підготовлене сервісом БД.
                ShowError(ex.Message);
                SkuBox.Focus();
                SkuBox.SelectAll();
            }
            catch (Exception ex)
            {
                ShowError("Не вдалося зберегти запчастину: " + ex.Message);
            }
        }

        // --- Допоміжні методи ---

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

        private static bool TryParseNonNegativeInt(string? text, out int value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            return int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value);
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
