# Contribuir a WinPreserve

Puedes contribuir proponiendo una funcionalidad, probando un módulo en otra versión de Windows o enviando un cambio de código. Para las propuestas y los resultados de pruebas, usa las plantillas de Issues de GitHub.

## Añadir un módulo

1. Documenta la funcionalidad y las ediciones o compilaciones de Windows que afecta. Enlaza la documentación de Microsoft o del proyecto que mantiene el sustituto.
2. Usa `WordPadModule` en [Modules.cs](Modules.cs) como ejemplo. Implementa `IFeatureModule` y registra el módulo junto a WordPad en el constructor de `ReportWindow`, en [Program.cs](Program.cs). Si creas un archivo C# nuevo, añádelo a [build.ps1](build.ps1).
3. Usa `Detect` para hacer comprobaciones locales de solo lectura. Devuelve `Unknown` cuando falten datos para clasificar el estado.
4. Para restaurar la funcionalidad, documenta la fuente oficial, los requisitos y las versiones compatibles. Para sustituirla, incluye el nombre, la licencia y la fuente oficial de cada alternativa, y explica el orden recomendado. Cualquier instalación empieza tras una acción explícita de la persona que usa la app.
5. Compila en Windows de 64 bits con `powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1`. Abre `dist\WinPreserve.exe` y prueba el estado y las acciones que ofrece el módulo. En la pull request, indica las compilaciones probadas y qué casos quedan por verificar.

## Comunicar un resultado de prueba

Para traducir textos de la aplicación, incorpora las cadenas al diccionario de [Strings.cs](Strings.cs) y usa `Strings.Get` al mostrarlas.

Ejecuta `winver` y anota la edición, la versión y la compilación de Windows. Indica qué función probaste, qué mostró WinPreserve y qué esperabas ver. Si añades capturas o registros, elimina nombres de usuario, rutas personales y otros datos privados.
