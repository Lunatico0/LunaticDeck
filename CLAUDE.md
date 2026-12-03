# LunaticDeck · reglas del repo

La especificación completa está en `lunatic/` (docs, diseño y marca). Leé `lunatic/README.md` antes de empezar una etapa.

Este repo es un fork de Macro Deck 3 (Apache-2.0). Reemplaza al `CLAUDE.md` original: lo que no está acá y sí estaba allá (arquitectura, pruebas, convenciones de código) sigue valiendo, salvo lo que esto contradiga. Si algo choca, gana este archivo.

## Identidad

1. Nada de la marca Macro Deck a la vista: ni nombre, ni logo, ni textos, ni nombres de ejecutables o instaladores. El `NOTICE` del original lo prohíbe para forks.
2. Se conservan `LICENSE`, `NOTICE` y `THIRD-PARTY-NOTICES`, más una línea en `NOTICE` que diga que LunaticDeck es un trabajo derivado y qué cambia.
3. El logo y los íconos salen de `lunatic/brand/`. No se dibujan a mano.

## Contrato público

4. `sdk/`, `protocol/` y `ui-model/` no se rompen. Las integraciones propias se escriben solo contra el SDK público, como pide el ADR 0107 del original, para poder sacarlas a plugin sin reescribirlas.
5. La rama `main` queda como espejo del original (`upstream`). El trabajo va en `lunatic/main`. Lo nuevo vive en carpetas nuevas para que los merges no choquen: `lunatic/` (docs, diseño, marca), `mobile/android/`, `landing/` (más adelante) y `MacroDeckHost.Integrations/Lunatic*/`.

## Diseño

6. Colores, tipografías, radios y espacios salen solo de `lunatic/design/tokens/lunatic-console.tokens.css`. Nunca un hex, `rgba()` o tamaño suelto en una pantalla. Si falta un valor, falta un token: se agrega ahí.
7. Tipografías empaquetadas (`lunatic/design/fonts/`), nunca desde Google Fonts: el teléfono puede no tener internet.
8. En el teléfono no hay `backdrop-filter` ni fondos animados. Nada se anima en reposo.
9. Rojo solo para avisos (silenciado, ensordecido, batería baja). Teal para lo prendido. Ámbar para "esperando". Nunca se comunica algo solo con color: siempre hay ícono o palabra.
10. El editor existe solo en la PC. El teléfono muestra y usa el deck, nunca lo edita.

## Textos

11. Todo texto visible sale de recursos de localización, en español (neutro alcanza; no hace falta voseo) e inglés. No se traducen los otros 17 idiomas del original: se quitan.
12. Botones con verbo y objeto ("Emparejar teléfono"). Errores que dicen qué pasó y cómo seguir. Sin emoji y sin signos de exclamación salvo un éxito real.

## Recursos

13. El host corre 24/7: cualquier cambio que pueda tocar memoria o CPU se mide contra `lunatic/docs/09-recursos.md` antes de darlo por terminado, y la medición se anota en el PR.
14. Ninguna dependencia nueva (NuGet, npm, Gradle, Cargo) sin aprobación explícita del dueño. Vale igual que en el original.

## Servidores

15. Nada llama a `*.macro-deck.app`. Actualizaciones, paquetes y catálogo de plugins salen de los releases de GitHub de este repo hasta que exista la landing.
