# Catálogo de integraciones

19 quedan incorporadas, 17 pasan a plugins opcionales y 4 se borran. Lo opcional no ocupa nada en la PC de quien no lo instala.

## Incorporadas (19)

| Integración | Para qué |
|---|---|
| Deck | Navegar carpetas y perfiles |
| System | Volumen, sliders de audio, energía, métricas, abrir apps |
| Keyboard | Atajos y texto |
| Mouse | Clics y movimientos |
| Clipboard | Copiar y pegar |
| Scripts | Scripts propios (y variables desde su salida) |
| Http | Llamar a cualquier API |
| Adb | Instalar el APK en el teléfono por ADB |
| MusicPlayer | Base común de reproductores (la usa Spotify) |
| Ui | Interna |
| Spotify | Reproducción, biblioteca y variables |
| Discord | Micrófono, sordera, canales |
| HomeAssistant | Domótica |
| Ping | Ver si un equipo responde |
| Steam | Abrir juegos, estado |
| AutoHotkey | Disparar scripts de AutoHotkey |
| Weather | Clima |
| GoogleCalendar | Eventos |
| MicrosoftCalendar | Eventos de Outlook |

Más las dos nuevas: **Lunatic Assist** y **Lunatic Battery** (`07` y `08`).

## Plugins opcionales (17), en paquetes

Las que comparten una base viajan juntas, y cada plugin instalado es un proceso más: por eso van en paquetes.

| Paquete | Incluye |
|---|---|
| Streaming | Obs, Twitch, YouTube, StreamlabsDesktop, Streamerbot, Meld y la base Streaming |
| Audio | Voicemeeter, SoundPad, WebNowPlaying, YtmDesktop |
| Red y PCs | WakeOnLan, AdGuardHome, Delegation |
| Sueltos | DiscordWebhooks, Companion |
| Plantilla | Example (base para escribir plugins) |

## Se borran (4)

Jellyfin, Imap, Feeds, SinusBot. Borrar también los widgets que dependan solo de ellas (verificar la bandeja de correo, `MacroDeckHost.Widgets/EmailInbox`, que podría depender de Imap).

## Cómo se pasa una integración a plugin

Las incorporadas del original están escritas para poder extraerse (ADR 0107):

1. Mover la carpeta de `host/src/MacroDeckHost.Integrations/<Nombre>` a un proyecto propio que use `MacroDeck.Plugin.Hosting`.
2. Quitar su registro del host y sus textos de localización del host.
3. Empaquetar el paquete (varias integraciones en un proyecto) y firmarlo con nuestra clave.
4. Publicarlo en los releases. El host confía en nuestra clave en lugar de la de `platform.macro-deck.app`.

**Riesgo conocido:** la base Streaming vive en parte dentro del host (el `CLAUDE.md` original la menciona como deuda: integration hubs and sinks en Application). Sacarla es el trabajo más grande del recorte. Si se complica, el paquete Streaming puede esperar y quedar incorporado un tiempo.

## Antes de borrar

Revisar los perfiles propios: los botones de una integración que ya no está dejan de funcionar.
