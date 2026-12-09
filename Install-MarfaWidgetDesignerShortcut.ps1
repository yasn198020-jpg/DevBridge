$ErrorActionPreference = 'Stop'
$RepoRoot = 'C:\tep\git\DevBridge'
$Runner = Join-Path $RepoRoot 'Run-MarfaWidgetDesigner.ps1'
$PowerShell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$Desktop = [Environment]::GetFolderPath('Desktop')
$ShortcutPath = Join-Path $Desktop 'Marfa Widget Designer.lnk'
if (-not (Test-Path $Runner)) { throw "Не найден файл запуска: $Runner" }

$WshShell = New-Object -ComObject WScript.Shell
$Shortcut = $WshShell.CreateShortcut($ShortcutPath)
$Shortcut.TargetPath = $PowerShell
$Shortcut.Arguments = '-NoLogo -NoProfile -ExecutionPolicy Bypass -NoExit -File "' + $Runner + '"'
$Shortcut.WorkingDirectory = $RepoRoot
$Shortcut.Description = 'Проверка Git, обновление и сборка Marfa Widget Designer'
$Shortcut.IconLocation = "$PowerShell,0"
$Shortcut.Save()
Write-Host "Ярлык создан: $ShortcutPath" -ForegroundColor Green
Write-Host 'Теперь запускай Marfa Widget Designer этим ярлыком.' -ForegroundColor Cyan
