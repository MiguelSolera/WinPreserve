$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$destination = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Path $destination -Force | Out-Null

$compilerArgs = @(
    '/nologo', '/target:winexe', '/optimize+', '/codepage:65001'
    "/out:$destination\WinPreserve.exe"
    "/reference:$framework\System.Xaml.dll"
    "/reference:$framework\System.Net.Http.dll"
    "/reference:$framework\System.Web.Extensions.dll"
    "/reference:$framework\WPF\WindowsBase.dll"
    "/reference:$framework\WPF\PresentationCore.dll"
    "/reference:$framework\WPF\PresentationFramework.dll"
    "/reference:$framework\WPF\UIAutomationClient.dll"
    "/reference:$framework\WPF\UIAutomationTypes.dll"
    "/resource:$PSScriptRoot\windows-settings.json,windows-settings.json"
    "$PSScriptRoot\VisualShell.cs"
    "$PSScriptRoot\WinPreserveTheme.cs"
    "$PSScriptRoot\FeatureNews.cs"
    "$PSScriptRoot\Modules.cs"
    "$PSScriptRoot\Scan.cs"
    "$PSScriptRoot\VisualOptimizationPanel.cs"
    "$PSScriptRoot\GuidedOptimization.cs"
    "$PSScriptRoot\SettingsHistory.cs"
    "$PSScriptRoot\VisualOptimizationOptions.cs"
    "$PSScriptRoot\VisualOptimizationDescriptions.cs"
    "$PSScriptRoot\VisualOptimizationCharts.cs"
    "$PSScriptRoot\OptimizationMetrics.cs"
    "$PSScriptRoot\OptimizationAnalysis.cs"
    "$PSScriptRoot\OptimizationScreenReader.cs"
    "$PSScriptRoot\Strings.cs"
    "$PSScriptRoot\RegionFlag.cs"
)
& "$framework\csc.exe" @compilerArgs
if ($LASTEXITCODE -ne 0) { throw 'WinPreserve compilation failed.' }
Compress-Archive -LiteralPath "$destination\WinPreserve.exe", "$PSScriptRoot\LICENSE" -DestinationPath "$destination\WinPreserve.zip" -Force
