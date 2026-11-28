# Dónde está cada cosa en Macro Deck 3

Rutas verificadas en el commit `fa27f90` (28/11/2026). En el fork están igual hasta que se muevan.

## Documentación del original (en el repo)

| Tema | Ruta |
|---|---|
| Decisiones de arquitectura | `engineering/decisions/` |
| Sesiones de dispositivo y layouts | `engineering/decisions/0068-device-sessions-and-layouts.md` |
| Emparejar con código de seis dígitos | `engineering/decisions/0083-companion-pairing-code-and-year-long-refresh.md` |
| Licencia de la Companion (se borra) | `engineering/decisions/0087-companion-license-token.md` |
| Revocación y tokens largos | `engineering/decisions/0091-enforced-device-revocation-and-long-client-access-tokens.md` |
| Diseños responsivos por celdas | `engineering/decisions/0094-responsive-layouts-are-chosen-by-the-reader.md` |
| Integraciones extraíbles como plugins | `engineering/decisions/0107-built-in-integrations-are-built-as-extractable-plugins.md` |
| Catálogo de baterías | `engineering/decisions/0109-battery-devices-are-a-host-brokered-catalog-every-plugin-may-read.md` |
| Acceso de plugins a dispositivos Companion | `engineering/decisions/0110-plugins-reach-companion-devices-through-a-permission-gated-host-api.md` |
| Imágenes de teclas para Stream Deck | `engineering/decisions/0115-the-host-renders-device-key-images-from-ui-trees.md` |
| Protocolo de plugins | `docs/src/content/docs/reference/protocol.md`, `websocket.md`, `authentication.md`, `plugin-hosting.md` |
| Funciones | `docs/src/content/docs/features/` (`batteries.md`, `button-icons.md`, `button-labels.md`, `button-states.md`, `variables.md`, `layouts.md`, `music-players.md`, `devices.md`…) |
| Guías de usuario | `docs/src/content/docs/guide/` |
| Reglas del repo original | `CLAUDE.md` (localización en la sección Localization, deuda de hubs en Application) |

## Código

| Qué | Ruta |
|---|---|
| Host y arranque web | `host/src/MacroDeckHost/Startup.cs` (web client en `/`, editor en `/admin`, targets en `/targets/<id>`) |
| Proyecto del host | `host/src/MacroDeckHost/MacroDeckHost.csproj` (`Microsoft.NET.Sdk.Web`) |
| Anuncio mDNS | `host/src/MacroDeckHost.Application/Network/Discovery/ServiceAdvertisementPlanner.cs` |
| Integraciones | `host/src/MacroDeckHost.Integrations/<Nombre>/` |
| Widgets | `host/src/MacroDeckHost.Widgets/` (ActionButton, Battery, Slider, MusicPlayer, ScreenSavers…) |
| Plantillas de texto con variables | `host/src/MacroDeckHost.Widgets/WidgetCaptionTemplate.cs` |
| Importar íconos | `host/src/MacroDeckHost.Application/Icons/IconImportFiles.cs`, `host/src/MacroDeckHost.Infrastructure/Icons/AppIcons/AppIconExtractor.cs` |
| APK de la Companion (redirigir) | `host/src/MacroDeckHost.Infrastructure/CompanionApp/CompanionAppReleaseClient.cs` |
| Localización | `host/src/MacroDeckHost.Localization/Localization/` |
| Web client | `ui/web-client/src/` (`client.ts`, `idle-timer.ts`, `screensaver.ts`, `network-watch.ts`, `pwa/`) |
| Transporte WebSocket | `ui/runtime/src/protocol/websocket-transport.ts` (`/ws/ui`, subprotocolo `macrodeck.ui.v1`) |
| Editor | `ui/angular/` |
| Bandeja y ventana | `ui/bootstrapper/src/` (`window.rs`, `host.rs` con `--autostart --minimized`) |
| Entorno | `global.json` (SDK 10.0.402), `Makefile` (`make install`, `make dev`, `make dev-app`) |
