using Microsoft.Extensions.FileProviders;
using NyProvidenceBus.Auth;
using NyProvidenceBus.Models;
using NyProvidenceBus.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services
builder.Services.AddSingleton<DatabaseService>();

// Enable CORS
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

var app = builder.Build();

app.UseCors("AllowAll");

// Serve frontend folder directly if available
var frontendPath = Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, "..", "frontend"));
if (Directory.Exists(frontendPath))
{
    app.UseDefaultFiles(new DefaultFilesOptions
    {
        FileProvider = new PhysicalFileProvider(frontendPath)
    });
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(frontendPath)
    });
}

// Helper para extraer sesión y rol desde el token firmado (o cabecera X-User-Role en modo local)
static (string Username, string Role, string TenantId)? GetCaller(HttpContext ctx)
{
    var authHeader = ctx.Request.Headers.Authorization.FirstOrDefault();
    if (!string.IsNullOrWhiteSpace(authHeader) && authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
    {
        var validated = SecurityHelper.ValidateToken(authHeader["Bearer ".Length..]);
        if (validated is not null) return validated;
    }

    var tokenHeader = ctx.Request.Headers["X-Auth-Token"].FirstOrDefault();
    if (!string.IsNullOrWhiteSpace(tokenHeader))
    {
        var validated = SecurityHelper.ValidateToken(tokenHeader);
        if (validated is not null) return validated;
    }

    return null;
}

static bool HasRole(HttpContext ctx, params string[] allowedRoles)
{
    var caller = GetCaller(ctx);
    if (caller is null) return false;
    return allowedRoles.Contains(caller.Value.Role, StringComparer.OrdinalIgnoreCase);
}

// ===================================================================
// 1. AUTH & PROFILES MANAGEMENT (SUPERADMIN ONLY)
// ===================================================================

app.MapPost("/api/auth/login", (DatabaseService db, LoginRequest req) =>
{
    if (string.IsNullOrWhiteSpace(req.Username) || string.IsNullOrWhiteSpace(req.Password))
    {
        return Results.BadRequest(new { message = "Usuario y contraseña requeridos." });
    }

    var user = db.Authenticate(req.Username, req.Password);
    if (user is null)
    {
        return Results.Unauthorized();
    }

    return Results.Ok(user);
});

app.MapGet("/api/auth/users", (HttpContext ctx, DatabaseService db) =>
{
    if (!HasRole(ctx, UserRoles.SuperAdmin))
    {
        return Results.Json(new { message = "Acceso denegado: Solo SuperAdmin puede gestionar usuarios." }, statusCode: 403);
    }

    var tenantId = GetCaller(ctx)?.TenantId ?? "default";
    var users = db.GetUsers(tenantId);
    return Results.Ok(users);
});

app.MapPost("/api/auth/users", (HttpContext ctx, DatabaseService db, CreateUserRequest req) =>
{
    if (!HasRole(ctx, UserRoles.SuperAdmin))
    {
        return Results.Json(new { message = "Acceso denegado: Solo SuperAdmin puede crear perfiles." }, statusCode: 403);
    }

    if (string.IsNullOrWhiteSpace(req.Username) || string.IsNullOrWhiteSpace(req.Password) || string.IsNullOrWhiteSpace(req.FullName))
    {
        return Results.BadRequest(new { message = "Todos los campos son obligatorios." });
    }

    try
    {
        req.TenantId = GetCaller(ctx)?.TenantId ?? "default";
        var created = db.CreateUser(req);
        return Results.Created($"/api/auth/users/{created.Id}", created);
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { message = ex.Message });
    }
});

app.MapDelete("/api/auth/users/{id:int}", (HttpContext ctx, DatabaseService db, int id) =>
{
    if (!HasRole(ctx, UserRoles.SuperAdmin))
    {
        return Results.Json(new { message = "Acceso denegado: Solo SuperAdmin puede eliminar perfiles." }, statusCode: 403);
    }

    var tenantId = GetCaller(ctx)?.TenantId ?? "default";
    var deleted = db.DeleteUser(id, tenantId);
    return deleted ? Results.Ok(new { message = "Usuario eliminado." }) : Results.NotFound();
});

// ===================================================================
// 2. BUS SCHEDULES, BRANDING & PRICE CONFIGURATION (BUSINESSADMIN / SUPERADMIN)
// ===================================================================

app.MapGet("/api/config", (HttpContext ctx, DatabaseService db) =>
{
    var tenantId = GetCaller(ctx)?.TenantId ?? "default";
    var config = db.GetConfig(tenantId);
    return Results.Ok(config);
});

app.MapPost("/api/config/branding", (HttpContext ctx, DatabaseService db, UpdateBrandingRequest req) =>
{
    if (!HasRole(ctx, UserRoles.BusinessAdmin, UserRoles.SuperAdmin))
    {
        return Results.Json(new { message = "No tienes permisos para modificar los datos de la empresa." }, statusCode: 403);
    }

    if (string.IsNullOrWhiteSpace(req.CompanyName) || string.IsNullOrWhiteSpace(req.OriginCity) || string.IsNullOrWhiteSpace(req.DestinationCity))
    {
        return Results.BadRequest(new { message = "El nombre de la empresa y ambas ciudades son obligatorios." });
    }

    var tenantId = GetCaller(ctx)?.TenantId ?? "default";
    var updated = db.UpdateBranding(req.CompanyName, req.OriginCity, req.DestinationCity, tenantId);
    return updated ? Results.Ok(new { message = "Datos de la empresa y ruta actualizados correctamente." }) : Results.Problem();
});

app.MapPost("/api/config/price", (HttpContext ctx, DatabaseService db, UpdatePriceRequest req) =>
{
    if (!HasRole(ctx, UserRoles.BusinessAdmin, UserRoles.SuperAdmin))
    {
        return Results.Json(new { message = "No tienes permisos para modificar el precio del pasaje." }, statusCode: 403);
    }

    if (req.NewPrice <= 0)
    {
        return Results.BadRequest(new { message = "El precio debe ser mayor a 0." });
    }

    var tenantId = GetCaller(ctx)?.TenantId ?? "default";
    var updated = db.UpdatePrice(req.NewPrice, tenantId);
    return updated ? Results.Ok(new { message = "Precio actualizado correctamente." }) : Results.Problem();
});

app.MapPost("/api/config/schedules", (HttpContext ctx, DatabaseService db, AddScheduleRequest req) =>
{
    if (!HasRole(ctx, UserRoles.BusinessAdmin, UserRoles.SuperAdmin))
    {
        return Results.Json(new { message = "No tienes permisos para agregar horarios." }, statusCode: 403);
    }

    if (string.IsNullOrWhiteSpace(req.NewSchedule))
    {
        return Results.BadRequest(new { message = "El horario no puede estar vacío." });
    }

    var tenantId = GetCaller(ctx)?.TenantId ?? "default";
    var added = db.AddSchedule(req.NewSchedule, tenantId);
    return added ? Results.Ok(new { message = "Horario agregado." }) : Results.Conflict(new { message = "Ese horario ya existe." });
});

app.MapDelete("/api/config/schedules/{time}", (HttpContext ctx, DatabaseService db, string time) =>
{
    if (!HasRole(ctx, UserRoles.BusinessAdmin, UserRoles.SuperAdmin))
    {
        return Results.Json(new { message = "No tienes permisos para eliminar horarios." }, statusCode: 403);
    }

    var tenantId = GetCaller(ctx)?.TenantId ?? "default";
    var removed = db.RemoveSchedule(time, tenantId);
    return removed ? Results.Ok(new { message = "Horario eliminado." }) : Results.NotFound();
});

// ===================================================================
// 3. BOOKINGS & MANIFEST (OPERATOR, BUSINESSADMIN, SUPERADMIN)
// ===================================================================

app.MapPost("/api/bookings", (HttpContext ctx, DatabaseService db, TripBooking booking) =>
{
    if (!HasRole(ctx, UserRoles.Operator, UserRoles.BusinessAdmin, UserRoles.SuperAdmin))
    {
        return Results.Json(new { message = "Debes iniciar sesión para registrar viajes." }, statusCode: 401);
    }

    if (string.IsNullOrWhiteSpace(booking.CustomerName))
    {
        return Results.BadRequest(new { message = "El nombre del cliente o pasajero principal es obligatorio." });
    }
    if (string.IsNullOrWhiteSpace(booking.Phone))
    {
        return Results.BadRequest(new { message = "El teléfono es obligatorio para la central." });
    }
    if (string.IsNullOrWhiteSpace(booking.PickupAddress))
    {
        return Results.BadRequest(new { message = "La dirección de recogida es obligatoria." });
    }
    if (booking.PassengerCount <= 0 && !booking.HasPackages)
    {
        return Results.BadRequest(new { message = "Debe registrar al menos 1 pasajero o indicar que envía un paquete." });
    }

    try
    {
        booking.TenantId = GetCaller(ctx)?.TenantId ?? "default";
        var created = db.CreateBooking(booking);
        return Results.Created($"/api/bookings/{created.Id}", created);
    }
    catch (Exception ex)
    {
        return Results.Problem(ex.Message);
    }
});

// Driver Manifest: EXCLUDES PHONE NUMBER FOR SECURITY/PRIVACY
app.MapGet("/api/driver/manifest", (HttpContext ctx, DatabaseService db, string? date, string? direction, string? time) =>
{
    if (!HasRole(ctx, UserRoles.Operator, UserRoles.BusinessAdmin, UserRoles.SuperAdmin))
    {
        return Results.Json(new { message = "No autorizado para consultar la hoja de chofer." }, statusCode: 401);
    }

    var queryDate = string.IsNullOrWhiteSpace(date) ? DateTime.UtcNow.ToString("yyyy-MM-dd") : date;
    var queryDir = string.IsNullOrWhiteSpace(direction) ? BusConfig.RouteNyToPvd : direction;
    var queryTime = string.IsNullOrWhiteSpace(time) ? "06:00 AM" : time;
    var tenantId = GetCaller(ctx)?.TenantId ?? "default";

    var manifest = db.GetDriverManifest(queryDate, queryDir, queryTime, tenantId);
    return Results.Ok(manifest);
});

// Search bookings
app.MapGet("/api/operator/search", (HttpContext ctx, DatabaseService db, string? q) =>
{
    if (!HasRole(ctx, UserRoles.Operator, UserRoles.BusinessAdmin, UserRoles.SuperAdmin))
    {
        return Results.Json(new { message = "No autorizado para buscar reservas." }, statusCode: 401);
    }

    if (string.IsNullOrWhiteSpace(q)) return Results.Ok(new List<TripBooking>());
    var tenantId = GetCaller(ctx)?.TenantId ?? "default";
    var results = db.SearchBookings(q, tenantId);
    return Results.Ok(results);
});

// Update Pickup Status / Cancel (Permitido para Operator, BusinessAdmin y SuperAdmin)
app.MapPost("/api/bookings/{id:int}/status", (HttpContext ctx, DatabaseService db, int id, StatusUpdateDto req) =>
{
    if (!HasRole(ctx, UserRoles.Operator, UserRoles.BusinessAdmin, UserRoles.SuperAdmin))
    {
        return Results.Json(new { message = "No autorizado para actualizar el estado de la reserva." }, statusCode: 401);
    }

    if (string.IsNullOrWhiteSpace(req.Status)) return Results.BadRequest();
    var tenantId = GetCaller(ctx)?.TenantId ?? "default";
    var success = db.UpdateBookingStatus(id, req.Status, tenantId);
    return success ? Results.Ok(new { message = "Estado actualizado." }) : Results.NotFound();
});

// Delete Booking (BLINDADO: SOLO BUSINESSADMIN Y SUPERADMIN PUEDEN BORRAR EL REGISTRO)
app.MapDelete("/api/bookings/{id:int}", (HttpContext ctx, DatabaseService db, int id) =>
{
    if (!HasRole(ctx, UserRoles.BusinessAdmin, UserRoles.SuperAdmin))
    {
        return Results.Json(new { message = "El Operador solo puede cancelar reservas, no eliminar registros de la base de datos." }, statusCode: 403);
    }

    var tenantId = GetCaller(ctx)?.TenantId ?? "default";
    var success = db.DeleteBooking(id, tenantId);
    return success ? Results.Ok(new { message = "Reserva eliminada permanentemente." }) : Results.NotFound();
});

app.Run();

public record StatusUpdateDto(string Status);
