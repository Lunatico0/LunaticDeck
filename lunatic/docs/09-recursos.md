# Presupuesto de recursos 24/7

Primero se mide el original tal cual (etapa 3): esa es la línea de base. Las metas son un punto de partida y se ajustan con esa medición. Cada etapa cierra midiendo de nuevo con las mismas herramientas, y la medición se anota en el PR.

| Dónde | Métrica | Meta | Cómo se mide |
|---|---|---|---|
| PC | Memoria privada del host en reposo, editor cerrado, 1 teléfono conectado | 120 MB o menos | Administrador de tareas, `dotnet-counters monitor -n <proceso>` |
| PC | Memoria del bootstrapper de Tauri | 20 MB o menos | Administrador de tareas |
| PC | CPU promedio del host en reposo, 10 minutos | Menos de 0,5 % | `dotnet-counters`, Monitor de rendimiento |
| PC | Procesos WebView2 con el editor cerrado | Cero | Administrador de tareas |
| PC | Desde iniciar sesión hasta el host listo | Menos de 5 s | Log del host |
| Teléfono | Memoria de la app (PSS) con el deck abierto | 150 MB o menos | `adb shell dumpsys meminfo app.codebypittana.lunaticDeck` |
| Teléfono | Cuadros al pulsar o mover un slider | 60 fps sin saltos | `adb shell dumpsys gfxinfo app.codebypittana.lunaticDeck` |
| Teléfono | CPU con el deck quieto | Cerca de cero | Perfetto o `adb shell top` |
| Teléfono | Latencia de pulsación a acción en la PC | Menos de 100 ms por Wi-Fi | Marca de tiempo en el log del host |
| Teléfono | Temperatura enchufado 24/7 | Menos de 40 °C | `adb shell dumpsys battery` |

## Reglas que salen de esto

- Nada se anima en reposo. Las animaciones existen al tocar, al cambiar un valor o al navegar, y se detienen.
- Sin `backdrop-filter` ni fondos animados en el teléfono.
- Un widget que no cambió no se redibuja: el runtime de UI ya compara cada propiedad con su último valor y manda solo lo que cambió. No romper eso.
- Las integraciones sin configurar no abren conexiones ni temporizadores.
- Lunatic Assist y Lunatic Battery funcionan por eventos (SSE y named pipe), no consultando cada tantos segundos.
- Teléfono enchufado todo el día: si ofrece proteger la batería (límite de carga), activarlo; si no, un enchufe con temporizador.
