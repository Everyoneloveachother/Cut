# Installs Cut for the current user (no admin needed) and adds it to the Start menu,
# so Win, then "c", then Enter opens it.
#   .\install.ps1              install or update
#   .\install.ps1 -Uninstall   remove the app and its Start menu entry (keeps your settings)
param([switch]$Uninstall)

$ErrorActionPreference = 'Stop'
$programs = Join-Path $env:LOCALAPPDATA 'Programs'
$startMenu = [Environment]::GetFolderPath('Programs')
$dir = Join-Path $programs 'Cut'
$target = Join-Path $dir 'Cut.exe'
$shortcut = Join-Path $startMenu 'Cut.lnk'

# Until 2026-12-05 the app was called Capture. Installing replaces that copy (see the end of this script).
$oldDir = Join-Path $programs 'Capture'
$oldTarget = Join-Path $oldDir 'Capture.exe'
$oldShortcut = Join-Path $startMenu 'Capture.lnk'

# Close a running copy so the file can be replaced.
function Stop-App([string]$Name, [string]$Path) {
    Get-Process -Name $Name -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -eq $Path } |
        ForEach-Object { $_.CloseMainWindow() | Out-Null; if (-not $_.WaitForExit(3000)) { $_.Kill() } }
}
Stop-App 'Cut' $target

if ($Uninstall) {
    if (Test-Path $shortcut) { Remove-Item $shortcut -Force }
    if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }
    Write-Output "Cut removed."
    return
}

$source = Join-Path $PSScriptRoot 'bin\Cut.exe'
if (-not (Test-Path $source)) { throw "Build first: .\build.ps1" }

New-Item -ItemType Directory -Force $dir | Out-Null
Copy-Item $source $target -Force

$shell = New-Object -ComObject WScript.Shell
$link = $shell.CreateShortcut($shortcut)
$link.TargetPath = $target
$link.WorkingDirectory = $dir
$link.IconLocation = "$target,0"
$link.Description = 'Capture a part of your screen'
$link.Save()

Write-Output "Installed $target"
Write-Output "Start menu entry: $shortcut"

# Old name: carry the settings over, then remove the old copy and its Start menu entry.
# Only the app's own exe and a shortcut pointing at it are removed.
$oldSettings = Join-Path $env:APPDATA 'Capture'
$newSettings = Join-Path $env:APPDATA 'Cut'
if ((Test-Path $oldSettings) -and -not (Test-Path $newSettings)) {
    Move-Item $oldSettings $newSettings
    Write-Output "Settings moved to $newSettings"
}
if (Test-Path $oldShortcut) {
    if ($shell.CreateShortcut($oldShortcut).TargetPath -eq $oldTarget) {
        Remove-Item $oldShortcut -Force
        Write-Output "Removed old Start menu entry: $oldShortcut"
    }
}
if (Test-Path $oldTarget) {
    Stop-App 'Capture' $oldTarget
    Remove-Item $oldTarget -Force
    if (-not (Get-ChildItem -LiteralPath $oldDir -Force)) { Remove-Item $oldDir -Force }
    Write-Output "Removed old copy: $oldTarget"
}
