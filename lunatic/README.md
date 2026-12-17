# LunaticDeck · paquete para Claude Code

Todo lo necesario para construir LunaticDeck: un fork de Macro Deck 3 con host liviano en Windows, editor rediseñado y una app Android propia, gratis y sin licencias.

Empezá por acá y seguí el orden. Cada archivo es corto y dice qué hacer, no solo qué pensamos.

## Qué hay en este paquete

| Ruta | Qué es | Cuándo leerlo |
|---|---|---|
| `CLAUDE.md` | Reglas del fork. Se copia a la raíz del repo en la etapa 3 | Antes de tocar código |
| `PROMPTS.md` | Los pedidos para pegarle a Claude Code, uno por etapa | Al arrancar cada etapa |
| `docs/01-decisiones.md` | Todo lo decidido, en una tabla | Siempre a mano |
| `docs/02-arquitectura.md` | Host, procesos, memoria, renombre, servidores a redirigir | Etapas 3 y 4 |
| `docs/03-app-android.md` | App Android: enfoque, protocolo verificado, pantallas, build | Etapa 5 |
| `docs/04-editor-pc.md` | Editor Angular: pantallas y comportamiento | Etapa 6 |
| `docs/05-windows.md` | Bandeja, instalador, actualizador, firma | Etapas 6 y 8 |
| `docs/06-integraciones.md` | Catálogo final: incorporadas, plugins y borradas | Etapa 4 |
| `docs/07-lunatic-assist.md` | Widget y cambios en el repo LunaticAssist | Etapa 7 |
| `docs/08-lunatic-battery.md` | Widget y named pipe en el repo lunatic-battery | Etapa 7 |
| `docs/09-recursos.md` | Presupuesto de RAM, CPU y batería, y cómo se mide | Cierre de cada etapa |
| `docs/10-tareas.md` | Tareas por etapa con criterio de terminado | Para crear los issues |
| `docs/11-referencias-macro-deck.md` | Dónde está cada cosa en el repo original | Cuando haga falta |
| `docs/00-plan-original.md` | El documento de planificación completo, exportado | Contexto de fondo |
| `design/` | Diseño final: capturas PNG, HTML abribles, fuentes `.dc.html`, tokens y tipografías | Etapas 5 y 6 |
| `brand/` | Logo en todos los formatos (web, Windows, Android) | Etapas 4, 5 y 8 |

## Orden de trabajo

1. **Etapa 3 · Base.** Fork, compilar en Windows sin cambios, medir la línea de base, copiar `CLAUDE.md`.
2. **Etapa 4 · Host liviano.** Renombrar, sacar licencias y servidores del original, recortar integraciones, ajustar memoria.
3. **Etapa 5 · App Android.** Cáscara Kotlin con el deck del web client rediseñado.
4. **Etapa 6 · Editor e identidad.** Editor, bandeja e instalador con Lunatic Console y el logo.
5. **Etapa 7 · Integraciones Lunatic.** Lunatic Assist y Lunatic Battery (con cambios en sus repos).
6. **Etapa 7b · Deck a medida e IA.** El servidor MCP del host, probado con una IA que arma el deck desde un texto o una imagen, y el deck propio con Spotify.
7. **Etapa 8 · Lanzamiento.** Firmas, releases y actualizaciones. La landing queda para después.

Las etapas 4 y 5 se pueden hacer en paralelo. Cada una cierra midiendo contra `docs/09-recursos.md`.

## Links

- Documento de planificación (editable): https://claude.ai/artifact/875RDZutwLUzXSFDZybLQS
- Diseño final (lienzo): https://claude.ai/artifact/FA4X4deht1VNhuHFdtNneE
- Lienzo de pruebas, con todas las variantes descartadas: https://claude.ai/artifact/WqymwUWJEFMesHt5DVQVCf
- Repo original: https://github.com/Macro-Deck-App/Macro-Deck (revisado en `fa27f90`, 28/11/2026)
- LunaticAssist: https://github.com/Lunatico0/LunaticAssist (revisado en `c780feb`)
- lunatic-battery: https://github.com/Lunatico0/lunatic-battery (revisado en `b726e41`)

## Datos fijos

- Nombre: **LunaticDeck**. ID de la app Android: `com.codebypittana.LunaticDeck`.
- PC: Windows. Teléfono de referencia: Galaxy A12 SM-A125M (Helio P35, Android 12). La app soporta Android 10 o más nuevo.
- Idiomas: español neutro e inglés.
- Licencia: Apache-2.0, como el original. Se conservan `LICENSE`, `NOTICE` y `THIRD-PARTY-NOTICES`.
