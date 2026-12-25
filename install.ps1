# Installs Cut for the current user (no admin needed) and adds it to the Start menu,
# so Win, then "c", then Enter opens it.
#   .\install.ps1              install or update
#   .\install.ps1 -Uninstall   removes Cut, its shortcut and viewer registration (keeps tabs and settings)
param([switch]$Uninstall)

$ErrorActionPreference = 'Stop'
$programs = Join-Path $env:LOCALAPPDATA 'Programs'
$startMenu = [Environment]::GetFolderPath('Programs')
$dir = Join-Path $programs 'Cut'
$target = Join-Path $dir 'Cut.exe'
$shortcut = Join-Path $startMenu 'Cut.lnk'

# Never force-terminate an editor that may still be writing its open tabs.
$running = Get-Process -Name Cut -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $target }
if ($running) { throw 'Close Cut so it can save your tabs, then try again.' }

if ($Uninstall) {
    if (Test-Path -LiteralPath $target) {
        $unregister = Start-Process -FilePath $target -ArgumentList '--unregister-viewer' -WindowStyle Hidden -Wait -PassThru
        if ($unregister.ExitCode -ne 0) { throw 'Could not unregister Cut.' }
        Remove-Item -LiteralPath $target -Force
    }
    if (Test-Path -LiteralPath $shortcut) {
        $shell = New-Object -ComObject WScript.Shell
        if ($shell.CreateShortcut($shortcut).TargetPath -eq $target) { Remove-Item -LiteralPath $shortcut -Force }
    }
    if ((Test-Path -LiteralPath $dir) -and !(Get-ChildItem -LiteralPath $dir -Force)) { Remove-Item -LiteralPath $dir }
    Write-Output 'Cut removed. Open tabs and settings were kept.'
    return
}

$source = Join-Path $PSScriptRoot 'bin\Cut.exe'
if (-not (Test-Path $source)) { throw "Build first: .\build.ps1" }

New-Item -ItemType Directory -Force $dir | Out-Null
$staged = Join-Path $dir ("Cut-" + [Guid]::NewGuid().ToString("N") + ".tmp")
try {
    Copy-Item -LiteralPath $source -Destination $staged
    if ((Get-FileHash -LiteralPath $staged).Hash -ne (Get-FileHash -LiteralPath $source).Hash) { throw "Copy failed." }
    if (Test-Path -LiteralPath $target) {
        [IO.File]::Replace($staged, $target, [NullString]::Value)
    } else {
        [IO.File]::Move($staged, $target)
    }
} finally {
    if (Test-Path -LiteralPath $staged) { Remove-Item -LiteralPath $staged }
}
$registration = Start-Process -FilePath $target -ArgumentList '--register-viewer' -WindowStyle Hidden -Wait -PassThru
if ($registration.ExitCode -ne 0) { throw 'Could not register Cut as an available image viewer.' }

$shell = New-Object -ComObject WScript.Shell
$link = $shell.CreateShortcut($shortcut)
$link.TargetPath = $target
$link.WorkingDirectory = $dir
$link.IconLocation = "$target,0"
$link.Description = 'View, capture and edit images'
$link.Save()

Write-Output "Installed $target"
Write-Output "Start menu entry: $shortcut"

Write-Output "To choose file types, use Default image viewer in Cut's More menu."
