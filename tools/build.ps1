# Build Sims3Access on Windows with nothing but PowerShell: compile, package,
# and optionally install into the game's Mods folder.
#
#   powershell -ExecutionPolicy Bypass -File tools\build.ps1            # build only
#   powershell -ExecutionPolicy Bypass -File tools\build.ps1 -Install   # build and install
#   powershell -ExecutionPolicy Bypass -File tools\build.ps1 -Install -Launch
#
# Same steps as build.sh + build_with_s3pe.ps1 (see DEVELOPERS.md), without
# needing a Unix shell. The output name stays Sims3Access.dll because the game
# finds the assembly by the identity csc /out: gives it.
param(
    [switch]$Install,     # copy the package into Documents\...\Mods\Packages
    [switch]$Launch,      # then start the game through install\launch.ps1
    [switch]$Release,     # also copy the package over install\Sims3Access.package
    [string]$S3peDir      # where s3pi lives, if not tools\s3pe
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$asm = Join-Path $PSScriptRoot 'asm'
$out = Join-Path $root 'build'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v2.0.50727\csc.exe'

if (-not (Test-Path (Join-Path $asm 'SimIFace.dll'))) {
    Write-Output "Extracting the game's assemblies into tools\asm (once)..."
    & python -I (Join-Path $PSScriptRoot 'extract_assemblies.py') $asm
    if ($LASTEXITCODE -ne 0) { throw 'extract_assemblies.py failed' }
}
if (-not (Test-Path $csc)) { throw "No .NET 2.0 compiler at $csc" }

# s3pi: tools\s3pe, -S3peDir, or the copy Tiny UI Fix for TS3 installs.
if (-not $S3peDir) {
    foreach ($c in @((Join-Path $PSScriptRoot 's3pe'),
                     (Join-Path $env:LOCALAPPDATA 'tiny-ui-fix-for-ts3\Binaries\DBPF'))) {
        if (Test-Path (Join-Path $c 's3pi.Package.dll')) { $S3peDir = $c; break }
    }
}
if (-not $S3peDir) { throw 'No s3pi found. See DEVELOPERS.md, step 3.' }

New-Item -ItemType Directory -Force $out | Out-Null
$dll = Join-Path $out 'Sims3Access.dll'
Remove-Item $dll -ErrorAction SilentlyContinue
$src = Get-ChildItem (Join-Path $root 'src\mod') -Filter *.cs | ForEach-Object { $_.FullName }
& $csc /nologo /target:library /optimize+ "/out:$dll" `
    "/reference:$(Join-Path $asm 'SimIFace.dll')" `
    "/reference:$(Join-Path $asm 'Sims3GameplaySystems.dll')" `
    "/reference:$(Join-Path $asm 'UI.dll')" $src
if ($LASTEXITCODE -ne 0) { throw 'Compile failed' }

$package = Join-Path $out 'Sims3Access.package'
& powershell -ExecutionPolicy Bypass -NoProfile -File (Join-Path $PSScriptRoot 'build_with_s3pe.ps1') `
    -Dll $dll -Out $package -TypeName Sims3Access.Bootstrap -ScriptName Sims3Access -S3peDir $S3peDir
if ($LASTEXITCODE -ne 0) { throw 'Packaging failed' }

if ($Release) {
    Copy-Item $package (Join-Path $root 'install\Sims3Access.package') -Force
    Write-Output 'Updated install\Sims3Access.package'
}

if ($Install -or $Launch) {
    if (Get-Process TS3W -ErrorAction SilentlyContinue) {
        throw 'The Sims 3 is running and holds the package open. Quit the game first.'
    }
    $packages = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Electronic Arts\The Sims 3\Mods\Packages'
    New-Item -ItemType Directory -Force $packages | Out-Null
    Copy-Item $package $packages -Force
    Write-Output "Installed $packages\Sims3Access.package"
}

if ($Launch) {
    $launcher = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Sims3Access\launch.ps1'
    if (-not (Test-Path $launcher)) { $launcher = Join-Path $root 'install\launch.ps1' }
    Start-Process powershell.exe -WindowStyle Hidden -ArgumentList @(
        '-ExecutionPolicy', 'Bypass', '-NoProfile', '-File', $launcher)
    Write-Output 'Started the game with the speech companion.'
}
