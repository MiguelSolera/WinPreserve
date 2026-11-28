@echo off
setlocal
set "WINPRESERVE_SOURCE=%~dp0WinPreserve.exe"
powershell.exe -NoProfile -Command "$ErrorActionPreference = 'Stop'; $dir = Join-Path $env:LOCALAPPDATA 'Programs\WinPreserve'; $programs = [Environment]::GetFolderPath('Programs'); New-Item -ItemType Directory -Path $dir -Force | Out-Null; $target = Join-Path $dir 'WinPreserve.exe'; Copy-Item -LiteralPath $env:WINPRESERVE_SOURCE -Destination $target -Force; $shell = New-Object -ComObject WScript.Shell; $shortcut = $shell.CreateShortcut((Join-Path $programs 'WinPreserve.lnk')); $shortcut.TargetPath = $target; $shortcut.Save(); Start-Process -FilePath $target"
if errorlevel 1 pause
