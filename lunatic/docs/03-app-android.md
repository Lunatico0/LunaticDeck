# App Android

La app es una cáscara nativa en Kotlin que abre el deck del host dentro de un WebView. El deck es el web client del fork (`ui/web-client`), rediseñado con Lunatic Console. Lo nativo hace lo que el navegador no puede: encontrar la PC, quedarse en pantalla completa y prendida, reconectar, vibrar, atenuar y actualizarse.

## Por qué este enfoque

- **El web client ya hace casi todo.** Ya hace el emparejamiento con código (`/api/auth/device-enrollment/redeem` en `client.ts`), la sesión de dispositivo, perfiles, carpetas, el WebSocket, la ejecución de acciones, la detección de red (`network-watch.ts`), el temporizador de reposo (`idle-timer.ts`) y el protector de pantalla (`screensaver.ts`). Además dibuja los widgets con `ui/runtime`, igual que el host.
- **Siempre en sync.** El host sirve el web client en `/`, así que la versión del deck en el teléfono coincide siempre con la del host. Un deck empaquetado en el APK se rompería cuando cambie el protocolo.
- **Una sola base.** Rediseñar el web client rediseña a la vez la app Android, la PWA para iPhone y el navegador.
- **Descartado:** Jetpack Compose nativo y Flutter, porque obligan a reimplementar el renderizador de widgets y mantenerlo igual al del host (lo que hizo la Companion paga). Tauri móvil queda como alternativa futura.

## Qué es nativo y qué es web

| Pantalla o función | Dónde vive | Diseño |
|---|---|---|
| Buscar PCs | Nativo, empaquetado en el APK (funciona sin host) | `design/screens/telefono/R4Buscar.png` |
| Emparejar con código | Web client (`client.ts`), rediseñado. Teclado numérico propio en pantalla | `R4Emparejar.png` |
| Deck, carpetas, widgets | Web client rediseñado | `Main.png`, `R5Spotify.png`, `R3Assist.png`, `R3Teclas.png` |
| Sin conexión | Nativo si no hay host. Si el host se cae con el deck abierto, el web client lo muestra sobre el deck | `R4Offline.png` |
| Reposo | Web client (`screensaver.ts`), rediseñado: reloj, baterías, mensajes de Lunatic Assist | `R4Reposo.png` |
| Ajustes de la app | Nativo, empaquetado | `R4Ajustes.png` |
| Pantalla completa, pantalla siempre encendida | Nativo | |
| Vibración al tocar, brillo, atenuado | Nativo, expuesto al web client por un puente JS | |
| Reconexión, cambio de red | Nativo (`ConnectivityManager`) + `network-watch.ts` | |
| Actualizaciones de la app | Nativo | |

Las pantallas nativas usan los mismos tokens y tipografías (`design/tokens`, `design/fonts`). Se pueden hacer como HTML local en el mismo WebView (`file:///android_asset/`), que es lo más simple para que se vean idénticas al resto.

## Protocolo con el host (verificado en `ui/web-client`, commit `fa27f90`)

| Paso | Llamada |
|---|---|
| Descubrir | mDNS `_macrodeck._tcp` (pasa a `_lunaticdeck._tcp`), con `NsdManager` |
| Emparejar | `POST /api/auth/device-enrollment/redeem` con el código de seis dígitos que muestra la PC (ADR 0083). Devuelve una sesión de dispositivo de 60 días con renovación de hasta un año (ADR 0091) |
| Sesión | `GET /api/auth/status`, `POST /api/auth/refresh`, `POST /api/auth/logout` |
| Cargar | `GET /api/profiles`, `GET /api/folders?profileId=…`, `GET /api/settings/appearance`, `GET /api/localization`, `GET /api/system/time`, `GET /api/system/fonts` |
| En vivo | `POST /api/ui-websocket/tickets` → WebSocket `/ws/ui` con subprotocolo `macrodeck.ui.v1` (`ui/runtime/src/protocol/websocket-transport.ts`) |
| Pulsar | `POST /api/actions/execute` o el socket, según el widget |

Con el enfoque elegido, la cáscara solo necesita descubrir el host y abrir su URL. Todo lo demás lo hace el web client. El WebView guarda las cookies y el almacenamiento, así que la sesión sobrevive a reinicios.

**No se implementa** el protocolo Companion (`ReportCompanionState` y `CompanionCommandEvent`): el deck no controla el teléfono.

## Puente nativo para el web client

Un objeto `LunaticDeckNative` inyectado con `addJavascriptInterface`, que el web client usa solo si existe (así sigue andando en el navegador):

| Método | Qué hace |
|---|---|
| `vibrate(ms)` | Vibración corta al tocar, si está activada en Ajustes |
| `setDimmed(boolean)` | Baja o restaura el brillo de la ventana al entrar o salir del reposo |
| `openSettings()` | Abre los Ajustes nativos |
| `switchHost()` | Vuelve a Buscar PCs |
| `appVersion()` | Para mostrar en Ajustes y diagnosticar |

## Requisitos técnicos

- Kotlin, `minSdk` 29 (Android 10), `targetSdk` el vigente. Sin Google Play Services.
- APK de menos de 10 MB. Ninguna dependencia nueva sin aprobación: Android SDK y AndroidX alcanzan.
- `android:usesCleartextTraffic` limitado por `network_security_config` a direcciones de la red local, porque el host habla HTTP en la LAN.
- Pantalla completa inmersiva, `FLAG_KEEP_SCREEN_ON` mientras el deck está conectado, orientación horizontal por defecto.
- **Modo dock:** la app se puede elegir como launcher (categoría `HOME`) para abrirse sola al prender el teléfono. Android 10 y posteriores no dejan abrir pantallas desde segundo plano al arrancar, y esta es la forma permitida.
- Íconos: `brand/android/res/` se copia tal cual a `app/src/main/res` (adaptativo, monocromo y clásicos).
- Carpeta en el repo: `mobile/android/`.

## Ajustes de la app (nativos)

Vibración al tocar · Brillo · Atenuar después de (1 min, 5 min, 15 min, nunca) · Protector de pantalla · PC conectada (cambiar) · Idioma (español, English) · Versión y buscar actualizaciones.

## Actualizaciones y firma

- Al abrir, la app consulta un `android.json` en el último release de GitHub del fork (`version`, `url`, `sha256`). Si hay versión nueva, baja el APK, verifica el hash e instala con `PackageInstaller` (permiso `REQUEST_INSTALL_PACKAGES`). Android pide confirmación cada vez.
- El host también puede servir el APK e instalarlo por ADB (`/api/settings/companion-app/apk`): apuntar su fuente de versiones al mismo release.
- Una sola clave de firma, guardada fuera de la PC. Si se pierde, nadie puede actualizar sin desinstalar.
- Cuando se publique en Play: subir con la misma clave en Play App Signing.

## Rendimiento (Galaxy A12)

- Sin `backdrop-filter`, sin fondos animados, sin sombras grandes en lo que se redibuja.
- Nada se anima en reposo. Medir con `adb shell dumpsys gfxinfo` y `dumpsys meminfo` (`09-recursos.md`).
