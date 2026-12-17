[CmdletBinding()]
param(
    [string]$RepositoryPath = "I:\tep\git\Marfa-Extensions",
    [string]$DevBridgeRoot = "",
    [switch]$NoLaunch
)

$ErrorActionPreference = "Stop"
$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)
try { [Console]::OutputEncoding = $Utf8NoBom } catch {}
$OutputEncoding = $Utf8NoBom

$ScriptDirectory = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $DevBridgeRoot) {
    if (Test-Path -LiteralPath (Join-Path $ScriptDirectory "DevBridge.ps1")) {
        $DevBridgeRoot = $ScriptDirectory
    } elseif (Test-Path -LiteralPath "C:\tep\git\DevBridge\DevBridge.ps1") {
        $DevBridgeRoot = "C:\tep\git\DevBridge"
    } else {
        throw "Не найден DevBridge.ps1. Укажи каталог параметром -DevBridgeRoot."
    }
}
$DevBridgeRoot = [IO.Path]::GetFullPath($DevBridgeRoot)
$RepositoryUrl = "https://github.com/yasn198020-jpg/Marfa-Extensions.git"
$RepositoryBranch = "feature/tv-control-discovery"
$ProjectName = "Marfa TV Control"
$RepositoryPath = [IO.Path]::GetFullPath($RepositoryPath)

function Invoke-Git([string]$WorkingDirectory, [string[]]$Arguments) {
    $previous = $ErrorActionPreference
    try {
        $ErrorActionPreference = "Continue"
        $output = & git -C $WorkingDirectory @Arguments 2>&1
        $code = $LASTEXITCODE
    } finally { $ErrorActionPreference = $previous }
    if ($code -ne 0) {
        throw ("git {0} failed (exit {1}): {2}" -f ($Arguments -join " "), $code, ($output -join [Environment]::NewLine))
    }
    return @($output)
}

Write-Host "=== Marfa TV Control: загрузка проекта и подключение к DevBridge ===" -ForegroundColor Cyan
Write-Host "Репозиторий: $RepositoryUrl"
Write-Host "Ветка:       $RepositoryBranch"
Write-Host "Каталог:     $RepositoryPath"

if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
    throw "Git не найден в PATH. Установи Git и повтори запуск."
}

if (-not (Test-Path -LiteralPath (Join-Path $RepositoryPath ".git"))) {
    if (Test-Path -LiteralPath $RepositoryPath) {
        $items = @(Get-ChildItem -LiteralPath $RepositoryPath -Force -ErrorAction SilentlyContinue)
        if ($items.Count -gt 0) {
            throw "Каталог уже существует и не является клоном Git: $RepositoryPath. Ничего не удалял."
        }
    } else {
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $RepositoryPath) | Out-Null
    }
    Write-Host "Скачиваю полный репозиторий..." -ForegroundColor Yellow
    & git clone --single-branch --branch $RepositoryBranch $RepositoryUrl $RepositoryPath
    if ($LASTEXITCODE -ne 0) { throw "Не удалось клонировать Marfa-Extensions." }
} else {
    $origin = (Invoke-Git $RepositoryPath @("remote", "get-url", "origin") | Select-Object -First 1).Trim()
    $normalizedOrigin = $origin.TrimEnd("/")
    $normalizedExpected = $RepositoryUrl.TrimEnd("/")
    if ($normalizedOrigin.EndsWith(".git")) { $normalizedOrigin = $normalizedOrigin.Substring(0, $normalizedOrigin.Length - 4) }
    if ($normalizedExpected.EndsWith(".git")) { $normalizedExpected = $normalizedExpected.Substring(0, $normalizedExpected.Length - 4) }
    if ($normalizedOrigin -ne $normalizedExpected) {
        throw "В каталоге уже другой Git-репозиторий: $origin. Ничего не переключал."
    }
    $currentBranch = (Invoke-Git $RepositoryPath @("branch", "--show-current") | Select-Object -First 1).Trim()
    if ($currentBranch -ne $RepositoryBranch) {
        throw "В каталоге выбрана ветка '$currentBranch', а нужна '$RepositoryBranch'. DevBridge не переключает ветки автоматически."
    }
    $dirty = @(Invoke-Git $RepositoryPath @("status", "--porcelain") | Where-Object { $_.Trim() })
    if ($dirty.Count -gt 0) {
        throw "В Marfa-Extensions есть локальные изменения. Сначала сохрани или убери их; скрипт ничего не перезаписывает."
    }
    Write-Host "Репозиторий уже скачан. Проверяю подключение к origin..." -ForegroundColor Yellow
    Invoke-Git $RepositoryPath @("fetch", "origin", $RepositoryBranch) | Out-Null
}

$TvProjectDir = Join-Path $RepositoryPath "extensions\tv-control"
$BuildScript = Join-Path $TvProjectDir "build.ps1"
if (-not (Test-Path -LiteralPath $BuildScript)) {
    throw "Не найден скрипт сборки TV Control: $BuildScript"
}

$configDir = Join-Path $DevBridgeRoot "config"
$projectsPath = Join-Path $configDir "projects.json"
$examplePath = Join-Path $configDir "projects.example.json"
if (-not (Test-Path -LiteralPath $projectsPath)) {
    if (-not (Test-Path -LiteralPath $examplePath)) {
        throw "Не найден шаблон DevBridge config/projects.example.json."
    }
    Copy-Item -LiteralPath $examplePath -Destination $projectsPath
}

$config = Get-Content -LiteralPath $projectsPath -Raw -Encoding UTF8 | ConvertFrom-Json
if ($null -eq $config.projects) { $config | Add-Member -NotePropertyName projects -NotePropertyValue @() }
$project = [pscustomobject]@{
    name = $ProjectName
    repository = $RepositoryPath
    branch = $RepositoryBranch
    buildCommand = "powershell.exe"
    buildArguments = @(
        "-NoProfile",
        "-ExecutionPolicy",
        "Bypass",
        "-File",
        "extensions\tv-control\build.ps1"
    )
    workingDirectory = "."
    enabled = $false
}

$existing = @($config.projects | Where-Object { $_.name -eq $ProjectName })
if ($existing.Count -gt 1) {
    throw "В config/projects.json найдено несколько проектов с именем '$ProjectName'. Исправь дубликаты вручную."
}
if ($existing.Count -eq 1) {
    $index = [Array]::IndexOf([object[]]$config.projects, $existing[0])
    $projects = @($config.projects)
    $projects[$index] = $project
    $config.projects = $projects
} else {
    $config.projects = @($config.projects) + @($project)
}

$config | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $projectsPath -Encoding UTF8
Write-Host "Проект зарегистрирован в DevBridge." -ForegroundColor Green

$gradleHome = Join-Path $DevBridgeRoot "Gradle\android-5.1.1"
if (Test-Path -LiteralPath (Join-Path $gradleHome "bin\gradle.bat")) {
    $env:GRADLE_HOME = $gradleHome
    Write-Host "Gradle: $gradleHome"
} elseif (-not (Get-Command gradle -ErrorAction SilentlyContinue)) {
    Write-Warning "Gradle не найден ни в DevBridge\Gradle\android-5.1.1, ни в PATH. Перед сборкой потребуется настроить Gradle 9.6+."
}

if ($NoLaunch) {
    Write-Host "Готово. Проект скачан и зарегистрирован; запуск DevBridge пропущен." -ForegroundColor Green
    exit 0
}

$devBridgeScript = Join-Path $DevBridgeRoot "DevBridge.ps1"
if (-not (Test-Path -LiteralPath $devBridgeScript)) {
    throw "Не найден DevBridge.ps1 в $DevBridgeRoot"
}

Write-Host "Запускаю DevBridge для проекта '$ProjectName'..." -ForegroundColor Cyan
$arguments = @(
    "-NoProfile",
    "-ExecutionPolicy",
    "Bypass",
    "-File",
    $devBridgeScript,
    "-Project",
    $ProjectName
)
Start-Process -FilePath "powershell.exe" -ArgumentList $arguments -WorkingDirectory $DevBridgeRoot
Write-Host "DevBridge запущен. Он будет отслеживать origin/$RepositoryBranch и собирать проект после новых коммитов." -ForegroundColor Green
