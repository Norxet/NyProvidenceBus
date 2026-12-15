using Microsoft.Data.Sqlite;
using NyProvidenceBus.Auth;
using NyProvidenceBus.Models;

namespace NyProvidenceBus.Services;

public class DatabaseService
{
    private readonly string _connectionString;

    public DatabaseService(IHostEnvironment env)
    {
        var dbPath = Path.Combine(env.ContentRootPath, "transit_bus.db");
        _connectionString = $"Data Source={dbPath}";
        InitializeDatabase();
    }

    private void InitializeDatabase()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            PRAGMA journal_mode=WAL;

            CREATE TABLE IF NOT EXISTS TripBookings (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                TenantId TEXT NOT NULL DEFAULT 'default',
                TripDate TEXT NOT NULL,
                Direction TEXT NOT NULL,
                TripTime TEXT NOT NULL,
                ServiceType TEXT NOT NULL,
                CustomerName TEXT NOT NULL,
                Phone TEXT NOT NULL,
                PickupAddress TEXT NOT NULL,
                PassengerCount INTEGER NOT NULL,
                PassengerTotal REAL NOT NULL,
                HasPackages INTEGER NOT NULL,
                PackageDescription TEXT,
                PackagePrice REAL NOT NULL,
                TotalAmount REAL NOT NULL,
                Notes TEXT,
                PickupStatus TEXT NOT NULL,
                CreatedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS UserProfiles (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                TenantId TEXT NOT NULL DEFAULT 'default',
                Username TEXT UNIQUE NOT NULL,
                Password TEXT NOT NULL,
                FullName TEXT NOT NULL,
                Role TEXT NOT NULL,
                CreatedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS SystemConfig (
                ConfigKey TEXT PRIMARY KEY,
                ConfigValue TEXT NOT NULL
            );
        ";
        cmd.ExecuteNonQuery();

        EnsureColumnExists(connection, "TripBookings", "TenantId", "TEXT NOT NULL DEFAULT 'default'");
        EnsureColumnExists(connection, "UserProfiles", "TenantId", "TEXT NOT NULL DEFAULT 'default'");

        using (var idxCmd = connection.CreateCommand())
        {
            idxCmd.CommandText = "CREATE INDEX IF NOT EXISTS idx_bookings_tenant_trip ON TripBookings(TenantId, TripDate, Direction, TripTime);";
            idxCmd.ExecuteNonQuery();
        }

        SeedAuthAndConfigIfEmpty(connection);
    }

    private static string ScopedKey(string tenantId, string rawKey)
    {
        var t = string.IsNullOrWhiteSpace(tenantId) ? "default" : tenantId.Trim();
        return string.Equals(t, "default", StringComparison.OrdinalIgnoreCase) ? rawKey : $"{t}:{rawKey}";
    }

    private static void EnsureColumnExists(SqliteConnection connection, string tableName, string columnName, string columnDef)
    {
        using var checkCmd = connection.CreateCommand();
        checkCmd.CommandText = $"PRAGMA table_info({tableName});";
        using var reader = checkCmd.ExecuteReader();
        while (reader.Read())
        {
            if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }
        reader.Close();

        using var alterCmd = connection.CreateCommand();
        alterCmd.CommandText = $"ALTER TABLE {tableName} ADD COLUMN {columnName} {columnDef};";
        alterCmd.ExecuteNonQuery();
    }

    private void SeedAuthAndConfigIfEmpty(SqliteConnection connection)
    {
        // Seed default config keys (INSERT OR IGNORE para preservar cambios previos)
        using (var insertCfg = connection.CreateCommand())
        {
            insertCfg.CommandText = @"
                INSERT OR IGNORE INTO SystemConfig (ConfigKey, ConfigValue) VALUES 
                ('CompanyName', 'ATLANTIC EXPRESS'),
                ('OriginCity', 'New York'),
                ('DestinationCity', 'Providence'),
                ('BasePassengerPrice', '50.00'),
                ('Schedules', '06:00 AM,02:00 PM,05:00 PM');
            ";
            insertCfg.ExecuteNonQuery();
        }

        // Seed default users
        using (var checkUsers = connection.CreateCommand())
        {
            checkUsers.CommandText = "SELECT COUNT(*) FROM UserProfiles;";
            var count = Convert.ToInt64(checkUsers.ExecuteScalar());
            if (count == 0)
            {
                var now = DateTime.UtcNow.ToString("o");
                using var insertUsers = connection.CreateCommand();
                insertUsers.CommandText = @"
                    INSERT INTO UserProfiles (TenantId, Username, Password, FullName, Role, CreatedAt) VALUES 
                    ('default', 'superadmin', @pSuper, 'Administrador del Software (SaaS)', 'SuperAdmin', @now),
                    ('default', 'admin', @pAdmin, 'Administrador de Autobuses', 'BusinessAdmin', @now),
                    ('default', 'operador', @pOp, 'Operador y Despachador', 'Operator', @now);
                ";
                insertUsers.Parameters.AddWithValue("@pSuper", SecurityHelper.HashPassword("admin123"));
                insertUsers.Parameters.AddWithValue("@pAdmin", SecurityHelper.HashPassword("admin123"));
                insertUsers.Parameters.AddWithValue("@pOp", SecurityHelper.HashPassword("operador123"));
                insertUsers.Parameters.AddWithValue("@now", now);
                insertUsers.ExecuteNonQuery();
            }
        }
    }

    // -------------------------------------------------------------
    // AUTHENTICATION & PROFILE MANAGEMENT (SUPERADMIN ONLY)
    // -------------------------------------------------------------

    public UserProfileDto? Authenticate(string username, string password)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT Id, TenantId, Username, Password, FullName, Role, CreatedAt FROM UserProfiles WHERE LOWER(Username) = LOWER(@u);";
        cmd.Parameters.AddWithValue("@u", username.Trim());

        using var reader = cmd.ExecuteReader();
        if (reader.Read())
        {
            var id = reader.GetInt32(0);
            var tenantId = reader.IsDBNull(1) ? "default" : reader.GetString(1);
            var uname = reader.GetString(2);
            var storedPassword = reader.GetString(3);
            var fullName = reader.GetString(4);
            var role = reader.GetString(5);
            var createdAt = DateTime.Parse(reader.GetString(6));
            reader.Close();

            if (!SecurityHelper.VerifyPassword(password.Trim(), storedPassword, out bool needsUpgrade))
            {
                return null;
            }

            if (needsUpgrade)
            {
                using var upgradeCmd = connection.CreateCommand();
                upgradeCmd.CommandText = "UPDATE UserProfiles SET Password = @hash WHERE Id = @id;";
                upgradeCmd.Parameters.AddWithValue("@hash", SecurityHelper.HashPassword(password.Trim()));
                upgradeCmd.Parameters.AddWithValue("@id", id);
                upgradeCmd.ExecuteNonQuery();
            }

            return new UserProfileDto
            {
                Id = id,
                TenantId = tenantId,
                Username = uname,
                FullName = fullName,
                Role = role,
                Token = SecurityHelper.GenerateToken(uname, role, tenantId),
                CreatedAt = createdAt
            };
        }
        return null;
    }

    public List<UserProfileDto> GetUsers(string tenantId = "default")
    {
        var list = new List<UserProfileDto>();
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT Id, TenantId, Username, FullName, Role, CreatedAt FROM UserProfiles WHERE TenantId = @t ORDER BY Id ASC;";
        cmd.Parameters.AddWithValue("@t", tenantId);

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new UserProfileDto
            {
                Id = reader.GetInt32(0),
                TenantId = reader.IsDBNull(1) ? "default" : reader.GetString(1),
                Username = reader.GetString(2),
                FullName = reader.GetString(3),
                Role = reader.GetString(4),
                CreatedAt = DateTime.Parse(reader.GetString(5))
            });
        }
        return list;
    }

    public UserProfileDto CreateUser(CreateUserRequest req)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        // Check if username already exists
        using var checkCmd = connection.CreateCommand();
        checkCmd.CommandText = "SELECT COUNT(*) FROM UserProfiles WHERE LOWER(Username) = LOWER(@u);";
        checkCmd.Parameters.AddWithValue("@u", req.Username.Trim());
        if (Convert.ToInt64(checkCmd.ExecuteScalar()) > 0)
        {
            throw new InvalidOperationException($"El nombre de usuario '{req.Username}' ya existe.");
        }

        var tenantId = string.IsNullOrWhiteSpace(req.TenantId) ? "default" : req.TenantId.Trim();
        var createdAt = DateTime.UtcNow;
        var hashedPassword = SecurityHelper.HashPassword(req.Password.Trim());

        using var insertCmd = connection.CreateCommand();
        insertCmd.CommandText = @"
            INSERT INTO UserProfiles (TenantId, Username, Password, FullName, Role, CreatedAt)
            VALUES (@t, @u, @p, @name, @role, @created);
            SELECT last_insert_rowid();
        ";
        insertCmd.Parameters.AddWithValue("@t", tenantId);
        insertCmd.Parameters.AddWithValue("@u", req.Username.Trim());
        insertCmd.Parameters.AddWithValue("@p", hashedPassword);
        insertCmd.Parameters.AddWithValue("@name", req.FullName.Trim());
        insertCmd.Parameters.AddWithValue("@role", req.Role);
        insertCmd.Parameters.AddWithValue("@created", createdAt.ToString("o"));

        var id = Convert.ToInt32(insertCmd.ExecuteScalar());

        return new UserProfileDto
        {
            Id = id,
            TenantId = tenantId,
            Username = req.Username.Trim(),
            FullName = req.FullName.Trim(),
            Role = req.Role,
            CreatedAt = createdAt
        };
    }

    public bool DeleteUser(int id, string tenantId = "default")
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM UserProfiles WHERE Id = @id AND TenantId = @t AND LOWER(Username) != 'superadmin';";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@t", tenantId);
        return cmd.ExecuteNonQuery() > 0;
    }

    // -------------------------------------------------------------
    // DYNAMIC SCHEDULES & PRICE CONFIGURATION (BUSINESSADMIN / SUPERADMIN)
    // -------------------------------------------------------------

    public BusSystemConfig GetConfig(string tenantId = "default")
    {
        var t = string.IsNullOrWhiteSpace(tenantId) ? "default" : tenantId.Trim();
        var config = new BusSystemConfig { TenantId = t };

        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        var kName = ScopedKey(t, "CompanyName");
        var kOrigin = ScopedKey(t, "OriginCity");
        var kDest = ScopedKey(t, "DestinationCity");
        var kPrice = ScopedKey(t, "BasePassengerPrice");
        var kSched = ScopedKey(t, "Schedules");

        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            SELECT ConfigKey, ConfigValue FROM SystemConfig
            WHERE ConfigKey IN (@kName, @kOrigin, @kDest, @kPrice, @kSched);
        ";
        cmd.Parameters.AddWithValue("@kName", kName);
        cmd.Parameters.AddWithValue("@kOrigin", kOrigin);
        cmd.Parameters.AddWithValue("@kDest", kDest);
        cmd.Parameters.AddWithValue("@kPrice", kPrice);
        cmd.Parameters.AddWithValue("@kSched", kSched);

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var key = reader.GetString(0);
            var val = reader.GetString(1);

            if (key == kName && !string.IsNullOrWhiteSpace(val))
            {
                config.CompanyName = val.Trim();
            }
            else if (key == kOrigin && !string.IsNullOrWhiteSpace(val))
            {
                config.OriginCity = val.Trim();
            }
            else if (key == kDest && !string.IsNullOrWhiteSpace(val))
            {
                config.DestinationCity = val.Trim();
            }
            else if (key == kPrice && decimal.TryParse(val, out var price))
            {
                config.BasePassengerPrice = price;
            }
            else if (key == kSched)
            {
                config.Schedules = val.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            }
        }

        return config;
    }

    public bool UpdateBranding(string companyName, string originCity, string destinationCity, string tenantId = "default")
    {
        if (string.IsNullOrWhiteSpace(companyName) || string.IsNullOrWhiteSpace(originCity) || string.IsNullOrWhiteSpace(destinationCity))
        {
            return false;
        }

        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            INSERT OR REPLACE INTO SystemConfig (ConfigKey, ConfigValue) VALUES (@kName, @name);
            INSERT OR REPLACE INTO SystemConfig (ConfigKey, ConfigValue) VALUES (@kOrigin, @origin);
            INSERT OR REPLACE INTO SystemConfig (ConfigKey, ConfigValue) VALUES (@kDest, @dest);
        ";
        cmd.Parameters.AddWithValue("@kName", ScopedKey(tenantId, "CompanyName"));
        cmd.Parameters.AddWithValue("@name", companyName.Trim());
        cmd.Parameters.AddWithValue("@kOrigin", ScopedKey(tenantId, "OriginCity"));
        cmd.Parameters.AddWithValue("@origin", originCity.Trim());
        cmd.Parameters.AddWithValue("@kDest", ScopedKey(tenantId, "DestinationCity"));
        cmd.Parameters.AddWithValue("@dest", destinationCity.Trim());
        return cmd.ExecuteNonQuery() > 0;
    }

    public bool UpdatePrice(decimal newPrice, string tenantId = "default")
    {
        if (newPrice <= 0) return false;

        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "INSERT OR REPLACE INTO SystemConfig (ConfigKey, ConfigValue) VALUES (@kPrice, @p);";
        cmd.Parameters.AddWithValue("@kPrice", ScopedKey(tenantId, "BasePassengerPrice"));
        cmd.Parameters.AddWithValue("@p", newPrice.ToString("F2"));
        return cmd.ExecuteNonQuery() > 0;
    }

    public bool AddSchedule(string time, string tenantId = "default")
    {
        if (string.IsNullOrWhiteSpace(time)) return false;

        var config = GetConfig(tenantId);
        var normalized = NormalizeSchedule(time);

        if (!config.Schedules.Contains(normalized, StringComparer.OrdinalIgnoreCase))
        {
            config.Schedules.Add(normalized);
            config.Schedules = SortSchedulesChronologically(config.Schedules);
            SaveSchedules(config.Schedules, tenantId);
            return true;
        }

        return false;
    }

    private static List<string> SortSchedulesChronologically(List<string> schedules)
    {
        return schedules.OrderBy(s =>
        {
            if (DateTime.TryParse(s, out var dt)) return dt.TimeOfDay;
            return TimeSpan.Zero;
        }).ToList();
    }

    public bool RemoveSchedule(string time, string tenantId = "default")
    {
        var config = GetConfig(tenantId);
        var normalized = NormalizeSchedule(time);

        var removed = config.Schedules.RemoveAll(s => s.Equals(normalized, StringComparison.OrdinalIgnoreCase) || s.Equals(time, StringComparison.OrdinalIgnoreCase)) > 0;
        if (removed)
        {
            SaveSchedules(config.Schedules, tenantId);
            return true;
        }

        return false;
    }

    private void SaveSchedules(List<string> schedules, string tenantId = "default")
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "INSERT OR REPLACE INTO SystemConfig (ConfigKey, ConfigValue) VALUES (@kSched, @s);";
        cmd.Parameters.AddWithValue("@kSched", ScopedKey(tenantId, "Schedules"));
        cmd.Parameters.AddWithValue("@s", string.Join(",", schedules));
        cmd.ExecuteNonQuery();
    }

    private static string NormalizeSchedule(string time)
    {
        var trimmed = time.Trim().ToUpperInvariant();
        if (trimmed.Length == 7 && char.IsDigit(trimmed[0]) && trimmed[1] == ':')
        {
            return "0" + trimmed;
        }
        return trimmed;
    }

    // -------------------------------------------------------------
    // BOOKING OPERATIONS (ACCESSIBLE TO OPERATOR, ADMIN & SUPERADMIN)
    // -------------------------------------------------------------

    public TripBooking CreateBooking(TripBooking booking)
    {
        booking.TenantId = string.IsNullOrWhiteSpace(booking.TenantId) ? "default" : booking.TenantId.Trim();
        var currentConfig = GetConfig(booking.TenantId);
        booking.PassengerTotal = booking.PassengerCount * currentConfig.BasePassengerPrice;

        if (!booking.HasPackages)
        {
            booking.PackagePrice = 0.00m;
            booking.PackageDescription = null;
        }
        booking.TotalAmount = booking.PassengerTotal + booking.PackagePrice;

        if (booking.PassengerCount > 0 && booking.HasPackages)
            booking.ServiceType = "Pasajeros y Paquetes";
        else if (booking.PassengerCount > 0)
            booking.ServiceType = "Pasajeros";
        else
            booking.ServiceType = "Solo Paquete";

        booking.PickupStatus = "Pendiente";
        booking.CreatedAt = DateTime.UtcNow;

        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO TripBookings 
            (TenantId, TripDate, Direction, TripTime, ServiceType, CustomerName, Phone, PickupAddress, PassengerCount, PassengerTotal, HasPackages, PackageDescription, PackagePrice, TotalAmount, Notes, PickupStatus, CreatedAt)
            VALUES 
            (@tenant, @date, @dir, @time, @service, @name, @phone, @addr, @pCount, @pTotal, @hasPkg, @pkgDesc, @pkgPrice, @total, @notes, @status, @created);
            SELECT last_insert_rowid();
        ";
        cmd.Parameters.AddWithValue("@tenant", booking.TenantId);
        cmd.Parameters.AddWithValue("@date", booking.TripDate);
        cmd.Parameters.AddWithValue("@dir", booking.Direction);
        cmd.Parameters.AddWithValue("@time", booking.TripTime);
        cmd.Parameters.AddWithValue("@service", booking.ServiceType);
        cmd.Parameters.AddWithValue("@name", booking.CustomerName);
        cmd.Parameters.AddWithValue("@phone", booking.Phone);
        cmd.Parameters.AddWithValue("@addr", booking.PickupAddress);
        cmd.Parameters.AddWithValue("@pCount", booking.PassengerCount);
        cmd.Parameters.AddWithValue("@pTotal", (double)booking.PassengerTotal);
        cmd.Parameters.AddWithValue("@hasPkg", booking.HasPackages ? 1 : 0);
        cmd.Parameters.AddWithValue("@pkgDesc", (object?)booking.PackageDescription ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@pkgPrice", (double)booking.PackagePrice);
        cmd.Parameters.AddWithValue("@total", (double)booking.TotalAmount);
        cmd.Parameters.AddWithValue("@notes", (object?)booking.Notes ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@status", booking.PickupStatus);
        cmd.Parameters.AddWithValue("@created", booking.CreatedAt.ToString("o"));

        booking.Id = Convert.ToInt32(cmd.ExecuteScalar());
        return booking;
    }

    // Driver Manifest: NO PHONE NUMBERS FOR SECURITY
    public DriverManifestResponse GetDriverManifest(string date, string direction, string time, string tenantId = "default")
    {
        var cfg = GetConfig(tenantId);
        var response = new DriverManifestResponse
        {
            TripDate = date,
            Direction = direction,
            DirectionTitle = direction == BusConfig.RouteNyToPvd
                ? $"{cfg.OriginCity} → {cfg.DestinationCity}"
                : $"{cfg.DestinationCity} → {cfg.OriginCity}",
            TripTime = time
        };

        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            SELECT Id, CustomerName, PickupAddress, PassengerCount, HasPackages, PackageDescription, TotalAmount, Notes, PickupStatus
            FROM TripBookings 
            WHERE TenantId = @tenant AND TripDate = @date AND Direction = @dir AND TripTime = @time AND PickupStatus != 'Cancelado'
            ORDER BY Id ASC;
        ";
        cmd.Parameters.AddWithValue("@tenant", tenantId);
        cmd.Parameters.AddWithValue("@date", date);
        cmd.Parameters.AddWithValue("@dir", direction);
        cmd.Parameters.AddWithValue("@time", time);

        using var reader = cmd.ExecuteReader();
        int stopIndex = 1;
        while (reader.Read())
        {
            var stop = new DriverStopItem
            {
                Id = reader.GetInt32(0),
                StopNumber = stopIndex++,
                CustomerName = reader.GetString(1),
                PickupAddress = reader.GetString(2),
                PassengerCount = reader.GetInt32(3),
                HasPackages = reader.GetInt32(4) == 1,
                PackageDescription = reader.IsDBNull(5) ? null : reader.GetString(5),
                TotalAmount = (decimal)reader.GetDouble(6),
                Notes = reader.IsDBNull(7) ? null : reader.GetString(7),
                PickupStatus = reader.GetString(8)
            };

            response.Stops.Add(stop);
            response.TotalPassengers += stop.PassengerCount;
            if (stop.HasPackages) response.TotalPackages += 1;
            response.TotalMoneyToCollect += stop.TotalAmount;
        }

        response.TotalStops = response.Stops.Count;
        return response;
    }

    public List<TripBooking> SearchBookings(string term, string tenantId = "default")
    {
        var list = new List<TripBooking>();
        if (string.IsNullOrWhiteSpace(term)) return list;

        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            SELECT * FROM TripBookings 
            WHERE TenantId = @tenant AND (CustomerName LIKE @q OR Phone LIKE @q OR PickupAddress LIKE @q OR TripDate LIKE @q)
            ORDER BY Id DESC LIMIT 30;
        ";
        cmd.Parameters.AddWithValue("@tenant", tenantId);
        cmd.Parameters.AddWithValue("@q", $"%{term.Trim()}%");

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(MapBooking(reader));
        }

        return list;
    }

    public bool UpdateBookingStatus(int id, string newStatus, string tenantId = "default")
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "UPDATE TripBookings SET PickupStatus = @status WHERE Id = @id AND TenantId = @tenant;";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@status", newStatus);
        cmd.Parameters.AddWithValue("@tenant", tenantId);

        return cmd.ExecuteNonQuery() > 0;
    }

    public bool DeleteBooking(int id, string tenantId = "default")
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM TripBookings WHERE Id = @id AND TenantId = @tenant;";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@tenant", tenantId);

        return cmd.ExecuteNonQuery() > 0;
    }

    private static TripBooking MapBooking(SqliteDataReader r)
    {
        return new TripBooking
        {
            Id = r.GetInt32(r.GetOrdinal("Id")),
            TenantId = r.IsDBNull(r.GetOrdinal("TenantId")) ? "default" : r.GetString(r.GetOrdinal("TenantId")),
            TripDate = r.GetString(r.GetOrdinal("TripDate")),
            Direction = r.GetString(r.GetOrdinal("Direction")),
            TripTime = r.GetString(r.GetOrdinal("TripTime")),
            ServiceType = r.GetString(r.GetOrdinal("ServiceType")),
            CustomerName = r.GetString(r.GetOrdinal("CustomerName")),
            Phone = r.GetString(r.GetOrdinal("Phone")),
            PickupAddress = r.GetString(r.GetOrdinal("PickupAddress")),
            PassengerCount = r.GetInt32(r.GetOrdinal("PassengerCount")),
            PassengerTotal = (decimal)r.GetDouble(r.GetOrdinal("PassengerTotal")),
            HasPackages = r.GetInt32(r.GetOrdinal("HasPackages")) == 1,
            PackageDescription = r.IsDBNull(r.GetOrdinal("PackageDescription")) ? null : r.GetString(r.GetOrdinal("PackageDescription")),
            PackagePrice = (decimal)r.GetDouble(r.GetOrdinal("PackagePrice")),
            TotalAmount = (decimal)r.GetDouble(r.GetOrdinal("TotalAmount")),
            Notes = r.IsDBNull(r.GetOrdinal("Notes")) ? null : r.GetString(r.GetOrdinal("Notes")),
            PickupStatus = r.GetString(r.GetOrdinal("PickupStatus")),
            CreatedAt = DateTime.Parse(r.GetString(r.GetOrdinal("CreatedAt")))
        };
    }
}
