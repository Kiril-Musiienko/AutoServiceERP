#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using AutoServiceERP.Models;
using Microsoft.Data.Sqlite;

namespace AutoServiceERP.Data
{
    /// <summary>
    /// Сервіс роботи з SQLite: створення схеми, початкові дані (seed), CRUD та бізнес-логіка СТО.
    /// База autoservice.db створюється поруч із .exe.
    /// Усі запити параметризовані.
    /// </summary>
    public class DatabaseService
    {
        private const string DateFormat = "yyyy-MM-dd HH:mm:ss";

        private readonly string _connectionString;

        /// <summary>Повний шлях до файлу бази даних.</summary>
        public string DatabasePath { get; }

        public DatabaseService()
        {
            DatabasePath = Path.Combine(AppContext.BaseDirectory, "autoservice.db");

            var builder = new SqliteConnectionStringBuilder
            {
                DataSource = DatabasePath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                ForeignKeys = true
            };
            _connectionString = builder.ToString();

            Initialize();
        }

        // =====================================================================
        //  ІНФРАСТРУКТУРА
        // =====================================================================

        /// <summary>Відкриває з'єднання, вмикає зовнішні ключі та реєструє функцію ulower для пошуку без урахування регістру (в т.ч. кирилиця).</summary>
        private SqliteConnection OpenConnection()
        {
            var conn = new SqliteConnection(_connectionString);
            conn.Open();

            using (var pragma = conn.CreateCommand())
            {
                pragma.CommandText = "PRAGMA foreign_keys = ON;";
                pragma.ExecuteNonQuery();
            }

            // Стандартний LIKE у SQLite нечутливий до регістру лише для ASCII — тому власна функція.
            conn.CreateFunction("ulower", (string? s) => s?.ToLowerInvariant(), isDeterministic: true);
            return conn;
        }

        private static object ToDbValue(object? value)
        {
            switch (value)
            {
                case null: return DBNull.Value;
                case decimal d: return (double)d;
                case DateTime dt: return dt.ToString(DateFormat, CultureInfo.InvariantCulture);
                case bool b: return b ? 1 : 0;
                default: return value;
            }
        }

        private static SqliteCommand CreateCommand(SqliteConnection conn, SqliteTransaction? tx, string sql,
            params (string Name, object? Value)[] parameters)
        {
            var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            if (tx != null) cmd.Transaction = tx;
            foreach (var (name, value) in parameters)
                cmd.Parameters.AddWithValue(name, ToDbValue(value));
            return cmd;
        }

        private static int Exec(SqliteConnection conn, SqliteTransaction? tx, string sql,
            params (string Name, object? Value)[] parameters)
        {
            using var cmd = CreateCommand(conn, tx, sql, parameters);
            return cmd.ExecuteNonQuery();
        }

        private static long ScalarLong(SqliteConnection conn, SqliteTransaction? tx, string sql,
            params (string Name, object? Value)[] parameters)
        {
            using var cmd = CreateCommand(conn, tx, sql, parameters);
            var result = cmd.ExecuteScalar();
            return result == null || result == DBNull.Value ? 0 : Convert.ToInt64(result);
        }

        private static string? ScalarString(SqliteConnection conn, SqliteTransaction? tx, string sql,
            params (string Name, object? Value)[] parameters)
        {
            using var cmd = CreateCommand(conn, tx, sql, parameters);
            var result = cmd.ExecuteScalar();
            return result == null || result == DBNull.Value ? null : Convert.ToString(result, CultureInfo.InvariantCulture);
        }

        private static int InsertAndGetId(SqliteConnection conn, SqliteTransaction? tx, string sql,
            params (string Name, object? Value)[] parameters)
        {
            Exec(conn, tx, sql, parameters);
            return (int)ScalarLong(conn, tx, "SELECT last_insert_rowid();");
        }

        private List<T> Query<T>(string sql, Func<SqliteDataReader, T> map,
            params (string Name, object? Value)[] parameters)
        {
            var list = new List<T>();
            using var conn = OpenConnection();
            using var cmd = CreateCommand(conn, null, sql, parameters);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                list.Add(map(reader));
            return list;
        }

        // --- Читання значень з DataReader за назвою колонки ---

        private static int GetInt(SqliteDataReader r, string col)
        {
            int i = r.GetOrdinal(col);
            return r.IsDBNull(i) ? 0 : r.GetInt32(i);
        }

        private static string GetStr(SqliteDataReader r, string col)
        {
            int i = r.GetOrdinal(col);
            return r.IsDBNull(i) ? string.Empty : r.GetString(i);
        }

        private static decimal GetDec(SqliteDataReader r, string col)
        {
            int i = r.GetOrdinal(col);
            return r.IsDBNull(i) ? 0m : Convert.ToDecimal(r.GetDouble(i));
        }

        private static bool GetBool(SqliteDataReader r, string col) => GetInt(r, col) != 0;

        private static DateTime? GetDateOrNull(SqliteDataReader r, string col)
        {
            int i = r.GetOrdinal(col);
            if (r.IsDBNull(i)) return null;
            return DateTime.TryParse(r.GetString(i), CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)
                ? dt
                : (DateTime?)null;
        }

        private static DateTime GetDate(SqliteDataReader r, string col) =>
            GetDateOrNull(r, col) ?? DateTime.MinValue;

        private static string SearchPattern(string search) =>
            "%" + search.Trim().ToLowerInvariant() + "%";

        // =====================================================================
        //  СХЕМА БАЗИ ДАНИХ
        // =====================================================================

        private void Initialize()
        {
            using var conn = OpenConnection();
            CreateSchema(conn);
            SeedIfEmpty(conn);
        }

        private static void CreateSchema(SqliteConnection conn)
        {
            string sql = $@"
CREATE TABLE IF NOT EXISTS Clients (
    Id        INTEGER PRIMARY KEY AUTOINCREMENT,
    FullName  TEXT NOT NULL,
    Phone     TEXT NOT NULL DEFAULT '',
    Email     TEXT NOT NULL DEFAULT '',
    Notes     TEXT NOT NULL DEFAULT ''
);

CREATE TABLE IF NOT EXISTS Vehicles (
    Id           INTEGER PRIMARY KEY AUTOINCREMENT,
    ClientId     INTEGER NOT NULL,
    Brand        TEXT NOT NULL,
    Model        TEXT NOT NULL,
    Year         INTEGER NOT NULL,
    LicensePlate TEXT NOT NULL,
    VinCode      TEXT NOT NULL DEFAULT '',
    FOREIGN KEY (ClientId) REFERENCES Clients(Id) ON DELETE RESTRICT
);

CREATE TABLE IF NOT EXISTS Mechanics (
    Id             INTEGER PRIMARY KEY AUTOINCREMENT,
    FullName       TEXT NOT NULL,
    Specialization TEXT NOT NULL DEFAULT '',
    HourlyRate     REAL NOT NULL CHECK (HourlyRate >= 0),
    Phone          TEXT NOT NULL DEFAULT '',
    IsActive       INTEGER NOT NULL DEFAULT 1
);

CREATE TABLE IF NOT EXISTS Services (
    Id               INTEGER PRIMARY KEY AUTOINCREMENT,
    Name             TEXT NOT NULL,
    Category         TEXT NOT NULL DEFAULT '',
    DefaultNormHours REAL NOT NULL CHECK (DefaultNormHours >= 0)
);

CREATE TABLE IF NOT EXISTS Parts (
    Id            INTEGER PRIMARY KEY AUTOINCREMENT,
    Sku           TEXT NOT NULL UNIQUE,
    Name          TEXT NOT NULL,
    Category      TEXT NOT NULL DEFAULT '',
    UnitPrice     REAL NOT NULL CHECK (UnitPrice >= 0),
    StockQuantity INTEGER NOT NULL DEFAULT 0 CHECK (StockQuantity >= 0),
    MinStockLevel INTEGER NOT NULL DEFAULT 0 CHECK (MinStockLevel >= 0)
);

CREATE TABLE IF NOT EXISTS WorkOrders (
    Id              INTEGER PRIMARY KEY AUTOINCREMENT,
    OrderNumber     TEXT NOT NULL UNIQUE,
    VehicleId       INTEGER NOT NULL,
    MechanicId      INTEGER NOT NULL,
    ClientComplaint TEXT NOT NULL DEFAULT '',
    Status          TEXT NOT NULL DEFAULT '{OrderStatuses.New}'
                    CHECK (Status IN ('{OrderStatuses.New}', '{OrderStatuses.InProgress}', '{OrderStatuses.Closed}')),
    CreatedAt       TEXT NOT NULL,
    ClosedAt        TEXT NULL,
    LaborTotal      REAL NOT NULL DEFAULT 0,
    PartsTotal      REAL NOT NULL DEFAULT 0,
    TotalAmount     REAL NOT NULL DEFAULT 0,
    FOREIGN KEY (VehicleId)  REFERENCES Vehicles(Id)  ON DELETE RESTRICT,
    FOREIGN KEY (MechanicId) REFERENCES Mechanics(Id) ON DELETE RESTRICT
);

CREATE TABLE IF NOT EXISTS OrderServices (
    Id                  INTEGER PRIMARY KEY AUTOINCREMENT,
    WorkOrderId         INTEGER NOT NULL,
    ServiceId           INTEGER NOT NULL,
    ServiceNameSnapshot TEXT NOT NULL,
    NormHours           REAL NOT NULL CHECK (NormHours > 0),
    HourlyRateSnapshot  REAL NOT NULL CHECK (HourlyRateSnapshot >= 0),
    LineTotal           REAL NOT NULL DEFAULT 0,
    FOREIGN KEY (WorkOrderId) REFERENCES WorkOrders(Id) ON DELETE CASCADE,
    FOREIGN KEY (ServiceId)   REFERENCES Services(Id)   ON DELETE RESTRICT
);

CREATE TABLE IF NOT EXISTS OrderParts (
    Id                INTEGER PRIMARY KEY AUTOINCREMENT,
    WorkOrderId       INTEGER NOT NULL,
    PartId            INTEGER NOT NULL,
    PartNameSnapshot  TEXT NOT NULL,
    SkuSnapshot       TEXT NOT NULL,
    Quantity          INTEGER NOT NULL CHECK (Quantity > 0),
    UnitPriceSnapshot REAL NOT NULL CHECK (UnitPriceSnapshot >= 0),
    LineTotal         REAL NOT NULL DEFAULT 0,
    FOREIGN KEY (WorkOrderId) REFERENCES WorkOrders(Id) ON DELETE CASCADE,
    FOREIGN KEY (PartId)      REFERENCES Parts(Id)      ON DELETE RESTRICT
);

CREATE INDEX IF NOT EXISTS IX_Vehicles_ClientId       ON Vehicles(ClientId);
CREATE INDEX IF NOT EXISTS IX_WorkOrders_VehicleId    ON WorkOrders(VehicleId);
CREATE INDEX IF NOT EXISTS IX_WorkOrders_MechanicId   ON WorkOrders(MechanicId);
CREATE INDEX IF NOT EXISTS IX_WorkOrders_Status       ON WorkOrders(Status);
CREATE INDEX IF NOT EXISTS IX_OrderServices_WorkOrder ON OrderServices(WorkOrderId);
CREATE INDEX IF NOT EXISTS IX_OrderParts_WorkOrder    ON OrderParts(WorkOrderId);
";
            Exec(conn, null, sql);
        }

        // =====================================================================
        //  ПОЧАТКОВІ ДАНІ (SEED)
        // =====================================================================

        private void SeedIfEmpty(SqliteConnection conn)
        {
            long total = ScalarLong(conn, null, @"SELECT
                (SELECT COUNT(*) FROM Clients) + (SELECT COUNT(*) FROM Mechanics) +
                (SELECT COUNT(*) FROM Services) + (SELECT COUNT(*) FROM Parts) +
                (SELECT COUNT(*) FROM WorkOrders);");
            if (total > 0) return;

            using var tx = conn.BeginTransaction();

            int AddClientRow(string name, string phone, string email, string notes) =>
                InsertAndGetId(conn, tx,
                    "INSERT INTO Clients (FullName, Phone, Email, Notes) VALUES (@n, @p, @e, @no)",
                    ("@n", name), ("@p", phone), ("@e", email), ("@no", notes));

            int AddVehicleRow(int clientId, string brand, string model, int year, string plate, string vin) =>
                InsertAndGetId(conn, tx,
                    @"INSERT INTO Vehicles (ClientId, Brand, Model, Year, LicensePlate, VinCode)
                      VALUES (@c, @b, @m, @y, @l, @v)",
                    ("@c", clientId), ("@b", brand), ("@m", model), ("@y", year), ("@l", plate), ("@v", vin));

            int AddMechanicRow(string name, string spec, decimal rate, string phone) =>
                InsertAndGetId(conn, tx,
                    @"INSERT INTO Mechanics (FullName, Specialization, HourlyRate, Phone, IsActive)
                      VALUES (@n, @s, @r, @p, 1)",
                    ("@n", name), ("@s", spec), ("@r", rate), ("@p", phone));

            int AddServiceRow(string name, string category, decimal hours) =>
                InsertAndGetId(conn, tx,
                    "INSERT INTO Services (Name, Category, DefaultNormHours) VALUES (@n, @c, @h)",
                    ("@n", name), ("@c", category), ("@h", hours));

            int AddPartRow(string sku, string name, string category, decimal price, int stock, int min) =>
                InsertAndGetId(conn, tx,
                    @"INSERT INTO Parts (Sku, Name, Category, UnitPrice, StockQuantity, MinStockLevel)
                      VALUES (@s, @n, @c, @p, @q, @m)",
                    ("@s", sku), ("@n", name), ("@c", category), ("@p", price), ("@q", stock), ("@m", min));

            int AddOrderRow(int vehicleId, int mechanicId, string complaint, string status,
                DateTime created, DateTime? closed,
                (int ServiceId, decimal Hours)[] services, (int PartId, int Qty)[] parts)
            {
                string number = GenerateOrderNumber(conn, tx);
                int id = InsertAndGetId(conn, tx,
                    @"INSERT INTO WorkOrders
                        (OrderNumber, VehicleId, MechanicId, ClientComplaint, Status, CreatedAt, ClosedAt,
                         LaborTotal, PartsTotal, TotalAmount)
                      VALUES (@num, @v, @m, @comp, @st, @cr, @cl, 0, 0, 0)",
                    ("@num", number), ("@v", vehicleId), ("@m", mechanicId), ("@comp", complaint),
                    ("@st", status), ("@cr", created), ("@cl", closed));

                foreach (var s in services) InsertServiceLine(conn, tx, id, s.ServiceId, s.Hours);
                foreach (var p in parts) InsertPartLine(conn, tx, id, p.PartId, p.Qty);
                RecalculateOrderTotals(conn, tx, id);
                return id;
            }

            // --- Клієнти (5) ---
            int cIvanenko = AddClientRow("Іваненко Олександр Петрович", "+380 50 123-45-67", "o.ivanenko@gmail.com", "Постійний клієнт, знижка 5%");
            int cKovalenko = AddClientRow("Коваленко Марія Іванівна", "+380 67 234-56-78", "m.kovalenko@ukr.net", "Телефонувати лише після 10:00");
            int cShevchenko = AddClientRow("Шевченко Андрій Миколайович", "+380 63 345-67-89", "a.shevchenko@gmail.com", "");
            int cBondarenko = AddClientRow("Бондаренко Наталія Василівна", "+380 66 456-78-90", "n.bondarenko@i.ua", "Автомобіль для роботи в таксі");
            int cTkachenko = AddClientRow("Ткаченко Сергій Олегович", "+380 95 567-89-01", "s.tkachenko@gmail.com", "Обслуговування службового авто");

            // --- Автомобілі (6) ---
            int vCamry = AddVehicleRow(cIvanenko, "Toyota", "Camry", 2018, "АА 1234 ВК", "JTNB11HK3J3012345");
            int vPassat = AddVehicleRow(cKovalenko, "Volkswagen", "Passat", 2015, "КА 5678 СТ", "WVWZZZ3CZFE123456");
            int vOctavia = AddVehicleRow(cShevchenko, "Skoda", "Octavia", 2020, "ВС 4321 НО", "TMBAG7NE7L0234567");
            int vLogan = AddVehicleRow(cBondarenko, "Renault", "Logan", 2012, "АХ 9087 ІА", "VF1LSR8H5CY345678");
            int vTucson = AddVehicleRow(cTkachenko, "Hyundai", "Tucson", 2019, "ВН 2468 ММ", "TMAJ3813AKJ456789");
            int vFocus = AddVehicleRow(cIvanenko, "Ford", "Focus", 2016, "АЕ 1357 ОР", "WF0NXXGCDNGU56789");

            // --- Майстри (4), ставки 650–950 грн/год ---
            int mPetrenko = AddMechanicRow("Петренко Ігор Васильович", "Двигун і трансмісія", 850m, "+380 50 700-11-22");
            int mSavchuk = AddMechanicRow("Савчук Дмитро Олегович", "Електрика та діагностика", 950m, "+380 67 700-33-44");
            int mLysenko = AddMechanicRow("Лисенко Олексій Андрійович", "Гальма та підвіска", 750m, "+380 63 700-55-66");
            int mHrytsenko = AddMechanicRow("Гриценко Віктор Миколайович", "Планове ТО, слюсарні роботи", 650m, "+380 66 700-77-88");

            // --- Послуги (8) ---
            int sOil = AddServiceRow("Заміна моторної оливи та масляного фільтра", "Технічне обслуговування", 0.5m);
            int sBrakes = AddServiceRow("Заміна гальмівних колодок (одна вісь)", "Гальмівна система", 1.0m);
            int sChassisDiag = AddServiceRow("Діагностика ходової частини", "Ходова частина", 0.8m);
            int sEngineDiag = AddServiceRow("Комп'ютерна діагностика двигуна", "Діагностика", 0.7m);
            int sTiming = AddServiceRow("Заміна ременя ГРМ з роликами та помпою", "Двигун", 3.5m);
            int sSpark = AddServiceRow("Заміна свічок запалювання", "Двигун", 0.6m);
            int sShocks = AddServiceRow("Заміна передніх амортизаторів", "Ходова частина", 1.8m);
            int sAlign = AddServiceRow("Розвал-сходження", "Ходова частина", 1.0m);

            // --- Запчастини (12): 2 відсутні, 3 з критичним залишком, решта в нормі ---
            int pOil = AddPartRow("OIL-5W30-4L", "Моторна олива 5W-30 (4 л)", "Мастила та рідини", 1450m, 12, 4);
            int pOilFilter = AddPartRow("FLT-OIL-001", "Масляний фільтр", "Фільтри", 220m, 20, 5);
            int pAirFilter = AddPartRow("FLT-AIR-002", "Повітряний фільтр", "Фільтри", 310m, 3, 5);           // критичний
            int pPads = AddPartRow("BRK-PAD-F01", "Гальмівні колодки передні", "Гальмівна система", 1250m, 0, 4); // відсутні
            int pDisc = AddPartRow("BRK-DSK-F02", "Гальмівний диск передній", "Гальмівна система", 1890m, 6, 2);
            int pTiming = AddPartRow("TMG-KIT-003", "Комплект ГРМ з помпою", "Двигун", 5200m, 2, 2);             // критичний
            int pSpark = AddPartRow("SPK-NGK-004", "Свічка запалювання NGK", "Запалювання", 185m, 24, 8);
            int pShock = AddPartRow("SHK-FRT-005", "Амортизатор передній", "Підвіска", 2350m, 0, 2);             // відсутні
            int pBelt = AddPartRow("BLT-ACC-006", "Ремінь приводний", "Двигун", 640m, 4, 4);                   // критичний
            int pStab = AddPartRow("ARM-STB-007", "Стійка стабілізатора", "Підвіска", 380m, 10, 4);
            int pCoolant = AddPartRow("COL-ANT-008", "Антифриз G12 (5 л)", "Мастила та рідини", 720m, 9, 3);
            int pBulb = AddPartRow("BLB-H7-009", "Лампа H7", "Електрика", 160m, 15, 6);

            // --- Замовлення-наряди (4): Закрито ×2, В роботі, Новий ---
            DateTime now = DateTime.Now;

            AddOrderRow(vCamry, mHrytsenko, "Планове ТО: заміна оливи та фільтрів",
                OrderStatuses.Closed, now.AddDays(-25).Date.AddHours(9), now.AddDays(-25).Date.AddHours(12),
                new[] { (sOil, 0.5m) },
                new[] { (pOil, 1), (pOilFilter, 1), (pAirFilter, 1) });

            AddOrderRow(vOctavia, mSavchuk, "Нестабільна робота двигуна на холостому ході",
                OrderStatuses.Closed, now.AddDays(-12).Date.AddHours(10), now.AddDays(-11).Date.AddHours(15),
                new[] { (sEngineDiag, 0.7m), (sSpark, 0.6m) },
                new[] { (pSpark, 4) });

            // «В роботі»: колодок немає на складі — закриття покаже повідомлення про дефіцит
            AddOrderRow(vPassat, mLysenko, "Скрип і вібрація при гальмуванні",
                OrderStatuses.InProgress, now.AddDays(-2).Date.AddHours(11), null,
                new[] { (sBrakes, 1.0m), (sChassisDiag, 0.8m) },
                new[] { (pPads, 1), (pDisc, 2) });

            AddOrderRow(vLogan, mPetrenko, "Потрібна заміна ременя ГРМ за пробігом",
                OrderStatuses.New, now.Date.AddHours(8).AddMinutes(30), null,
                new[] { (sTiming, 3.5m) },
                new[] { (pTiming, 1), (pBelt, 1) });

            tx.Commit();
        }

        /// <summary>Формує наступний унікальний номер наряду виду ЗН-2026-0001.</summary>
        private static string GenerateOrderNumber(SqliteConnection conn, SqliteTransaction? tx)
        {
            string prefix = $"ЗН-{DateTime.Now.Year}-";
            long n = ScalarLong(conn, tx, "SELECT COUNT(*) FROM WorkOrders WHERE OrderNumber LIKE @p",
                ("@p", prefix + "%")) + 1;

            string number;
            do
            {
                number = prefix + n.ToString("0000", CultureInfo.InvariantCulture);
                n++;
            }
            while (ScalarLong(conn, tx, "SELECT COUNT(*) FROM WorkOrders WHERE OrderNumber = @n", ("@n", number)) > 0);

            return number;
        }

        // =====================================================================
        //  КЛІЄНТИ
        // =====================================================================

        private static Client ReadClient(SqliteDataReader r) => new Client
        {
            Id = GetInt(r, "Id"),
            FullName = GetStr(r, "FullName"),
            Phone = GetStr(r, "Phone"),
            Email = GetStr(r, "Email"),
            Notes = GetStr(r, "Notes")
        };

        public List<Client> GetClients(string? search = null)
        {
            string sql = "SELECT Id, FullName, Phone, Email, Notes FROM Clients";
            if (string.IsNullOrWhiteSpace(search))
                return Query(sql + " ORDER BY FullName", ReadClient);

            return Query(sql + @" WHERE ulower(FullName) LIKE @q OR ulower(Phone) LIKE @q OR ulower(Email) LIKE @q
                                  ORDER BY FullName", ReadClient, ("@q", SearchPattern(search)));
        }

        public Client? GetClientById(int id) =>
            Query("SELECT Id, FullName, Phone, Email, Notes FROM Clients WHERE Id = @id", ReadClient, ("@id", id))
                .FirstOrDefault();

        public int AddClient(Client c)
        {
            using var conn = OpenConnection();
            c.Id = InsertAndGetId(conn, null,
                "INSERT INTO Clients (FullName, Phone, Email, Notes) VALUES (@n, @p, @e, @no)",
                ("@n", c.FullName), ("@p", c.Phone), ("@e", c.Email), ("@no", c.Notes));
            return c.Id;
        }

        public void UpdateClient(Client c)
        {
            using var conn = OpenConnection();
            Exec(conn, null,
                "UPDATE Clients SET FullName = @n, Phone = @p, Email = @e, Notes = @no WHERE Id = @id",
                ("@n", c.FullName), ("@p", c.Phone), ("@e", c.Email), ("@no", c.Notes), ("@id", c.Id));
        }

        public OperationResult DeleteClient(int id) =>
            SafeDelete("Clients", id,
                "Неможливо видалити клієнта: за ним закріплені автомобілі. Спочатку видаліть або перенесіть їх.");

        // =====================================================================
        //  АВТОМОБІЛІ
        // =====================================================================

        private const string VehicleSelectSql = @"
SELECT v.Id AS Id, v.ClientId AS ClientId, v.Brand AS Brand, v.Model AS Model, v.Year AS Year,
       v.LicensePlate AS LicensePlate, v.VinCode AS VinCode, c.FullName AS ClientName
FROM Vehicles v
JOIN Clients c ON c.Id = v.ClientId";

        private static Vehicle ReadVehicle(SqliteDataReader r) => new Vehicle
        {
            Id = GetInt(r, "Id"),
            ClientId = GetInt(r, "ClientId"),
            Brand = GetStr(r, "Brand"),
            Model = GetStr(r, "Model"),
            Year = GetInt(r, "Year"),
            LicensePlate = GetStr(r, "LicensePlate"),
            VinCode = GetStr(r, "VinCode"),
            ClientName = GetStr(r, "ClientName")
        };

        public List<Vehicle> GetVehicles(int? clientId = null, string? search = null)
        {
            var where = new List<string>();
            var p = new List<(string Name, object? Value)>();

            if (clientId.HasValue)
            {
                where.Add("v.ClientId = @cid");
                p.Add(("@cid", clientId.Value));
            }
            if (!string.IsNullOrWhiteSpace(search))
            {
                where.Add(@"(ulower(v.Brand) LIKE @q OR ulower(v.Model) LIKE @q OR ulower(v.LicensePlate) LIKE @q
                             OR ulower(v.VinCode) LIKE @q OR ulower(c.FullName) LIKE @q)");
                p.Add(("@q", SearchPattern(search)));
            }

            string sql = VehicleSelectSql + (where.Count > 0 ? " WHERE " + string.Join(" AND ", where) : "")
                         + " ORDER BY v.Brand, v.Model, v.Id";
            return Query(sql, ReadVehicle, p.ToArray());
        }

        public int AddVehicle(Vehicle v)
        {
            using var conn = OpenConnection();
            v.Id = InsertAndGetId(conn, null,
                @"INSERT INTO Vehicles (ClientId, Brand, Model, Year, LicensePlate, VinCode)
                  VALUES (@c, @b, @m, @y, @l, @v)",
                ("@c", v.ClientId), ("@b", v.Brand), ("@m", v.Model), ("@y", v.Year),
                ("@l", v.LicensePlate), ("@v", v.VinCode));
            return v.Id;
        }

        public void UpdateVehicle(Vehicle v)
        {
            using var conn = OpenConnection();
            Exec(conn, null,
                @"UPDATE Vehicles SET ClientId = @c, Brand = @b, Model = @m, Year = @y,
                                      LicensePlate = @l, VinCode = @v
                  WHERE Id = @id",
                ("@c", v.ClientId), ("@b", v.Brand), ("@m", v.Model), ("@y", v.Year),
                ("@l", v.LicensePlate), ("@v", v.VinCode), ("@id", v.Id));
        }

        public OperationResult DeleteVehicle(int id) =>
            SafeDelete("Vehicles", id,
                "Неможливо видалити автомобіль: він фігурує в замовленнях-нарядах.");

        // =====================================================================
        //  МАЙСТРИ
        // =====================================================================

        private static Mechanic ReadMechanic(SqliteDataReader r) => new Mechanic
        {
            Id = GetInt(r, "Id"),
            FullName = GetStr(r, "FullName"),
            Specialization = GetStr(r, "Specialization"),
            HourlyRate = GetDec(r, "HourlyRate"),
            Phone = GetStr(r, "Phone"),
            IsActive = GetBool(r, "IsActive")
        };

        public List<Mechanic> GetMechanics(bool onlyActive = false)
        {
            string sql = "SELECT Id, FullName, Specialization, HourlyRate, Phone, IsActive FROM Mechanics"
                         + (onlyActive ? " WHERE IsActive = 1" : "") + " ORDER BY FullName";
            return Query(sql, ReadMechanic);
        }

        public int AddMechanic(Mechanic m)
        {
            using var conn = OpenConnection();
            m.Id = InsertAndGetId(conn, null,
                @"INSERT INTO Mechanics (FullName, Specialization, HourlyRate, Phone, IsActive)
                  VALUES (@n, @s, @r, @p, @a)",
                ("@n", m.FullName), ("@s", m.Specialization), ("@r", m.HourlyRate),
                ("@p", m.Phone), ("@a", m.IsActive));
            return m.Id;
        }

        public void UpdateMechanic(Mechanic m)
        {
            using var conn = OpenConnection();
            Exec(conn, null,
                @"UPDATE Mechanics SET FullName = @n, Specialization = @s, HourlyRate = @r,
                                       Phone = @p, IsActive = @a
                  WHERE Id = @id",
                ("@n", m.FullName), ("@s", m.Specialization), ("@r", m.HourlyRate),
                ("@p", m.Phone), ("@a", m.IsActive), ("@id", m.Id));
        }

        public OperationResult DeleteMechanic(int id) =>
            SafeDelete("Mechanics", id,
                "Неможливо видалити майстра: він призначений на замовлення-наряди. Позначте його як неактивного.");

        // =====================================================================
        //  ПОСЛУГИ
        // =====================================================================

        private static ServiceItem ReadService(SqliteDataReader r) => new ServiceItem
        {
            Id = GetInt(r, "Id"),
            Name = GetStr(r, "Name"),
            Category = GetStr(r, "Category"),
            DefaultNormHours = GetDec(r, "DefaultNormHours")
        };

        public List<ServiceItem> GetServices(string? search = null)
        {
            string sql = "SELECT Id, Name, Category, DefaultNormHours FROM Services";
            if (string.IsNullOrWhiteSpace(search))
                return Query(sql + " ORDER BY Category, Name", ReadService);

            return Query(sql + " WHERE ulower(Name) LIKE @q OR ulower(Category) LIKE @q ORDER BY Category, Name",
                ReadService, ("@q", SearchPattern(search)));
        }

        public int AddService(ServiceItem s)
        {
            using var conn = OpenConnection();
            s.Id = InsertAndGetId(conn, null,
                "INSERT INTO Services (Name, Category, DefaultNormHours) VALUES (@n, @c, @h)",
                ("@n", s.Name), ("@c", s.Category), ("@h", s.DefaultNormHours));
            return s.Id;
        }

        public void UpdateService(ServiceItem s)
        {
            using var conn = OpenConnection();
            Exec(conn, null,
                "UPDATE Services SET Name = @n, Category = @c, DefaultNormHours = @h WHERE Id = @id",
                ("@n", s.Name), ("@c", s.Category), ("@h", s.DefaultNormHours), ("@id", s.Id));
        }

        public OperationResult DeleteService(int id) =>
            SafeDelete("Services", id,
                "Неможливо видалити послугу: вона використовується в замовленнях-нарядах.");

        // =====================================================================
        //  ЗАПЧАСТИНИ (СКЛАД)
        // =====================================================================

        private const string PartSelectSql =
            "SELECT Id, Sku, Name, Category, UnitPrice, StockQuantity, MinStockLevel FROM Parts";

        private static Part ReadPart(SqliteDataReader r) => new Part
        {
            Id = GetInt(r, "Id"),
            Sku = GetStr(r, "Sku"),
            Name = GetStr(r, "Name"),
            Category = GetStr(r, "Category"),
            UnitPrice = GetDec(r, "UnitPrice"),
            StockQuantity = GetInt(r, "StockQuantity"),
            MinStockLevel = GetInt(r, "MinStockLevel")
        };

        public List<Part> GetParts(string? search = null)
        {
            if (string.IsNullOrWhiteSpace(search))
                return Query(PartSelectSql + " ORDER BY Category, Name", ReadPart);

            return Query(PartSelectSql + @" WHERE ulower(Sku) LIKE @q OR ulower(Name) LIKE @q OR ulower(Category) LIKE @q
                                           ORDER BY Category, Name", ReadPart, ("@q", SearchPattern(search)));
        }

        public Part? GetPartById(int id) =>
            Query(PartSelectSql + " WHERE Id = @id", ReadPart, ("@id", id)).FirstOrDefault();

        /// <summary>Деталі, яких немає або залишок яких &lt;= мінімального рівня (дефіцит).</summary>
        public List<Part> GetPartsWithDeficit() =>
            Query(PartSelectSql + " WHERE StockQuantity <= MinStockLevel ORDER BY StockQuantity, Name", ReadPart);

        /// <summary>Додає запчастину. Якщо артикул вже існує — кидає InvalidOperationException з поясненням.</summary>
        public int AddPart(Part p)
        {
            try
            {
                using var conn = OpenConnection();
                p.Id = InsertAndGetId(conn, null,
                    @"INSERT INTO Parts (Sku, Name, Category, UnitPrice, StockQuantity, MinStockLevel)
                      VALUES (@s, @n, @c, @pr, @q, @m)",
                    ("@s", p.Sku), ("@n", p.Name), ("@c", p.Category), ("@pr", p.UnitPrice),
                    ("@q", p.StockQuantity), ("@m", p.MinStockLevel));
                return p.Id;
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
            {
                throw new InvalidOperationException(
                    $"Не вдалося додати деталь: артикул «{p.Sku}» вже існує або вказано некоректні значення (від'ємна ціна/залишок).", ex);
            }
        }

        /// <summary>Оновлює запчастину. Якщо артикул дублюється — кидає InvalidOperationException.</summary>
        public void UpdatePart(Part p)
        {
            try
            {
                using var conn = OpenConnection();
                Exec(conn, null,
                    @"UPDATE Parts SET Sku = @s, Name = @n, Category = @c, UnitPrice = @pr,
                                       StockQuantity = @q, MinStockLevel = @m
                      WHERE Id = @id",
                    ("@s", p.Sku), ("@n", p.Name), ("@c", p.Category), ("@pr", p.UnitPrice),
                    ("@q", p.StockQuantity), ("@m", p.MinStockLevel), ("@id", p.Id));
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
            {
                throw new InvalidOperationException(
                    $"Не вдалося зберегти деталь: артикул «{p.Sku}» вже існує або вказано некоректні значення (від'ємна ціна/залишок).", ex);
            }
        }

        public OperationResult DeletePart(int id) =>
            SafeDelete("Parts", id,
                "Неможливо видалити деталь: вона використовується в замовленнях-нарядах.");

        /// <summary>Поповнення складу (оприбуткування).</summary>
        public OperationResult RestockPart(int partId, int quantity)
        {
            if (quantity <= 0) return OperationResult.Fail("Кількість поповнення має бути більшою за нуль.");
            using var conn = OpenConnection();
            int rows = Exec(conn, null,
                "UPDATE Parts SET StockQuantity = StockQuantity + @q WHERE Id = @id",
                ("@q", quantity), ("@id", partId));
            return rows == 1
                ? OperationResult.Ok($"Склад поповнено на {quantity} шт.")
                : OperationResult.Fail("Деталь не знайдено.");
        }

        // =====================================================================
        //  ЗАМОВЛЕННЯ-НАРЯДИ
        // =====================================================================

        private const string WorkOrderSelectSql = @"
SELECT wo.Id AS Id, wo.OrderNumber AS OrderNumber, wo.VehicleId AS VehicleId, wo.MechanicId AS MechanicId,
       wo.ClientComplaint AS ClientComplaint, wo.Status AS Status, wo.CreatedAt AS CreatedAt, wo.ClosedAt AS ClosedAt,
       wo.LaborTotal AS LaborTotal, wo.PartsTotal AS PartsTotal, wo.TotalAmount AS TotalAmount,
       c.Id AS ClientId, c.FullName AS ClientName, c.Phone AS ClientPhone, c.Email AS ClientEmail,
       v.Brand AS VehicleBrand, v.Model AS VehicleModel, v.Year AS VehicleYear,
       v.LicensePlate AS LicensePlate, v.VinCode AS VinCode,
       m.FullName AS MechanicName, m.HourlyRate AS MechanicHourlyRate
FROM WorkOrders wo
JOIN Vehicles v ON v.Id = wo.VehicleId
JOIN Clients  c ON c.Id = v.ClientId
JOIN Mechanics m ON m.Id = wo.MechanicId";

        private static WorkOrder ReadWorkOrder(SqliteDataReader r) => new WorkOrder
        {
            Id = GetInt(r, "Id"),
            OrderNumber = GetStr(r, "OrderNumber"),
            VehicleId = GetInt(r, "VehicleId"),
            MechanicId = GetInt(r, "MechanicId"),
            ClientComplaint = GetStr(r, "ClientComplaint"),
            Status = GetStr(r, "Status"),
            CreatedAt = GetDate(r, "CreatedAt"),
            ClosedAt = GetDateOrNull(r, "ClosedAt"),
            LaborTotal = GetDec(r, "LaborTotal"),
            PartsTotal = GetDec(r, "PartsTotal"),
            TotalAmount = GetDec(r, "TotalAmount"),
            ClientId = GetInt(r, "ClientId"),
            ClientName = GetStr(r, "ClientName"),
            ClientPhone = GetStr(r, "ClientPhone"),
            ClientEmail = GetStr(r, "ClientEmail"),
            VehicleBrand = GetStr(r, "VehicleBrand"),
            VehicleModel = GetStr(r, "VehicleModel"),
            VehicleYear = GetInt(r, "VehicleYear"),
            LicensePlate = GetStr(r, "LicensePlate"),
            VinCode = GetStr(r, "VinCode"),
            MechanicName = GetStr(r, "MechanicName"),
            MechanicHourlyRate = GetDec(r, "MechanicHourlyRate")
        };

        /// <summary>Список замовлень із фільтром за статусом та пошуком (номер, клієнт, номер авто, марка, майстер).</summary>
        public List<WorkOrder> GetWorkOrders(string? status = null, string? search = null)
        {
            var where = new List<string>();
            var p = new List<(string Name, object? Value)>();

            if (!string.IsNullOrWhiteSpace(status))
            {
                where.Add("wo.Status = @status");
                p.Add(("@status", status));
            }
            if (!string.IsNullOrWhiteSpace(search))
            {
                where.Add(@"(ulower(wo.OrderNumber) LIKE @q OR ulower(c.FullName) LIKE @q
                             OR ulower(v.LicensePlate) LIKE @q OR ulower(v.Brand || ' ' || v.Model) LIKE @q
                             OR ulower(m.FullName) LIKE @q)");
                p.Add(("@q", SearchPattern(search)));
            }

            string sql = WorkOrderSelectSql + (where.Count > 0 ? " WHERE " + string.Join(" AND ", where) : "")
                         + " ORDER BY wo.CreatedAt DESC, wo.Id DESC";
            return Query(sql, ReadWorkOrder, p.ToArray());
        }

        public WorkOrder? GetWorkOrderById(int id) =>
            Query(WorkOrderSelectSql + " WHERE wo.Id = @id", ReadWorkOrder, ("@id", id)).FirstOrDefault();

        /// <summary>Створює новий наряд зі статусом «Новий» та автоматичним номером. Повертає Id.</summary>
        public int CreateWorkOrder(int vehicleId, int mechanicId, string complaint)
        {
            using var conn = OpenConnection();
            using var tx = conn.BeginTransaction();

            string number = GenerateOrderNumber(conn, tx);
            int id = InsertAndGetId(conn, tx,
                @"INSERT INTO WorkOrders
                    (OrderNumber, VehicleId, MechanicId, ClientComplaint, Status, CreatedAt, ClosedAt,
                     LaborTotal, PartsTotal, TotalAmount)
                  VALUES (@num, @v, @m, @c, @st, @cr, NULL, 0, 0, 0)",
                ("@num", number), ("@v", vehicleId), ("@m", mechanicId), ("@c", complaint),
                ("@st", OrderStatuses.New), ("@cr", DateTime.Now));

            tx.Commit();
            return id;
        }

        /// <summary>
        /// Оновлює авто, майстра, скаргу та статус («Новий» / «В роботі») незакритого наряду.
        /// Для закриття використовуйте CloseWorkOrder. При зміні майстра ставка в рядках послуг оновлюється.
        /// </summary>
        public OperationResult UpdateWorkOrder(WorkOrder order)
        {
            if (order.Status == OrderStatuses.Closed)
                return OperationResult.Fail("Для закриття замовлення використовуйте дію «Закрити замовлення».");
            if (!OrderStatuses.All.Contains(order.Status))
                return OperationResult.Fail("Некоректний статус замовлення.");

            try
            {
                using var conn = OpenConnection();
                using var tx = conn.BeginTransaction();

                var state = EnsureOrderOpen(conn, tx, order.Id);
                if (!state.Success) return state;

                long oldMechanicId = ScalarLong(conn, tx, "SELECT MechanicId FROM WorkOrders WHERE Id = @id", ("@id", order.Id));

                Exec(conn, tx,
                    @"UPDATE WorkOrders SET VehicleId = @v, MechanicId = @m, ClientComplaint = @c, Status = @s
                      WHERE Id = @id",
                    ("@v", order.VehicleId), ("@m", order.MechanicId), ("@c", order.ClientComplaint),
                    ("@s", order.Status), ("@id", order.Id));

                if (oldMechanicId != order.MechanicId)
                {
                    using var cmd = CreateCommand(conn, tx, "SELECT HourlyRate FROM Mechanics WHERE Id = @id", ("@id", order.MechanicId));
                    var rateObj = cmd.ExecuteScalar();
                    decimal newRate = rateObj == null || rateObj == DBNull.Value ? 0m : Convert.ToDecimal(rateObj, CultureInfo.InvariantCulture);

                    Exec(conn, tx,
                        @"UPDATE OrderServices
                          SET HourlyRateSnapshot = @r, LineTotal = ROUND(NormHours * @r, 2)
                          WHERE WorkOrderId = @id",
                        ("@r", newRate), ("@id", order.Id));
                    RecalculateOrderTotals(conn, tx, order.Id);
                }

                tx.Commit();
                return OperationResult.Ok("Замовлення оновлено.");
            }
            catch (SqliteException ex)
            {
                return OperationResult.Fail("Помилка бази даних: " + ex.Message);
            }
        }

        /// <summary>Змінює статус незакритого наряду на «Новий» або «В роботі».</summary>
        public OperationResult SetWorkOrderStatus(int orderId, string newStatus)
        {
            if (newStatus == OrderStatuses.Closed)
                return OperationResult.Fail("Для закриття замовлення використовуйте дію «Закрити замовлення».");
            if (!OrderStatuses.All.Contains(newStatus))
                return OperationResult.Fail("Некоректний статус замовлення.");

            using var conn = OpenConnection();
            var state = EnsureOrderOpen(conn, null, orderId);
            if (!state.Success) return state;

            Exec(conn, null, "UPDATE WorkOrders SET Status = @s WHERE Id = @id", ("@s", newStatus), ("@id", orderId));
            return OperationResult.Ok();
        }

        /// <summary>Видаляє незакритий наряд (рядки послуг і запчастин видаляються каскадно). Закриті видаляти заборонено.</summary>
        public OperationResult DeleteWorkOrder(int orderId)
        {
            using var conn = OpenConnection();
            string? status = ScalarString(conn, null, "SELECT Status FROM WorkOrders WHERE Id = @id", ("@id", orderId));
            if (status == null) return OperationResult.Fail("Замовлення-наряд не знайдено.");
            if (status == OrderStatuses.Closed)
                return OperationResult.Fail("Закрите замовлення видаляти не можна: залишки на складі вже списано.");

            Exec(conn, null, "DELETE FROM WorkOrders WHERE Id = @id", ("@id", orderId));
            return OperationResult.Ok("Замовлення видалено.");
        }

        // =====================================================================
        //  РЯДКИ ЗАМОВЛЕННЯ: ПОСЛУГИ ТА ЗАПЧАСТИНИ
        // =====================================================================

        private static OrderServiceItem ReadOrderService(SqliteDataReader r) => new OrderServiceItem
        {
            Id = GetInt(r, "Id"),
            WorkOrderId = GetInt(r, "WorkOrderId"),
            ServiceId = GetInt(r, "ServiceId"),
            ServiceNameSnapshot = GetStr(r, "ServiceNameSnapshot"),
            NormHours = GetDec(r, "NormHours"),
            HourlyRateSnapshot = GetDec(r, "HourlyRateSnapshot"),
            LineTotal = GetDec(r, "LineTotal")
        };

        private static OrderPartItem ReadOrderPart(SqliteDataReader r) => new OrderPartItem
        {
            Id = GetInt(r, "Id"),
            WorkOrderId = GetInt(r, "WorkOrderId"),
            PartId = GetInt(r, "PartId"),
            PartNameSnapshot = GetStr(r, "PartNameSnapshot"),
            SkuSnapshot = GetStr(r, "SkuSnapshot"),
            Quantity = GetInt(r, "Quantity"),
            UnitPriceSnapshot = GetDec(r, "UnitPriceSnapshot"),
            LineTotal = GetDec(r, "LineTotal")
        };

        public List<OrderServiceItem> GetOrderServices(int orderId) =>
            Query(@"SELECT Id, WorkOrderId, ServiceId, ServiceNameSnapshot, NormHours, HourlyRateSnapshot, LineTotal
                    FROM OrderServices WHERE WorkOrderId = @id ORDER BY Id",
                ReadOrderService, ("@id", orderId));

        public List<OrderPartItem> GetOrderParts(int orderId) =>
            Query(@"SELECT Id, WorkOrderId, PartId, PartNameSnapshot, SkuSnapshot, Quantity, UnitPriceSnapshot, LineTotal
                    FROM OrderParts WHERE WorkOrderId = @id ORDER BY Id",
                ReadOrderPart, ("@id", orderId));

        /// <summary>Додає послугу в наряд. Нормо-години за замовчуванням беруться з довідника; ставка — від майстра наряду.</summary>
        public OperationResult AddServiceToOrder(int orderId, int serviceId, decimal? normHours = null)
        {
            if (normHours.HasValue && normHours.Value <= 0)
                return OperationResult.Fail("Нормо-години мають бути більшими за нуль.");

            return ModifyOrder(orderId, (conn, tx) => InsertServiceLine(conn, tx, orderId, serviceId, normHours));
        }

        /// <summary>Видаляє рядок послуги з наряду.</summary>
        public OperationResult RemoveServiceFromOrder(int lineId)
        {
            int orderId = GetOrderIdByLine("OrderServices", lineId);
            if (orderId == 0) return OperationResult.Fail("Рядок послуги не знайдено.");

            return ModifyOrder(orderId, (conn, tx) =>
            {
                Exec(conn, tx, "DELETE FROM OrderServices WHERE Id = @id", ("@id", lineId));
                return OperationResult.Ok();
            });
        }

        /// <summary>Змінює нормо-години в рядку послуги (для редагування в DataGrid).</summary>
        public OperationResult UpdateOrderServiceHours(int lineId, decimal normHours)
        {
            if (normHours <= 0) return OperationResult.Fail("Нормо-години мають бути більшими за нуль.");

            int orderId = GetOrderIdByLine("OrderServices", lineId);
            if (orderId == 0) return OperationResult.Fail("Рядок послуги не знайдено.");

            return ModifyOrder(orderId, (conn, tx) =>
            {
                Exec(conn, tx,
                    "UPDATE OrderServices SET NormHours = @h, LineTotal = ROUND(@h * HourlyRateSnapshot, 2) WHERE Id = @id",
                    ("@h", normHours), ("@id", lineId));
                return OperationResult.Ok();
            });
        }

        /// <summary>Додає запчастину в наряд (якщо така вже є — збільшує кількість). Попереджає про нестачу на складі.</summary>
        public OperationResult AddPartToOrder(int orderId, int partId, int quantity)
        {
            if (quantity <= 0) return OperationResult.Fail("Кількість має бути більшою за нуль.");
            return ModifyOrder(orderId, (conn, tx) => InsertPartLine(conn, tx, orderId, partId, quantity));
        }

        /// <summary>Видаляє рядок запчастини з наряду.</summary>
        public OperationResult RemovePartFromOrder(int lineId)
        {
            int orderId = GetOrderIdByLine("OrderParts", lineId);
            if (orderId == 0) return OperationResult.Fail("Рядок запчастини не знайдено.");

            return ModifyOrder(orderId, (conn, tx) =>
            {
                Exec(conn, tx, "DELETE FROM OrderParts WHERE Id = @id", ("@id", lineId));
                return OperationResult.Ok();
            });
        }

        /// <summary>Змінює кількість у рядку запчастини (для редагування в DataGrid).</summary>
        public OperationResult UpdateOrderPartQuantity(int lineId, int quantity)
        {
            if (quantity <= 0) return OperationResult.Fail("Кількість має бути більшою за нуль.");

            int orderId = GetOrderIdByLine("OrderParts", lineId);
            if (orderId == 0) return OperationResult.Fail("Рядок запчастини не знайдено.");

            return ModifyOrder(orderId, (conn, tx) =>
            {
                Exec(conn, tx,
                    "UPDATE OrderParts SET Quantity = @q, LineTotal = ROUND(@q * UnitPriceSnapshot, 2) WHERE Id = @id",
                    ("@q", quantity), ("@id", lineId));
                return OperationResult.Ok();
            });
        }

        /// <summary>Примусовий перерахунок сум наряду (LaborTotal, PartsTotal, TotalAmount).</summary>
        public void RecalculateOrderTotals(int orderId)
        {
            using var conn = OpenConnection();
            using var tx = conn.BeginTransaction();
            RecalculateOrderTotals(conn, tx, orderId);
            tx.Commit();
        }

        // --- Внутрішні допоміжні методи роботи з рядками наряду ---

        /// <summary>
        /// Виконує зміну складу наряду в одній транзакції: перевіряє, що наряд не закритий,
        /// застосовує зміну та автоматично перераховує суми.
        /// </summary>
        private OperationResult ModifyOrder(int orderId,
            Func<SqliteConnection, SqliteTransaction, OperationResult> change)
        {
            try
            {
                using var conn = OpenConnection();
                using var tx = conn.BeginTransaction();

                var state = EnsureOrderOpen(conn, tx, orderId);
                if (!state.Success) return state;

                var result = change(conn, tx);
                if (!result.Success)
                {
                    tx.Rollback();
                    return result;
                }

                RecalculateOrderTotals(conn, tx, orderId);
                tx.Commit();
                return result;
            }
            catch (SqliteException ex)
            {
                return OperationResult.Fail("Помилка бази даних: " + ex.Message);
            }
        }

        private static OperationResult EnsureOrderOpen(SqliteConnection conn, SqliteTransaction? tx, int orderId)
        {
            string? status = ScalarString(conn, tx, "SELECT Status FROM WorkOrders WHERE Id = @id", ("@id", orderId));
            if (status == null) return OperationResult.Fail("Замовлення-наряд не знайдено.");
            if (status == OrderStatuses.Closed)
                return OperationResult.Fail("Замовлення вже закрите — змінювати його склад заборонено.");
            return OperationResult.Ok();
        }

        /// <summary>Повертає Id наряду для рядка послуги/запчастини (0, якщо рядка немає). Таблиця — лише внутрішні константи.</summary>
        private int GetOrderIdByLine(string table, int lineId)
        {
            if (table != "OrderServices" && table != "OrderParts")
                throw new ArgumentException("Невідома таблиця.", nameof(table));

            using var conn = OpenConnection();
            return (int)ScalarLong(conn, null, $"SELECT WorkOrderId FROM {table} WHERE Id = @id", ("@id", lineId));
        }

        private static OperationResult InsertServiceLine(SqliteConnection conn, SqliteTransaction tx,
            int orderId, int serviceId, decimal? normHours)
        {
            string? name;
            decimal defaultHours;
            using (var cmd = CreateCommand(conn, tx, "SELECT Name, DefaultNormHours FROM Services WHERE Id = @id", ("@id", serviceId)))
            using (var r = cmd.ExecuteReader())
            {
                if (!r.Read()) return OperationResult.Fail("Послугу не знайдено в довіднику.");
                name = GetStr(r, "Name");
                defaultHours = GetDec(r, "DefaultNormHours");
            }

            decimal rate;
            using (var cmd = CreateCommand(conn, tx,
                @"SELECT m.HourlyRate FROM WorkOrders wo JOIN Mechanics m ON m.Id = wo.MechanicId WHERE wo.Id = @id",
                ("@id", orderId)))
            {
                var obj = cmd.ExecuteScalar();
                if (obj == null || obj == DBNull.Value) return OperationResult.Fail("Не вдалося визначити ставку майстра.");
                rate = Convert.ToDecimal(Convert.ToDouble(obj, CultureInfo.InvariantCulture));
            }

            decimal hours = normHours ?? defaultHours;
            if (hours <= 0) return OperationResult.Fail("Нормо-години мають бути більшими за нуль.");

            Exec(conn, tx,
                @"INSERT INTO OrderServices (WorkOrderId, ServiceId, ServiceNameSnapshot, NormHours, HourlyRateSnapshot, LineTotal)
                  VALUES (@o, @s, @n, @h, @r, ROUND(@h * @r, 2))",
                ("@o", orderId), ("@s", serviceId), ("@n", name), ("@h", hours), ("@r", rate));

            return OperationResult.Ok("Послугу додано.");
        }

        private static OperationResult InsertPartLine(SqliteConnection conn, SqliteTransaction tx,
            int orderId, int partId, int quantity)
        {
            string sku, name;
            decimal price;
            int stock;
            using (var cmd = CreateCommand(conn, tx,
                "SELECT Sku, Name, UnitPrice, StockQuantity FROM Parts WHERE Id = @id", ("@id", partId)))
            using (var r = cmd.ExecuteReader())
            {
                if (!r.Read()) return OperationResult.Fail("Деталь не знайдено на складі.");
                sku = GetStr(r, "Sku");
                name = GetStr(r, "Name");
                price = GetDec(r, "UnitPrice");
                stock = GetInt(r, "StockQuantity");
            }

            long existingLineId = ScalarLong(conn, tx,
                "SELECT Id FROM OrderParts WHERE WorkOrderId = @o AND PartId = @p ORDER BY Id LIMIT 1",
                ("@o", orderId), ("@p", partId));

            if (existingLineId > 0)
            {
                Exec(conn, tx,
                    @"UPDATE OrderParts
                      SET Quantity = Quantity + @q, LineTotal = ROUND((Quantity + @q) * UnitPriceSnapshot, 2)
                      WHERE Id = @id",
                    ("@q", quantity), ("@id", existingLineId));
            }
            else
            {
                Exec(conn, tx,
                    @"INSERT INTO OrderParts (WorkOrderId, PartId, PartNameSnapshot, SkuSnapshot, Quantity, UnitPriceSnapshot, LineTotal)
                      VALUES (@o, @p, @n, @s, @q, @pr, ROUND(@q * @pr, 2))",
                    ("@o", orderId), ("@p", partId), ("@n", name), ("@s", sku), ("@q", quantity), ("@pr", price));
            }

            long totalInOrder = ScalarLong(conn, tx,
                "SELECT COALESCE(SUM(Quantity), 0) FROM OrderParts WHERE WorkOrderId = @o AND PartId = @p",
                ("@o", orderId), ("@p", partId));

            if (totalInOrder > stock)
            {
                return OperationResult.Ok(
                    $"Деталь додано, але увага: на складі лише {stock} шт. «{name}», у наряді потрібно {totalInOrder}. " +
                    "Закрити наряд буде неможливо до поповнення складу.");
            }

            return OperationResult.Ok("Деталь додано.");
        }

        /// <summary>
        /// Перераховує суми наряду:
        /// LaborTotal = SUM(NormHours * HourlyRateSnapshot), PartsTotal = SUM(Quantity * UnitPriceSnapshot),
        /// TotalAmount = LaborTotal + PartsTotal.
        /// </summary>
        private static void RecalculateOrderTotals(SqliteConnection conn, SqliteTransaction? tx, int orderId)
        {
            Exec(conn, tx,
                @"UPDATE WorkOrders SET
                    LaborTotal = ROUND(COALESCE((SELECT SUM(NormHours * HourlyRateSnapshot)
                                                 FROM OrderServices WHERE WorkOrderId = @id), 0), 2),
                    PartsTotal = ROUND(COALESCE((SELECT SUM(Quantity * UnitPriceSnapshot)
                                                 FROM OrderParts WHERE WorkOrderId = @id), 0), 2)
                  WHERE Id = @id",
                ("@id", orderId));

            Exec(conn, tx,
                "UPDATE WorkOrders SET TotalAmount = ROUND(LaborTotal + PartsTotal, 2) WHERE Id = @id",
                ("@id", orderId));
        }

        // =====================================================================
        //  ТРАНЗАКЦІЙНЕ ЗАКРИТТЯ ЗАМОВЛЕННЯ-НАРЯДУ
        // =====================================================================

        private static WorkOrderCloseResult CloseFail(string message) =>
            new WorkOrderCloseResult { Success = false, Message = message };

        /// <summary>
        /// Закриває наряд в одній транзакції: перевіряє статус та залишки всіх деталей,
        /// списує їх зі складу, ставить статус «Закрито» та дату закриття.
        /// При нестачі будь-якої деталі — повний rollback і повідомлення (назва, потрібно, є).
        /// </summary>
        public WorkOrderCloseResult CloseWorkOrder(int orderId)
        {
            try
            {
                using var conn = OpenConnection();
                using var tx = conn.BeginTransaction();

                // 1. Перевірка статусу
                string? status = ScalarString(conn, tx, "SELECT Status FROM WorkOrders WHERE Id = @id", ("@id", orderId));
                if (status == null)
                    return CloseFail("Замовлення-наряд не знайдено.");
                if (status == OrderStatuses.Closed)
                    return CloseFail("Це замовлення вже закрите.");

                string orderNumber = ScalarString(conn, tx, "SELECT OrderNumber FROM WorkOrders WHERE Id = @id", ("@id", orderId)) ?? orderId.ToString();

                // 2. Загальна потреба по кожній деталі (на випадок кількох рядків з однією деталлю)
                var required = new List<(int PartId, string Name, string Sku, int Need, int Have)>();
                using (var cmd = CreateCommand(conn, tx,
                    @"SELECT op.PartId AS PartId, p.Name AS Name, p.Sku AS Sku,
                             SUM(op.Quantity) AS Need, p.StockQuantity AS Have
                      FROM OrderParts op
                      JOIN Parts p ON p.Id = op.PartId
                      WHERE op.WorkOrderId = @id
                      GROUP BY op.PartId, p.Name, p.Sku, p.StockQuantity
                      ORDER BY p.Name",
                    ("@id", orderId)))
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        required.Add((GetInt(r, "PartId"), GetStr(r, "Name"), GetStr(r, "Sku"),
                                      GetInt(r, "Need"), GetInt(r, "Have")));
                    }
                }

                // 3. Перевірка достатності залишків
                var shortages = required.Where(x => x.Have < x.Need).ToList();
                if (shortages.Count > 0)
                {
                    tx.Rollback();

                    var sb = new StringBuilder();
                    sb.AppendLine($"Замовлення {orderNumber} не закрито: на складі недостатньо деталей.");
                    foreach (var s in shortages)
                        sb.AppendLine($"• «{s.Name}» ({s.Sku}): потрібно {s.Need} шт., є {s.Have} шт.");
                    sb.Append("Поповніть склад і повторіть закриття.");
                    return CloseFail(sb.ToString());
                }

                // 4. Списання залишків
                foreach (var item in required)
                {
                    int rows = Exec(conn, tx,
                        "UPDATE Parts SET StockQuantity = StockQuantity - @q WHERE Id = @id AND StockQuantity >= @q",
                        ("@q", item.Need), ("@id", item.PartId));

                    if (rows != 1)
                    {
                        tx.Rollback();
                        return CloseFail($"Не вдалося списати деталь «{item.Name}» ({item.Sku}): залишок змінився. Спробуйте ще раз.");
                    }
                }

                // 5. Остаточний перерахунок сум і зміна статусу
                RecalculateOrderTotals(conn, tx, orderId);
                Exec(conn, tx,
                    "UPDATE WorkOrders SET Status = @s, ClosedAt = @d WHERE Id = @id",
                    ("@s", OrderStatuses.Closed), ("@d", DateTime.Now), ("@id", orderId));

                // 6. Які з списаних деталей тепер у дефіциті
                var result = new WorkOrderCloseResult
                {
                    Success = true,
                    Message = $"Замовлення {orderNumber} закрито. Залишки деталей списано зі складу."
                };

                foreach (var item in required)
                {
                    using var cmd = CreateCommand(conn, tx, PartSelectSql + " WHERE Id = @id", ("@id", item.PartId));
                    using var r = cmd.ExecuteReader();
                    if (r.Read())
                    {
                        var part = ReadPart(r);
                        if (part.StockQuantity <= part.MinStockLevel)
                            result.LowStockParts.Add(part);
                    }
                }

                tx.Commit();
                return result;
            }
            catch (SqliteException ex)
            {
                return CloseFail("Помилка бази даних під час закриття замовлення: " + ex.Message);
            }
        }

        // =====================================================================
        //  ЗАГАЛЬНЕ ВИДАЛЕННЯ З ОБРОБКОЮ ЗВ'ЯЗКІВ
        // =====================================================================

        /// <summary>Видаляє запис за Id; при порушенні FOREIGN KEY повертає зрозуміле повідомлення. Назва таблиці — лише внутрішні константи.</summary>
        private OperationResult SafeDelete(string table, int id, string constraintMessage)
        {
            string[] allowed = { "Clients", "Vehicles", "Mechanics", "Services", "Parts" };
            if (!allowed.Contains(table))
                throw new ArgumentException("Невідома таблиця.", nameof(table));

            try
            {
                using var conn = OpenConnection();
                int rows = Exec(conn, null, $"DELETE FROM {table} WHERE Id = @id", ("@id", id));
                return rows > 0 ? OperationResult.Ok("Запис видалено.") : OperationResult.Fail("Запис не знайдено.");
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
            {
                return OperationResult.Fail(constraintMessage);
            }
        }
    }
}
