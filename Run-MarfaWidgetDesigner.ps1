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
    Write-Log "ERROR: $Message" 'Red'
    Write-Log 'This window will remain open. Fix the issue and run the shortcut again.' 'Yellow'
    throw $Message
}

Clear-Host
Write-Host '============================================' -ForegroundColor Cyan
Write-Host '       MARFA WIDGET DESIGNER - LAUNCH' -ForegroundColor Cyan
Write-Host '============================================' -ForegroundColor Cyan
Write-Log 'Step 1/4. Checking local project.' 'Cyan'
if (-not (Test-Path $RepoRoot)) { Stop-WithError "Repository folder not found: $RepoRoot" }
if (-not (Test-Path $Project)) { Stop-WithError "Project file not found: $Project" }

Push-Location $RepoRoot
try {
    $gitRoot = (& git rev-parse --show-toplevel 2>&1 | Out-String).Trim()
    if ($LASTEXITCODE -ne 0 -or -not $gitRoot) { Stop-WithError 'Folder is not a Git repository.' }
    $currentBranch = (& git branch --show-current 2>&1 | Out-String).Trim()
    if ($LASTEXITCODE -ne 0) { Stop-WithError 'Could not determine current Git branch.' }
    Write-Log "Текущая ветка: $currentBranch"
    if ($currentBranch -ne $Branch) {
        Stop-WithError "Wrong branch '$currentBranch'. Expected '$Branch'. Automatic switching is disabled."
    }

    $status = @(& git status --porcelain 2>&1)
    if ($LASTEXITCODE -ne 0) { Stop-WithError 'Could not inspect working tree status.' }
    if ($status.Count -gt 0) {
        Write-Log 'Local changes detected:' 'Yellow'
        $status | ForEach-Object { Write-Host "  $_" -ForegroundColor Yellow }
        Stop-WithError 'Working tree is not clean. Update stopped; local files were not overwritten.'
    }

    Write-Log 'Step 2/4. Checking GitHub updates.' 'Cyan'
    Write-Log "Fetching origin/$Branch ..."
    & git fetch origin $Branch
    if ($LASTEXITCODE -ne 0) { Stop-WithError 'Git fetch failed. Check internet access and GitHub permissions.' }

    $behindText = (& git rev-list --count "HEAD..origin/$Branch" 2>&1 | Out-String).Trim()
    if ($LASTEXITCODE -ne 0) { Stop-WithError 'Could not compare local and remote branches.' }
    $aheadText = (& git rev-list --count "origin/$Branch..HEAD" 2>&1 | Out-String).Trim()
    if ($LASTEXITCODE -ne 0) { Stop-WithError 'Could not compare local and remote branches.' }
    $behind = [int]$behindText
    $ahead = [int]$aheadText
    $updated = $false

    if ($behind -gt 0 -and $ahead -gt 0) {
        Stop-WithError "Branches diverged: local is ahead by $ahead commit(s), remote is ahead by $behind. Manual review required."
    } elseif ($behind -gt 0) {
        Write-Log "New commits found: $behind. Updating project..." 'Yellow'
        & git merge --ff-only "origin/$Branch"
        if ($LASTEXITCODE -ne 0) { Stop-WithError 'Could not safely apply Git updates.' }
        $updated = $true
        Write-Log 'Source updated successfully.' 'Green'
    } else {
        Write-Log 'No new commits. Source is up to date.' 'Green'
    }

    $needBuild = $updated -or -not (Test-Path $Exe)
    if ($needBuild) {
        Write-Log 'Step 3/4. Building Marfa Widget Designer (Release).' 'Cyan'
        Write-Log 'Starting dotnet build. Build output follows.'
        & dotnet build $Project --configuration Release
        if ($LASTEXITCODE -ne 0) { Stop-WithError "Build failed with exit code $LASTEXITCODE. Application will not start." }
        if (-not (Test-Path $Exe)) { Stop-WithError "Build reported success, but EXE was not found: $Exe" }
        Write-Log 'Build completed successfully.' 'Green'
    } else {
        Write-Log 'No rebuild needed: Git is unchanged and the EXE already exists.' 'Green'
    }

    Write-Log 'Step 4/4. Starting application.' 'Cyan'
    Write-Log "Файл: $Exe"
    Start-Process -FilePath $Exe -WorkingDirectory (Split-Path $Exe)
    Write-Log 'Marfa Widget Designer started.' 'Green'
} finally {
    Pop-Location
}
Write-Host ''
Write-Host "Журнал запуска: $LogFile" -ForegroundColor DarkGray
Write-Host 'You can close this window after the application starts.' -ForegroundColor DarkGray
