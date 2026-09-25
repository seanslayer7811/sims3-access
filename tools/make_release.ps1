# Build the player-facing zip from this repository.
#
# The zip is what someone downloads who only wants to play: the package, the
# companion, the installer and the docs, with no source or build tooling.
#
# Entries are written one by one with forward slashes on purpose. Both
# Compress-Archive and ZipFile.CreateFromDirectory write backslashes in entry
# paths on Windows PowerShell, which some unzip tools mishandle.
param(
    [string]$Version = '1.0'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$name = "Sims3Access-$Version"
$stage = Join-Path $root "dist\$name"
$zip = Join-Path $root "dist\$name.zip"

if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
New-Item -ItemType Directory -Force -Path (Join-Path $stage 'install') | Out-Null

foreach ($f in 'README.md', 'LICENSE', 'PRISM-NOTICE.md', 'PRISM-LICENSE.txt', 'setup.ps1', 'Setup.cmd') {
    Copy-Item -LiteralPath (Join-Path $root $f) -Destination $stage
}
foreach ($f in 'Sims3Access.package', 'Resource.cfg', 'speak.ps1', 'launch.ps1', 'prism.dll', 'PLAYING.md') {
    Copy-Item -LiteralPath (Join-Path $root "install\$f") -Destination (Join-Path $stage 'install')
}

if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$fs = [IO.File]::Open($zip, 'CreateNew')
$archive = New-Object IO.Compression.ZipArchive($fs, [IO.Compression.ZipArchiveMode]::Create)
try {
    Get-ChildItem -LiteralPath $stage -Recurse -File | ForEach-Object {
        $rel = "$name/" + $_.FullName.Substring($stage.Length + 1).Replace('\', '/')
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
            $archive, $_.FullName, $rel, [IO.Compression.CompressionLevel]::Optimal)
    }
} finally {
    $archive.Dispose()
    $fs.Dispose()
}

Write-Output ("{0} ({1:N0} bytes)" -f $zip, (Get-Item $zip).Length)
