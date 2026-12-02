# WinPreserve

**Compatibilidad con Windows.** WinPreserve se ha desarrollado y probado en Windows 11. Es probable que algunas funciones fallen en versiones anteriores porque ciertos ajustes pueden ser distintos o no existir. El código fuente está disponible para quien quiera trastear, probar la app en otras versiones de Windows o adaptarla.

**Windows compatibility.** WinPreserve was developed and tested on Windows 11. Some features may fail on earlier versions because certain settings may work differently or be missing. The source code is available for anyone who wants to tinker with it, try the app on other Windows versions, or adapt it.

WinPreserve ayuda a revisar un equipo Windows, encontrar alternativas a funciones retiradas y decidir qué ajustes merece la pena cambiar. Permite revisar rendimiento, consumo de recursos, privacidad y distracciones. Puedes descargar el ejecutable desde [Releases](https://github.com/MiguelSolera/WinPreserve/releases).

## Qué hace la aplicación

**Funcionalidades** identifica WordPad según la versión de Windows y ofrece sus alternativas. Consulta las páginas de Microsoft Learn sobre [funciones retiradas](https://learn.microsoft.com/windows/whats-new/removed-features) y [funciones en desuso](https://learn.microsoft.com/en-us/windows/whats-new/deprecated-features) al arrancar y una vez por hora mientras la ventana está abierta. La app guarda una huella del texto y los validadores HTTP disponibles para comparar revisiones. Un cambio en el texto se muestra como novedad de la documentación. El catálogo local sigue decidiendo qué retiradas se pueden mostrar para el equipo.

**Optimización** organiza el catálogo en **Esencial** y **Avanzadas**. Las fichas explican qué cambia cada ajuste y cómo puede afectar al uso diario. **Analizar equipo** lee los estados que puede consultar directamente. **Verificar en Configuración** abre las páginas pendientes y consulta sus controles. Algunas opciones dependen de la versión de Windows, del equipo, de una directiva o de la aplicación concreta.

**Configuración** abre la página correspondiente de Windows o Edge. Cuando WinPreserve identifica el ajuste, resalta su fila o sección. El marco es rojo si el estado difiere de la recomendación, verde si coincide y azul si solo puede localizar el control o si hay varias opciones relacionadas. Tú decides qué cambiar en Windows.

**Recorrido guiado** presenta los ajustes pendientes, primero los esenciales y después los avanzados. La miniventana muestra en qué sección estás y cuánto queda. **Mostrar configuraciones** recoge los cambios que la app pudo guardar durante el recorrido y permite solicitar el restablecimiento de los ajustes compatibles desde la misma pestaña.

El carrusel conserva las mediciones de CPU, RAM, disco y red durante la sesión, incluso al cambiar entre español e inglés. Cada gráfica empieza con la primera muestra y se actualiza hasta completar la media de 10 segundos. Cuando el análisis detecta un cambio compatible, puede añadir una medición para comparar.

## Compilar

En Windows de 64 bits, ejecuta `powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1`. El script genera `dist\WinPreserve.exe` y un ZIP con el ejecutable y la licencia.

En [DESARROLLO.md](DESARROLLO.md) se explica el enfoque del proyecto. Para proponer o verificar un ajuste, consulta la [guía de contribución](CONTRIBUTING.md).

[Licencia MIT](LICENSE).
