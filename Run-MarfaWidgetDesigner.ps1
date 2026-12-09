$ErrorActionPreference = 'Stop'
$RepoRoot = 'C:\tep\git\DevBridge'
$Branch = 'feature/marfa-widget-designer'
$Project = Join-Path $RepoRoot 'MarfaWidgetDesigner\MarfaWidgetDesigner.csproj'
$Exe = Join-Path $RepoRoot 'MarfaWidgetDesigner\bin\Release\net8.0-windows\MarfaWidgetDesigner.exe'
$LogDir = Join-Path $RepoRoot 'logs'
$LogFile = Join-Path $LogDir 'marfa-widget-designer-launch.log'
if (-not (Test-Path $LogDir)) { New-Item -ItemType Directory -Path $LogDir -Force | Out-Null }

function Write-Log {
    param([string]$Message, [string]$Color = 'Gray')
    $line = "[$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')] $Message"
    Write-Host $line -ForegroundColor $Color
    Add-Content -LiteralPath $LogFile -Value $line -Encoding UTF8
}
function Stop-WithError {
    param([string]$Message)
    Write-Log "ОШИБКА: $Message" 'Red'
    Write-Log 'Окно оставлено открытым. Исправь проблему и запусти ярлык ещё раз.' 'Yellow'
    throw $Message
}

Clear-Host
Write-Host '============================================' -ForegroundColor Cyan
Write-Host '       MARFA WIDGET DESIGNER — ЗАПУСК' -ForegroundColor Cyan
Write-Host '============================================' -ForegroundColor Cyan
Write-Log 'Этап 1/4. Проверка локального проекта.' 'Cyan'
if (-not (Test-Path $RepoRoot)) { Stop-WithError "Не найдена папка репозитория: $RepoRoot" }
if (-not (Test-Path $Project)) { Stop-WithError "Не найден проект: $Project" }

Push-Location $RepoRoot
try {
    $gitRoot = (& git rev-parse --show-toplevel 2>&1 | Out-String).Trim()
    if ($LASTEXITCODE -ne 0 -or -not $gitRoot) { Stop-WithError 'Папка не является Git-репозиторием.' }
    $currentBranch = (& git branch --show-current 2>&1 | Out-String).Trim()
    if ($LASTEXITCODE -ne 0) { Stop-WithError 'Не удалось определить текущую ветку Git.' }
    Write-Log "Текущая ветка: $currentBranch"
    if ($currentBranch -ne $Branch) {
        Stop-WithError "Открыта ветка '$currentBranch', а требуется '$Branch'. Автоматическое переключение отключено."
    }

    $status = @(& git status --porcelain 2>&1)
    if ($LASTEXITCODE -ne 0) { Stop-WithError 'Не удалось проверить состояние рабочей копии.' }
    if ($status.Count -gt 0) {
        Write-Log 'Найдены локальные изменения:' 'Yellow'
        $status | ForEach-Object { Write-Host "  $_" -ForegroundColor Yellow }
        Stop-WithError 'Рабочая копия не чистая. Обновление остановлено; локальные файлы не перезаписываются.'
    }

    Write-Log 'Этап 2/4. Проверка обновлений на GitHub.' 'Cyan'
    Write-Log "Получаю состояние origin/$Branch ..."
    & git fetch origin $Branch
    if ($LASTEXITCODE -ne 0) { Stop-WithError 'Git fetch завершился с ошибкой. Проверь интернет и доступ к GitHub.' }

    $behindText = (& git rev-list --count "HEAD..origin/$Branch" 2>&1 | Out-String).Trim()
    if ($LASTEXITCODE -ne 0) { Stop-WithError 'Не удалось сравнить локальную и удалённую ветки.' }
    $aheadText = (& git rev-list --count "origin/$Branch..HEAD" 2>&1 | Out-String).Trim()
    if ($LASTEXITCODE -ne 0) { Stop-WithError 'Не удалось сравнить локальную и удалённую ветки.' }
    $behind = [int]$behindText
    $ahead = [int]$aheadText
    $updated = $false

    if ($behind -gt 0 -and $ahead -gt 0) {
        Stop-WithError "Ветки разошлись: локально впереди $ahead коммит(ов), на GitHub впереди $behind. Нужна ручная проверка."
    } elseif ($behind -gt 0) {
        Write-Log "Найдено новых коммитов: $behind. Обновляю проект..." 'Yellow'
        & git merge --ff-only "origin/$Branch"
        if ($LASTEXITCODE -ne 0) { Stop-WithError 'Не удалось безопасно применить обновления Git.' }
        $updated = $true
        Write-Log 'Исходники успешно обновлены.' 'Green'
    } else {
        Write-Log 'Новых коммитов нет. Исходники актуальны.' 'Green'
    }

    $needBuild = $updated -or -not (Test-Path $Exe)
    if ($needBuild) {
        Write-Log 'Этап 3/4. Сборка Marfa Widget Designer (Release).' 'Cyan'
        Write-Log 'Запускаю dotnet build. Вывод сборки будет показан ниже.'
        & dotnet build $Project --configuration Release
        if ($LASTEXITCODE -ne 0) { Stop-WithError "Сборка завершилась с кодом $LASTEXITCODE. Программа не будет запущена." }
        if (-not (Test-Path $Exe)) { Stop-WithError "Сборка завершилась без ошибки, но EXE не найден: $Exe" }
        Write-Log 'Сборка успешно завершена.' 'Green'
    } else {
        Write-Log 'Пересборка не требуется: Git не изменился, готовый EXE уже существует.' 'Green'
    }

    Write-Log 'Этап 4/4. Запуск приложения.' 'Cyan'
    Write-Log "Файл: $Exe"
    Start-Process -FilePath $Exe -WorkingDirectory (Split-Path $Exe)
    Write-Log 'Marfa Widget Designer запущен.' 'Green'
} finally {
    Pop-Location
}
Write-Host ''
Write-Host "Журнал запуска: $LogFile" -ForegroundColor DarkGray
Write-Host 'Это окно можно закрыть после запуска программы.' -ForegroundColor DarkGray
