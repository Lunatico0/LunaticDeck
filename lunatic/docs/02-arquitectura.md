# Arquitectura y tecnología en la PC

Se conserva el stack del original. En la PC corren dos procesos todo el día: el bootstrapper de Tauri (bandeja) y el host .NET. El editor abre un WebView2 solo mientras se usa.


```
PC con Windows (24/7)
├─ Bootstrapper Tauri 2 (ui/bootstrapper)   bandeja, arranque con la sesión, actualizador
│    └─ lanza y supervisa ─┐
├─ Host .NET 10 (host/src/MacroDeckHost)    acciones, integraciones, REST + WebSocket, SQLite
│    ├─ Editor Angular (ui/angular)         en WebView2, solo cuando lo abrís
│    └─ Integraciones                       System, Spotify, Discord, Lunatic Assist, Lunatic Battery…
│
Teléfono Android ── Wi-Fi ── REST + WebSocket (/ws/ui) ── Host
Releases de GitHub ── instalador, APK y manifiestos de actualización
```

## Piezas del repo

| Pieza | Tecnología | Qué hacemos |
|---|---|---|
| `host/` | .NET 10 (SDK 10.0.402 en `global.json`), ASP.NET Core, SQLite, SkiaSharp | Se conserva. Se adelgaza y se recorta |
| `ui/angular/` | Angular | Editor. Se rediseña con Lunatic Console |
| `ui/web-client/` | TypeScript sin framework, compila a ES5 | Deck en el navegador. Se rediseña y pasa a ser el deck de la app Android |
| `ui/runtime/` | TypeScript | Dibuja los árboles de UI de los widgets. No se toca |
| `ui/bootstrapper/` | Tauri 2 (Rust) | Bandeja, ventana, instalador, actualizador. Se rebrandea y se apunta a nuestros releases |
| `sdk/`, `protocol/`, `ui-model/` | .NET | Contrato público de plugins. No se rompe |

## Decisiones de ejecución

1. **Arranca con la sesión, no como servicio de Windows.** Un servicio corre en la sesión 0 y no puede mandar teclas, mover el mouse ni abrir apps en el escritorio. El bootstrapper ya soporta `--autostart --minimized`.
2. **El editor no queda vivo.** `ui/bootstrapper/src/window.rs` destruye la ventana al cerrarla (no hay `prevent_close` ni `hide`). Hay que mantenerlo así.
3. **Memoria del host.** `MacroDeckHost.csproj` usa `Microsoft.NET.Sdk.Web` sin ajustes de GC, o sea Server GC. Cambiar a:
   ```xml
   <PropertyGroup>
     <ServerGarbageCollection>false</ServerGarbageCollection>
     <ConcurrentGarbageCollection>false</ConcurrentGarbageCollection>
     <PublishReadyToRun>true</PublishReadyToRun>
   </PropertyGroup>
   <ItemGroup>
     <RuntimeHostConfigurationOption Include="System.GC.ConserveMemory" Value="5" />
   </ItemGroup>
   ```
   Medir antes y después (`09-recursos.md`). Native AOT y el recorte de ensamblados quedan descartados: plugins y EF Core usan reflexión.
4. **Integraciones apagadas de verdad.** Las que se borran salen del código. Las que quedan no abren conexiones ni temporizadores hasta que se configuran: verificarlo una por una.
5. **Sin renderizado de teclas para Stream Deck** (ADR 0115) mientras no haya un Stream Deck conectado.
6. **Red local.** El host escucha en la LAN con su regla de firewall. HTTPS es opcional (solo para PWA).

## Renombre

- Ensamblados visibles, proceso, instalador, carpeta de datos, identificador de la app Tauri, textos de UI, ícono de bandeja.
- Anuncio mDNS: `_macrodeck._tcp` pasa a `_lunaticdeck._tcp` (`MacroDeckHost.Application/Network/Discovery/ServiceAdvertisementPlanner.cs`).
- Los namespaces internos de C# pueden quedar como están para no romper merges con el original. Solo se renombra lo que se ve.

## Lo que se borra

- Licencia de la app Companion (ADR 0087) y sus llamadas a `platform.macro-deck.app`. La app propia no la necesita: se empareja con el código de seis dígitos como cualquier cliente.
- Tienda de plugins de `platform.macro-deck.app` (se reemplaza por paquetes en los releases de GitHub, firmados con nuestra clave).
- Canal APT `packages.macro-deck.app` y el empaquetado para Linux y macOS (el código puede quedar compilando, no se publica).
- Los 17 idiomas que no son español ni inglés.

## Lo que se redirige

| Hoy | Pasa a |
|---|---|
| `updater.macro-deck.app` | `latest.json` en los releases de GitHub del fork |
| `schemas.macro-deck.app` | Esquemas servidos por el propio host o publicados en el repo |
| Fuente de versiones del APK de la Companion (`MacroDeckHost.Infrastructure/CompanionApp/CompanionAppReleaseClient.cs`, servido en `/api/settings/companion-app/apk`) | Release de GitHub con el APK de LunaticDeck. El host lo sigue sirviendo e instalando por ADB |

Buscar todas las apariciones con `grep -rn "macro-deck.app" host ui`.

## Lo que se agrega

- Pantalla de "Emparejar teléfono" en el editor (código de seis dígitos grande, cuenta regresiva). El código ya existe en el host (ADR 0083): es diseño.
- Integraciones Lunatic Assist y Lunatic Battery (`07` y `08`).
- Tokens y tipografías de Lunatic Console en el editor y el web client.
