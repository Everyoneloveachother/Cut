# Builds Cut.exe with the C# compiler that ships with Windows (.NET Framework 4.8). No SDK needed.
#   .\build.ps1          -> bin\Cut.exe
#   .\build.ps1 -Test    -> bin\Cut.SelfTest.exe (adds test-only entry points)
param([switch]$Test)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }

$ico = Join-Path $root 'assets\app.ico'
if (-not (Test-Path $ico)) { & (Join-Path $root 'tools\make-icon.ps1') -Out $ico }

$bin = Join-Path $root 'bin'
New-Item -ItemType Directory -Force $bin | Out-Null
$name = if ($Test) { 'Cut.SelfTest.exe' } else { 'Cut.exe' }
$exe = Join-Path $bin $name

$sources = Get-ChildItem (Join-Path $root 'src') -Filter *.cs | ForEach-Object { $_.FullName }
$cscArgs = @(
    '/nologo', '/target:winexe', '/optimize+', '/platform:anycpu', '/codepage:65001', '/warn:4',
    "/win32manifest:$(Join-Path $root 'app.manifest')",
    "/win32icon:$ico",
    "/resource:$ico,Cut.app.ico",
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll',
    "/out:$exe"
)
if ($Test) { $cscArgs += '/define:SELFTEST' }

& $csc @cscArgs @sources
if ($LASTEXITCODE -ne 0) { throw "Build failed." }
$size = [math]::Round((Get-Item $exe).Length / 1KB)
Write-Output "Built $exe ($size KB)"
