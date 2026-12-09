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
    Write-Log "Current branch: $currentBranch"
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

    Write-Log 'Step 3/4. Building Marfa Widget Designer (Release).' 'Cyan'
    Write-Log 'Running an incremental build on every launch to ensure the EXE matches the current source.'
    & dotnet build $Project --configuration Release
    if ($LASTEXITCODE -ne 0) { Stop-WithError "Build failed with exit code $LASTEXITCODE. Application will not start." }
    if (-not (Test-Path $Exe)) { Stop-WithError "Build reported success, but EXE was not found: $Exe" }
    Write-Log 'Build completed successfully.' 'Green'

    Write-Log 'Step 4/4. Starting application.' 'Cyan'
    Write-Log "Executable: $Exe"
    try {
        $appProcess = Start-Process -FilePath $Exe -WorkingDirectory (Split-Path $Exe) -PassThru -ErrorAction Stop
    } catch {
        Stop-WithError "Windows could not start the application: $($_.Exception.Message)"
    }

    Write-Log "Application process created. PID: $($appProcess.Id)"
    $windowFound = $false
    for ($attempt = 1; $attempt -le 20; $attempt++) {
        Start-Sleep -Milliseconds 500
        $appProcess.Refresh()
        if ($appProcess.HasExited) {
            $exitCode = $appProcess.ExitCode
            Stop-WithError "Application exited before its window appeared. Exit code: $exitCode. Check Windows Event Viewer for the .NET Runtime or Application Error entry."
        }
        if ($appProcess.MainWindowHandle -ne 0) {
            $windowFound = $true
            break
        }
    }

    if (-not $windowFound) {
        Stop-WithError "Application process $($appProcess.Id) is still running, but Windows reports no main window after 10 seconds. The application may be blocked during startup or its window may not have been created."
    }

    Write-Log "Marfa Widget Designer window detected. PID: $($appProcess.Id)" 'Green'
} finally {
    Pop-Location
}
Write-Host ''
Write-Host "Launch log: $LogFile" -ForegroundColor DarkGray
Write-Host 'You can close this window after the application starts.' -ForegroundColor DarkGray
