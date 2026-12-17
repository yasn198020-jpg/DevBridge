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
        throw "DevBridge.ps1 was not found. Specify its folder with -DevBridgeRoot."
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

Write-Host "=== Marfa TV Control: download project and connect to DevBridge ===" -ForegroundColor Cyan
Write-Host "Repository: $RepositoryUrl"
Write-Host "Branch:       $RepositoryBranch"
Write-Host "Folder:      $RepositoryPath"

if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
    throw "Git was not found in PATH. Install Git and try again."
}

if (-not (Test-Path -LiteralPath (Join-Path $RepositoryPath ".git"))) {
    if (Test-Path -LiteralPath $RepositoryPath) {
        $items = @(Get-ChildItem -LiteralPath $RepositoryPath -Force -ErrorAction SilentlyContinue)
        if ($items.Count -gt 0) {
            throw "The folder already exists and is not a Git clone: $RepositoryPath. Nothing was deleted."
        }
    } else {
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $RepositoryPath) | Out-Null
    }
    Write-Host "Cloning the full repository..." -ForegroundColor Yellow
    & git clone --single-branch --branch $RepositoryBranch $RepositoryUrl $RepositoryPath
    if ($LASTEXITCODE -ne 0) { throw "Failed to clone Marfa-Extensions." }
} else {
    $origin = (Invoke-Git $RepositoryPath @("remote", "get-url", "origin") | Select-Object -First 1).Trim()
    $normalizedOrigin = $origin.TrimEnd("/")
    $normalizedExpected = $RepositoryUrl.TrimEnd("/")
    if ($normalizedOrigin.EndsWith(".git")) { $normalizedOrigin = $normalizedOrigin.Substring(0, $normalizedOrigin.Length - 4) }
    if ($normalizedExpected.EndsWith(".git")) { $normalizedExpected = $normalizedExpected.Substring(0, $normalizedExpected.Length - 4) }
    if ($normalizedOrigin -ne $normalizedExpected) {
        throw "A different Git repository is already in this folder: $origin. No branch was changed."
    }
    $currentBranch = (Invoke-Git $RepositoryPath @("branch", "--show-current") | Select-Object -First 1).Trim()
    if ($currentBranch -ne $RepositoryBranch) {
        throw "The current branch is '$currentBranch', but '$RepositoryBranch' is required. DevBridge does not switch branches automatically."
    }
    $dirty = @(Invoke-Git $RepositoryPath @("status", "--porcelain") | Where-Object { $_.Trim() })
    if ($dirty.Count -gt 0) {
        throw "Marfa-Extensions has local changes. Commit or stash them first; this script will not overwrite them."
    }
    Write-Host "Repository already exists. Checking origin..." -ForegroundColor Yellow
    Invoke-Git $RepositoryPath @("fetch", "origin", $RepositoryBranch) | Out-Null
}

$TvProjectDir = Join-Path $RepositoryPath "extensions\tv-control"
$BuildScript = Join-Path $TvProjectDir "build.ps1"
if (-not (Test-Path -LiteralPath $BuildScript)) {
    throw "TV Control build script was not found: $BuildScript"
}

$configDir = Join-Path $DevBridgeRoot "config"
$projectsPath = Join-Path $configDir "projects.json"
$examplePath = Join-Path $configDir "projects.example.json"
if (-not (Test-Path -LiteralPath $projectsPath)) {
    if (-not (Test-Path -LiteralPath $examplePath)) {
        throw "DevBridge config/projects.example.json template was not found."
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
    throw "Multiple projects named '$ProjectName' were found in config/projects.json. Resolve duplicates manually."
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
Write-Host "Project registered in DevBridge." -ForegroundColor Green

function Test-GradleHome([string]$Path) {
    if ([string]::IsNullOrWhiteSpace($Path)) { return $false }
    return (Test-Path -LiteralPath (Join-Path $Path "bin\gradle.bat"))
}

function Get-GradleVersion([string]$Path) {
    $leaf = Split-Path -Leaf $Path
    $match = [regex]::Match($leaf, '^gradle-(\d+(?:\.\d+)+)$')
    if (-not $match.Success) { return $null }
    try { return [version]$match.Groups[1].Value } catch { return $null }
}

$gradleCandidates = @()
if (Test-GradleHome $env:GRADLE_HOME) { $gradleCandidates += $env:GRADLE_HOME }

$devBridgeGradle = Join-Path $DevBridgeRoot "Gradle\android-5.1.1"
if (Test-GradleHome $devBridgeGradle) { $gradleCandidates += $devBridgeGradle }

$gradleCommand = Get-Command gradle -ErrorAction SilentlyContinue
if ($gradleCommand -and $gradleCommand.Source) {
    $commandHome = Split-Path -Parent (Split-Path -Parent $gradleCommand.Source)
    if (Test-GradleHome $commandHome) { $gradleCandidates += $commandHome }
}

$gradleCacheRoots = @()
if ($env:GRADLE_USER_HOME) { $gradleCacheRoots += (Join-Path $env:GRADLE_USER_HOME "wrapper\dists") }
if ($env:USERPROFILE) { $gradleCacheRoots += (Join-Path $env:USERPROFILE ".gradle\wrapper\dists") }

foreach ($cacheRoot in ($gradleCacheRoots | Select-Object -Unique)) {
    if (Test-Path -LiteralPath $cacheRoot) {
        Get-ChildItem -LiteralPath $cacheRoot -Directory -ErrorAction SilentlyContinue |
            ForEach-Object {
                Get-ChildItem -LiteralPath $_.FullName -Directory -ErrorAction SilentlyContinue |
                    ForEach-Object {
                        if (Test-GradleHome $_.FullName) { $gradleCandidates += $_.FullName }
                    }
            }
    }
}

$selectedGradle = $null
foreach ($candidate in ($gradleCandidates | Select-Object -Unique)) {
    $version = Get-GradleVersion $candidate
    if ($version -and $version -ge [version]"9.6" -and
        (-not $selectedGradle -or $version -gt $selectedGradle.Version)) {
        $selectedGradle = [pscustomobject]@{ Path = $candidate; Version = $version }
    }
}

if ($selectedGradle) {
    $env:GRADLE_HOME = $selectedGradle.Path
    Write-Host ("Gradle {0}: {1}" -f $selectedGradle.Version, $selectedGradle.Path) -ForegroundColor Green
} else {
    Write-Warning "Gradle 9.6 or newer was not found. Configure Gradle before building."
}

if ($NoLaunch) {
    Write-Host "Done. Project downloaded and registered; DevBridge launch skipped." -ForegroundColor Green
    exit 0
}

$devBridgeScript = Join-Path $DevBridgeRoot "DevBridge.ps1"
if (-not (Test-Path -LiteralPath $devBridgeScript)) {
    throw "DevBridge.ps1 was not found in $DevBridgeRoot"
}

Write-Host "Starting DevBridge for project '$ProjectName'..." -ForegroundColor Cyan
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
Write-Host "DevBridge started. It will monitor origin/$RepositoryBranch and build the project after new commits." -ForegroundColor Green
)
    if (-not $match.Success) { return $null }
    try { return [version]$match.Groups[1].Value } catch { return $null }
}

$gradleCandidates = @()
if (Test-GradleHome $env:GRADLE_HOME) {
    $gradleCandidates += $env:GRADLE_HOME
}
$devBridgeGradle = Join-Path $DevBridgeRoot "Gradle\android-5.1.1"
if (Test-GradleHome $devBridgeGradle) {
    $gradleCandidates += $devBridgeGradle
}

$gradleCommand = Get-Command gradle -ErrorAction SilentlyContinue
if ($gradleCommand -and $gradleCommand.Source) {
    $commandHome = Split-Path -Parent (Split-Path -Parent $gradleCommand.Source)
    if (Test-GradleHome $commandHome) { $gradleCandidates += $commandHome }
}

$gradleCacheRoots = @()
if ($env:GRADLE_USER_HOME) {
    $gradleCacheRoots += (Join-Path $env:GRADLE_USER_HOME "wrapper\dists")
}
if ($env:USERPROFILE) {
    $gradleCacheRoots += (Join-Path $env:USERPROFILE ".gradle\wrapper\dists")
}
foreach ($cacheRoot in ($gradleCacheRoots | Select-Object -Unique)) {
    if (Test-Path -LiteralPath $cacheRoot) {
        Get-ChildItem -LiteralPath $cacheRoot -Directory -ErrorAction SilentlyContinue |
            ForEach-Object {
                Get-ChildItem -LiteralPath $_.FullName -Directory -ErrorAction SilentlyContinue |
                    ForEach-Object {
                        if (Test-GradleHome $_.FullName) { $gradleCandidates += $_.FullName }
                    }
            }
    }
}

$selectedGradle = $null
foreach ($candidate in ($gradleCandidates | Select-Object -Unique)) {
    $version = Get-GradleVersion $candidate
    if ($version -and $version -ge [version]"9.6" -and
        (-not $selectedGradle -or $version -gt $selectedGradle.Version)) {
        $selectedGradle = [pscustomobject]@{ Path = $candidate; Version = $version }
    }
}

if ($selectedGradle) {
    $env:GRADLE_HOME = $selectedGradle.Path
    Write-Host ("Gradle {0}: {1}" -f $selectedGradle.Version, $selectedGradle.Path) -ForegroundColor Green
} else {
    Write-Warning "Gradle 9.6 or newer was not found. The build script will not be able to run until Gradle is configured."
}

if ($NoLaunch) {
    Write-Host "Done. Project downloaded and registered; DevBridge launch skipped." -ForegroundColor Green
    exit 0
}

$devBridgeScript = Join-Path $DevBridgeRoot "DevBridge.ps1"
if (-not (Test-Path -LiteralPath $devBridgeScript)) {
    throw "DevBridge.ps1 was not found in $DevBridgeRoot"
}

Write-Host "Starting DevBridge for project '$ProjectName'..." -ForegroundColor Cyan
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
Write-Host "DevBridge started. It will monitor origin/$RepositoryBranch and build the project after new commits." -ForegroundColor Green
