# Sims 3 Access - installer.
#
# Copies the mod into the Sims 3 Mods folder, the speech companion into
# Documents\Sims3Access, and puts a "Sims 3 Access" shortcut on the desktop.
# Run it again to update: it replaces the mod and companion, and never touches
# your saves or other mods.
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path

function Say([string]$text) {
    Write-Output $text
}

try {
    if (Get-Process TS3W -ErrorAction SilentlyContinue) {
        Say "The Sims 3 is running. Quit the game, then run setup again."
        exit 1
    }

    # Wherever Windows says Documents is - on OneDrive or not.
    $docs = [Environment]::GetFolderPath('MyDocuments')
    $sims = Join-Path $docs 'Electronic Arts\The Sims 3'
    $mods = Join-Path $sims 'Mods'
    $packages = Join-Path $mods 'Packages'
    $companion = Join-Path $docs 'Sims3Access'

    if (-not (Test-Path -LiteralPath $sims)) {
        Say "Note: no Sims 3 user folder yet at $sims. Creating it; if the game has never been started, that is expected."
    }
    New-Item -ItemType Directory -Force -Path $packages | Out-Null
    New-Item -ItemType Directory -Force -Path $companion | Out-Null

    # Resource.cfg tells the game to load packages from Mods\Packages. Most
    # modded games already have one, and it is the same file everywhere - so an
    # existing one is left alone rather than overwritten.
    $cfg = Join-Path $mods 'Resource.cfg'
    if (Test-Path -LiteralPath $cfg) {
        Say "Kept your existing Resource.cfg."
    } else {
        Copy-Item -LiteralPath (Join-Path $here 'install\Resource.cfg') -Destination $cfg
        Say "Installed Resource.cfg."
    }

    Copy-Item -LiteralPath (Join-Path $here 'install\Sims3Access.package') -Destination $packages -Force
    Say "Installed the mod: $packages\Sims3Access.package"

    # Stop an old companion first, or its files are in use.
    Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" -ErrorAction SilentlyContinue |
        Where-Object { $_.CommandLine -like '*speak.ps1*' } |
        ForEach-Object { try { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue } catch { } }
    Start-Sleep -Milliseconds 500

    foreach ($name in 'speak.ps1', 'launch.ps1', 'prism.dll') {
        Copy-Item -LiteralPath (Join-Path $here "install\$name") -Destination $companion -Force
    }
    # Files downloaded from the internet are marked as such, and PowerShell
    # refuses to run marked scripts under some policies.
    Get-ChildItem -LiteralPath $companion -File | Unblock-File -ErrorAction SilentlyContinue
    Say "Installed the speech companion: $companion"

    $desktop = [Environment]::GetFolderPath('Desktop')
    $link = Join-Path $desktop 'Sims 3 Access.lnk'
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($link)
    $shortcut.TargetPath = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $shortcut.Arguments = '-ExecutionPolicy Bypass -NoProfile -WindowStyle Hidden -File "' + (Join-Path $companion 'launch.ps1') + '"'
    $shortcut.WorkingDirectory = $companion
    $shortcut.Description = 'Start The Sims 3 with Sims 3 Access speech'
    $shortcut.Save()
    Say "Created the desktop shortcut: Sims 3 Access."

    Say ""
    Say "Done. Start the game from the Sims 3 Access shortcut on your desktop."
    exit 0
} catch {
    Say ("Setup failed: " + $_.Exception.Message)
    exit 1
}
