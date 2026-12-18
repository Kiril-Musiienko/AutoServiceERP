#nullable enable
using System;
using System.Collections.Generic;

namespace AutoServiceERP.Models
{
    /// <summary>Допустимі статуси замовлення-наряду.</summary>
    public static class OrderStatuses
    {
        public const string New = "Новий";
        public const string InProgress = "В роботі";
        public const string Closed = "Закрито";

        public static readonly string[] All = { New, InProgress, Closed };
    }

    /// <summary>Можливі стани залишку запчастини на складі.</summary>
    public static class StockStates
    {
        public const string OutOfStock = "OutOfStock";
        public const string LowStock = "LowStock";
        public const string Normal = "Normal";
    }

    /// <summary>Результат звичайної операції (успіх/помилка + повідомлення для користувача).</summary>
    public class OperationResult
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;

        public static OperationResult Ok(string message = "") =>
            new OperationResult { Success = true, Message = message };

        public static OperationResult Fail(string message) =>
            new OperationResult { Success = false, Message = message };
    }

    /// <summary>Результат закриття замовлення-наряду.</summary>
    public class WorkOrderCloseResult
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;

        /// <summary>Деталі, залишок яких після списання став &lt;= MinStockLevel.</summary>
        public List<Part> LowStockParts { get; set; } = new List<Part>();

        public bool HasLowStockWarning => LowStockParts.Count > 0;
    }

    /// <summary>Клієнт СТО.</summary>
    public class Client
    {
        public int Id { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Notes { get; set; } = string.Empty;

        public override string ToString() => FullName;
    }

    /// <summary>Автомобіль клієнта.</summary>
    public class Vehicle
    {
        public int Id { get; set; }
        public int ClientId { get; set; }
        public string Brand { get; set; } = string.Empty;
        public string Model { get; set; } = string.Empty;
        public int Year { get; set; }
        public string LicensePlate { get; set; } = string.Empty;
        public string VinCode { get; set; } = string.Empty;

        // --- Допоміжні властивості для відображення (заповнюються JOIN-ом) ---
        public string ClientName { get; set; } = string.Empty;

        public string CarDisplay => $"{Brand} {Model}, {Year} ({LicensePlate})";

        public string CarWithOwner => string.IsNullOrWhiteSpace(ClientName)
            ? CarDisplay
            : $"{CarDisplay} — {ClientName}";

        public override string ToString() => CarWithOwner;
    }

    /// <summary>Автомеханік (майстер).</summary>
    public class Mechanic
    {
        public int Id { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string Specialization { get; set; } = string.Empty;
        public decimal HourlyRate { get; set; }
        public string Phone { get; set; } = string.Empty;
        public bool IsActive { get; set; } = true;

        public string StatusText => IsActive ? "Активний" : "Неактивний";

        public string DisplayName => string.IsNullOrWhiteSpace(Specialization)
            ? FullName
            : $"{FullName} ({Specialization})";

        public override string ToString() => DisplayName;
    }

    /// <summary>Послуга (вид робіт) з довідника.</summary>
    public class ServiceItem
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public decimal DefaultNormHours { get; set; }

        public string DisplayName => $"{Name} ({DefaultNormHours:0.##} н-год)";

        public override string ToString() => DisplayName;
    }

    /// <summary>Запчастина на складі.</summary>
    public class Part
    {
        public int Id { get; set; }
        public string Sku { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public decimal UnitPrice { get; set; }
        public int StockQuantity { get; set; }
        public int MinStockLevel { get; set; }

        /// <summary>"OutOfStock", "LowStock" або "Normal" (зручно для DataTrigger у XAML).</summary>
        public string StockState
        {
            get
            {
                if (StockQuantity <= 0) return StockStates.OutOfStock;
                if (StockQuantity <= MinStockLevel) return StockStates.LowStock;
                return StockStates.Normal;
            }
        }

        /// <summary>Текстовий статус залишку українською.</summary>
        public string StockStatusText
        {
            get
            {
                switch (StockState)
                {
                    case StockStates.OutOfStock: return "Немає в наявності";
                    case StockStates.LowStock: return "Критичний залишок";
                    default: return "В нормі";
                }
            }
        }

        /// <summary>Псевдонім для StockStatusText (для прив'язки в DataGrid).</summary>
        public string StockStatus => StockStatusText;

        public bool IsDeficit => StockState != StockStates.Normal;

        public decimal StockValue => StockQuantity * UnitPrice;

        public string DisplayName => $"{Sku} — {Name}";

        public override string ToString() => DisplayName;
    }

    /// <summary>Замовлення-наряд.</summary>
    public class WorkOrder
    {
        public int Id { get; set; }
        public string OrderNumber { get; set; } = string.Empty;
        public int VehicleId { get; set; }
        public int MechanicId { get; set; }
        public string ClientComplaint { get; set; } = string.Empty;
        public string Status { get; set; } = OrderStatuses.New;
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime? ClosedAt { get; set; }
        public decimal LaborTotal { get; set; }
        public decimal PartsTotal { get; set; }
        public decimal TotalAmount { get; set; }

        // --- Допоміжні поля (заповнюються JOIN-ами) ---
        public int ClientId { get; set; }
        public string ClientName { get; set; } = string.Empty;
        public string ClientPhone { get; set; } = string.Empty;
        public string ClientEmail { get; set; } = string.Empty;
        public string VehicleBrand { get; set; } = string.Empty;
        public string VehicleModel { get; set; } = string.Empty;
        public int VehicleYear { get; set; }
        public string LicensePlate { get; set; } = string.Empty;
        public string VinCode { get; set; } = string.Empty;
        public string MechanicName { get; set; } = string.Empty;
        public decimal MechanicHourlyRate { get; set; }

        // --- Обчислювані властивості для відображення ---
        public bool IsClosed => Status == OrderStatuses.Closed;
        public bool IsNew => Status == OrderStatuses.New;
        public bool IsInProgress => Status == OrderStatuses.InProgress;
        public bool IsEditable => !IsClosed;

        public string CarDisplay => $"{VehicleBrand} {VehicleModel} ({LicensePlate})";

        public string CreatedAtText => CreatedAt.ToString("dd.MM.yyyy HH:mm");
        public string ClosedAtText => ClosedAt.HasValue ? ClosedAt.Value.ToString("dd.MM.yyyy HH:mm") : "—";

        public override string ToString() => $"{OrderNumber} — {ClientName}";
    }

    /// <summary>Рядок послуги у замовленні (зі «знімком» назви та ставки на момент додавання).</summary>
    public class OrderServiceItem
    {
        public int Id { get; set; }
        public int WorkOrderId { get; set; }
        public int ServiceId { get; set; }
        public string ServiceNameSnapshot { get; set; } = string.Empty;
        public decimal NormHours { get; set; }
        public decimal HourlyRateSnapshot { get; set; }
        public decimal LineTotal { get; set; }
    }

    /// <summary>Рядок запчастини у замовленні (зі «знімком» назви, артикула та ціни).</summary>
    public class OrderPartItem
    {
        public int Id { get; set; }
        public int WorkOrderId { get; set; }
        public int PartId { get; set; }
        public string PartNameSnapshot { get; set; } = string.Empty;
        public string SkuSnapshot { get; set; } = string.Empty;
        public int Quantity { get; set; }
        public decimal UnitPriceSnapshot { get; set; }
        public decimal LineTotal { get; set; }
    }
}
