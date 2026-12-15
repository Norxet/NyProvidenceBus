using System.Security.Cryptography;
using System.Text;

namespace NyProvidenceBus.Auth;

public static class UserRoles
{
    // Administrador del Software: crea perfiles, asigna permisos y tiene acceso total
    public const string SuperAdmin = "SuperAdmin";

    // Administrador del Autobús: cambia horarios, agrega o quita viajes y cambia el precio del pasaje
    public const string BusinessAdmin = "BusinessAdmin";

    // Operador / Despachador: agenda pasajeros/paquetes, cancela reservas y despacha la hoja de chofer (sin teléfonos)
    public const string Operator = "Operator";

    public static readonly string[] AllRoles = [SuperAdmin, BusinessAdmin, Operator];

    public static string GetRoleTitle(string role) => role switch
    {
        SuperAdmin => "Administrador del Software (SaaS)",
        BusinessAdmin => "Administrador de Autobuses",
        Operator => "Operador y Despachador",
        _ => role
    };
}

public static class SecurityHelper
{
    // En producción configurar la variable de entorno NYPB_HMAC_SECRET (>= 32 bytes).
    // El valor por defecto es solo un fallback para desarrollo/demo local.
    private static readonly byte[] SecretKey = Encoding.UTF8.GetBytes(
        Environment.GetEnvironmentVariable("NYPB_HMAC_SECRET") is { Length: >= 16 } envSecret
            ? envSecret
            : "NyProvidenceBus-Dev-Only-Fallback-Key-Change-In-Prod"
    );

    public static string HashPassword(string password)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32);
        return $"PBKDF2${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public static bool VerifyPassword(string inputPassword, string storedPassword, out bool needsUpgrade)
    {
        needsUpgrade = false;
        if (storedPassword.StartsWith("PBKDF2$"))
        {
            var parts = storedPassword.Split('$');
            if (parts.Length != 3) return false;
            byte[] salt = Convert.FromBase64String(parts[1]);
            byte[] expectedHash = Convert.FromBase64String(parts[2]);
            byte[] actualHash = Rfc2898DeriveBytes.Pbkdf2(inputPassword, salt, 100_000, HashAlgorithmName.SHA256, 32);
            return CryptographicOperations.FixedTimeEquals(expectedHash, actualHash);
        }

        // Compatibilidad con contraseñas previas en texto plano (se actualizan a hash al iniciar sesión)
        bool match = string.Equals(inputPassword, storedPassword, StringComparison.Ordinal);
        if (match) needsUpgrade = true;
        return match;
    }

    public static string GenerateToken(string username, string role, string tenantId)
    {
        long exp = DateTimeOffset.UtcNow.AddDays(7).ToUnixTimeSeconds();
        string payload = $"{username}|{role}|{tenantId}|{exp}";
        string sig = ComputeSignature(payload);
        return Convert.ToBase64String(Encoding.UTF8.GetBytes($"{payload}|{sig}"));
    }

    public static (string Username, string Role, string TenantId)? ValidateToken(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        try
        {
            string raw = Encoding.UTF8.GetString(Convert.FromBase64String(token.Trim()));
            var parts = raw.Split('|');
            if (parts.Length != 5) return null;

            string payload = $"{parts[0]}|{parts[1]}|{parts[2]}|{parts[3]}";
            string expectedSig = ComputeSignature(payload);
            if (!CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(parts[4]),
                    Encoding.UTF8.GetBytes(expectedSig)))
            {
                return null;
            }

            if (!long.TryParse(parts[3], out long exp) || DateTimeOffset.UtcNow.ToUnixTimeSeconds() > exp)
            {
                return null;
            }

            return (parts[0], parts[1], parts[2]);
        }
        catch
        {
            return null;
        }
    }

    private static string ComputeSignature(string payload)
    {
        using var hmac = new HMACSHA256(SecretKey);
        return Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload)));
    }
}

public class UserProfile
{
    public int Id { get; set; }
    public string TenantId { get; set; } = "default";
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Role { get; set; } = UserRoles.Operator;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class UserProfileDto
{
    public int Id { get; set; }
    public string TenantId { get; set; } = "default";
    public string Username { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string RoleTitle => UserRoles.GetRoleTitle(Role);
    public string Token { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

public class LoginRequest
{
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}

public class CreateUserRequest
{
    public string TenantId { get; set; } = "default";
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Role { get; set; } = UserRoles.Operator;
}

public class BusSystemConfig
{
    public string TenantId { get; set; } = "default";
    public string CompanyName { get; set; } = "ATLANTIC EXPRESS";
    public string OriginCity { get; set; } = "New York";
    public string DestinationCity { get; set; } = "Providence";
    public decimal BasePassengerPrice { get; set; } = 50.00m;
    public List<string> Schedules { get; set; } = ["06:00 AM", "02:00 PM", "05:00 PM"];
}

public class UpdatePriceRequest
{
    public decimal NewPrice { get; set; }
}

public class UpdateBrandingRequest
{
    public string CompanyName { get; set; } = string.Empty;
    public string OriginCity { get; set; } = string.Empty;
    public string DestinationCity { get; set; } = string.Empty;
}

public class AddScheduleRequest
{
    public string NewSchedule { get; set; } = string.Empty; // Ej: "09:00 AM", "08:00 PM"
}
