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

## Línea de base (etapa 3, original sin cambios)

### PC, medida el 28/11/2026

Equipo: Intel Core i5-11400F (12 hilos), 32 GB de RAM, Windows 11 Pro. Código: `upstream/main` en `2e815bd` (un PR después de `fa27f90`), sin cambios de producto.

Host: `MacroDeckHost.exe` compilado en Release por `make dev`, lanzado directo con `ASPNETCORE_ENVIRONMENT=Production` desde la raíz del repo, sin editor ni clientes conectados. Memoria y CPU con `Get-Process` (memoria privada y tiempo de CPU) cada 10 s durante 10 minutos, después de 1 minuto de calentamiento. El bootstrapper es el de `make dev-app` (build debug de Tauri).

| Métrica | Meta | Medido | Nota |
|---|---|---|---|
| Memoria privada del host en reposo | 120 MB o menos | 222 MB promedio (211 a 261), 380 MB de working set | Sin teléfono conectado. 62 hilos, 1162 handles |
| Memoria del bootstrapper de Tauri | 20 MB o menos | 5,4 MB privada, 37 MB de working set | Build debug; falta medir el release |
| CPU promedio del host en reposo, 10 minutos | Menos de 0,5 % | 0,17 % del equipo (2,0 % de un núcleo) | El log queda en nivel Debug y escribe en reposo |
| Procesos WebView2 con el editor cerrado | Cero | 0 | Con el editor abierto: 6 procesos, 235 MB privados en total |
| Desde iniciar el host hasta listo | Menos de 5 s | 7,1 s | Desde lanzar el proceso hasta "Application started". No incluye el inicio de sesión de Windows |

### PC con 1 teléfono conectado, medida el 28/11/2026

Mismo host y mismo método, ahora con `ASPNETCORE_WEBROOT` apuntando al cliente web y el A12 conectado por Wi-Fi con el deck abierto (2 teclas y 1 slider), sin tocarlo durante los 10 minutos.

| Métrica | Meta | Medido | Nota |
|---|---|---|---|
| Memoria privada del host, 1 teléfono conectado | 120 MB o menos | 179 MB promedio (146 a 192), 365 MB de working set | Da menos que sin teléfono (222 MB): la diferencia es el recolector de .NET entre corridas, no el teléfono. 57 hilos, 1352 handles |
| CPU promedio del host, 10 minutos | Menos de 0,5 % | 0,20 % del equipo (2,4 % de un núcleo) | |
| Desde iniciar el host hasta listo | Menos de 5 s | 6,4 s | Segunda corrida; la primera dio 7,1 s |

Pendiente para la PC: el bootstrapper en release (`npm run build` con el host empaquetado), que es lo que se instala.

### Teléfono (Galaxy A12), medido el 28/11/2026

Samsung SM-A125M, pantalla de 720 x 1600, conectado por depuración inalámbrica y sin cargador. Todavía no existe la app nativa: se midió el cliente web del original en Chrome, así que la memoria es la de Chrome entero y no se puede comparar directo con la meta de la app.

| Métrica | Meta (app nativa) | Medido (cliente web en Chrome) | Nota |
|---|---|---|---|
| Memoria (PSS) | 150 MB o menos | Pestaña (renderer): 103 MB. Chrome entero: 450 MB (navegador 252, renderer 103, GPU 95) | Chrome tenía otras pestañas abiertas, que suman al proceso del navegador |
| CPU con el deck quieto, 1 minuto | Casi cero | 1,3 % de un núcleo en total (renderer 0,55, navegador 0,70, GPU 0,05), unos 0,16 % de los 8 núcleos | Promedio de 6 muestras de 10 s, sin la primera |
| Latencia de un toque | Menos de 100 ms | Del toque al envío: 12 ms (10 a 15). Del envío a la respuesta del host: 19 ms de mediana (17 a 30, más un pico de 216 ms en el primer toque) | 10 toques en el slider. Una tecla sin acción no manda nada al host, por eso se midió con el slider |
| Cuadros por segundo | 60 | 60,2 durante 10 s moviendo el slider: 601 cuadros, percentil 99 de 16,8 ms, ninguno de más de 25 ms | Medido con `requestAnimationFrame` en la página. `dumpsys gfxinfo com.android.chrome` no sirve: ve la interfaz de Chrome, no el contenido de la página |
| Temperatura | Menos de 40 °C | 30,4 °C al empezar, 32,1 °C a los 15 minutos | Sin cargador. La prueba larga sale de los logs locales del teléfono con la app en uso |

### Teléfono: cómo medir

Con el A12 conectado por depuración USB o inalámbrica.

1. En la PC, levantá el host con el cliente web (`make host-web-client`, o el exe de Release con `ASPNETCORE_WEBROOT=ui/web-client/dist`). Para la cuenta y el deck alcanza con el editor; sin editor, `POST /api/auth/setup` y `POST /api/widgets` en el puerto loopback con el header `X-MacroDeck-Loopback-Secret` (el secreto está en `.data/config/loopback-secret`).
2. En el A12, conectado al mismo Wi-Fi, abrí Chrome en `http://<IP de la PC>:7193` (hoy `192.168.1.34`) y entrá con el código de vinculación (`GET /api/auth/pairing-code`). Si no carga, permití el host en el firewall de Windows.
3. Memoria (PSS): `adb shell dumpsys meminfo | grep -i chrome`. Anotá el renderer (`sandboxed_process`) y el total de Chrome.
4. CPU con el deck quieto: `adb shell top -b -n 7 -d 10 -p <pids de Chrome> -o PID,%CPU,RES,NAME`. Descartá la primera muestra y promediá el resto.
5. Latencia y cuadros: `adb forward tcp:9222 localabstract:chrome_devtools_remote` y, por el protocolo de DevTools, medí en la página el tiempo de `pointerdown` a `WebSocket.send` y de ahí al primer mensaje que vuelve, y los cuadros con `requestAnimationFrame` mientras movés el slider. Los toques, con `adb shell input tap` y `adb shell input swipe`. Los swipes no pueden empezar cerca del borde de la pantalla: con la navegación por gestos, Android los toma como "atrás" y saca a Chrome de la página.
6. Temperatura: con el deck abierto, `adb shell dumpsys battery` y anotá `temperature` (viene en décimas de °C: 352 son 35,2 °C).

En la etapa 5 se repite con la app nativa `app.codebypittana.lunaticDeck`. Ahí `dumpsys meminfo` y `dumpsys gfxinfo` sí miden lo que pide la meta.

## Etapa 4

### Memoria del host, medida el 01/12/2026

Mismo equipo y mismo método que la línea de base de la PC (sin editor ni clientes, 1 minuto de calentamiento y 60 muestras cada 10 s). Único cambio: recolector de estación de trabajo, sin recolección concurrente y con `System.GC.ConserveMemory` en 5 (`host/src/MacroDeckHost/MacroDeckHost.csproj`).

| Métrica | Meta | Antes (línea de base) | Después | Nota |
|---|---|---|---|---|
| Memoria privada del host en reposo | 120 MB o menos | 222 MB promedio (211 a 261) | 113 MB promedio (101 a 164) | 252 MB de working set (antes 380). 40 hilos (antes 62), 1122 handles |
| CPU promedio del host en reposo, 10 minutos | Menos de 0,5 % | 0,17 % del equipo | 0,18 % del equipo (2,1 % de un núcleo) | Sin cambio: el log en nivel Debug sigue escribiendo en reposo |
| Desde iniciar el host hasta listo | Menos de 5 s | 7,1 s | 7,3 s (7,1 a 7,4 en 3 corridas) | La primera corrida en frío dio 15 s. ReadyToRun solo aplica al publicar con RID, así que este build no lo tiene |

### Con 1 teléfono conectado, medida el 02/12/2026

Exe de Release en Production, con el cliente web servido por el host y el A12 vinculado y con el deck abierto (2 teclas y 1 slider). Mismo método: 1 minuto de calentamiento y 60 muestras cada 10 s. El directorio de trabajo fue `host/src/MacroDeckHost`, para conservar la cuenta, el deck y el teléfono vinculado de la prueba. El log del host no tuvo ninguna línea de aviso ni de error.

| Métrica | Meta | Medido | Nota |
|---|---|---|---|
| Memoria privada del host | 120 MB o menos | 78 MB promedio (73,1 a 92) | 232 MB de working set. 44 hilos, 1132 handles |
| CPU promedio del host, 10 minutos | Menos de 0,5 % | 0,22 % del equipo (2,65 % de un núcleo) | Con el teléfono conectado y el deck quieto |
| Desde iniciar el host hasta listo | Menos de 5 s | 6,2 s | No cumple la meta. Patricio lo aceptó el 02/12/2026 como buen tiempo, y la etapa 4 se cierra así |

| Métrica del teléfono | Meta | Medido | Nota |
|---|---|---|---|
| Memoria (PSS) | 150 MB o menos | Pestaña (renderer): 107 MB. Navegador 289 MB, GPU 98 MB | Chrome tenía otra pestaña abierta (84 MB de renderer), que suma al proceso del navegador |
| CPU con el deck quieto, 1 minuto | Casi cero | 0,79 % de un núcleo en total (renderer 0,37, navegador 0,37, GPU 0,03, la otra pestaña 0,02) | Promedio de 6 muestras de 10 s, sin la primera |
| Latencia de un toque | Menos de 100 ms | Del toque al envío: 1,2 a 2,6 ms. Del envío a la respuesta del host: 21 ms de mediana (13,6 a 32), con picos de hasta 292 ms | Los picos son del Wi-Fi: un ping de la PC al teléfono da de 4 a 270 ms (91 de promedio) |
| Cuadros por segundo | 60 | 60: 721 cuadros en 12 s, percentil 99 de 16,8 ms, ninguno de más de 25 ms | Moviendo el slider |
| Temperatura | Menos de 40 °C | 30,8 °C | Enchufado por USB. La prueba larga sale de los logs locales del teléfono con la app en uso |

## Etapa 7

### Con Lunatic Battery y Lunatic Assist activos, medida el 03/12/2026

Mismo método que la etapa 4 con 1 teléfono: exe de Release en Production (`9486189`), cliente web servido por el host, directorio de trabajo `host/src/MacroDeckHost`, 1 minuto de calentamiento y 60 muestras cada 10 s. El A12 tenía el deck abierto con los widgets de Assist (1x1 y 2x1), los de batería (1x1 y 2x1), 3 teclas y 4 sliders. Lunatic Battery mandaba datos por el pipe y el asistente respondía `/api/deck`. El log del host no tuvo ninguna línea de aviso ni de error.

| Métrica | Meta | Etapa 4 | Medido | Nota |
|---|---|---|---|---|
| Memoria privada del host | 120 MB o menos | 78 MB promedio (73,1 a 92) | 81,9 MB promedio (79,7 a 86,5) | 247,5 MB de working set (antes 232). 39 hilos (antes 44), 1171 handles (antes 1132) |
| CPU promedio del host, 10 minutos | Menos de 0,5 % | 0,22 % del equipo (2,65 % de un núcleo) | 0,16 % del equipo (1,96 % de un núcleo) | Con el teléfono conectado y el deck quieto |
| Desde iniciar el host hasta listo | Menos de 5 s | 6,2 s | 3 s aproximado | Del primer renglón del log a "Application started", con resolución de segundos. Una sola corrida, con el exe ya en caché |
