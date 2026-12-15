namespace NyProvidenceBus.Models;

public static class BusConfig
{
    public const string RouteNyToPvd = "NY_TO_PVD";
    public const string RoutePvdToNy = "PVD_TO_NY";

    public static readonly string[] Schedules = ["06:00 AM", "02:00 PM", "05:00 PM"];
    public const decimal PassengerFare = 50.00m; // $50 por persona fijo
}

public class TripBooking
{
    public int Id { get; set; }
    public string TenantId { get; set; } = "default";
    public string TripDate { get; set; } = string.Empty; // YYYY-MM-DD
    public string Direction { get; set; } = BusConfig.RouteNyToPvd; // NY_TO_PVD o PVD_TO_NY
    public string TripTime { get; set; } = "06:00 AM"; // 06:00 AM, 02:00 PM, 05:00 PM
    
    // Tipo: Solo Pasajeros, Pasajeros y Paquetes, Solo Paquete
    public string ServiceType { get; set; } = "Pasajeros";

    // Datos del cliente
    public string CustomerName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty; // Solo visible para el operador
    public string PickupAddress { get; set; } = string.Empty; // Casa donde se busca

    // Pasajeros
    public int PassengerCount { get; set; } = 1;
    public decimal PassengerTotal { get; set; } = 50.00m; // Cantidad * 50

    // Paquetes
    public bool HasPackages { get; set; }
    public string? PackageDescription { get; set; }
    public decimal PackagePrice { get; set; } = 0.00m; // Precio manual según tamaño/tipo

    // Total a cobrar en la casa
    public decimal TotalAmount { get; set; } = 50.00m;

    public string? Notes { get; set; }
    public string PickupStatus { get; set; } = "Pendiente"; // Pendiente, Recogido, Cancelado
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class DriverStopItem
{
    public int Id { get; set; }
    public int StopNumber { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string PickupAddress { get; set; } = string.Empty;
    public int PassengerCount { get; set; }
    public bool HasPackages { get; set; }
    public string? PackageDescription { get; set; }
    public decimal TotalAmount { get; set; }
    public string? Notes { get; set; }
    public string PickupStatus { get; set; } = "Pendiente";
    // ¡NO LLEVA TELÉFONO POR SEGURIDAD DEL CLIENTE!
}

public class DriverManifestResponse
{
    public string TripDate { get; set; } = string.Empty;
    public string Direction { get; set; } = string.Empty;
    public string DirectionTitle { get; set; } = string.Empty;
    public string TripTime { get; set; } = string.Empty;
    public int TotalStops { get; set; }
    public int TotalPassengers { get; set; }
    public int TotalPackages { get; set; }
    public decimal TotalMoneyToCollect { get; set; }
    public List<DriverStopItem> Stops { get; set; } = new();
}
