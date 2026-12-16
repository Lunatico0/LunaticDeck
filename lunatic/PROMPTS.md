# Pedidos para Claude Code

Uno por etapa. Pegalos tal cual en Claude Code, con el repo del fork abierto. Desde la etapa 4, el paquete ya está dentro del repo en `lunatic/`.

## Etapa 3 · Base

```
Vamos a construir LunaticDeck, un fork de Macro Deck 3. Te paso un paquete con toda la especificación (LunaticDeck-handoff).

1. Leé el README.md del paquete y docs/10-tareas.md, etapa 3.
2. Forkeá https://github.com/Macro-Deck-App/Macro-Deck en mi cuenta de GitHub, con el original como remoto upstream, y creá la rama lunatic/main. main queda espejo del original.
3. Copiá CLAUDE.md del paquete a la raíz del repo (reemplaza al original) y el resto del paquete a una carpeta lunatic/.
4. Compilá y corré todo en Windows sin cambios (make install, make dev, make dev-app). Si falta alguna herramienta, decime cuál y no instales nada sin preguntar.
5. Medí la línea de base de lunatic/docs/09-recursos.md en la PC y anotala ahí. Para el teléfono, decime cómo medir y lo hago yo con el A12.
6. Creá los issues de las etapas 4 a 8 a partir de lunatic/docs/10-tareas.md.

No cambies código de producto en esta etapa.
```

## Etapa 4 · Host liviano

```
Etapa 4 de LunaticDeck. Leé CLAUDE.md, lunatic/docs/02-arquitectura.md, lunatic/docs/06-integraciones.md y la etapa 4 de lunatic/docs/10-tareas.md.
Hacé las tareas en PRs chicos, en este orden: memoria del host (medí antes y después), borrar licencia Companion, tienda y APT, redirigir servidores, renombrar lo visible, dejar solo español e inglés, y recortar integraciones.
Si sacar la base Streaming a plugin se complica, frená y contame antes de seguir.
Cerrá midiendo contra lunatic/docs/09-recursos.md.
```

## Etapa 5 · App Android

```
Etapa 5 de LunaticDeck: la app Android. Leé CLAUDE.md, lunatic/docs/03-app-android.md, lunatic/design/README.md y mirá las capturas de lunatic/design/screens/telefono/.
Primero rediseñá ui/web-client con lunatic/design/tokens/lunatic-console.tokens.css y las tipografías de lunatic/design/fonts/. Las pantallas tienen que verse como las capturas, y los HTML de lunatic/design/screens/ tienen los valores exactos.
Después hacé la cáscara Kotlin en mobile/android/ con el ID com.codebypittana.LunaticDeck y los íconos de lunatic/brand/android/res/.
No agregues dependencias sin preguntarme. Probamos en el Galaxy A12 (Android 12).
```

## Etapa 6 · Editor e identidad

```
Etapa 6 de LunaticDeck: editor, bandeja, instalador y actualizador. Leé CLAUDE.md, lunatic/docs/04-editor-pc.md, lunatic/docs/05-windows.md y mirá lunatic/design/screens/editor/ y windows/.
La interacción de la grilla está en el prototipo lunatic/design/source/EdProto.dc.html: la lógica es la clase Component, en JavaScript plano.
Usá lo que el host ya tiene (estados de botón, etiquetas con variables, importar íconos) y cambiá solo la interfaz.
```

## Etapa 7 · Integraciones Lunatic

```
Etapa 7 de LunaticDeck. Leé lunatic/docs/07-lunatic-assist.md y lunatic/docs/08-lunatic-battery.md.
Hay cambios en tres repos: LunaticAssist (sugerencias y /api/deck), lunatic-battery (named pipe y --dump-pipe) y este (las dos integraciones con sus widgets). Empezá por los dos repos chicos, uno por vez, y mostrame cada cambio antes de pasar al siguiente.
```

## Etapa 7b · Deck a medida e IA

```
Etapa 7b de LunaticDeck. Leé lunatic/docs/10-tareas.md (etapa 7b) y docs/src/content/docs/reference/mcp.md (el servidor MCP que ya trae el host).
Verificá que el servidor MCP siga andando después de las etapas 4 y 6, que su pantalla esté en el editor nuevo y que no muestre la marca original. Probalo de punta a punta: una IA arma un deck a partir de un texto y a partir de una imagen.
Después armamos juntos mi deck, con la tecla de reproducir conectada a Spotify.
```

## Etapa 8 · Lanzamiento

```
Etapa 8 de LunaticDeck. Leé lunatic/docs/05-windows.md (firma y releases) y lunatic/docs/03-app-android.md (actualizaciones y firma).
Armá el workflow de release en GitHub Actions: instalador firmado con SignPath Foundation, latest.json del actualizador, APK firmado, android.json y paquetes de plugins. Las claves las cargo yo como secretos: decime cuáles hacen falta y cómo generarlas.
Escribí la guía de instalación en el README del repo.
```
