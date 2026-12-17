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

$gradleHome = Join-Path $DevBridgeRoot "Gradle\android-5.1.1"
if (Test-Path -LiteralPath (Join-Path $gradleHome "bin\gradle.bat")) {
    $env:GRADLE_HOME = $gradleHome
    Write-Host "Gradle: $gradleHome"
} elseif (-not (Get-Command gradle -ErrorAction SilentlyContinue)) {
    Write-Warning "Gradle was not found in DevBridge\Gradle\android-5.1.1 or PATH. Configure Gradle 9.6+ before building."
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
