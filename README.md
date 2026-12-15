# NyProvidenceBus — Sistema de Gestión de Transporte de Pasajeros y Paquetería

Aplicación web full-stack para gestionar reservas de pasajeros, envíos de paquetes, horarios, tarifas, perfiles con control de acceso por roles y hoja de chofer para rutas de transporte interurbano (ej. New York ↔ Providence).

## Arquitectura y Tecnologías

- **Backend:** ASP.NET Core Minimal API (.NET 10) con SQLite (`Microsoft.Data.Sqlite`)
- **Frontend:** HTML5, CSS3 y JavaScript Vanilla (servido directamente desde el backend)
- **Autenticación y Roles:** Tokens firmados con HMAC-SHA256, contraseñas con hash PBKDF2 y soporte multi-tenant (`SuperAdmin`, `BusinessAdmin`, `Operator`)

## Estructura del Proyecto

```text
NyProvidenceBus/
├── backend/
│   ├── Auth/                 # Roles, modelos de usuario y utilidades de seguridad
│   ├── Models/               # Modelos de reservas, configuración y manifiesto
│   ├── Services/             # Acceso a SQLite e inicialización automática de tablas
│   ├── Properties/           # Configuración de ejecución local (launchSettings.json)
│   ├── Program.cs            # Endpoints de la API y servidor de archivos estáticos
│   └── NyProvidenceBus.csproj
├── frontend/
│   ├── index.html            # Interfaz principal de operación y administración
│   ├── app.js                # Lógica del cliente y consumo de la API
│   └── styles.css            # Estilos de la aplicación
└── PLAN_PROXIMA_SESION.md    # Hoja de ruta de próximas mejoras
```

## Funcionalidades Principales

- **Gestión de Reservas:** Registro de pasajeros y/o paquetes por fecha, ruta, horario y dirección de recogida.
- **Hoja de Chofer (Manifiesto):** Consulta por fecha, ruta y horario con privacidad integrada (excluye los teléfonos de los pasajeros).
- **Búsqueda y Estados:** Búsqueda rápida de reservas y actualización de estado / cancelación.
- **Configuración del Negocio:** Administración de nombre de empresa, ciudades de origen/destino, horarios y precio del pasaje.
- **Control de Acceso por Roles:**
  - `SuperAdmin`: Gestión de usuarios/perfiles y acceso total.
  - `BusinessAdmin`: Configuración de empresa, horarios, precios y eliminación permanente de registros.
  - `Operator`: Creación de reservas, búsqueda, actualización/cancelación de estado y consulta de hoja de chofer.

## Cómo Ejecutar Localmente

### Requisitos previos
- [.NET 10 SDK](https://dotnet.microsoft.com/download)

### Pasos
1. Ir a la carpeta del backend y ejecutar la aplicación:
   ```bash
   cd backend
   dotnet run
   ```
2. Abrir en el navegador la URL local indicada en consola (por defecto `http://localhost:5187`).

> La base de datos SQLite (`backend/transit_bus.db`) se crea e inicializa automáticamente al arrancar el servidor por primera vez.
