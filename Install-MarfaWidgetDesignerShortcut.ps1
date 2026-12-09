$ErrorActionPreference = 'Stop'
$RepoRoot = 'C:\tep\git\DevBridge'
$Runner = Join-Path $RepoRoot 'Run-MarfaWidgetDesigner.ps1'
$PowerShell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$Desktop = [Environment]::GetFolderPath('Desktop')
$ShortcutPath = Join-Path $Desktop 'Marfa Widget Designer.lnk'

if (-not (Test-Path $Runner)) { throw "Launcher script not found: $Runner" }

$WshShell = New-Object -ComObject WScript.Shell
$Shortcut = $WshShell.CreateShortcut($ShortcutPath)
$Shortcut.TargetPath = $PowerShell
$Shortcut.Arguments = '-NoLogo -NoProfile -ExecutionPolicy Bypass -NoExit -File "' + $Runner + '"'
$Shortcut.WorkingDirectory = $RepoRoot
$Shortcut.Description = 'Check Git, update source and build Marfa Widget Designer'
$Shortcut.IconLocation = "$PowerShell,0"
$Shortcut.Save()

Write-Host "Shortcut created: $ShortcutPath" -ForegroundColor Green
Write-Host 'Launch Marfa Widget Designer using this desktop shortcut.' -ForegroundColor Cyan
