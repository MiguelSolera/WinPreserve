# Contribuir a WinPreserve

Puedes contribuir documentando una preferencia del catálogo, compartiendo una prueba de compatibilidad o enviando un cambio de código.

## Verificar una preferencia

1. Localiza el ajuste en el catálogo interno y documenta el control, su alcance y la fuente primaria.
2. Acredita la detección de solo lectura, los formatos compatibles, las directivas que bloquean el cambio y la recuperación exacta del valor o de su ausencia.
3. Vincula la implementación revisada en [OptimizationCatalog.cs](OptimizationCatalog.cs). Los comandos de las fichas de investigación sirven de referencia.
4. Compila y registra los resultados de pruebas simuladas. Las pruebas funcionales necesitan un entorno aislado autorizado. Indica las compilaciones probadas y las limitaciones.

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

## Alcance de la optimización

La revisión `scope.2` limita el [catálogo interno](optimization-catalog.json) a 58 preferencias candidatas en las nueve categorías acordadas. Las fichas de investigación de `External Aid` se conservan como antecedentes. El catálogo anterior de telemetría queda fuera del ejecutable.

Se retiran los diagnósticos opcionales, el seguimiento de inicio de aplicaciones, el identificador publicitario, la voz en línea y el acceso a diagnósticos de aplicaciones por sus efectos en resolución de problemas, historial, identidad publicitaria, dictado o aplicaciones dependientes. También se retiran la sincronización y el inicio automático de OneDrive, el inicio automático de Teams, el impulso de inicio y el segundo plano de Edge por sus efectos en las copias y sincronización, avisos, tiempo de apertura o extensiones. Las reglas retiradas que llegaron a modificar preferencias conservan su vía de restauración. Los comandos copiados anteriormente ya no permiten aplicar esos cambios con esta revisión.

En Telemetría y privacidad quedan tres candidatas para verificación: diagnóstico de escritura, experiencias personalizadas y solicitudes de comentarios. El código también conserva pruebas de sugerencias de Configuración, sincronización del portapapeles y los dos ámbitos de búsqueda en la nube. El octavo control simulado, acceso a diagnósticos de aplicaciones, queda solo para recuperar copias antiguas.

Ejecuta `& '.\External Aid\Test-TelemetryPrivacy.ps1'` con Python y `jsonschema` disponibles. El ensayo verifica el catálogo, los enlaces a las reglas, el modo de restauración de Edge y la lógica reversible con un almacén en memoria. El ensayo no instancia WinPreserve ni usa el Registro.

### Análisis y aportaciones de compatibilidad

Las comprobaciones de optimización empiezan tras la acción **Analizar equipo**. Durante esa sesión, el regreso a la ventana actualiza las observaciones por la misma vía de solo lectura. Las operaciones de escritura usan una vía separada y verifican la preferencia después del cambio. La copia original se guarda antes de la primera escritura y no se sustituye en análisis posteriores.

El informe local v0.1 marca por separado `detected`, `change_verified` y `restoration_verified`. Las dos últimas indican la relectura de una preferencia después de una operación efectuada desde la interfaz. Una lectura aislada no acredita el comportamiento de Windows. Cuando exista un canal de recepción, las aportaciones deberán validarse y revisarse antes de incorporarlas al catálogo. La evidencia validada podrá evitar comprobaciones de compatibilidad redundantes. La lectura del valor actual, la revisión de directivas y la conservación del original deberán seguir siendo locales.

Ejecuta `winver` y anota la edición, la versión y la compilación de Windows. Indica qué función probaste, qué mostró WinPreserve y qué esperabas ver. Si añades capturas o registros, elimina nombres de usuario, rutas personales y otros datos privados.
