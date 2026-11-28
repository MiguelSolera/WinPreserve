$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$destination = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Path $destination -Force | Out-Null

$compilerArgs = @(
    '/nologo', '/target:winexe', '/optimize+', '/codepage:65001'
    "/out:$destination\WinPreserve.exe"
    "/reference:$framework\System.Xaml.dll"
    "/reference:$framework\WPF\WindowsBase.dll"
    "/reference:$framework\WPF\PresentationCore.dll"
    "/reference:$framework\WPF\PresentationFramework.dll"
    "$PSScriptRoot\Program.cs"
    "$PSScriptRoot\Scan.cs"
    "$PSScriptRoot\Modules.cs"
    "$PSScriptRoot\Strings.cs"
    "$PSScriptRoot\RegionFlag.cs"
)
& "$framework\csc.exe" @compilerArgs
if ($LASTEXITCODE -ne 0) { throw 'WinPreserve compilation failed.' }
Compress-Archive -LiteralPath "$destination\WinPreserve.exe", "$PSScriptRoot\Install.cmd", "$PSScriptRoot\LICENSE" -DestinationPath "$destination\WinPreserve.zip" -Force
