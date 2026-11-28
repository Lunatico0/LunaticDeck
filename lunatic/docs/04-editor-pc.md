# Editor en la PC

El editor es la app Angular del original (`ui/angular`, servida por el host en `/admin` y abierta en el WebView2 de Tauri), rediseñada con Lunatic Console en la dirección "A · Consola". No se cambia su lógica salvo donde se indica.

## Estructura

Tres columnas: secciones y perfiles a la izquierda (240 px), la grilla en el centro y el inspector a la derecha (300 a 340 px). Por debajo de unos 1000 px de ancho, las columnas se apilan.

Secciones: **Deck · Integraciones · Plugins · Dispositivos · Ajustes**. Debajo de Deck, el árbol de perfiles y carpetas.

## Pantallas

| Pantalla | Qué muestra | Diseño |
|---|---|---|
| Grilla | Barra con la ruta (Escritorio / Inicio), selector de grilla, deshacer y estado del teléfono. El deck a escala con la tecla seleccionada. Paleta "Agregar a la grilla". Inspector de tecla: acción, estados (ícono y color por estado), etiqueta, eliminar | `design/screens/editor/EdA.png` |
| Widget seleccionado | Inspector de widget: tamaño (1 × 1, 2 × 1, 3 × 2), contenido, acción al tocar | `EdWidget.png` |
| Display | Inspector del preset Display: qué muestra, líneas con variables como chips, datos desde variables o script, texto sin datos | `EdDisplay.png` |
| Íconos por estado | Ícono normal y activo por tecla o carpeta, con selector (set Lunatic, apps instaladas, archivo) | `EdIconos.png` |
| Integraciones | Tarjetas de las incorporadas con su estado, y los paquetes de plugins para instalar | `EdIntegraciones.png` |
| Dispositivos | El teléfono conectado, su versión y perfil inicial. Diálogo "Emparejar teléfono" con el código grande y la cuenta regresiva | `EdDispositivos.png` |
| Ajustes | Arrancar con Windows, idioma, dirección y puerto, HTTPS, canal de actualizaciones, exportar perfiles | `EdAjustes.png` |

## Comportamiento de la grilla

Hay un prototipo funcionando en `design/source/EdProto.dc.html` (la lógica está en la clase `Component`, en JavaScript plano). Reglas:

- **Agregar:** se arrastra desde la paleta a una celda. Tocar sin arrastrar agrega en el primer lugar libre.
- **Mover:** se arrastra el widget. Durante el arrastre, el destino se marca en teal si entra y en rojo si choca o se sale.
- **Redimensionar:** con el punto de la esquina inferior derecha del seleccionado, o con los botones de ancho y alto del inspector.
- **Cambiar la grilla:** columnas y filas desde el inspector. Al achicar, lo que queda afuera se reacomoda en el primer lugar libre; si no entra, se avisa.
- **Los widgets se adaptan solos** a su tamaño con los diseños responsivos que el host ya elige por celdas (`ui.responsive`, ADR 0094). Reglas de cada widget en `design/screens/sistema/Sistema.png`.

Rango propuesto de la grilla: 3 a 9 columnas y 2 a 5 filas. Si el host ya define otros límites, mandan los del host.

## Lo que ya existe en el host (solo se rediseña)

- **Estados por botón** con ícono, color y etiquetas propias (`MacroDeckHost.Widgets/ActionButton`).
- **Etiquetas con variables:** un botón sin acción con etiquetas que usan variables funciona como display. En la paleta, "Display" es un atajo que crea ese botón. El host no descarga imágenes desde una URL guardada en una variable (`ActionButtonImageResource.cs`): para portadas se usa el widget Music Player.
- **Importar íconos** `.ico`, `.icns`, `.svg`, `.png` y el ícono de un `.exe`, `.dll` o acceso directo (`MacroDeckHost.Application/Icons/IconImportFiles.cs`, `MacroDeckHost.Infrastructure/Icons/AppIcons/AppIconExtractor.cs`). El selector nuevo (pestañas Set Lunatic, Apps de Windows, Archivo y zona para soltar) usa eso.
- **Variables de Spotify**, por ejemplo `spotify_current_track_name`, `spotify_current_artist`, `spotify_current_album`, `spotify_album_art_url`, `spotify_progress_percentage`, `spotify_volume`, `spotify_is_playing`, `spotify_shuffle_enabled`, `spotify_current_track_is_liked`.

## Regla de colores para teclas con estado

| Tipo | Apagado | Prendido |
|---|---|---|
| Aviso (micrófono, ensordecer) | Superficie normal, ícono en contorno | Relleno rojo `--danger`, ícono tachado en `--on-danger` |
| Algo que se prende (luz, enchufe) | Ícono en contorno | Fondo `--brand-soft`, ícono relleno en `--brand-ink` |
| Acción alternada (reproducir) | Ícono de la acción | Fondo `--brand-soft`, ícono de la acción opuesta |

El editor ofrece esto como presets al crear los estados de un botón.
