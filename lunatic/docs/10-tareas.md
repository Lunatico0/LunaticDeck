# Tareas por etapa

Cada etapa termina en una puerta: si no se cumple, no se pasa a la siguiente. Sirve para crear los issues de GitHub (una lista por etapa).

## Etapa 3 · Base

- [ ] Fork de `Macro-Deck-App/Macro-Deck` con el original como remoto `upstream`. Rama de trabajo `lunatic/main`; `main` queda espejo del original.
- [ ] Copiar este paquete al repo: `CLAUDE.md` a la raíz (reemplaza al original) y el resto en `lunatic/` (README, docs, design, brand, PROMPTS).
- [ ] Compilar y correr todo en Windows sin cambios: `make install`, `make dev`, `make dev-app` (desde Git Bash o WSL). SDK .NET 10.0.402, Node LTS, Rust 1.89 o más nuevo.
- [ ] Medir la línea de base de `lunatic/docs/09-recursos.md`, en la PC y en el A12 con el web client en el navegador. Anotarla en `lunatic/docs/09-recursos.md`.
- [ ] Crear los issues de las etapas 4 a 8 a partir de este archivo.

**Puerta:** compila y corre sin cambios, y la línea de base está anotada.

## Etapa 4 · Host liviano

- [ ] Ajustes de memoria del host (`lunatic/docs/02-arquitectura.md`) y medir.
- [ ] Borrar la licencia Companion, la tienda y el canal APT. Redirigir actualizador, esquemas y APK (`grep -rn "macro-deck.app"` sin resultados en código de producción).
- [ ] Renombrar lo visible a LunaticDeck, incluido mDNS `_lunaticdeck._tcp`. Íconos desde `lunatic/brand/windows/`.
- [ ] Localización: quedarse con español e inglés.
- [ ] Recorte de integraciones (`06-integraciones.md`): borrar las 4, extraer los paquetes de plugins. Si la base Streaming se complica, dejar ese paquete para después.
- [ ] Verificar que ninguna integración sin configurar abra conexiones ni temporizadores.

**Puerta:** presupuesto de la PC cumplido, sin llamadas a `*.macro-deck.app`, tests del original en verde.

## Etapa 5 · App Android

- [ ] Rediseñar el web client con Lunatic Console: tokens, tipografías empaquetadas, deck, emparejamiento, reposo y sin conexión (`design/screens/telefono/`).
- [ ] Reglas de teclas con estado: rojo de aviso con ícono tachado, teal de prendido con ícono relleno, al tocar, ejecutando, no disponible.
- [ ] Cáscara Kotlin en `mobile/android/` (`03-app-android.md`): buscar PCs por mDNS, WebView al host, pantalla completa y siempre encendida, reconexión, puente `LunaticDeckNative`, ajustes nativos, modo dock, íconos de `lunatic/brand/android/`.
- [ ] Actualización por `android.json` desde los releases.
- [ ] Probar en el A12: emparejar, usar, cortar el Wi-Fi, reiniciar la PC, reiniciar el teléfono.

**Puerta:** 7 días seguidos 24/7 en el A12 sin cortes que no se recuperen solos, y presupuesto del teléfono cumplido.

## Etapa 6 · Editor e identidad

- [ ] Editor Angular con Lunatic Console en la dirección A (`04-editor-pc.md`, `design/screens/editor/`).
- [ ] Interacción de la grilla según el prototipo `design/source/EdProto.dc.html`.
- [ ] Preset Display, selector de íconos, emparejar teléfono, integraciones y plugins, dispositivos, ajustes.
- [ ] Bandeja, instalador y actualizador (`05-windows.md`).
- [ ] Revisar que no quede nada de la marca original a la vista.

**Puerta:** sin rastros de la marca original, y todas las pantallas del diseño implementadas.

## Etapa 7 · Integraciones Lunatic

- [ ] LunaticAsist: hasta 2 sugerencias y `GET /api/deck` con su evento SSE (`07-lunatic-assist.md`). En ese repo.
- [ ] lunatic-battery: named pipe y `--dump-pipe` (`08-lunatic-battery.md`). En ese repo.
- [ ] Integraciones `LunaticAssist` y `LunaticBattery` en el host, con sus widgets adaptables, variables y acciones.

**Puerta:** los dos widgets funcionando en el deck, en los tres tamaños y con sus estados.

## Etapa 7b · Deck a medida e IA

Va cuando ya está todo lo demás, antes de la firma (Patricio, 2026-12-03).

- [ ] Servidor MCP del host (heredado del original, `docs/src/content/docs/reference/mcp.md`): verificar que sigue andando después de las etapas 4 y 6, con tokens y la pantalla "Clientes de IA" en el editor nuevo.
- [ ] Sacar la marca original de lo que ve el usuario del MCP (prefijo `mdmcp_` de los tokens, contrato `macrodeck-mcp/1`, extensión de Claude Desktop). Cambiar el contrato rompe clientes ya conectados: decidirlo antes.
- [ ] Probar de punta a punta con cualquier cliente MCP: el usuario le dice a la IA qué deck quiere, o le pasa una imagen, y la IA lo arma. La imagen la lee la IA; el host solo recibe las llamadas a herramientas.
- [ ] Armar el deck de Patricio a su gusto: la tecla de reproducir con dos estados (reproducir y pausar) que siguen a `spotify_is_playing`, con Spotify conectado.

**Puerta:** una IA arma un deck que anda en el teléfono, desde un texto y desde una imagen, sin tocar el editor.

## Etapa 8 · Lanzamiento

- [ ] Clave de firma del APK y minisign de Tauri configurados en GitHub Actions.
- [ ] Workflow de release: instalador, `latest.json`, APK firmado, `android.json`, paquetes de plugins. El instalador sale sin firma de Authenticode hasta que llegue SignPath.
- [ ] Guía corta de instalación en el README del repo.
- [ ] Instalar desde cero en una PC y un teléfono limpios siguiendo solo esa guía.

**Puerta:** instalación desde cero con la guía, sin ayuda.

La landing se diseña y construye después, cuando la app ya esté en uso.

## Más adelante (dentro de varios meses)

- [ ] Firma del instalador con SignPath Foundation, para que Windows no avise "editor desconocido". Pedirla a SignPath y, con su OK, sumar la acción `signpath/github-action-submit-signing-request` al workflow de release (dependencia nueva: la aprueba Patricio en ese momento). Hace falta solo si LunaticDeck se reparte a gente que no lo conoce (Patricio, 2026-12-03).
