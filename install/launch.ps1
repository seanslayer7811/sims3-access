# Sims 3 Access - start speech, start the game, clean up afterwards.
#
# This is what the desktop shortcut runs. It exists because the speech companion
# has to be a SEPARATE PROCESS: a Sims 3 mod assembly cannot P/Invoke at all, so
# the mod writes lines and the companion (speak.ps1) says them through Prism.
# Starting them together means nobody has to remember to start the companion.
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path

# ---------------------------------------------------------------- find the game
# Steam first (every library folder, on any drive), then the location EA and disc
# installs register, then the usual defaults. If none is found, Steam is asked to
# start the game by its id.
function Find-Sims3 {
    $candidates = New-Object System.Collections.Generic.List[string]
    try {
        $steam = (Get-ItemProperty 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam' -ErrorAction Stop).InstallPath
        if ($steam) {
            $candidates.Add((Join-Path $steam 'steamapps\common\The Sims 3\Game\Bin\TS3W.exe'))
            $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
            if (Test-Path -LiteralPath $vdf) {
                foreach ($line in Get-Content -LiteralPath $vdf) {
                    if ($line -match '"path"\s+"([^"]+)"') {
                        $lib = $Matches[1] -replace '\\\\', '\'
                        $candidates.Add((Join-Path $lib 'steamapps\common\The Sims 3\Game\Bin\TS3W.exe'))
                    }
                }
            }
        }
    } catch { }
    foreach ($key in 'HKLM:\SOFTWARE\WOW6432Node\Sims\The Sims 3', 'HKLM:\SOFTWARE\Sims\The Sims 3') {
        try {
            $dir = (Get-ItemProperty $key -ErrorAction Stop).'Install Dir'
            if ($dir) { $candidates.Add((Join-Path $dir 'Game\Bin\TS3W.exe')) }
        } catch { }
    }
    $candidates.Add("${env:ProgramFiles(x86)}\Steam\steamapps\common\The Sims 3\Game\Bin\TS3W.exe")
    $candidates.Add("${env:ProgramFiles(x86)}\Electronic Arts\The Sims 3\Game\Bin\TS3W.exe")
    $candidates.Add("${env:ProgramFiles}\EA Games\The Sims 3\Game\Bin\TS3W.exe")
    foreach ($c in $candidates) {
        if ($c -and (Test-Path -LiteralPath $c)) { return $c }
    }
    return $null
}
$game = Find-Sims3

# ------------------------------------------- let a closing game finish first
# A game that was just quit can take a while to exit fully. Starting a second
# one while the first still holds its files is a likely cause of the start-up
# stalls seen right after quitting, so wait (up to a minute) for it to go.
for ($i = 0; $i -lt 60 -and (Get-Process TS3W -ErrorAction SilentlyContinue); $i++) {
    Start-Sleep -Seconds 1
}

# ------------------------------------------------ clear out a stale companion
# If the game was killed from Task Manager, the cleanup at the bottom never ran
# and the old companion is still alive - two of them would speak every line.
Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" -ErrorAction SilentlyContinue |
    Where-Object { $_.CommandLine -like '*speak.ps1*' -and $_.ProcessId -ne $PID } |
    ForEach-Object { try { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue } catch { } }

# ------------------------------------------- clear read-only on save folders
# Saving over an existing town ends by REMOVING the old save folder, and Windows
# refuses to remove a read-only folder. OneDrive (and some copy tools) mark
# folders read-only, which makes every save after the first fail with
# "Error Code 16". Only the flag is changed - nothing is moved or deleted.
try {
    $savesDir = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Electronic Arts\The Sims 3\Saves'
    if (Test-Path -LiteralPath $savesDir) {
        foreach ($d in @(Get-Item -LiteralPath $savesDir -Force) + @(Get-ChildItem -LiteralPath $savesDir -Directory -Force)) {
            if ($d.Attributes -band [IO.FileAttributes]::ReadOnly) {
                $d.Attributes = $d.Attributes -band (-bnot [IO.FileAttributes]::ReadOnly)
            }
        }
    }
} catch { }

# --------------------------------------------- set the game's caches aside
# The game rebuilds these five files at start-up. Left to grow (one reached
# 397 MB) they are the classic cause of the game stalling on its start-up
# screen: start-ups stalled repeatedly, clearing them fixed it, and the stall
# came back as they grew again. So they are moved aside before every start -
# into one folder, replacing the previous set, so the last set can always be
# put back and nothing accumulates. Saves, mods and settings are untouched.
try {
    $userDir = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Electronic Arts\The Sims 3'
    $aside = Join-Path $here 'LastCache'
    New-Item -ItemType Directory -Force -Path $aside | Out-Null
    foreach ($name in 'CASPartCache.package', 'compositorCache.package', 'scriptCache.package',
                      'simCompositorCache.package', 'socialCache.package') {
        $file = Join-Path $userDir $name
        if (Test-Path -LiteralPath $file) {
            Move-Item -LiteralPath $file -Destination (Join-Path $aside $name) -Force
        }
    }
} catch { }

# ------------------------------------------------------- start the companion
# Hidden: a stray console window is one more thing to land on with a screen
# reader. -AllowSapi only matters if Prism cannot load at all; then the Windows
# voice speaks instead of nothing. It never speaks alongside Prism.
$companion = Start-Process -FilePath 'powershell.exe' -PassThru -WindowStyle Hidden `
    -ArgumentList @(
        '-ExecutionPolicy', 'Bypass',
        '-NoProfile',
        '-File', (Join-Path $here 'speak.ps1'),
        '-AllowSapi'
    )

try {
    if ($null -ne $game) {
        $proc = Start-Process -FilePath $game -PassThru
    } else {
        $proc = Start-Process -FilePath 'steam://rungameid/47890' -PassThru
    }
    if ($null -ne $proc) { $proc.WaitForExit() }
    # Steam can hand the game over to a fresh TS3W process (or start it itself
    # when launched by URL), so wait until no game process is left at all.
    for ($i = 0; $i -lt 60 -and -not (Get-Process TS3W -ErrorAction SilentlyContinue); $i++) {
        Start-Sleep -Seconds 1
    }
    while (Get-Process TS3W -ErrorAction SilentlyContinue) { Start-Sleep -Seconds 2 }
} finally {
    # The game is gone; the companion has nothing left to read.
    if ($null -ne $companion -and -not $companion.HasExited) {
        try { $companion.Kill() } catch { }
    }
}
