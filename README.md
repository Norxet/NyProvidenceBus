# NyProvidenceBus — Plataforma SaaS de Gestión de Transporte y Paquetería

Prototipo full-stack diseñado para centralizar la operación diaria de una empresa de transporte interurbano puerta a puerta (pasajeros y envíos de paquetes), como la ruta **New York ↔ Providence**.

Construido con **ASP.NET Core Minimal API (.NET 10)**, **SQLite (modo WAL)** y un **frontend web ligero (HTML5, CSS3, JavaScript Vanilla)** sin dependencias externas de compilación.

---

## Aspectos Técnicos Destacados

- **Control de Acceso Basado en Roles (RBAC) y Multi-Tenant:**
  - Aislamiento lógico de datos mediante `TenantId` en reservas, usuarios y configuración del negocio.
  - Tres niveles de permisos validados en cada endpoint del backend (`SuperAdmin`, `BusinessAdmin`, `Operator`).
- **Seguridad Criptográfica sin Dependencias Pesadas:**
  - Contraseñas almacenadas con **PBKDF2-SHA256** (100,000 iteraciones + *salt* aleatorio de 16 bytes) y verificación en tiempo constante (`CryptographicOperations.FixedTimeEquals`).
  - Tokens de sesión firmados con **HMAC-SHA256** y expiración automática (7 días), con clave configurable mediante la variable de entorno `NYPB_HMAC_SECRET`.
  - Actualización transparente de hashes para contraseñas heredadas al iniciar sesión.
- **Privacidad por Diseño (Hoja de Chofer):**
  - El endpoint de manifiesto (`/api/driver/manifest`) filtra y **excluye los números telefónicos** de los clientes para que el chofer reciba únicamente los datos necesarios de recogida.
- **Persistencia Ligera y Consultas Seguras:**
  - Base de datos SQLite en modo **WAL** (`Write-Ahead Logging`) con consultas parametrizadas, índice compuesto `(TenantId, TripDate, Direction, TripTime)` y migraciones idempotentes al arrancar.

---

## Roles y Permisos

| Rol | Capacidades |
| --- | --- |
| **SuperAdmin** | Gestión completa de perfiles de usuario, permisos y acceso total al sistema. |
| **BusinessAdmin** | Configuración de empresa/marca, rutas, horarios, precio del pasaje y eliminación permanente de registros. |
| **Operator** | Registro de reservas (pasajeros/paquetes), búsqueda, actualización/cancelación de estados y emisión de hoja de chofer (sin acceso a borrado definitivo). |

---

## Endpoints Principales de la API

### Autenticación y Usuarios
- `POST /api/auth/login` — Autenticación de usuario y emisión de token firmado.
- `GET /api/auth/users` — Listado de usuarios del tenant *(SuperAdmin)*.
- `POST /api/auth/users` — Creación de perfil *(SuperAdmin)*.
- `DELETE /api/auth/users/{id}` — Eliminación de perfil *(SuperAdmin)*.

### Configuración del Negocio
- `GET /api/config` — Obtiene marca, ruta, tarifa base y horarios vigentes.
- `POST /api/config/branding` — Actualiza nombre de empresa y ciudades *(BusinessAdmin / SuperAdmin)*.
- `POST /api/config/price` — Actualiza precio del pasaje *(BusinessAdmin / SuperAdmin)*.
- `POST /api/config/schedules` / `DELETE /api/config/schedules/{time}` — Gestión de horarios *(BusinessAdmin / SuperAdmin)*.

### Reservas y Operación
- `POST /api/bookings` — Crea una reserva de pasajeros y/o paquetes.
- `GET /api/driver/manifest` — Genera la hoja de chofer filtrada por fecha, dirección y horario *(sin teléfonos)*.
- `GET /api/operator/search?q=` — Búsqueda rápida de reservas.
- `POST /api/bookings/{id}/status` — Actualiza el estado de recogida o cancela la reserva.
- `DELETE /api/bookings/{id}` — Eliminación permanente *(BusinessAdmin / SuperAdmin)*.

---

## Estructura del Proyecto

```text
NyProvidenceBus/
├── backend/
│   ├── Auth/                 # Roles, modelos de usuario y SecurityHelper (PBKDF2 + HMAC)
│   ├── Models/               # Modelos de reservas, manifiesto y configuración
│   ├── Services/             # DatabaseService (SQLite WAL, seed inicial y consultas)
│   ├── Properties/           # Configuración de puertos locales (launchSettings.json)
│   ├── Program.cs            # Minimal API, middleware de archivos estáticos y autorización
│   └── NyProvidenceBus.csproj
└── frontend/
    ├── index.html            # Interfaz de operación, manifiesto y panel administrativo
    ├── app.js                # Lógica de cliente, sesión y consumo de API
    └── styles.css            # Estilos responsivos
```

---

## Cómo Ejecutar la Demo Localmente

### Requisitos previos
- [.NET 10 SDK](https://dotnet.microsoft.com/download)

### Ejecución
1. Clonar el repositorio y entrar al backend:
   ```bash
   git clone https://github.com/Norxet/NyProvidenceBus.git
   cd NyProvidenceBus/backend
   ```
2. *(Opcional)* Definir la clave de firma de tokens por variable de entorno:
   ```powershell
   $env:NYPB_HMAC_SECRET = "tu-clave-secreta-de-al-menos-32-caracteres"
   ```
3. Iniciar el servidor:
   ```bash
   dotnet run
   ```
4. Abrir en el navegador `http://localhost:5187`.

> La base de datos SQLite (`backend/transit_bus.db`) se crea e inicializa automáticamente con datos de configuración y cuentas demo en el primer arranque.

### Credenciales Demo (solo entorno local)

| Usuario | Contraseña | Rol |
| --- | --- | --- |
| `superadmin` | `admin123` | SuperAdmin |
| `admin` | `admin123` | BusinessAdmin |
| `operador` | `operador123` | Operator |

---

## Roadmap / Próximas Mejoras

- **Pantalla de Login dedicada y Logout:** Bloquear el acceso inicial hasta iniciar sesión y agregar cierre de sesión explícito en el encabezado.
- **Selección consciente de ruta y horario:** Iniciar formularios sin ruta ni horario preseleccionados, con diferenciación visual por dirección y resumen dinámico en el botón de confirmación.
- **Detección de reservas duplicadas:** Alerta instantánea si un cliente o teléfono ya tiene un viaje activo el mismo día.
- **Autocompletado de pasajeros frecuentes:** Catálogo de clientes con contador de viajes (`TripCount`), autocompletado por nombre/teléfono y rutina de saneamiento para registros inactivos de un solo uso.
