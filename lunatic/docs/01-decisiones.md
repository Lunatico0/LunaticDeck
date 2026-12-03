# Decisiones tomadas

Todo esto está cerrado. Si algo del código empuja a cambiarlo, se le pregunta al dueño antes.

## Producto

| Tema | Decisión |
|---|---|
| Nombre | LunaticDeck |
| Base | Fork de Macro Deck 3 (Apache-2.0). Se siguen trayendo las mejoras del original con merge cada tanto |
| PC | Solo Windows. El host corre 24/7 |
| Teléfono | App Android propia, gratis, sin licencia. ID `app.codebypittana.lunaticDeck`. Android 10 o más nuevo |
| Teléfono de referencia | Galaxy A12 SM-A125M (Helio P35, PLS LCD 720 × 1600, Android 12). Solo para medir rendimiento |
| iOS | No se hace app. Si alguien quiere, usa el web client como PWA (requiere HTTPS en el host) |
| Editor | Solo en la PC. El teléfono nunca edita el deck |
| Control del teléfono desde el deck | No. Brillo, vibración y pantalla se configuran en la app, no ocupan teclas. El protocolo Companion del host no se implementa |
| Idiomas | Español neutro e inglés (Patricio, 2026-12-03: el voseo no hace falta) |
| Web client | Se viste con Lunatic Console. Es la base del deck dentro de la app Android (ver `03-app-android.md`) |
| Landing | Más adelante, cuando la app ya esté en uso. Mientras tanto, los releases de GitHub |

## Distribución y firmas

| Tema | Decisión |
|---|---|
| Android ahora | APK firmado, descarga directa (releases de GitHub) con cuenta de distribución limitada |
| Android después | Play Console (US$ 25, en un mes aproximadamente). Al subirla, firmar con la misma clave propia en Play App Signing para que los que la instalaron por APK puedan actualizar |
| Windows | Instalador NSIS de Tauri firmado con SignPath Foundation (gratis para código abierto) |
| Actualizador de Windows | El de Tauri, con clave minisign nueva y propia, apuntando a los releases de GitHub |

## Diseño

| Tema | Decisión |
|---|---|
| Lenguaje visual | **Lunatic Console**: la variante de Lunatic Glass para pantallas siempre prendidas. Superficies sólidas, sin desenfoque, sin aurora |
| Dirección | "A · Consola" para el deck y para el editor |
| Teléfono | Acostado, 800 × 360 dp, grilla 7 × 3 por defecto |
| Fondo | Estático, casi monocromo: `#070c10` con un degradé teal mínimo en una esquina |
| Rojo | Aviso. Micrófono silenciado y ensordecido: tecla rellena de rojo e ícono tachado. La etiqueta no cambia |
| Teal | Prendido. Fondo teal suave, ícono teal |
| Íconos según estado | Relleno = prendido, contorno = apagado (luces, enchufes, domótica). Tachado = aviso. Cambio de ícono = acción alternada (reproducir y pausar) |
| Al tocar | Escala 0.96 y destello del borde durante 160 ms. Mientras corre la acción, barra teal abajo. No disponible = opacidad 0.45 |
| Logo | La luna creciente partida en cuatro teclas, un cuadrante ámbar y la estrella de la familia Lunatic (`brand/`) |

## Integraciones

| Tema | Decisión |
|---|---|
| Incorporadas | 19: Deck, System, Keyboard, Mouse, Clipboard, Scripts, Http, Adb, MusicPlayer, Ui, Spotify, Discord, HomeAssistant, Ping, Steam, AutoHotkey, Weather, GoogleCalendar, MicrosoftCalendar |
| Plugins opcionales | 17, en paquetes (ver `06-integraciones.md`) |
| Se borran | Jellyfin, Imap, Feeds, SinusBot |
| Bot de música propio | Queda afuera de este plan. Se integra después de relanzarlo |
| Lunatic Assist | Un widget adaptable (1 × 1, 2 × 1, 3 × 2). "Sin contestar" = conversaciones cuyo último mensaje es del asistente |
| Lunatic Battery | Un widget adaptable con los anillos de la bandeja. Los datos llegan por named pipe desde la app de bandeja |
| Display e íconos propios | Ya existen en el host. Solo se rediseñan (ver `04-editor-pc.md`) |
