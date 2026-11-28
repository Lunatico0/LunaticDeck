# Windows: bandeja, instalador, actualizador y firma

Todo vive en `ui/bootstrapper` (Tauri 2). Diseños en `design/screens/windows/`.

## Bandeja

Diseño: `WinBandeja.png`. Clic en el ícono abre el menú:

1. Encabezado: logo, "LunaticDeck" y el estado del teléfono ("Galaxy A12 conectado", con punto verde; si no hay teléfono, "Sin teléfono").
2. **Abrir editor** (resaltado, es la acción principal).
3. **Emparejar teléfono** (abre el editor en Dispositivos con el diálogo abierto).
4. **Perfil activo** › submenú con los perfiles.
5. **Pausar el deck** (el host deja de ejecutar acciones hasta reanudar).
6. Separador.
7. **Buscar actualizaciones**.
8. **Salir** (en rojo).

Íconos de bandeja: `brand/windows/tray-dark.ico` y `tray-light.ico`. Elegir según el tema de la barra (`AppsUseLightTheme` / `SystemUsesLightTheme` en el registro). Si eso complica, usar `icon.ico` con fondo, que se ve en las dos.

Al iniciar con Windows: `--autostart --minimized`, sin ventana.

## Instalador

Diseño: `WinInstalador.png`. El instalador NSIS de Tauri usa la ventana estándar de Windows. Lo propio es:

| Config de Tauri | Archivo | Tamaño |
|---|---|---|
| `bundle.windows.nsis.sidebarImage` | `brand/windows/installer-sidebar.bmp` | 164 × 314 |
| `bundle.windows.nsis.headerImage` | `brand/windows/installer-header.bmp` | 150 × 57 |
| `bundle.windows.nsis.installerIcon` | `brand/windows/icon.ico` | |
| `bundle.icon` | `brand/windows/32x32.png`, `128x128.png`, `128x128@2x.png`, `icon.ico`, `icon.png` | |

Textos de bienvenida (español e inglés): "Te damos la bienvenida a LunaticDeck. Vamos a instalarlo en esta PC. Arranca con Windows y queda en la bandeja, sin ventanas abiertas."

## Actualizador

Diseño: `WinActualizar.png`. Muestra versión actual → nueva, lista corta de cambios, barra de descarga, "Más tarde" y "Reiniciar y actualizar", y la nota "El teléfono se reconecta solo cuando LunaticDeck vuelve a abrir".

- Plugin updater de Tauri 2 con una clave minisign nueva (`tauri signer generate`). La pública va en `plugins.updater.pubkey`. La privada, en los secretos de GitHub Actions y en un gestor de contraseñas.
- `plugins.updater.endpoints`: `https://github.com/<usuario>/<repo>/releases/latest/download/latest.json`.
- `bundle.createUpdaterArtifacts: true` para que el build genere los `.sig`.

## Firma de código

- SignPath Foundation (gratis para proyectos de código abierto: el fork es público y Apache-2.0).
- Firmar el instalador y los ejecutables desde GitHub Actions con la integración de SignPath, en el job de release.
- Sin firma, SmartScreen avisa al instalar. No bloquea el uso propio mientras se tramita.

## Releases

Cada release de GitHub publica: instalador firmado, `latest.json` del actualizador con sus firmas, APK firmado y `android.json` (versión, URL y SHA-256 del APK). La landing reemplazará esto más adelante.
