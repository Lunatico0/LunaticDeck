# Fork de Macro Deck: visión, arquitectura y plan

Nov 28, 2026 · @Patricio

## Resumen

Vamos a construir **LunaticDeck**, un fork de Macro Deck 3 con identidad visual propia, un host que corre 24/7 en una PC con Windows sin hacerse notar y una app Android nueva, hecha de cero, gratis y descargable desde una landing.

- **Por qué un fork y no de cero:** Macro Deck 3 ya resolvió lo difícil (grilla libre, sliders de volumen, más de 40 integraciones, plugins, renderizado). Reescribirlo nos llevaría meses para ganar poco.
- **Qué cambia:** la app del teléfono (la oficial es paga y cerrada), el diseño de toda la superficie, el catálogo de integraciones (recortado) y el consumo del host en reposo.
- **Qué se suma:** integraciones del ecosistema Lunatic, empezando por Lunatic Battery y Lunatic Assist.
- **Orden de trabajo:** documentación y producto, después diseño, después implementación con Claude Code.

## Visión del producto

Un teléfono viejo se convierte en una consola física de la PC: siempre prendido al lado del teclado, con botones, sliders y widgets armados a gusto, y con el sello visual de Lunatic.

**El problema.** La versión anterior de Macro Deck no tenía sliders de volumen ni grilla configurable. La versión 3 ya los tiene, pero su app Android es paga, cerrada y con la identidad de otro proyecto. Además, el catálogo trae integraciones que no se usan y que suman consumo.

**Para quién.** Primero para el dueño: una PC con Windows y un Samsung Galaxy A12 dedicado. Después, para cualquiera que baje la app desde la landing, gratis.

**Principios**

1. **Invisible en la PC.** El host corre 24/7 y no se tiene que notar en RAM, CPU ni ventanas abiertas.
2. **Fluido en un teléfono modesto.** Si anda bien en un A12, anda bien en cualquier lado. Cada efecto visual se justifica contra ese teléfono.
3. **Identidad propia.** Nada de la marca Macro Deck a la vista. El lenguaje visual es de la familia Lunatic, adaptado a una consola de uso continuo.
4. **Menos es más.** Solo las integraciones que se usan. Cada una que queda tiene que justificar su lugar.
5. **Abierto con lo propio.** Las integraciones Lunatic entran como plugins, sin tocar el núcleo, para poder seguir trayendo mejoras del proyecto original.

**Qué es**

- Un host en Windows que ejecuta acciones y sirve la configuración.
- Una app Android liviana que muestra la consola y manda las pulsaciones.
- Un editor para armar perfiles, carpetas, grilla y widgets.
- Una landing desde donde se descargan las dos cosas, y un catálogo de plugins opcionales para quien los quiera.

**Qué no es (por ahora)**

- No es un producto pago ni tiene licencias.
- No apunta a iOS: si la misma base corre en iPhone sin esfuerzo extra, se suma; si no, queda afuera.
- No es multiusuario ni se administra desde internet: vive en la red de la casa.

## Punto de partida: Macro Deck 3

Macro Deck 3.0.0 es estable, está bajo Apache-2.0 y se puede forkear, con tres condiciones: otro nombre y otro logo, conservar los avisos de licencia y no depender de los servidores del proyecto original. Revisado sobre el repositorio [Macro-Deck-App/Macro-Deck](https://github.com/Macro-Deck-App/Macro-Deck) (rama `main`, noviembre de 2026).

| Pieza | Tecnología | Qué hace | Qué hacemos |
| --- | --- | --- | --- |
| `host/` | .NET 10, ASP.NET Core, SQLite, SkiaSharp | Estado, acciones, integraciones, API REST y WebSocket | Se conserva. Se adelgaza y se recorta |
| `ui/angular/` | Angular 22 | Editor de escritorio: perfiles, grilla, widgets, ajustes | Se conserva. Se rediseña con la nueva identidad |
| `ui/web-client/` | TypeScript sin framework, compila a ES5 | El deck en el navegador | Se conserva como respaldo y como base del renderizado del teléfono |
| `ui/runtime/` | TypeScript | Dibuja los árboles de UI de los widgets | Se reutiliza en la app Android |
| `ui/bootstrapper/` | Tauri 2 (Rust) | Bandeja del sistema, ventana, instalador, actualizaciones | Se conserva. Se apunta a nuestros servidores |
| `sdk/`, `protocol/`, `ui-model/` | .NET | Contrato público de plugins | Se conserva sin cambios. Acá entran las integraciones Lunatic |
| App Companion (Android/iOS) | Kotlin Multiplatform, repo aparte | App nativa paga | No está en el repo. La reemplazamos con una propia |

**Restricciones del fork**

- **Nombre y logo.** El aviso `NOTICE` reserva el nombre Macro Deck y su logo: ningún fork puede usarlos. Hay que renombrar ejecutables, instalador, textos, íconos y el identificador de la app.
- **Licencia Apache-2.0.** Se mantienen `LICENSE`, `NOTICE` y `THIRD-PARTY-NOTICES`, y se agrega una línea que diga que es un trabajo derivado y qué se cambió.
- **Licencia de la Companion.** El host guarda tokens firmados por `platform.macro-deck.app` para la app paga (ADR 0087). La app propia no los necesita: se empareja con el código de seis dígitos como cualquier cliente. Ese código se borra del fork.
- **Servidores del proyecto original.** El host y el bootstrapper llaman a `updater.macro-deck.app` (actualizaciones), `packages.macro-deck.app` (APT), `platform.macro-deck.app` (tienda de plugins y licencias) y `schemas.macro-deck.app` (esquemas de widgets). Todas esas direcciones pasan a nuestra landing o se apagan.
- **Reglas del repo.** El `CLAUDE.md` original exige traducir cada texto a 19 idiomas y no romper el contrato público de plugins. En el fork bajamos los idiomas a español e inglés y mantenemos el contrato tal cual, para poder seguir trayendo cambios del original.

## Arquitectura y tecnología en la PC

En la PC corren solo dos procesos todo el día: el bootstrapper de Tauri (bandeja) y el host .NET. El editor abre una ventana WebView2 solo cuando lo usás, y al cerrarla se destruye (lo confirma `window.rs`: no hay `prevent_close` ni `hide`).

&#91;embedded content: arquitectura · PC, teléfono y landing\]

El host es el único punto central: el editor, las integraciones y el teléfono hablan con él, nunca entre sí.

**Decisiones**

1. **Se mantiene el stack.** Host en .NET 10, editor en Angular, bandeja en Tauri. Reescribir el host en Rust o Go bajaría la RAM, pero perderíamos las integraciones, el SDK de plugins y el renderizador.
2. **Arranca con la sesión, no como servicio de Windows.** Un servicio corre en la sesión 0 y no puede mandar teclas, mover el mouse ni abrir apps en el escritorio. El bootstrapper ya soporta `--autostart --minimized`: arranca al iniciar sesión, sin ventana.
3. **Recolector de memoria ajustado.** El host usa `Microsoft.NET.Sdk.Web` sin ajustes de GC, así que corre con Server GC, pensado para servidores con mucho tráfico. Pasamos a Workstation GC no concurrente con `GCConserveMemory`. Son tres líneas en el `.csproj`.
4. **Compilado ReadyToRun.** Reduce el trabajo del JIT al arrancar. Native AOT y el recorte de ensamblados quedan descartados: los plugins y EF Core usan reflexión.
5. **Integraciones apagadas de verdad.** Las que salen del catálogo se borran del código. Las que quedan no abren conexiones ni temporizadores hasta que se configuran (hay que verificarlo una por una).
6. **Sin renderizado de teclas.** El host puede dibujar imágenes por tecla para Stream Deck (ADR 0115). El teléfono no lo necesita y queda apagado.
7. **Red local.** El host escucha en la LAN con una regla de firewall propia. HTTPS es opcional y solo hace falta para instalar el web client como PWA.

**Qué se toca en el host**

- Renombrar: ensamblados visibles, instalador, carpeta de datos, nombre del proceso, textos.
- Borrar: licencias de la Companion, tienda de plugins de `platform.macro-deck.app`, canal APT, lógica de Linux y macOS que no usamos (se puede dejar compilando, pero no se empaqueta).
- Redirigir: el actualizador de Tauri a un JSON servido por nuestra landing, firmado con nuestra clave minisign.
- Agregar: una pantalla de "Emparejar teléfono" con el código de seis dígitos y un QR que la app Android sepa leer.

## App Android desde cero

La app es una cáscara nativa en Kotlin que muestra el deck en un WebView, y el deck se dibuja con nuestra propia interfaz en TypeScript montada sobre `ui/runtime`. Lo nativo se encarga de lo que el navegador no puede (emparejar, quedarse prendida, reconectar, vibrar). Lo web dibuja los widgets exactamente como los define el host.

**Por qué esta combinación.** Los widgets y los plugins mandan árboles de UI que dibuja `ui/runtime`. Una app 100 % nativa tendría que reimplementar ese renderizador y mantenerlo igual al del host, que es lo que hizo la Companion paga. El WebView de Android es Chromium y se actualiza solo desde Play.

| Opción | Peso en el teléfono | Esfuerzo | Sirve para iOS | Veredicto |
| --- | --- | --- | --- | --- |
| **Kotlin + WebView con `ui/runtime`** | Bajo | Medio | La misma interfaz web corre como PWA | **Elegida** |
| Kotlin + Jetpack Compose nativo | Bajo | Alto: reimplementar el renderizador | No | Descartada |
| Tauri 2 móvil | Bajo | Medio, con Rust en Android | Sí, con Mac y cuenta de Apple | Posible más adelante |
| Flutter | Medio | Alto: reimplementar el renderizador | Sí | Descartada |
| Solo el web client como PWA | Mínimo | Bajo | Sí | Respaldo, sin funciones nativas |

**El teléfono de referencia.** Galaxy A12: Helio P35 con ocho Cortex-A53, GPU PowerVR GE8320, 3 a 6 GB de RAM, pantalla PLS LCD de 720 × 1600 a 60 Hz y Android 12 (One UI 4.1) como última versión oficial ([GSMArena](https://www.gsmarena.com/samsung_galaxy_a12-10604.php)). Como la pantalla es LCD, no hay riesgo de quemado. El límite real es la GPU: desenfoques en vivo y fondos animados a pantalla completa la saturan.

**Cómo habla con el host**

1. **Descubrir.** El host ya anuncia `_macrodeck._tcp` por mDNS. La app lo busca con `NsdManager` y lista las PCs de la red. Lo renombramos a `_lunaticdeck._tcp`.
2. **Emparejar.** La PC muestra un código de seis dígitos. La app lo canjea en `POST /api/auth/device-enrollment/redeem` y recibe una sesión de dispositivo de 60 días con renovación de 365 (ADR 0083 y 0091). Escanear el QR es opcional: suma una dependencia de cámara.
3. **Cargar.** `GET /api/profiles`, `/api/folders`, `/api/settings/appearance`, `/api/localization`, igual que el web client.
4. **Vivir.** Un WebSocket JSON recibe los cambios de cada widget. Las pulsaciones van por `POST /api/actions/execute` o por el socket, según el widget.

**Sin control del teléfono desde el deck.** El host trae un protocolo para que el deck maneje el teléfono (brillo, vibración, pantalla, capturas). No lo implementamos: esos ajustes viven en la app y no ocupan lugar en la grilla. La integración Companion pasa a plugin opcional. Sí aprovechamos que el host sabe servir el APK en `/api/settings/companion-app/apk` e instalarlo por ADB: se apunta su fuente de versiones a nuestra landing.

**Funciones nativas de la primera versión**

- Pantalla completa inmersiva y pantalla siempre encendida mientras esté conectada.
- Reconexión automática al volver el Wi-Fi o la PC.
- Atenuar el brillo tras un rato sin tocar, y volver al tocar.
- Vibración corta al pulsar, brillo y tiempo de atenuado, configurables en los ajustes de la propia app.
- Modo dock: la app puede registrarse como launcher para abrirse sola al prender el teléfono. Android 10 en adelante no deja abrir pantallas desde segundo plano al arrancar, y esta es la forma permitida.
- Ningún control del teléfono desde el deck: brillo, vibración y pantalla se manejan en el teléfono y no ocupan teclas.

**Requisitos técnicos**

- `minSdk` 29 (Android 10), `targetSdk` el vigente de Play aunque no se publique ahí.
- Sin Google Play Services: la app tiene que funcionar instalada a mano.
- Peso objetivo del APK: menos de 10 MB.

**iOS.** Instalar una app nativa en iPhone fuera del App Store requiere cuenta paga de Apple y una Mac. Lo único gratis y descargable desde el navegador es la PWA. Como la interfaz del deck es web, la misma corre en Safari con "Agregar a inicio" (el host tiene que servirla con HTTPS). Queda como bonus sin trabajo extra, sin funciones nativas.

## Distribución

Todo se baja gratis desde la landing: el instalador de Windows y el APK de Android. No hay tienda, cuentas ni licencias. El único cambio en el horizonte es la verificación de desarrolladores de Google, que llega a Argentina en 2027.

**La landing sirve**

- `/descargar`: botones para Windows (instalador NSIS firmado) y Android (APK firmado), con versión y fecha.
- `/updates/windows.json`: el manifiesto que lee el actualizador de Tauri, firmado con nuestra clave minisign.
- `/updates/android.json`: versión, URL y hash SHA-256 del último APK.
- Una guía corta de instalación: permitir "Instalar apps desconocidas" para el navegador y emparejar con el código.

**Actualizaciones de la app Android.** Al abrir, la app consulta `android.json`. Si hay versión nueva, baja el APK, verifica el hash y lo instala con `PackageInstaller` (permiso `REQUEST_INSTALL_PACKAGES`). Android pide confirmación al usuario cada vez.

**Firmas y claves**

- Una sola clave de firma del APK para siempre. Si se pierde, los teléfonos no pueden actualizar sin desinstalar. Va a un gestor de contraseñas y a una copia fuera de la PC.
- Una clave minisign para el actualizador de Windows, nueva y propia.
- El instalador de Windows sin certificado de firma de código muestra el aviso de SmartScreen. Para uso propio alcanza; para publicarlo conviene un certificado (decisión abierta).

**Verificación de desarrolladores de Android.** Google va a exigir que toda app instalada en un dispositivo Android certificado esté registrada por un desarrollador verificado ([Google](https://support.google.com/android-developer-console/answer/16561738)). Arrancó el 30 de septiembre de 2026 en Brasil, Indonesia, Singapur y Tailandia y se extiende al resto del mundo en 2027 ([Android Developers](https://developer.android.com/developer-verification/guides)). Hay dos caminos:

| Cuenta | Costo | Alcance | Sirve para |
| --- | --- | --- | --- |
| Distribución limitada | Gratis, sin documento | Hasta 20 dispositivos | Uso propio y amigos |
| Android Developer Console | US$ 25, una vez, con identidad verificada | Sin límite | Bajarla desde la landing cualquiera |

Mientras tanto el APK se instala como hoy. Sin registro, después de 2027 queda el flujo avanzado de instalación o ADB. Registrar el nombre de paquete (``com.codebypittana.LunaticDeck) antes de la primera publicación evita cambiarlo después.

**Plan elegido.** Primero la landing con distribución limitada. En un mes, aproximadamente, la cuenta de Play Console (US$ 25, un solo pago), que también deja verificado al desarrollador para el APK de la landing. Al subirla a Play hay que elegir firmar con nuestra propia clave en Play App Signing. Así, los teléfonos que la instalaron desde la landing pueden actualizar desde Play sin desinstalar.

## Auditoría de integraciones

Decidido: 19 integraciones quedan incorporadas, 17 pasan a plugins opcionales que se instalan desde la landing y 4 se borran. Lo opcional no ocupa nada en la PC de quien no lo instala. En la tabla, "Revisar" significa plugin opcional.

| Integración | Qué hace | Propuesta | Tu decisión |
| --- | --- | --- | --- |
| Deck | Navegar carpetas y perfiles desde un botón | Conservar: es el núcleo | Conservar |
| System | Volumen y sliders de audio, energía, métricas de CPU y RAM, abrir apps | Conservar: es el núcleo | Conservar |
| Keyboard | Atajos y texto tipeado | Conservar | Conservar |
| Mouse | Clics y movimientos | Conservar | Conservar |
| Clipboard | Copiar y pegar contenido | Conservar | Conservar |
| Scripts | Ejecutar scripts propios | Conservar | Conservar |
| Http | Llamar a cualquier API | Conservar: sirve para prototipar integraciones Lunatic | Conservar |
| Companion | Batería, brillo y comandos del teléfono | Conservar: la usa nuestra app | Revisar |
| Adb | Controlar Android por ADB e instalar el APK | Conservar: instala la app en el teléfono | Conservar |
| MusicPlayer | Base común de los reproductores | Conservar si queda algún reproductor | Conservar |
| Ui | Piezas internas de interfaz | Conservar: interna | Conservar |
| Spotify | Reproducción y biblioteca de Spotify | Revisar según uso | Conservar |
| WebNowPlaying | Lo que suena en reproductores web | Revisar según uso | Revisar |
| YtmDesktop | YouTube Music Desktop | Revisar según uso | Revisar |
| Voicemeeter | Mezclador de audio virtual | Revisar según uso | Revisar |
| SoundPad | Botonera de sonidos | Revisar según uso | Revisar |
| Discord | Micrófono, sordera y canales de Discord | Revisar según uso | Conservar |
| DiscordWebhooks | Enviar mensajes a un canal | Revisar según uso | Revisar |
| Obs | Escenas, fuentes y grabación en OBS | Revisar: solo si streameás o grabás | Revisar |
| Twitch | Chat, marcadores y estado del canal | Revisar: solo si streameás | Revisar |
| YouTube | Transmisiones y chat de YouTube | Revisar: solo si streameás | Revisar |
| Streaming | Base común de chat y estadísticas de stream | Quitar si no queda ninguna de stream | Revisar |
| HomeAssistant | Domótica | Revisar según uso | Conservar |
| WakeOnLan | Prender otras PCs por red | Revisar según uso | Revisar |
| Ping | Ver si un equipo responde | Revisar según uso | Conservar |
| Steam | Abrir juegos y ver estado | Revisar según uso | Conservar |
| AutoHotkey | Disparar scripts de AutoHotkey | Revisar según uso | Conservar |
| Weather | Clima para el widget | Revisar según uso | Conservar |
| GoogleCalendar | Eventos de Google Calendar | Revisar según uso | Conservar |
| MicrosoftCalendar | Eventos de Outlook | Revisar según uso | Conservar |
| Delegation | Ejecutar acciones en otras PCs con el host | Quitar: hay una sola PC | Revisar |
| StreamlabsDesktop | Control de Streamlabs Desktop | Quitar: se superpone con OBS | Revisar |
| Streamerbot | Disparar acciones de Streamer.bot | Quitar salvo que lo uses | Revisar |
| Meld | Control de Meld Studio | Quitar salvo que lo uses | Revisar |
| SinusBot | Bot de música para TeamSpeak y Discord | Quitar | Quitar |
| Jellyfin | Servidor multimedia propio | Quitar salvo que lo uses | Quitar |
| AdGuardHome | Bloqueador de anuncios por DNS | Quitar salvo que lo uses | Revisar |
| Imap | Bandeja de correo por IMAP | Quitar salvo que lo uses | Quitar |
| Feeds | Lector de RSS | Quitar salvo que lo uses | Quitar |
| Example | Integración de ejemplo para desarrolladores | Quitar | Revisar |

**Incorporadas (19).** Deck, System, Keyboard, Mouse, Clipboard, Scripts, Http, Adb, MusicPlayer, Ui, Spotify, Discord, HomeAssistant, Ping, Steam, AutoHotkey, Weather, GoogleCalendar y MicrosoftCalendar.

**Plugins opcionales, agrupados en paquetes (17).** Las integraciones que comparten una base tienen que viajar juntas, y cada plugin instalado es un proceso más en la PC. Por eso se agrupan:

| Paquete | Incluye | Para quién |
| --- | --- | --- |
| Streaming | OBS, Twitch, YouTube, Streamlabs Desktop, Streamer.bot, Meld y la base Streaming | Amigos que streamean |
| Audio | Voicemeeter, SoundPad, WebNowPlaying, YouTube Music Desktop | Quien mezcla audio o usa reproductores web |
| Red y PCs | Wake on LAN, AdGuard Home, Delegation | Quien tiene varias PCs o servidores en casa |
| Sueltos | Discord Webhooks, Companion | Uno por uno, según necesidad |
| Plantilla | Example | Base para que otros escriban sus plugins |

**Se borran (4).** Jellyfin, Imap, Feeds y SinusBot.

**Notas**

- Mouse y Clipboard quedan incorporadas: son chicas y, como plugin, cada una sumaría un proceso.
- SinusBot se borra porque tu bot de música es propio. Su integración queda para más adelante, cuando el bot esté relanzado, y no entra en este plan.
- La base Streaming vive en parte dentro del host: el `CLAUDE.md` original la reconoce como deuda. Sacarla a un plugin es el trabajo más grande del recorte.
- La tienda del proyecto original se apaga. La landing publica los paquetes firmados con nuestra clave, y el host confía en esa clave en lugar de la original.

**Cómo se pasa una integración a plugin.** Están escritas para poder extraerse (ADR 0107): se mueve su carpeta a un proyecto con `MacroDeck.Plugin.Hosting`, se empaqueta y se publica en la landing. Las que se borran se quitan junto con su registro y sus textos. Antes de empezar, revisá tus perfiles: los botones de una integración que ya no está dejan de funcionar.

**Widgets incluidos.** Botón de acción, slider, batería, reloj, calendario, bandeja de correo, medidores, gráfico histórico, reproductor, temporizadores, clima y protectores de pantalla. Se conservan todos. La bandeja de correo se va si solo depende de Imap (hay que verificarlo).

## Integraciones propias: ecosistema Lunatic

Las integraciones Lunatic entran como integraciones incorporadas escritas solo contra el SDK público, en su propia carpeta. Así no suman procesos en la PC, y si algún día conviene, se sacan a un plugin aparte sin reescribirlas (la regla del ADR 0107 del proyecto original).

**Tres formas de conectar algo al host**

| Forma | Dónde corre | Costo en la PC | Cuándo usarla |
| --- | --- | --- | --- |
| Integración incorporada | Dentro del host | Ninguno extra | Por defecto para todo lo Lunatic |
| Plugin .NET fuera de proceso | Proceso propio, `MacroDeck.Plugin.Hosting` | Un proceso .NET más | Si la integración puede colgarse o necesita aislarse |
| Plugin que se autorregistra | Cualquier app, cualquier lenguaje, por HTTP y WebSocket | El de esa app, que ya corre | Si el producto Lunatic ya es una app que vive en la PC o en la red |

El tercer camino es interesante: el protocolo de plugins es JSON sobre HTTP y WebSocket, versionado y documentado con OpenAPI y AsyncAPI. Un producto Lunatic que ya corre puede hablar con el host directamente, sin código nuevo en el fork.

### Lunatic Assist: un solo widget que cambia según su tamaño

Es un widget, no dos. El host ya elige el diseño de un widget según las celdas que ocupa (`ui.responsive`, ADR 0094), así que el mismo widget muestra el ícono con su badge en una celda y el mensaje completo con respuestas rápidas cuando es rectangular. Se pueden poner dos en la grilla, uno chico y uno grande.

| Tamaño | Qué muestra | Al tocar |
| --- | --- | --- |
| 1 × 1 | Ícono del asistente con badge de mensajes sin contestar. El color cambia con el estado: pensando, esperando tu respuesta, error | Abre una carpeta con el widget grande |
| 2 × 1 | Ícono con badge, resumen de dos líneas del último mensaje y su primera respuesta rápida | La respuesta rápida la manda; el resto abre el widget grande |
| 3 × 2 o más | El último mensaje con desplazamiento y hasta tres respuestas rápidas debajo | Cada botón manda su respuesta y el badge baja |

**De dónde salen los datos** (leído en el repo [LunaticAssist](https://github.com/Lunatico0/LunaticAssist))

- El servidor escucha en `127.0.0.1:4521`. El host corre en la misma PC, así que llega sin abrir puertos. Los pedidos del host no traen `Origin`, y `sameOrigin` los acepta.
- Mensajes: `GET /api/chat` lista las conversaciones y `GET /api/chat/<id>` trae una. Cada mensaje del asistente tiene `summary` y `suggestions`: son las mismas respuestas rápidas que ya usa el widget de escritorio.
- Responder: `POST /api/chat/<id>/send` con `{ text }`. La respuesta llega como SSE; el deck solo necesita saber que salió.
- En vivo: `GET /api/events` (SSE) avisa `chat-updated`, `agent-reply` y `widget`. Nada se consulta cada tantos segundos.
- **Sin contestar** = conversaciones cuyo último mensaje es del asistente, incluidos los avisos que llegan de sesiones de Claude Code.
- Si el servidor no corre, el widget muestra "Lunatic Assist apagado" y se reconecta solo.

**Cambio propuesto en LunaticAssist.** Un endpoint liviano `GET /api/deck` que devuelva cuántos mensajes hay sin contestar, el último mensaje con su resumen y sugerencias, y el estado. Hoy `/api/chat` calcula el costo de cada conversación en cada llamada, y el deck no lo necesita.

### Lunatic Battery: los mismos anillos de la bandeja

Lunatic Battery es una app de bandeja en .NET 10, como el host. Lee mouse, teclados, auriculares y joysticks (Razer, SteelSeries, Redragon, Rapoo, XInput y Bluetooth) y dibuja por dispositivo un anillo de 8 segmentos con el ícono de su tipo y un color por nivel. El deck copia ese lenguaje tal cual, también con un solo widget que cambia según su tamaño ([lunatic-battery](https://github.com/Lunatico0/lunatic-battery)).

| Tamaño | Qué muestra |
| --- | --- |
| 1 × 1 | Todos en un cuadrado: hasta 4 anillos chicos en 2 × 2. Con más dispositivos, los 3 más bajos y "+N". Opción: el modo "el más bajo" de la bandeja, con un solo anillo grande |
| N × 1 o 1 × N | Un anillo por dispositivo en línea, como la bandeja, con el porcentaje debajo. Si no entran, se achican hasta un mínimo legible y después aparece "+N" |

**Reglas compartidas con la bandeja.** Las mismas que ya usa la app, para que bandeja y deck nunca digan cosas distintas:

- Anillo de 8 segmentos que se encienden de a 12,5 %, en sentido horario desde las 12.
- Colores: alto, medio (50 % o menos), bajo (el umbral propio de cada dispositivo), cargando y desconocido, mapeados a tokens del design system.
- Ícono por tipo: mouse, teclado, auricular, joystick y otro.
- Los dispositivos ocultos no aparecen y los fijados van primero, igual que en la bandeja.
- Cada dispositivo se registra también en el catálogo de baterías del host (ADR 0109), así el widget de batería común puede mostrar uno solo en una tecla.

**Cambio en Lunatic Battery: un named pipe.** Hoy la app no expone nada hacia afuera. Se le agrega un named pipe, `\\.\pipe\lunatic-battery`, que publica la lista de dispositivos (`DeviceSnapshot`) y sus ajustes (oculto, fijado, umbral). La integración del deck se suscribe y no lee el hardware por su cuenta: dos procesos hablando con el mismo dispositivo HID a la vez se pueden pisar.

Por qué pipe y no HTTP:

- Las dos apps son .NET 10 y `System.IO.Pipes` viene en la plataforma: ninguna dependencia nueva en ninguno de los dos lados. HTTP en una app de bandeja obliga a sumar un servidor web.
- No ocupa un puerto ni pasa por el firewall, y el pipe se restringe al usuario de la sesión, que es el mismo con el que corren las dos apps.
- No consume nada mientras no hay cambios.

**Protocolo del pipe.** JSON de una línea por mensaje. Al conectarse, Battery manda una foto completa (`snapshot`: dispositivos, ajustes y modo de la bandeja). Después manda `changed` solo cuando algo cambia. Lleva un campo `version` para poder sumar datos sin romper al deck. Para probarlo sin el deck, la app suma un comando `--dump-pipe` que imprime lo que publica.

**Decidido.** "Sin contestar" queda como está definido arriba, y Lunatic Battery publica por named pipe. Los cambios en LunaticAssist (`/api/deck`) y en Lunatic Battery (el pipe) son tareas de Claude Code en sus propios repos y entran en la etapa 7.

## Presupuesto de recursos 24/7

Antes de tocar nada medimos Macro Deck 3 tal cual en tu PC y en el A12: esa es la línea de base. Las metas de abajo son un punto de partida y se ajustan con esa medición. Cada etapa del plan cierra midiendo de nuevo con las mismas herramientas.

| Dónde | Métrica | Meta | Cómo se mide |
| --- | --- | --- | --- |
| PC | Memoria privada del host en reposo, editor cerrado, 1 teléfono conectado | 120 MB o menos | Administrador de tareas y `dotnet-counters` |
| PC | Memoria del bootstrapper de Tauri | 20 MB o menos | Administrador de tareas |
| PC | CPU promedio del host en reposo, 10 minutos | Menos de 0,5 % | `dotnet-counters`, Monitor de rendimiento |
| PC | Procesos WebView2 con el editor cerrado | Cero | Administrador de tareas |
| PC | Arranque con la sesión hasta el host listo | Menos de 5 s | Log del host |
| Teléfono | Memoria de la app (PSS) en el deck | 150 MB o menos | `adb shell dumpsys meminfo` |
| Teléfono | Cuadros por segundo al pulsar o mover un slider | 60, sin saltos | `adb shell dumpsys gfxinfo` |
| Teléfono | CPU con el deck quieto | Cerca de cero: nada se redibuja sin cambios | Perfetto |
| Teléfono | Latencia de pulsación a acción en la PC | Menos de 100 ms en Wi-Fi | Marca de tiempo en el log del host |
| Teléfono | Temperatura enchufado 24/7 | Por debajo de 40 °C | `adb shell dumpsys battery` |

**Reglas que salen de este presupuesto**

- Nada se anima en reposo. Las animaciones existen al tocar, al cambiar un valor o al navegar, y después se detienen.
- Sin desenfoque en vivo sobre contenido que cambia. Ver la dirección de diseño.
- Un widget que no cambió no se redibuja: el runtime de UI ya compara cada propiedad con su último valor y manda solo lo que cambió.
- Batería enchufada todo el día: si el teléfono tiene la opción de proteger la batería (límite de carga), se activa. Si no, conviene un enchufe con temporizador.

## Dirección de diseño

El deck necesita un hermano de Lunatic Glass, no una copia: misma familia (teal, tipografías, voz, tokens), pero pensado para una pantalla que está prendida todo el día, se mira a un brazo de distancia y se toca sin mirar. Nombre de trabajo del lenguaje: **Lunatic Console**.

**Qué se hereda de Lunatic Glass**

- Paleta por tokens: `ink`, `ink-muted`, `brand`, `brand-ink`, `brand-soft`, estados con su `-soft`. Ningún color suelto en el código.
- Bricolage Grotesque para la interfaz y Geist Mono para números (volúmenes, porcentajes, CPU, temporizadores), con cifras tabulares.
- Voz rioplatense con voseo, verbo + objeto en botones, errores que dicen qué pasó y cómo seguir.
- Tema Noche por defecto. Niebla queda para el editor y la landing.
- Anillo de foco de 2 px en el editor.

**Qué cambia y por qué**

| Lunatic Glass | Lunatic Console | Motivo |
| --- | --- | --- |
| Vidrio con `backdrop-filter: blur` | Superficies sólidas en capas, con borde y reflejo dibujados | El desenfoque en vivo satura la GPU del A12 |
| Aurora animada de fondo | Sin aurora: fondo estático y casi monocromo, el \`ground\` de Noche con un degradé mínimo | Menos trabajo de GPU y menos batería en un teléfono prendido todo el día |
| Una acción primaria por vista | Muchas acciones iguales en una grilla; el acento marca lo que está activo (toggle prendido, escena actual) | Un deck es todo acciones |
| `body` de 15 px como piso | Etiquetas de tecla grandes y cortas, íconos de 28 px o más | Se lee a 50 cm y se toca sin mirar |
| Movimiento que explica | Respuesta al toque inmediata (presión, vibración, destello del acento) | Confirmar que la acción salió |
| Sin modo de reposo | Atenuado progresivo y protector de pantalla propio | Pantalla 24/7 |

**Tokens nuevos que necesita el deck**

- Celda: tamaño mínimo, separación, radio, padding interno.
- Tecla: estados reposo, presionada, activa, deshabilitada, sin conexión, ejecutando.
- Slider: pista, relleno, perilla, valor en mono, orientación vertical y horizontal.
- Widget: cabecera, valor principal, unidad, umbrales de color (bien, aviso, crítico).
- Reposo y badge: niveles de atenuado, tiempos y el contador sobre una tecla (mensajes sin contestar de Lunatic Assist).

**Decidido en el diseño (lienzo [LunaticDeck · Deck en el teléfono](https://claude.ai/artifact/WqymwUWJEFMesHt5DVQVCf))**

- Dirección elegida: **A · Consola**. Superficies sólidas oscuras con borde suave, sin desenfoque. El teléfono va acostado, a 800 × 360, con una grilla de 7 × 3. El editor de la PC usa la misma dirección, en tres columnas: secciones y perfiles, grilla, inspector.
- **Rojo = aviso.** Micrófono silenciado y ensordecido: la tecla se rellena de rojo y el ícono aparece tachado. La etiqueta no cambia.
- **Teal = prendido.** Lo que está activo se tiñe de teal.
- **Íconos según el estado:** relleno = prendido y contorno = apagado (luces, enchufes, domótica); tachado = aviso; cambio de ícono = acción alternada (reproducir y pausar).
- **Estados de cualquier tecla:** al tocar se achica y destella el borde (160 ms); mientras corre la acción muestra una barra teal abajo; no disponible = opacidad 0,45.
- **Lunatic Assist:** cuatro estados (esperando, pensando, al día, apagado) en tres tamaños. En 1 × 1 el estado se lee solo por el aro de color y el badge.

**Ya existe en el host: solo se rediseña**

- **Display:** los botones ya aceptan varias etiquetas con variables, así que un botón sin acción funciona como display de texto. El widget Music Player ya muestra canción, artista, portada y controles. En el editor, "Display" es solo un atajo de la paleta que crea ese botón. Límite del host: no descarga imágenes desde una URL guardada en una variable.
- **Íconos por estado:** los botones ya tienen estados con ícono y color propios, y el host ya importa `.ico`, `.svg`, `.png` y el ícono de un `.exe`, `.dll` o acceso directo (`AppIconExtractor`). No hay trabajo nuevo: solo el diseño del selector.

**Superficies a diseñar**

1. **App Android:** deck (grilla con teclas, sliders y widgets, más los widgets de Lunatic Assist y Lunatic Battery), buscar PCs, emparejar con código, sin conexión y reconectando, reposo y protector, ajustes de la app, actualización disponible.
2. **Editor en la PC:** perfiles y carpetas, editor de grilla, inspector de tecla y widget, integraciones (ya recortadas) y plugins instalados, dispositivos y emparejamiento, ajustes.
3. **Landing:** inicio, descargas, catálogo de plugins, guía de instalación, novedades. Se diseña cuando la app ya esté en uso.
4. **Windows:** ícono de bandeja y menú, instalador, ventana de actualización.
5. **Marca:** logotipo de LunaticDeck, ícono de la app y de la bandeja (hoy Lunatic no tiene logo, solo la inicial sobre `brand`).

**Cómo llega al código.** Los tokens viven en un `tokens.css` compartido. El editor (Angular) y la interfaz del deck (TypeScript) importan el mismo archivo. Los colores del tema que hoy manda el host (`/api/settings/appearance`) se mapean a esos tokens.

## Plan por etapas

Son ocho etapas: las dos primeras se hacen acá, sin código, y las seis siguientes con Claude Code. El host se adelgaza antes de construir la app, así la app se prueba contra el host definitivo.

&#91;embedded content: plan por etapas · 8 etapas, cada una con su puerta\]

Las etapas 4 y 5 pueden ir en paralelo si la app se prueba primero contra el host sin recortar. No hay fechas porque dependen de tus horas disponibles; cuando las definas, se agregan como hitos.

## Decisiones abiertas

Estas respuestas cierran la etapa de producto. Las del primer grupo bloquean el diseño; el resto se puede decidir en paralelo.

**Bloquean el diseño**

- [x] **Nombre final:** LunaticDeck.
- [x] **Catálogo de integraciones:** 19 incorporadas, 17 como plugins opcionales, 4 se borran.
- [x] **Lunatic Assist y Lunatic Battery:** un widget adaptable cada uno, "sin contestar" confirmado, Battery publica por named pipe.
- [x] **Fondo del deck:** sin aurora, estático y casi monocromo, para gastar menos batería.
- [x] **Bot de música:** es propio. SinusBot se borra y la integración del bot queda para después de relanzarlo.

**Se deciden en paralelo**

- [x] **Cuenta de Android:** distribución limitada ahora, Play Console en un mes aproximadamente.
- [x] **Nombre del paquete:** `com.codebypittana.LunaticDeck`.
- [x] **Mouse y Clipboard:** quedan incorporadas.
- [x] **Teléfono de referencia:** Galaxy A12 SM-A125M (Helio P35, hasta Android 12). Solo sirve para medir rendimiento; la app funciona en cualquier Android 10 o más nuevo.
- [x] **Firma para Windows:** SignPath Foundation, gratis para proyectos de código abierto.
- [x] **Proyecto original:** se sigue, trayendo sus mejoras con merge cada tanto.
- [x] **Editor:** solo en la PC. La app del teléfono muestra y usa el deck, nunca lo edita.
- [x] **Web client:** se viste con Lunatic Console, sin prioridad.
- [x] **Idiomas:** español e inglés.
- [x] **Landing:** se diseña cuando la app ya esté en uso.

## Handoff a Claude Code

Claude Code arranca cuando este documento tenga las decisiones cerradas y los diseños aprobados. Le pasás el link de este documento, el del design system y el del [diseño final](https://claude.ai/artifact/FA4X4deht1VNhuHFdtNneE) (sus tokens están en `lunatic-console.tokens.css`, dentro del lienzo), y le pedís empezar por la etapa 3 (Base).

**Repositorio**

- Fork de `Macro-Deck-App/Macro-Deck` en tu cuenta de GitHub, con el original como remoto `upstream`.
- Rama de trabajo `lunatic/main`. `main` queda espejo del original para facilitar los merges.
- Todo lo nuevo va en carpetas nuevas para no chocar con el original: `mobile/android/` (app Kotlin), `mobile/deck-ui/` (interfaz del deck en TypeScript), `landing/`, `design/tokens.css` y una carpeta `Lunatic*` por integración propia dentro de `MacroDeckHost.Integrations`.

**Herramientas en tu PC con Windows**

- .NET SDK 10.0.402 (lo fija `global.json`), Node LTS, Rust 1.89 o más nuevo (para Tauri), Android Studio con JDK 17 y ADB.
- Puntos de entrada del original: `make install`, `make dev` (host, editor en :4200 y web client en :7193) y `make dev-app` (todo dentro de la ventana de Tauri). En Windows se corren desde Git Bash o WSL.

**Nuevo `CLAUDE.md` del fork.** Reemplaza al original y deja estas reglas:

1. Este repo es un fork: nada de la marca Macro Deck a la vista; se conservan `LICENSE`, `NOTICE` y `THIRD-PARTY-NOTICES`.
2. El contrato público de plugins (`sdk/`, `protocol/`, `ui-model/`) no se rompe.
3. Textos visibles en español (e inglés si se decide), siempre desde recursos de localización.
4. Ninguna dependencia nueva sin aprobación explícita (se mantiene la regla del original).
5. Colores, tipografías y espacios solo desde `design/tokens.css`.
6. Cada cambio que toque consumo se mide contra el presupuesto de recursos antes de darlo por terminado.
7. Integraciones propias solo contra el SDK público (regla del ADR 0107).

**Primer pedido a Claude Code (etapa 3, Base)**

1. Hacer el fork, crear `lunatic/main` y compilar todo en Windows sin cambios.
2. Medir la línea de base del presupuesto de recursos en la PC y en el A12 con el web client, y anotarla acá.
3. Escribir el nuevo `CLAUDE.md`.
4. Abrir una lista de tareas por fase en GitHub Issues a partir del plan.
