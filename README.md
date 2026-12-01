# WinPreserve

**Compatibilidad con Windows.** WinPreserve se ha desarrollado y probado en Windows 11. Es probable que algunas funciones fallen en versiones anteriores porque ciertos ajustes pueden ser distintos o no existir. El código fuente está disponible para quien quiera trastear, probar la app en otras versiones de Windows o adaptarla.

**Windows compatibility.** WinPreserve was developed and tested on Windows 11. Some features may fail on earlier versions because certain settings may work differently or be missing. The source code is available for anyone who wants to tinker with it, try the app on other Windows versions, or adapt it.

WinPreserve conserva las pestañas **Funcionalidades** y **Optimización** y el selector de idioma.

**Funcionalidades** identifica WordPad según la versión de Windows y ofrece sus alternativas. Consulta las páginas de Microsoft Learn sobre [funciones retiradas](https://learn.microsoft.com/windows/whats-new/removed-features) y [funciones en desuso](https://learn.microsoft.com/en-us/windows/whats-new/deprecated-features) al arrancar y una vez por hora mientras la ventana está abierta. La app guarda una huella del texto y los validadores HTTP disponibles para comparar revisiones. Un cambio en el texto se muestra como novedad de la documentación. El catálogo local sigue decidiendo qué retiradas se pueden mostrar para el equipo.

**Optimización** muestra 10 ajustes en **Esencial** y 20 en **Avanzadas**. **Analizar equipo** comprueba los ajustes locales en modo de solo lectura. **Configuración** abre la página de Windows o Edge para el ajuste manual. Cuando está disponible, **Leer en pantalla** comprueba el control enfocado en español o inglés. Si falta información, la fila muestra **No verificado** o indica que el ajuste se administra por aplicación.

El carrusel conserva las mediciones de CPU, RAM, disco y red durante la sesión. Cada gráfica aparece con la primera muestra y se actualiza hasta completar la media de 10 segundos. Al volver de Configuración, se añade una comparación si WinPreserve confirma un cambio en un ajuste que puede leer.

## Compilar

En Windows de 64 bits, ejecuta `powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1`. El script genera `dist\WinPreserve.exe` y un ZIP con el ejecutable y la licencia.

Para proponer o verificar un ajuste, consulta la [guía de contribución](CONTRIBUTING.md).

[Licencia MIT](LICENSE).
