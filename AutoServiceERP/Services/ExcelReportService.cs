#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AutoServiceERP.Models;
using ClosedXML.Excel;

namespace AutoServiceERP.Services
{
    /// <summary>Експорт документів СТО в Excel (.xlsx) через ClosedXML.</summary>
    public class ExcelReportService
    {
        private const string CompanyName = "СТО «AutoService ERP»";
        private const string MoneyFormat = "#,##0.00";
        private const int LastColumn = 6; // A..F

        private static readonly XLColor HeaderFill = XLColor.FromHtml("#1F3864");
        private static readonly XLColor SectionFill = XLColor.FromHtml("#D9E2F3");
        private static readonly XLColor SubtotalFill = XLColor.FromHtml("#F2F2F2");
        private static readonly XLColor GrandTotalFill = XLColor.FromHtml("#FFD966");
        private static readonly XLColor LabelFill = XLColor.FromHtml("#EDEDED");

        /// <summary>
        /// Формує оформлений «Акт виконаних робіт» для замовлення-наряду та зберігає його у filePath.
        /// </summary>
        public void ExportWorkOrderAct(WorkOrder order, List<OrderServiceItem> services,
            List<OrderPartItem> parts, string filePath)
        {
            if (order == null) throw new ArgumentNullException(nameof(order));
            if (services == null) throw new ArgumentNullException(nameof(services));
            if (parts == null) throw new ArgumentNullException(nameof(parts));
            if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentException("Не вказано шлях до файлу.", nameof(filePath));

            string? directory = Path.GetDirectoryName(Path.GetFullPath(filePath));
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("Акт");

            ws.Style.Font.FontName = "Calibri";
            ws.Style.Font.FontSize = 11;
            ws.ShowGridLines = false;

            int row = 1;

            // ---------- Шапка ----------
            WriteMerged(ws, row, 1, LastColumn, CompanyName, bold: true, size: 16, center: true);
            ws.Row(row).Height = 26;
            row++;

            WriteMerged(ws, row, 1, LastColumn, $"АКТ ВИКОНАНИХ РОБІТ № {order.OrderNumber}", bold: true, size: 15, center: true);
            ws.Row(row).Height = 24;
            row++;

            DateTime actDate = order.ClosedAt ?? DateTime.Now;
            WriteMerged(ws, row, 1, LastColumn, $"від {actDate:dd.MM.yyyy}", bold: false, size: 11, center: true);
            row += 2;

            // ---------- Реквізити ----------
            string clientText = string.IsNullOrWhiteSpace(order.ClientPhone)
                ? order.ClientName
                : $"{order.ClientName}, тел. {order.ClientPhone}";

            WriteInfoRow(ws, ref row, "Замовник:", clientText);
            WriteInfoRow(ws, ref row, "Автомобіль:", $"{order.VehicleBrand} {order.VehicleModel}, {order.VehicleYear} р.в.");
            WriteInfoRow(ws, ref row, "Держномер / VIN-код:",
                string.IsNullOrWhiteSpace(order.VinCode) ? order.LicensePlate : $"{order.LicensePlate} / {order.VinCode}");
            WriteInfoRow(ws, ref row, "Майстер (виконавець):", order.MechanicName);
            WriteInfoRow(ws, ref row, "Дата прийому авто:", order.CreatedAt.ToString("dd.MM.yyyy HH:mm"));
            WriteInfoRow(ws, ref row, "Дата закриття наряду:", order.ClosedAt.HasValue ? order.ClosedAt.Value.ToString("dd.MM.yyyy HH:mm") : "—");
            WriteInfoRow(ws, ref row, "Статус:", order.Status);
            WriteInfoRow(ws, ref row, "Скарга клієнта:",
                string.IsNullOrWhiteSpace(order.ClientComplaint) ? "—" : order.ClientComplaint, wrap: true);
            row++;

            // ---------- Таблиця робіт ----------
            WriteSectionTitle(ws, row, "ВИКОНАНІ РОБОТИ");
            row++;

            WriteTableHeader(ws, row, "№", "Найменування роботи", "Виконавець", "Нормо-годин", "Ставка, грн/год", "Сума, грн");
            row++;

            decimal laborTotal = 0m;
            if (services.Count == 0)
            {
                WriteEmptyRow(ws, row, "Роботи не виконувались");
                row++;
            }
            else
            {
                int index = 1;
                foreach (var s in services)
                {
                    decimal line = Math.Round(s.NormHours * s.HourlyRateSnapshot, 2);
                    laborTotal += line;

                    ws.Cell(row, 1).Value = index++;
                    ws.Cell(row, 2).Value = s.ServiceNameSnapshot;
                    ws.Cell(row, 3).Value = order.MechanicName;
                    ws.Cell(row, 4).Value = s.NormHours;
                    ws.Cell(row, 5).Value = s.HourlyRateSnapshot;
                    ws.Cell(row, 6).Value = line;

                    StyleBodyRow(ws, row, quantityFormat: "0.00");
                    row++;
                }
            }

            WriteSubtotalRow(ws, row, "Разом за роботи:", laborTotal);
            row += 2;

            // ---------- Таблиця запчастин ----------
            WriteSectionTitle(ws, row, "ВИКОРИСТАНІ ЗАПЧАСТИНИ ТА МАТЕРІАЛИ");
            row++;

            WriteTableHeader(ws, row, "№", "Найменування", "Артикул", "Кількість, шт.", "Ціна, грн", "Сума, грн");
            row++;

            decimal partsTotal = 0m;
            if (parts.Count == 0)
            {
                WriteEmptyRow(ws, row, "Запчастини не використовувались");
                row++;
            }
            else
            {
                int index = 1;
                foreach (var p in parts)
                {
                    decimal line = Math.Round(p.Quantity * p.UnitPriceSnapshot, 2);
                    partsTotal += line;

                    ws.Cell(row, 1).Value = index++;
                    ws.Cell(row, 2).Value = p.PartNameSnapshot;
                    ws.Cell(row, 3).Value = p.SkuSnapshot;
                    ws.Cell(row, 4).Value = p.Quantity;
                    ws.Cell(row, 5).Value = p.UnitPriceSnapshot;
                    ws.Cell(row, 6).Value = line;

                    StyleBodyRow(ws, row, quantityFormat: "0");
                    row++;
                }
            }

            WriteSubtotalRow(ws, row, "Разом за запчастини:", partsTotal);
            row += 2;

            // ---------- Загальна сума ----------
            decimal grandTotal = laborTotal + partsTotal;

            var totalLabel = ws.Range(row, 1, row, LastColumn - 1);
            totalLabel.Merge();
            totalLabel.FirstCell().Value = "ВСЬОГО ДО СПЛАТИ, грн:";
            totalLabel.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

            var totalValue = ws.Cell(row, LastColumn);
            totalValue.Value = grandTotal;
            totalValue.Style.NumberFormat.Format = MoneyFormat;
            totalValue.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

            var totalRange = ws.Range(row, 1, row, LastColumn);
            totalRange.Style.Font.Bold = true;
            totalRange.Style.Font.FontSize = 14;
            totalRange.Style.Fill.BackgroundColor = GrandTotalFill;
            totalRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            totalRange.Style.Border.OutsideBorder = XLBorderStyleValues.Medium;
            totalRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
            ws.Row(row).Height = 28;
            row += 2;

            // ---------- Підтвердження та підписи ----------
            WriteMerged(ws, row, 1, LastColumn,
                "Роботи виконано в повному обсязі та в узгоджені терміни. Замовник претензій до обсягу, якості та термінів виконання робіт не має.",
                bold: false, size: 10, center: false, wrap: true);
            ws.Row(row).Height = 30;
            row += 2;

            WriteMerged(ws, row, 1, 3, "Виконавець (СТО «AutoService ERP»):", bold: true, size: 11, center: false);
            WriteMerged(ws, row, 4, LastColumn, "Замовник:", bold: true, size: 11, center: false);
            row++;

            ws.Row(row).Height = 34;
            WriteMerged(ws, row, 1, 3, $"______________________ / {order.MechanicName} /", bold: false, size: 11, center: false);
            WriteMerged(ws, row, 4, LastColumn, $"______________________ / {order.ClientName} /", bold: false, size: 11, center: false);
            ws.Range(row, 1, row, LastColumn).Style.Alignment.Vertical = XLAlignmentVerticalValues.Bottom;
            row++;

            WriteMerged(ws, row, 1, 3, "(підпис)                              (прізвище, ініціали)", bold: false, size: 9, center: false);
            WriteMerged(ws, row, 4, LastColumn, "(підпис)                (прізвище, ініціали)", bold: false, size: 9, center: false);
            ws.Range(row, 1, row, LastColumn).Style.Font.Italic = true;
            ws.Range(row, 1, row, LastColumn).Style.Font.FontColor = XLColor.Gray;
            row++;

            WriteMerged(ws, row, 1, 3, "М.П.", bold: false, size: 10, center: false);

            // ---------- Ширини колонок ----------
            ws.Columns().AdjustToContents();
            ApplyColumnWidthLimits(ws);

            // ---------- Друк ----------
            ws.PageSetup.PageOrientation = XLPageOrientation.Portrait;
            ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
            ws.PageSetup.FitToPages(1, 0);
            ws.PageSetup.Margins.Left = 0.5;
            ws.PageSetup.Margins.Right = 0.5;
            ws.PageSetup.Margins.Top = 0.6;
            ws.PageSetup.Margins.Bottom = 0.6;

            workbook.SaveAs(filePath);
        }

        // =====================================================================
        //  ДОПОМІЖНІ МЕТОДИ ОФОРМЛЕННЯ
        // =====================================================================

        /// <summary>Мінімальні/максимальні ширини, щоб довгі тексти (скарга, підписи) не розтягували таблицю.</summary>
        private static void ApplyColumnWidthLimits(IXLWorksheet ws)
        {
            double[] min = { 6, 36, 22, 14, 16, 16 };
            double[] max = { 6, 56, 30, 16, 18, 20 };

            for (int i = 1; i <= LastColumn; i++)
            {
                double width = ws.Column(i).Width;
                ws.Column(i).Width = Math.Min(Math.Max(width, min[i - 1]), max[i - 1]);
            }
        }

        private static void WriteMerged(IXLWorksheet ws, int row, int fromCol, int toCol, string text,
            bool bold, double size, bool center, bool wrap = false)
        {
            var range = ws.Range(row, fromCol, row, toCol);
            range.Merge();
            range.FirstCell().Value = text;
            range.Style.Font.Bold = bold;
            range.Style.Font.FontSize = size;
            range.Style.Alignment.Horizontal = center ? XLAlignmentHorizontalValues.Center : XLAlignmentHorizontalValues.Left;
            range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            range.Style.Alignment.WrapText = wrap;
        }

        /// <summary>Рядок реквізитів: підпис (A:B) та значення (C:F).</summary>
        private static void WriteInfoRow(IXLWorksheet ws, ref int row, string label, string value, bool wrap = false)
        {
            var labelRange = ws.Range(row, 1, row, 2);
            labelRange.Merge();
            labelRange.FirstCell().Value = label;
            labelRange.Style.Font.Bold = true;
            labelRange.Style.Fill.BackgroundColor = LabelFill;

            var valueRange = ws.Range(row, 3, row, LastColumn);
            valueRange.Merge();
            valueRange.FirstCell().Value = value;
            valueRange.Style.Alignment.WrapText = true;

            var full = ws.Range(row, 1, row, LastColumn);
            full.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            full.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            full.Style.Border.InsideBorder = XLBorderStyleValues.Thin;

            // Висота об'єднаних комірок автоматично не підбирається — оцінюємо вручну
            int lines = wrap ? Math.Max(1, (int)Math.Ceiling(value.Length / 60.0)) : 1;
            ws.Row(row).Height = Math.Max(18, lines * 16);

            row++;
        }

        private static void WriteSectionTitle(IXLWorksheet ws, int row, string title)
        {
            var range = ws.Range(row, 1, row, LastColumn);
            range.Merge();
            range.FirstCell().Value = title;
            range.Style.Font.Bold = true;
            range.Style.Font.FontSize = 12;
            range.Style.Fill.BackgroundColor = SectionFill;
            range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            range.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            ws.Row(row).Height = 22;
        }

        private static void WriteTableHeader(IXLWorksheet ws, int row, params string[] headers)
        {
            for (int i = 0; i < headers.Length; i++)
                ws.Cell(row, i + 1).Value = headers[i];

            var range = ws.Range(row, 1, row, headers.Length);
            range.Style.Font.Bold = true;
            range.Style.Font.FontColor = XLColor.White;
            range.Style.Fill.BackgroundColor = HeaderFill;
            range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            range.Style.Alignment.WrapText = true;
            range.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            range.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
            ws.Row(row).Height = 22;
        }

        private static void StyleBodyRow(IXLWorksheet ws, int row, string quantityFormat)
        {
            var range = ws.Range(row, 1, row, LastColumn);
            range.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            range.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
            range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

            ws.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Cell(row, 4).Style.NumberFormat.Format = quantityFormat;
            ws.Cell(row, 4).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            ws.Cell(row, 5).Style.NumberFormat.Format = MoneyFormat;
            ws.Cell(row, 5).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            ws.Cell(row, 6).Style.NumberFormat.Format = MoneyFormat;
            ws.Cell(row, 6).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        }

        private static void WriteEmptyRow(IXLWorksheet ws, int row, string text)
        {
            var range = ws.Range(row, 1, row, LastColumn);
            range.Merge();
            range.FirstCell().Value = text;
            range.Style.Font.Italic = true;
            range.Style.Font.FontColor = XLColor.Gray;
            range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            range.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        }

        private static void WriteSubtotalRow(IXLWorksheet ws, int row, string label, decimal amount)
        {
            var labelRange = ws.Range(row, 1, row, LastColumn - 1);
            labelRange.Merge();
            labelRange.FirstCell().Value = label;
            labelRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

            var amountCell = ws.Cell(row, LastColumn);
            amountCell.Value = amount;
            amountCell.Style.NumberFormat.Format = MoneyFormat;
            amountCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

            var full = ws.Range(row, 1, row, LastColumn);
            full.Style.Font.Bold = true;
            full.Style.Fill.BackgroundColor = SubtotalFill;
            full.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            full.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        }
    }
}
