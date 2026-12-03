# Integración Lunatic Assist

Lunatic Assist es el asistente de IA que coordina las sesiones de Claude Code en la PC. Tiene un servidor local en Node y una interfaz web. En el deck aparece como **un solo widget que cambia según su tamaño**, más variables y una acción.

Diseño: `design/screens/telefono/R3Assist.png` (cuatro estados × tres tamaños) y `Main.png` (en contexto).

## El widget

| Tamaño | Muestra | Al tocar |
|---|---|---|
| 1 × 1 | Avatar del asistente con aro de estado y badge rojo con la cantidad sin contestar. Texto "Assist" | Abre una carpeta con el widget grande |
| 2 × 1 | Avatar con badge, resumen del último mensaje (dos líneas) y su primera respuesta rápida | La respuesta rápida la manda; el resto abre el widget grande |
| 2 × 2 o más | Encabezado, estado, último mensaje con desplazamiento y hasta dos respuestas rápidas: dos solo si entran, si no una | Cada respuesta se manda y el badge baja |

| Estado | Aro / punto | Texto |
|---|---|---|
| Esperando tu respuesta | Ámbar `--warning` | El mensaje y sus respuestas rápidas |
| Pensando | Celeste `--info` | En qué está trabajando |
| Al día | Verde `--success`, sin badge | "No hay mensajes sin contestar. El último llegó a las HH:MM." |
| Apagado | Gris, widget al 60 % de opacidad | "El servidor de Lunatic Assist no responde. Se reconecta solo cuando vuelva." |

Se construye con el DSL de UI del host (`MacroDeck.Ui`) y diseños responsivos por celdas (ADR 0094), como cualquier widget del host.

## De dónde salen los datos (verificado en LunaticAsist `c780feb`)

- Servidor en `http://127.0.0.1:4521` (puerto configurable con `ASISTENTE_PORT`). El host corre en la misma PC: no hay que abrir puertos.
- `sameOrigin` acepta pedidos sin cabecera `Origin`, así que el host puede hacer POST sin más.
- `GET /api/chat`: lista de conversaciones.
- `GET /api/chat/<id>`: una conversación. Cada mensaje del asistente trae `content`, `summary` y, si hay, `suggestions` (las respuestas rápidas que ya usa el widget de escritorio en `lib/widget.mjs`).
- `POST /api/chat/<id>/send` con `{ "text": "…" }`: manda la respuesta. Contesta por streaming; el deck solo necesita saber que salió.
- `GET /api/events`: SSE. Eventos relevantes: `chat-updated`, `agent-reply`, `widget`, `data-changed`.
- **Sin contestar** = conversaciones cuyo último mensaje es del asistente, incluidos los avisos que llegan de sesiones de Claude Code.

`suggestions` es una lista de strings (`public/suggest.js`, `extractSuggestions`), de hasta 200 caracteres cada una. **Hoy guarda solo la primera:** el bucle corta con `break` después de la primera sugerencia válida.

## Cambios en el repo LunaticAsist

1. En `public/suggest.js`, guardar hasta 2 sugerencias en lugar de una, y que el prompt (`SUGGEST_HELP`) pida hasta 2. Nunca 3: las respuestas del asistente suelen ser largas y no entran (Patricio, 2026-12-03). Revisar que la interfaz web y `lib/widget.mjs` sigan bien con más de una.
2. Agregar `GET /api/deck`, liviano, porque `/api/chat` calcula el costo de cada conversación en cada llamada:

```json
{
  "version": 1,
  "state": "waiting",
  "unanswered": 2,
  "last": {
    "conversationId": "…",
    "summary": "¿Sigo con el host liviano?",
    "content": "Terminé la etapa 3 de LunaticDeck: …",
    "suggestions": ["Seguí", "Después"],
    "ts": "2026-11-28T15:41:00Z"
  }
}
```

`state`: `waiting` (hay sin contestar), `thinking` (alguna conversación está respondiendo), `idle` (al día), `error`. Emitir un evento SSE `deck` cuando cambie cualquiera de esos campos, para que el deck no tenga que filtrar.

## La integración en el host

- Carpeta `host/src/MacroDeckHost.Integrations/LunaticAssist/`, escrita solo contra el SDK público (ADR 0107).
- Configuración: URL del servidor (por defecto `http://127.0.0.1:4521`).
- Se suscribe a `/api/events` y relee `/api/deck` al recibir `deck`. Si el servidor no responde, reintenta con espera creciente (5 s hasta 60 s) y muestra el estado Apagado.
- Variables: `lunatic_assist_state`, `lunatic_assist_unanswered`, `lunatic_assist_last_summary`.
- Acción: "Responder a Lunatic Assist" con un texto fijo, o la primera sugerencia.
- Ícono del widget: el ícono real de Lunatic Assist (`icon.svg` del servidor) dentro del avatar redondo con el aro del estado (no es el logo de LunaticDeck).
