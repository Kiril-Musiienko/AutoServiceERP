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
    /// Модальне вікно оприбуткування (поповнення залишку) запчастини на складі.
    /// </summary>
    public partial class RestockWindow : Window
    {
        private const int MaxRestockQuantity = 100_000;

        private readonly DatabaseService _db;
        private readonly Part _part;
        private readonly bool _isReady;

        public RestockWindow(DatabaseService db, Part part)
        {
            InitializeComponent();

            _db = db ?? throw new ArgumentNullException(nameof(db));
            _part = part ?? throw new ArgumentNullException(nameof(part));

            PartTitleText.Text = $"{part.DisplayName} ({part.StockStatusText})";
            CurrentStockText.Text = $"{part.StockQuantity} шт.";
            MinStockText.Text = $"{part.MinStockLevel} шт.";

            // Якщо позиція у дефіциті — підказуємо кількість, достатню для виходу з дефіциту.
            int suggested = part.StockQuantity <= part.MinStockLevel
                ? Math.Max(1, part.MinStockLevel - part.StockQuantity + 2)
                : 1;

            QuantityBox.Text = suggested.ToString(CultureInfo.InvariantCulture);
            QuantityBox.SelectAll();

            _isReady = true;
            UpdatePreview();
        }

        private void QuantityBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isReady) return;
            HideError();
            UpdatePreview();
        }

        private void QuickAdd_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || !int.TryParse(btn.Tag?.ToString(), out int delta))
                return;

            int current = TryParsePositiveInt(QuantityBox.Text, out int val) ? val : 0;
            int updated = Math.Min(MaxRestockQuantity, current + delta);
            QuantityBox.Text = updated.ToString(CultureInfo.InvariantCulture);
            QuantityBox.Focus();
            QuantityBox.CaretIndex = QuantityBox.Text.Length;
        }

        private void UpdatePreview()
        {
            if (!TryParsePositiveInt(QuantityBox.Text, out int addQty) || addQty > MaxRestockQuantity)
            {
                PreviewBorder.Visibility = Visibility.Collapsed;
                return;
            }

            int newStock = _part.StockQuantity + addQty;
            var after = new Part { StockQuantity = newStock, MinStockLevel = _part.MinStockLevel };

            string bg, fg;
            switch (after.StockState)
            {
                case StockStates.OutOfStock:
                    bg = "#FEE2E2"; fg = "#991B1B";
                    break;
                case StockStates.LowStock:
                    bg = "#FEF3C7"; fg = "#92400E";
                    break;
                default:
                    bg = "#DCFCE7"; fg = "#166534";
                    break;
            }

            PreviewBorder.Background = (Brush)new BrushConverter().ConvertFromString(bg)!;
            PreviewText.Foreground = (Brush)new BrushConverter().ConvertFromString(fg)!;
            PreviewText.Text = $"Новий залишок: {newStock} шт. ({after.StockStatusText})";
            PreviewBorder.Visibility = Visibility.Visible;
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            HideError();

            if (!TryParsePositiveInt(QuantityBox.Text, out int qty) || qty > MaxRestockQuantity)
            {
                ShowError($"Вкажіть цілу додатну кількість від 1 до {MaxRestockQuantity}.");
                QuantityBox.Focus();
                QuantityBox.SelectAll();
                return;
            }

            try
            {
                var result = _db.RestockPart(_part.Id, qty);
                if (!result.Success)
                {
                    ShowError(result.Message);
                    return;
                }

                DialogResult = true;
            }
            catch (Exception ex)
            {
                ShowError("Не вдалося оприбуткувати деталь: " + ex.Message);
            }
        }

        private static bool TryParsePositiveInt(string? text, out int value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            return int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value) && value > 0;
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
