# WinPreserve

Your Windows. Your choice.

WinPreserve es un proyecto de código abierto para conservar funcionalidades que Windows retira. Detecta las que están amenazadas y ofrece vías de preservación, restauración o sustitución cuando hay una opción verificada para el equipo.

## Primer módulo · WordPad

WordPad es el único módulo de esta primera versión. El panel lee la compilación de Windows del equipo y comprueba si WordPad está presente en versiones anteriores de Windows 11. Desde 24H2 indica su retirada.

**Ver opciones** muestra LibreOffice Writer, Apache OpenOffice Writer y el editor integrado, en orden recomendado para editar RTF. Puedes instalar los dos primeros con WinGet tras confirmar la acción o abrir la página oficial de descarga. El editor integrado funciona sin conexión y guarda copias. Algunos formatos avanzados pueden cambiar al guardar.

## Probar en Windows

La interfaz está disponible en español e inglés. El selector de la esquina superior derecha usa inicialmente el idioma de Windows si está disponible, e inglés en los demás casos. El distintivo de al lado indica la región configurada en Windows.

Tras compilar, abre `dist\WinPreserve.exe` directamente. Si obtienes un ZIP de una publicación, extráelo primero. El paquete incluye `Install.cmd` para agregar un acceso directo al menú Inicio. Para quitar esa instalación, elimina la carpeta `%LOCALAPPDATA%\Programs\WinPreserve` y el acceso directo `WinPreserve.lnk` de la carpeta `shell:programs`.

## Compilar y contribuir

En Windows de 64 bits, ejecuta `powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1`. El script utiliza el compilador de .NET Framework incluido en Windows y genera el ejecutable y el ZIP en `dist`.

Puedes proponer una funcionalidad, compartir el resultado de una prueba en otra compilación de Windows o aportar un módulo. Consulta la [guía de contribución](CONTRIBUTING.md).

[Licencia MIT](LICENSE).
