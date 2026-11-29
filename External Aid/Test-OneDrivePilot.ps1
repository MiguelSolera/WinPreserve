param([string] $Executable = (Join-Path $PSScriptRoot '..\dist\WinPreserve.exe'))

$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
Push-Location $project
try {
    python -c "import json,pathlib,jsonschema; root=pathlib.Path('External Aid'); s=json.loads((root/'WinPreserve.schema.v0.3.json').read_text(encoding='utf-8-sig')); p=json.loads((root/'WinPreserve.pilot.onedrive.v0.3.json').read_text(encoding='utf-8-sig')); jsonschema.Draft202012Validator.check_schema(s); jsonschema.Draft202012Validator(s,format_checker=jsonschema.Draft202012Validator.FORMAT_CHECKER).validate(p)"
    if ($LASTEXITCODE -ne 0) { throw 'Draft 2020-12 validation failed.' }
} finally { Pop-Location }

$assembly = [Reflection.Assembly]::LoadFile((Resolve-Path -LiteralPath $Executable).Path)
$pilot = $assembly.GetType('OneDrivePilot', $true)
$flags = [Reflection.BindingFlags]'Static,NonPublic'
$bind = $pilot.GetMethod('Bind', $flags)
$json = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'WinPreserve.pilot.onedrive.v0.3.json') -Raw -Encoding UTF8
if ($null -ne $bind.Invoke($null, @($json.Replace('"schema_version": "0.3"', '"schema_version": "0.2"')))) {
    throw 'Unexpected schema version was accepted.'
}
$injected = $json.Replace('"powershell": null', '"powershell": "throw ''Catalog text must never run''"')
if ($null -eq $bind.Invoke($null, @($injected))) { throw 'Reference text changed the metadata binding.' }
if ($null -ne $bind.Invoke($null, @($json.Replace('"rule_id": "onedrive-startup"', '"rule_id": "teams-startup"')))) {
    throw 'Mismatching implementation ID was accepted.'
}
$catalog = $assembly.GetType('OptimizationCatalog', $true)
$rule = $catalog.GetMethod('FindRule').Invoke($null, @('onedrive-startup'))
$entry = $pilot.GetMethod('Load').Invoke($null, @())
if ($null -eq $entry) { throw 'The compiled v0.3 resource did not bind.' }
$language = $assembly.GetType('Strings', $true).GetField('Language')
foreach ($locale in 'es', 'en') {
    $language.SetValue($null, $locale)
    if ($rule.DisplayTitle -cne $entry.name.$locale -or $rule.DisplayDescription -cne $entry.description.$locale) {
        throw "Catalog text was not displayed in $locale."
    }
}

# Compile the production startup code with disposable registry locations and controlled OS/file probes.
$testRoot = 'Software\WinPreserve.PilotTest.' + [guid]::NewGuid().ToString('N')
$source = Get-Content -LiteralPath (Join-Path $project 'StartupChanges.cs') -Raw -Encoding UTF8
$source = $source.Replace('internal static class StartupChanges', 'public static class StartupChanges').
    Replace('internal sealed class Observation', 'public sealed class Observation').
    Replace('Software\Microsoft\Windows\CurrentVersion\Run', "$testRoot\Run").
    Replace('Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run', "$testRoot\Approval").
    Replace('Software\WinPreserve\StartupBackup', "$testRoot\Legacy").
    Replace('Software\WinPreserve\StartupBaseline', "$testRoot\Baseline").
    Replace('Software\Policies\Microsoft\Windows\OneDrive', "$testRoot\WindowsPolicy").
    Replace('Software\Policies\Microsoft\OneDrive', "$testRoot\Policy").
    Replace('if (hive == RegistryHive.LocalMachine)', 'if (hive == RegistryHive.CurrentUser)').
    Replace('root.OpenSubKey(Run)', 'root.OpenSubKey(Run + "Machine")').
    Replace('IsInstalled(name)', 'PilotFixture.Installed').
    Replace('File.Exists(command.Substring(1, end - 1))', 'PilotFixture.TargetExists')
$source += @'

public static class PilotFixture
{
    public static int Build = 26200;
    public static bool Installed = true;
    public static bool TargetExists = true;
}
internal static class Scan
{
    public static string WindowsLabel(out int build) { build = PilotFixture.Build; return ""; }
}
'@
Add-Type -TypeDefinition $source -ReferencedAssemblies 'System.Web.Extensions.dll','System.Core.dll'
$registry = [Microsoft.Win32.Registry]::CurrentUser
$run = $null
$approval = $null
$policy = $null
try {
    $run = $registry.CreateSubKey("$testRoot\Run")
    $approval = $registry.CreateSubKey("$testRoot\Approval")
    $policy = $registry.CreateSubKey("$testRoot\Policy")
    $name = 'OneDrive'
    $command = '"%LOCALAPPDATA%\Microsoft\OneDrive\OneDrive.exe" /background'
    $raw = [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames
    $run.SetValue($name, $command, [Microsoft.Win32.RegistryValueKind]::ExpandString)
    $run.SetValue('Unrelated', 'keep')
    $enabled = [byte[]]@(2,0,0,0,0,0,0,0,0,0,0,0)
    $approval.SetValue($name, $enabled, [Microsoft.Win32.RegistryValueKind]::Binary)
    $initial = [StartupChanges]::Observe($name, $true)
    if (!$initial.Known -or !$initial.Recommended -or $initial.Changed) { throw 'Initial detection failed.' }

    [PilotFixture]::Build = 19045
    if ([StartupChanges]::Observe($name, $true).Known) { throw 'Windows 10 was accepted by the Windows 11 pilot.' }
    [PilotFixture]::Build = 26200
    [PilotFixture]::Installed = $false
    if ([StartupChanges]::Observe($name, $true).Known) { throw 'Missing client was accepted.' }
    [PilotFixture]::Installed = $true
    [PilotFixture]::TargetExists = $false
    if ([StartupChanges]::Observe($name, $true).Known) { throw 'Missing executable was accepted.' }
    [PilotFixture]::TargetExists = $true
    $approval.SetValue($name, [byte[]]@(7,0,0), [Microsoft.Win32.RegistryValueKind]::Binary)
    if ([StartupChanges]::Observe($name, $true).Known) { throw 'Unsupported data was accepted.' }
    $disabled = [byte[]]@(3,0,0,0,8,7,6,5,4,3,2,1)
    $approval.SetValue($name, $disabled, [Microsoft.Win32.RegistryValueKind]::Binary)
    $changed = [StartupChanges]::Observe($name, $true)
    if (!$changed.Known -or $changed.Recommended -or !$changed.Changed) { throw 'External change was missed.' }
    $policy.SetValue('DisablePersonalSync', 1)
    if ([StartupChanges]::Observe($name, $true).Known) { throw 'Managed setup was accepted.' }
    $blocked = $false
    try { [StartupChanges]::Restore($name) }
    catch { $blocked = $_.Exception.InnerException -is [InvalidOperationException] }
    if (!$blocked) { throw 'Restore was not blocked after policy changed.' }
    $policy.DeleteValue('DisablePersonalSync')
    [StartupChanges]::Restore($name)
    if (($approval.GetValue($name) -join ',') -ne ($enabled -join ',')) { throw 'Approval bytes were not restored.' }

    [StartupChanges]::Apply($name)
    $optimized = [StartupChanges]::Observe($name, $true)
    if ($null -ne $run.GetValue($name) -or !$optimized.Known -or $optimized.Recommended -or !$optimized.Changed) {
        throw 'Reversible optimization was not detected.'
    }
    [StartupChanges]::Restore($name)
    if ($run.GetValueKind($name) -ne 'ExpandString' -or $run.GetValue($name, $null, $raw) -cne $command -or
        [StartupChanges]::Observe($name, $false).Changed -or $run.GetValue('Unrelated') -ne 'keep') {
        throw 'Original value or unrelated data was not preserved.'
    }

    # A distinct test profile starts with both values absent.
    $baseline = $registry.OpenSubKey("$testRoot\Baseline", $true)
    try { $baseline.DeleteValue($name) } finally { $baseline.Dispose() }
    $run.DeleteValue($name)
    $approval.DeleteValue($name)
    if ([StartupChanges]::Observe($name, $true).Recommended) { throw 'Absent original was recommended.' }
    $run.SetValue($name, $command, [Microsoft.Win32.RegistryValueKind]::ExpandString)
    $approval.SetValue($name, $enabled, [Microsoft.Win32.RegistryValueKind]::Binary)
    [StartupChanges]::Restore($name)
    if ($null -ne $run.GetValue($name) -or $null -ne $approval.GetValue($name) -or
        [StartupChanges]::Observe($name, $false).Changed) { throw 'Original absence was not restored.' }
    'PASS: schema, binding, locales, incompatibility, indeterminate state, policy guard, and exact rollback.'
} finally {
    if ($policy) { $policy.Dispose() }
    if ($approval) { $approval.Dispose() }
    if ($run) { $run.Dispose() }
    $registry.DeleteSubKeyTree($testRoot, $false)
}
