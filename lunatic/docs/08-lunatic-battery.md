# Integración Lunatic Battery

Lunatic Battery es una app de bandeja en .NET 10 que lee la batería de mouse, teclados, auriculares y joysticks (Razer, SteelSeries, Redragon, Rapoo, XInput y Bluetooth) y dibuja un anillo por dispositivo en la bandeja. El deck muestra lo mismo, con el mismo lenguaje, y la app de bandeja es la única que lee el hardware.

Diseño: `design/screens/telefono/Main.png` (tira 2 × 1) y las reglas en `design/screens/sistema/Sistema.png`.

## El widget

Un solo widget que cambia según su tamaño:

| Tamaño | Muestra |
|---|---|
| 1 × 1 | Un solo dispositivo: el primero fijado o, si no hay, el más bajo, con su anillo y su porcentaje |
| Más ancho que alto | Un anillo por dispositivo en fila, como la bandeja, con el porcentaje debajo |
| Más alto que ancho | Los anillos en columna |

Reglas, iguales a las de la app de bandeja:

- Anillo de 8 segmentos. Encendidos = `ceil(percent × 8 / 100)`, entre 0 y 8 (`RingSegments.Lit`). Empieza a las 12 y gira en sentido horario.
- Color (`LevelColor`): `Low` si percent ≤ umbral propio del dispositivo, `Medium` si ≤ 50, `High` si no. `Charging` y `Unknown` aparte. En el deck: High → `--success`, Medium → `--warning`, Low → `--danger`, Charging → `--info` con un rayito, Unknown → `--ink-muted`.
- Ícono del tipo en el centro: mouse, teclado, auricular, joystick, otro (`DeviceKind`).
- Los dispositivos ocultos no aparecen y los fijados van primero.
- El porcentaje bajo se pinta en `--danger`. Nunca solo color: el anillo corto y el número ya lo dicen.

## Lo que hay en el repo (verificado en lunatic-battery `b726e41`)

- Proyectos: `BatteryDisplay.Core` (modelo), `BatteryDisplay.Devices` (lectores), `BatteryDisplay.App` (bandeja, `net10.0-windows` con WinForms y WPF).
- `BatteryDisplay.App/Polling/DeviceSnapshot.cs`: `record DeviceSnapshot(string Id, string Name, string DisplayName, DeviceKind Kind, string Source, BatteryStatus? Status, DateTimeOffset? LastReadAt)` e `IDeviceSnapshots` con `Devices` y el evento `DevicesChanged`. `BatteryMonitor` lo implementa.
- `BatteryDisplay.Core/Battery.cs`: `DeviceKind { Mouse, Keyboard, Headset, Gamepad, Other }`, `ChargeState { Unknown, Discharging, Charging, Full }`, `BatteryStatus(int? Percent, ChargeState Charge)`.
- Ajustes por dispositivo (`Settings/SettingsStore.cs`): `DisplayName`, `Pinned`, `LowBatteryThreshold`, `NotifyWhenCharged`, `Hidden`. Modo de bandeja (`TrayIconMode`): `PerDevice`, `Lowest`, `LowestWithPinned`.
- Hoy no expone nada hacia afuera.

## Cambio en el repo lunatic-battery: named pipe

Elegido sobre HTTP porque las dos apps son .NET 10 y `System.IO.Pipes` viene en la plataforma: cero dependencias nuevas, sin puerto, sin firewall, restringido al usuario de la sesión y sin consumo mientras no hay cambios.

- Nombre: `\\.\pipe\lunatic-battery`. Servidor en la app de bandeja, varias conexiones a la vez, ACL solo para el usuario actual.
- JSON UTF-8, un mensaje por línea.
- Al conectarse un cliente, Battery manda la foto completa. Después, en cada `DevicesChanged` o cambio de ajustes, manda la lista completa de nuevo (son pocos dispositivos; más simple que mandar diferencias).

```json
{"type":"snapshot","version":1,"trayMode":"PerDevice","devices":[
  {"id":"razer-…","displayName":"Mouse","kind":"Mouse",
   "percent":82,"charge":"Discharging","level":"High","litSegments":7,
   "lowThreshold":20,"pinned":false,"hidden":false,"lastReadAt":"2026-11-28T15:40:12Z"}
]}
```

- Solo viaja `displayName`, el nombre que se le da en la app. Ni el nombre del hardware ni el origen (Patricio, 2026-12-03): ocupan lugar y el deck no los muestra.
- `level` y `litSegments` se calculan en Battery con `LevelColor` y `RingSegments`, para que bandeja y deck nunca difieran.
- El cliente puede saludar con `{"type":"hello","client":"LunaticDeck","version":1}`. Battery ignora lo que no conoce.
- Agregar `BatteryDisplay.App.exe --dump-pipe`: se conecta como cliente e imprime lo que recibe, para probar sin el deck.

## La integración en el host

- Carpeta `host/src/MacroDeckHost.Integrations/LunaticBattery/`, solo contra el SDK público.
- Cliente del pipe con reconexión (espera creciente de 5 s a 60 s) si Lunatic Battery no está corriendo. Sin pipe: el widget muestra "Lunatic Battery no está abierto".
- Registra cada dispositivo en el catálogo de baterías del host (ADR 0109; `docs/src/content/docs/features/batteries.md` y la capacidad `battery-provider` en `docs/src/content/docs/reference/websocket.md`), así el widget de batería común también puede mostrar un dispositivo en una tecla.
- Variables: `lunatic_battery_<id>_percent` y `lunatic_battery_lowest`.
