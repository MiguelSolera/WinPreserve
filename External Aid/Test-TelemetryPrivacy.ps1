$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$catalog = Join-Path $PSScriptRoot 'WinPreserve.01.telemetry-privacy.v0.4.0.json'
$schema = Join-Path $PSScriptRoot 'WinPreserve.schema.v0.3.json'
python -c "import json,pathlib,sys,jsonschema; s,p=[json.loads(pathlib.Path(f).read_text(encoding='utf-8-sig')) for f in sys.argv[1:]]; jsonschema.Draft202012Validator.check_schema(s); jsonschema.Draft202012Validator(s,format_checker=jsonschema.Draft202012Validator.FORMAT_CHECKER).validate(p)" $schema $catalog
if ($LASTEXITCODE -ne 0) { throw 'Section 01 catalog schema validation failed.' }

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$testExe = Join-Path ([IO.Path]::GetTempPath()) ('WinPreserve.Telemetry.Tests.' + [guid]::NewGuid().ToString('N') + '.exe')
try {
    $arguments = @(
        '/nologo', '/target:exe', '/codepage:65001', "/out:$testExe",
        '/reference:System.Web.Extensions.dll',
        "/resource:$catalog,WinPreserve.01.telemetry-privacy.v0.4.0.json",
        (Join-Path $root 'TelemetryPrivacy.cs'), (Join-Path $root 'OneDrivePilot.cs'),
        (Join-Path $root 'Strings.cs'), (Join-Path $PSScriptRoot 'TelemetryPrivacy.Tests.cs')
    )
    & $compiler @arguments
    if ($LASTEXITCODE -ne 0) { throw 'Section 01 test compilation failed.' }
    & $testExe
    if ($LASTEXITCODE -ne 0) { throw 'Section 01 in-memory cases failed.' }
} finally {
    if (Test-Path -LiteralPath $testExe) { Remove-Item -LiteralPath $testExe }
}
