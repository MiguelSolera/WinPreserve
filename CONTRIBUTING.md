# Contribuir a WinPreserve

Puedes contribuir proponiendo una funcionalidad, probando un módulo en otra versión de Windows o enviando un cambio de código. Para las propuestas y los resultados de pruebas, usa las plantillas de Issues de GitHub.

## Añadir un módulo

1. Documenta la funcionalidad y las ediciones o compilaciones de Windows que afecta. Enlaza la documentación de Microsoft o del proyecto que mantiene el sustituto.
2. Usa `WordPadModule` en [Modules.cs](Modules.cs) como ejemplo. Implementa `IFeatureModule` y registra el módulo junto a WordPad en el constructor de `ReportWindow`, en [Program.cs](Program.cs). Si creas un archivo C# nuevo, añádelo a [build.ps1](build.ps1).
3. Usa `Detect` para hacer comprobaciones locales de solo lectura. Devuelve `Unknown` cuando falten datos para clasificar el estado.
4. Para restaurar la funcionalidad, documenta la fuente oficial, los requisitos y las versiones compatibles. Para sustituirla, incluye el nombre, la licencia y la fuente oficial de cada alternativa, y explica el orden recomendado. Cualquier instalación empieza tras una acción explícita de la persona que usa la app.
5. Compila en Windows de 64 bits con `powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1`. Abre `dist\WinPreserve.exe` y prueba el estado y las acciones que ofrece el módulo. En la pull request, indica las compilaciones probadas y qué casos quedan por verificar.

## Comunicar un resultado de prueba

Para verificar una optimización, localiza su identificador en [optimization-catalog.json](optimization-catalog.json). Documenta versiones y ediciones compatibles, una fuente primaria, cómo detectar el estado y aplicar el cambio, cómo guardar y recuperar el valor original y qué efectos puede tener. Indica si el beneficio es de privacidad o si se ha medido un ahorro de recursos. Solo las reglas con una implementación revisada se registran en [OptimizationCatalog.cs](OptimizationCatalog.cs) y pueden ejecutarse desde la interfaz.

Para traducir textos de la aplicación, incorpora las cadenas al diccionario de [Strings.cs](Strings.cs) y usa `Strings.Get` al mostrarlas.

## Piloto de intercambio · OneDrive

La [ficha de OneDrive v0.3](External%20Aid/WinPreserve.pilot.onedrive.v0.3.json) valida contra el [esquema v0.3](External%20Aid/WinPreserve.schema.v0.3.json), incluido el formato de fechas y URI. El ejecutable incorpora esa versión como recurso. El adaptador exige un único elemento con `id` e `implementation_ref.rule_id` iguales a `onedrive-startup` y dos traducciones completas. Solo importa el nombre y la descripción. La regla preexistente autoriza y ejecuta cambios desde C#, y proporciona el enlace a Configuración. Los datos de revisión y de entornos probados quedan en la ficha como documentación.

### Prueba reproducible

Compila con `build.ps1` y ejecuta `& '.\External Aid\Test-OneDrivePilot.ps1'` desde PowerShell con Python y el paquete `jsonschema` disponibles. La prueba valida el esquema y la ficha, comprueba que un identificador ajeno se rechaza y que los campos PowerShell de referencia no alteran el enlace. También verifica el uso del texto en español e inglés.

El ciclo de escritura se prueba compilando el código de inicio contra claves temporales de HKCU y simulando la compilación y la presencia del ejecutable. Pasaron los casos de Windows incompatible, cliente o destino ausente, estado de inicio indeterminado y directiva reconocida. Pasaron también el cambio externo seguido de un nuevo análisis, el bloqueo de la restauración tras aparecer una directiva, la desactivación de la entrada de inicio y la restauración del tipo, texto sin expandir, bytes y ausencia original. Un valor vecino de control se conservó. La prueba elimina las claves temporales al terminar.

### Alcance y decisiones de esquema

- La revisión de compatibilidad se limita a Windows 11 cliente, instalaciones y entradas de inicio reconocidas, los formatos de aprobación admitidos y las ubicaciones de directivas y registros alternativos que consulta el motor. La ficha no habilita otras plataformas. Las combinaciones de edición, arquitectura y versión de OneDrive siguen pendientes de pruebas con sesiones reales.
- El ensayo no cierra sesión ni mide rendimiento, sincronización o copias en la nube. Las tareas o vías alternativas de inicio fuera de las ubicaciones verificadas quedan por investigar. Aplicar el cambio requiere seleccionar OneDrive o confirmar su acción individual.
- El esquema v0.3 distingue las pruebas aisladas, funcionales y de inicio de sesión mediante `tested_environments[].test_type`. La ficha piloto mantiene vacía la lista de entornos estructurados.
- El esquema v0.3 exige `validation.reviewed_engine_revision` cuando la revisión de la implementación figura como aprobada. En la ficha piloto ese campo sigue siendo `null` y la revisión sigue pendiente. Si se automatiza la publicación, queda por comprobar que esa revisión coincida con la del motor. La autorización de la regla y la instantánea de cada usuario pertenecen al motor.

## Sección 01 · Telemetría y privacidad

Revisión del motor: `telemetry-privacy-stage.1`. El [catálogo v0.4.0](External%20Aid/WinPreserve.01.telemetry-privacy.v0.4.0.json) valida contra el esquema v0.3. El adaptador enlaza por identificador y lee textos bilingües. Los destinos, tipos y valores del motor están declarados en [TelemetryPrivacy.cs](TelemetryPrivacy.cs). Los comandos del catálogo quedan como referencia.

| Resultado | Identificadores |
| --- | --- |
| 16 fichas implementadas para simulación | `diagnostic-typing`, `tailored-experiences`, `language-list`, `app-launch-tracking`, `online-speech`, `clipboard-cloud`, `search-cloud`, `feedback-prompts`, `suggested-settings-content`, `search-highlights`, `advertising-id`, `voice-activation`, `app-diagnostics-access`, `search-cloud-file-providers`, `clipboard-auto-upload`, `search-local-history` |
| 5 fichas admitidas con escritura aplazada | `diagnostic-required`, `search-location`, `diagnostic-dumps`, `diagnostic-logs`, `diagnostic-viewer-cache` |
| 5 fichas excluidas del adaptador | `recall-snapshots`, `activity-upload`, `diagnostic-device-name`, `recall-user-pause`, `activity-local` |

`search-cloud` mantiene por separado los controles de cuenta personal y profesional, por lo que hay 17 casos de ejecución para las 16 fichas. `search-cloud-file-providers` es un control independiente. El modo manual del portapapeles requiere sincronización e historial activos y se excluye mientras exista pendiente un cambio incompatible. El diagnóstico de escritura requiere que los datos opcionales estén activos. La frecuencia «Nunca» requiere conservar el contador y el periodo originales, incluido el QWORD o su ausencia.

Ejecuta `& '.\External Aid\Test-TelemetryPrivacy.ps1'` con Python y `jsonschema` disponibles. La prueba compila un ejecutable de consola independiente con un almacén de memoria. Pasaron los casos de detección, consentimiento, contexto incompatible, valores indeterminados, fallo de escritura, fallo de verificación, conservación del original al volver a analizar y restauración del tipo, dato y ausencia. La prueba no instancia WinPreserve ni usa el Registro.

**Primera acción habilitada.** `app-diagnostics-access` muestra **Optimizar** cuando la preferencia explícita del usuario es `Allow`, el dispositivo permite el acceso y las ubicaciones de directivas consultadas no lo administran. El análisis de esta regla es de solo lectura. La primera aplicación confirmada guarda el valor original antes de escribir, y la restauración comprueba de nuevo la compatibilidad y el resultado. El adaptador solo escribe el valor de usuario reconocido. Las pruebas en memoria y la vinculación del ejecutable no equivalen a una prueba de escritura en Windows.

Las otras 20 fichas admitidas permanecen en consulta, con accesos directos a Configuración cuando hay una URI documentada. Una página puede contener varios ajustes o variar por compilación. Las fichas de consulta no se contabilizan como recomendaciones ni habilitan escrituras. Queda pendiente verificar sus dependencias y, para los cambios de varios valores, conectar un almacén con reversión de escrituras parciales. Restaurar la preferencia no recupera el historial ni identificadores secundarios que el sistema pueda eliminar.

En una fase funcional aislada, probar primero Windows 11 Home y Pro, en x64 y ARM64 cuando estén disponibles, con cuentas personales y profesionales y equipos administrados y sin administrar. Para cada ficha, contrastar la detección con Configuración, verificar el acceso directo o la ruta manual, comprobar persistencia y reversión exacta, y confirmar que seguridad, actualización y recuperación conservan su comportamiento. Registrar esos resultados en el catálogo antes de habilitar las reglas.

Ejecuta `winver` y anota la edición, la versión y la compilación de Windows. Indica qué función probaste, qué mostró WinPreserve y qué esperabas ver. Si añades capturas o registros, elimina nombres de usuario, rutas personales y otros datos privados.
