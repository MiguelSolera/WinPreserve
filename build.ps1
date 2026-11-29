$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$destination = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Path $destination -Force | Out-Null

$compilerArgs = @(
    '/nologo', '/target:winexe', '/optimize+', '/codepage:65001'
    "/out:$destination\WinPreserve.exe"
    "/reference:$framework\System.Xaml.dll"
    "/reference:$framework\System.Web.Extensions.dll"
    "/resource:$PSScriptRoot\optimization-catalog.json,optimization-catalog.json"
    "/resource:$PSScriptRoot\External Aid\WinPreserve.pilot.onedrive.v0.3.json,WinPreserve.pilot.onedrive.v0.3.json"
    "/resource:$PSScriptRoot\External Aid\WinPreserve.01.telemetry-privacy.v0.4.0.json,WinPreserve.01.telemetry-privacy.v0.4.0.json"
    "/reference:$framework\WPF\WindowsBase.dll"
    "/reference:$framework\WPF\PresentationCore.dll"
    "/reference:$framework\WPF\PresentationFramework.dll"
    "$PSScriptRoot\Program.cs"
    "$PSScriptRoot\Scan.cs"
    "$PSScriptRoot\Modules.cs"
    "$PSScriptRoot\Strings.cs"
    "$PSScriptRoot\RegionFlag.cs"
    "$PSScriptRoot\OptimizationPanel.cs"
    "$PSScriptRoot\StartupChanges.cs"
    "$PSScriptRoot\EdgePolicies.cs"
    "$PSScriptRoot\OptimizationCatalog.cs"
    "$PSScriptRoot\OptimizationConsole.cs"
    "$PSScriptRoot\OneDrivePilot.cs"
    "$PSScriptRoot\TelemetryPrivacy.cs"
    "$PSScriptRoot\AppDiagnosticsPrivacy.cs"
)
& "$framework\csc.exe" @compilerArgs
if ($LASTEXITCODE -ne 0) { throw 'WinPreserve compilation failed.' }
Compress-Archive -LiteralPath "$destination\WinPreserve.exe", "$PSScriptRoot\Install.cmd", "$PSScriptRoot\LICENSE" -DestinationPath "$destination\WinPreserve.zip" -Force
