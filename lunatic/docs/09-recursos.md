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

Pendiente para la PC: medir con 1 teléfono conectado y con el bootstrapper en release (`npm run build` con el host empaquetado), que es lo que se instala.

### Teléfono (Galaxy A12): cómo medir

Lo mide Patricio con el A12 enchufado a la PC por USB y la depuración USB activada.

1. En la PC, desde Git Bash en la raíz del repo: `make dev`. Abrí `http://localhost:4200`, creá la cuenta y dejá el deck con algunas teclas y un slider. Cerrá esa pestaña.
2. En el A12, conectado al mismo Wi-Fi, abrí Chrome en `http://<IP de la PC>:7193` (hoy `192.168.1.34`) e iniciá sesión. Si no carga, permití el host en el firewall de Windows.
3. Memoria (PSS) con el deck abierto: `adb shell dumpsys meminfo com.android.chrome`. Anotá el `TOTAL PSS` del proceso de Chrome y del renderer (`adb shell dumpsys meminfo | grep -i chrome` lista los procesos).
4. Cuadros: `adb shell dumpsys gfxinfo com.android.chrome reset`, pulsá teclas y mové un slider 10 segundos, y después `adb shell dumpsys gfxinfo com.android.chrome`. Anotá `Janky frames` y los percentiles 50, 90 y 99.
5. CPU con el deck quieto: `adb shell top -b -n 6 -d 10 | grep -i chrome` (un minuto). Anotá el `%CPU` promedio.
6. Latencia: pulsá una tecla y compará la hora del toque con la línea del log del host que registra la acción. Repetí 10 veces y anotá el promedio.
7. Temperatura: después de una hora con el deck abierto y enchufado, `adb shell dumpsys battery` y anotá `temperature` (viene en décimas de °C: 352 son 35,2 °C).

La app nativa todavía no existe: en la etapa 5 se repite con `app.codebypittana.lunaticDeck` en lugar de `com.android.chrome`.
