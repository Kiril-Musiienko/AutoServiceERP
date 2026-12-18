#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AutoServiceERP.Data;
using AutoServiceERP.Models;

namespace AutoServiceERP.Views
{
    /// <summary>
    /// Модальне вікно додавання запчастини до відкритого замовлення-наряду.
    /// Списання зі складу відбувається пізніше — транзакційно при закритті наряду.
    /// </summary>
    public partial class AddOrderPartWindow : Window
    {
        private const int MaxQuantity = 10_000;

        private readonly DatabaseService _db;
        private readonly WorkOrder _order;
        private readonly List<Part> _allParts;
        private readonly bool _isReady;

        public AddOrderPartWindow(DatabaseService db, WorkOrder order)
        {
            InitializeComponent();

            _db = db ?? throw new ArgumentNullException(nameof(db));
            _order = order ?? throw new ArgumentNullException(nameof(order));

            OrderInfoText.Text = $"Наряд {order.OrderNumber} · {order.CarDisplay}";

            _allParts = _db.GetParts();
            PartBox.ItemsSource = _allParts;

            _isReady = true;

            if (_allParts.Count > 0)
            {
                PartBox.SelectedIndex = 0;
                UpdatePartPreview();
            }
            else
            {
                ShowError("На складі немає жодної запчастини. Спочатку додайте деталі в розділі «Склад запчастин».");
            }
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isReady) return;

            string query = SearchBox.Text.Trim();
            int? keepId = PartBox.SelectedValue as int?;

            var filtered = query.Length == 0
                ? _allParts
                : _allParts.Where(p =>
                    p.Sku.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    p.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    p.Category.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();

            PartBox.ItemsSource = filtered;
            if (keepId.HasValue && filtered.Any(p => p.Id == keepId.Value))
                PartBox.SelectedValue = keepId.Value;
            else if (filtered.Count > 0)
                PartBox.SelectedIndex = 0;
            else
                UpdatePartPreview();
        }

        private void PartBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isReady) return;
            HideError();
            UpdatePartPreview();
        }

        private void QuantityBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isReady) return;
            HideError();
            UpdatePartPreview();
        }

        private void UpdatePartPreview()
        {
            if (PartBox.SelectedItem is not Part part)
            {
                PriceReadOnlyBox.Text = string.Empty;
                StockReadOnlyBox.Text = string.Empty;
                PreviewBorder.Visibility = Visibility.Collapsed;
                return;
            }

            PriceReadOnlyBox.Text = $"{part.UnitPrice.ToString("N2", CultureInfo.CurrentCulture)} грн";
            StockReadOnlyBox.Text = $"{part.StockQuantity} шт.";

            if (!TryParsePositiveInt(QuantityBox.Text, out int qty) || qty > MaxQuantity)
            {
                PreviewBorder.Visibility = Visibility.Collapsed;
                return;
            }

            decimal total = Math.Round(qty * part.UnitPrice, 2);

            if (qty > part.StockQuantity)
            {
                string bg = part.StockQuantity == 0 ? "#FEE2E2" : "#FEF3C7";
                string fg = part.StockQuantity == 0 ? "#991B1B" : "#92400E";
                PreviewBorder.Background = (Brush)new BrushConverter().ConvertFromString(bg)!;
                PreviewText.Foreground = (Brush)new BrushConverter().ConvertFromString(fg)!;
                PreviewText.Text =
                    $"Сума: {total.ToString("N2", CultureInfo.CurrentCulture)} грн · " +
                    $"Увага: на складі лише {part.StockQuantity} шт. (закриття наряду потребуватиме поповнення).";
            }
            else
            {
                PreviewBorder.Background = (Brush)new BrushConverter().ConvertFromString("#DCFCE7")!;
                PreviewText.Foreground = (Brush)new BrushConverter().ConvertFromString("#166534")!;
                PreviewText.Text =
                    $"Сума позиції: {qty} шт. × {part.UnitPrice.ToString("N2", CultureInfo.CurrentCulture)} грн = " +
                    $"{total.ToString("N2", CultureInfo.CurrentCulture)} грн (на складі достатньо)";
            }

            PreviewBorder.Visibility = Visibility.Visible;
        }

        private void BtnAdd_Click(object sender, RoutedEventArgs e)
        {
            HideError();

            if (PartBox.SelectedItem is not Part part)
            {
                Fail("Оберіть запчастину зі списку.", PartBox);
                return;
            }

            if (!TryParsePositiveInt(QuantityBox.Text, out int qty) || qty > MaxQuantity)
            {
                Fail($"Кількість має бути цілим числом від 1 до {MaxQuantity}.", QuantityBox);
                return;
            }

            try
            {
                var result = _db.AddPartToOrder(_order.Id, part.Id, qty);
                if (!result.Success)
                {
                    ShowError(result.Message);
                    return;
                }

                // Якщо додана кількість перевищує залишок — попереджаємо користувача перед закриттям діалогу.
                if (result.Message.Contains("увага", StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show(this, result.Message, "Попередження складу",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                }

                DialogResult = true;
            }
            catch (Exception ex)
            {
                ShowError("Не вдалося додати запчастину: " + ex.Message);
            }
        }

        private static bool TryParsePositiveInt(string? text, out int value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            return int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value) && value > 0;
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
