# Contribuir a WinPreserve

Puedes ayudar probando la app, proponiendo un ajuste de Windows, mejorando una traducción o enviando un cambio de código. Si quieres conocer el objetivo del proyecto y la idea detrás de sus dos modos, consulta [DESARROLLO.md](DESARROLLO.md).

## Compartir una prueba

WinPreserve se ha desarrollado y probado en Windows 11. Las pruebas en distintas versiones, ediciones y configuraciones ayudan a saber qué opciones tienen sentido en cada equipo. Sirve tanto confirmar que algo funciona como contar que una opción falta, se comporta de otra manera o causa un problema.

Usa la [plantilla para compartir una prueba](.github/ISSUE_TEMPLATE/report-test.md) e incluye, si puedes:

1. La edición, versión y compilación de Windows que muestra `winver`, y la versión de WinPreserve que usaste.
2. La función o el ajuste que probaste, los pasos que seguiste, qué esperabas y qué ocurrió.
3. Si cambiaste algo, el efecto que observaste en el uso diario y si pudiste recuperar el estado anterior. Si mediste el rendimiento, indica cómo hiciste la comparación.

Antes de compartir capturas o informes, revisa que no incluyan nombres de usuario, rutas personales ni otros datos privados.

## Proponer una opción

Usa la [plantilla para proponer una funcionalidad](.github/ISSUE_TEMPLATE/propose-feature.md). Explica qué problema quieres resolver, qué ajuste, restauración o alternativa propones y en qué versión de Windows lo has visto. Incluye la documentación original si la tienes.

Todas las opciones propuestas merecen investigarse. El objetivo es que WinPreserve muestre las que correspondan a la versión de Windows de cada equipo. El **modo sencillo** priorizará las que más mejoren el rendimiento con menos impacto en el uso diario. Las demás opciones aplicables quedarán en el **modo avanzado**. Por ejemplo, desactivar el micrófono iría en el avanzado porque podrías necesitarlo más adelante y olvidar por qué dejó de funcionar.

## Aportaciones técnicas

- Si el ajuste ya existe en [`optimization-catalog.json`](optimization-catalog.json), incluye su identificador. Documenta el alcance, las versiones probadas, cómo leer su estado, las directivas que pueden condicionar el resultado y cómo recuperar el valor original o su ausencia si se aplica un cambio.
- Distingue entre detectar el estado, confirmar que un ajuste cambió y verificar que se restauró. Anota también si el beneficio que observaste fue de privacidad o si mediste una mejora de rendimiento.
- Si envías código, vincula la regla correspondiente en [`OptimizationCatalog.cs`](OptimizationCatalog.cs) cuando proceda y explica qué verificaste y en qué entorno. Las instrucciones para compilar están en el [README](README.md#compilar).
- Para traducir la interfaz, incorpora las cadenas en [`Strings.cs`](Strings.cs) y usa `Strings.Get` al mostrarlas.
