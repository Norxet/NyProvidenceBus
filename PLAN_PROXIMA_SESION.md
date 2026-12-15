# Plan de Trabajo — Próxima Sesión (Flujo de Operador, Login Real y Pasajeros Frecuentes)

Fecha de registro: 2026-10-18

## 1. Pantalla de Inicio de Sesión Real y Botón de Cerrar Sesión (Logout)
- Crear una **Pantalla de Login dedicada (bloqueante)** al abrir la aplicación cuando no hay sesión iniciada.
- Eliminar el inicio de sesión automático por defecto en `app.js`.
- Añadir el botón **"Cerrar Sesión" (Logout)** en el encabezado principal para limpiar el token y volver a la pantalla de Login.

## 2. Selección Consciente de Ruta y Horario (Sin Preselección)
- Iniciar el formulario de reserva sin ruta (`direction = null`) ni horario (`tripTime = null`) preseleccionados.
- Hacer obligatorio que el primer paso consciente del operador sea elegir la ruta (`Origen → Destino` vs `Destino → Origen`) antes de habilitar el guardado.
- Al guardar una reserva, reiniciar la selección para evitar errores de inercia en la siguiente llamada.

## 3. Prevención de Errores del Operador sin Perder Velocidad (Flujo de Alta Demanda)
- **Diferenciación visual por color según dirección:** Cambiar el color acento de la tarjeta de reserva según el sentido del viaje (ej. Azul para `Origen → Destino` y Ámbar/Esmeralda para `Destino → Origen`).
- **Alerta instantánea de reserva duplicada:** Avisar si el teléfono o nombre ingresado ya tiene un viaje activo ese mismo día.
- **Texto dinámico en el botón de confirmar:** Mostrar el resumen exacto en el botón principal (ej. *"Agendar: New York → Providence (02:00 PM)"*).

## 4. Autocompletado de Pasajeros Frecuentes
- Al escribir el **Nombre** o **Teléfono**, mostrar sugerencias instantáneas de pasajeros anteriores y rellenar con un clic (o `Enter`/`Tab`) su nombre, teléfono, dirección de recogida (según la ciudad de salida seleccionada) y notas.

## 5. Contador de Viajes (`TripCount`) y Saneamiento de Almacenamiento
- Crear tabla `Passengers` / `Customers` con `TenantId`, `CustomerName`, `Phone`, `PickupAddressOrigin`, `PickupAddressDestination`, `Notes`, `TripCount` (cantidad de veces que ha viajado) y `LastTripDate`.
- Incrementar `TripCount` en cada viaje reservado y priorizar en el autocompletado a quienes más viajan.
- Implementar rutina/botón de **Saneamiento de Datos** para purgar pasajeros de una sola vez (`TripCount <= 1`) inactivos después de cierto tiempo, evitando que acaparen el almacenamiento.
