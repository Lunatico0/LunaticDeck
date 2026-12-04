# Diseño final de LunaticDeck

Lenguaje visual: **Lunatic Console**, la variante de Lunatic Glass para pantallas siempre prendidas. Superficies sólidas, sin desenfoque, sin aurora, nada se anima en reposo.

Lienzo original (editable, con Play en los prototipos): https://claude.ai/artifact/FA4X4deht1VNhuHFdtNneE

## Carpetas

| Ruta | Qué es |
|---|---|
| `tokens/lunatic-console.tokens.css` | **La fuente de verdad**: colores, tipografía, radios, espacios, estados. Lo que no está acá no se usa |
| `tokens/lunatic-glass.tokens.json` | Tokens de la familia (Lunatic Glass), solo como referencia |
| `fonts/` | Bricolage Grotesque (variable) y Geist Mono, en woff2, con `fonts.css` y licencias SIL OFL 1.1. Empaquetarlas en la app y el editor |
| `screens/<página>/<pantalla>.png` | Captura de cada pantalla (el teléfono a 2×) |
| `screens/<página>/<pantalla>.html` | La misma pantalla como HTML estático que se abre en el navegador: los valores exactos de cada estilo están ahí |
| `source/*.dc.html` | Archivos fuente del lienzo, incluidos los interactivos |

## Pantallas

### Teléfono (`screens/telefono/`, 800 × 360, acostado)

| Archivo | Qué muestra |
|---|---|
| `Main` | Deck de inicio: Lunatic Assist 3 × 2, Lunatic Battery 2 × 1, dos sliders de volumen, teclas. Micrófono silenciado en rojo con ícono tachado |
| `R5Spotify` | Carpeta Spotify: botón volver, portada, título y artista (botón con etiquetas con variables), progreso, controles, aleatorio, repetir, me gusta (corazón relleno) y volumen |
| `R3Assist` | Lunatic Assist: cuatro estados (esperando, pensando, al día, apagado) en tres tamaños (3 × 2, 2 × 1, 1 × 1) |
| `R3Teclas` | Teclas con estado: apagado y prendido de micrófono, ensordecer, reproducir y luz; al tocar, ejecutando y no disponible |
| `R4Buscar` | Buscar PCs en la red |
| `R4Emparejar` | Emparejar con código de seis dígitos y teclado numérico propio |
| `R4Offline` | Sin conexión, sobre el deck oscurecido |
| `R4Reposo` | Protector de pantalla: reloj, fecha, baterías y mensajes sin contestar |
| `R4Ajustes` | Ajustes de la app |

### Editor en la PC (`screens/editor/`, 1280 de ancho, fluido)

| Archivo | Qué muestra |
|---|---|
| `EdA` | Grilla con tecla seleccionada e inspector de tecla |
| `EdWidget` | Widget seleccionado e inspector de widget |
| `EdDisplay` | Preset Display e inspector con variables |
| `EdIconos` | Íconos por estado y selector de íconos |
| `EdIntegraciones` | Integraciones incorporadas y paquetes de plugins |
| `EdDispositivos` | Dispositivos y diálogo de emparejar |
| `EdAjustes` | Ajustes de la PC |
| `EdSidebar` | Menú lateral: agrupación, estados, colapsado, ancho chico, tabla de secciones, textos ES/EN y contraste |
| `source/EdProto.dc.html` | **Prototipo interactivo** de la grilla: agregar, mover, redimensionar y cambiar la grilla. Sin captura: la lógica está en la clase `Component` del script, en JavaScript plano, y se puede portar tal cual |

### Windows (`screens/windows/`)

`WinBandeja` (menú de la bandeja), `WinInstalador` (instalador NSIS con imagen lateral), `WinActualizar` (actualización disponible).

### Sistema y marca

- `screens/sistema/Sistema`: hoja de Lunatic Console con principios, paleta, tipografía, forma y espacio, estados de tecla y reglas de widgets adaptables.
- `screens/marca/MarcaLogo`: el logo en todos los tamaños, en la bandeja, en Android y los archivos.

## Cómo leer los HTML

- Son estáticos, con estilos en línea: valen como especificación de medidas y colores, no como código para copiar. En el código, todo valor sale de un token.
- Los datos (canción, mensajes, baterías, IP, versión) son de ejemplo.
- Los íconos de apps en `EdIconos` son cuadrados con la inicial: en la app real va el ícono verdadero de cada programa.
- El avatar redondo con "L" es el de Lunatic Assist. El logo de LunaticDeck está en `../brand/`.
