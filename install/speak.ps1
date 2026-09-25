# Sims 3 Access companion - speaks what the mod writes, through Prism.
#
# The mod cannot speak for itself. A Sims 3 mod assembly cannot P/Invoke at all:
# every DllImport fails with EntryPointNotFoundException, including Sims3Common,
# which the game imports 1,638 times successfully from its own assemblies. Out
# here in an ordinary process, P/Invoke works normally - which is the entire
# reason this file exists.
#
# The channel is the game's own log writer. The mod calls
# Simulator.AppendToScriptErrorFile, which appends to a ScriptError_*.xml in the
# Sims 3 user folder, and that file is flushed live. Lines to be heard are
# tagged "SAY ".
#
# Prism is the point: it routes through whatever screen reader the player
# actually uses, at their own voice and rate. SAPI is kept only as a fallback so
# the companion is never silent - a wrong voice beats no voice.
param(
    # Wherever Windows says Documents is - redirected to OneDrive or not. This
    # used to assume the author's OneDrive layout, which on most computers does
    # not exist: the mod would load and the companion would wait forever, silent.
    [string]$Folder = (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Electronic Arts\The Sims 3'),
    [int]$PollMs = 100,
    # SAPI is a LAST resort and off unless asked for. A leftover companion from
    # an earlier session once spoke every line a second time in the wrong voice,
    # which sounded like a bug in the mod and was not.
    [switch]$AllowSapi
)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path

# Exactly one companion, ever. Two of them means every line is spoken twice,
# and because the older one may be a previous build it can even be a different
# voice - which is precisely how this failed the first time.
# A leftover companion must never be able to silence a new session. Standing
# down politely is the wrong default here: the older process may be watching a
# folder from a previous run, or wedged, and the player has no way to tell - the
# symptom is simply a game that does not talk. So the newest companion wins.
Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" -ErrorAction SilentlyContinue |
    Where-Object { $_.CommandLine -like '*speak.ps1*' -and $_.ProcessId -ne $PID } |
    ForEach-Object {
        try { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue } catch { }
    }

$mutex = New-Object System.Threading.Mutex($false, 'Global\Sims3AccessCompanion')
# The companion just stopped above may not be fully gone yet; when it dies it
# leaves the lock "abandoned", and WaitOne reports that as an exception even
# though the lock is ours. That is the normal case here, not an error.
try {
    if (-not $mutex.WaitOne(3000)) {
        Write-Output "could not take the companion lock; continuing without it"
    }
} catch [System.Threading.AbandonedMutexException] {
    # Ours now; carry on.
}

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

public static class Prism
{
    // Returned BY VALUE from prism_config_init, so the layout has to be exact
    // AND the struct has to be BLITTABLE. A `bool` field - even marshalled as
    // I1 - is not blittable, and a non-blittable struct cannot be returned by
    // value at all: the runtime rejects the signature outright with
    // "Method's type signature is not PInvoke compatible" before any call
    // happens. A raw byte carries the same one byte with no marshalling.
    [StructLayout(LayoutKind.Sequential)]
    public struct Config
    {
        public byte Version;
        public IntPtr Registry;
        public IntPtr AvailabilityCallback;
        public IntPtr AvailabilityUserdata;
        public uint PollIntervalMs;
        public uint DebounceSamples;
        public uint BackoffMaxMs;
        public byte AutoPowerManage;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadLibraryW(string path);

    [DllImport("prism.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern Config prism_config_init();

    [DllImport("prism.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr prism_init(ref Config config);

    [DllImport("prism.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr prism_registry_acquire_best(IntPtr context);

    [DllImport("prism.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int prism_backend_initialize(IntPtr backend);

    [DllImport("prism.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int prism_backend_speak(IntPtr backend,
        [MarshalAs(UnmanagedType.LPStr)] string text,
        [MarshalAs(UnmanagedType.I1)] bool interrupt);

    private const int OK = 0;

    // acquire_best has already initialised the backend, so "already
    // initialized" is a WORKING backend rather than a failure. This cost an
    // afternoon the first time round, on the Sims 4 mod.
    private const int ALREADY_INITIALIZED = 15;

    private static IntPtr sBackend = IntPtr.Zero;

    public static string Start(string dllPath)
    {
        try
        {
            // Load by absolute path first: DllImport would search the
            // PowerShell executable's folder, not ours.
            if (LoadLibraryW(dllPath) == IntPtr.Zero)
                return "could not load " + dllPath;

            Config config = prism_config_init();
            IntPtr context = prism_init(ref config);
            if (context == IntPtr.Zero) return "prism_init returned nothing";

            IntPtr backend = prism_registry_acquire_best(context);
            if (backend == IntPtr.Zero) return "no screen reader is running";

            int code = prism_backend_initialize(backend);
            if (code != OK && code != ALREADY_INITIALIZED)
                return "backend would not start, code " + code;

            sBackend = backend;
            return null;
        }
        catch (Exception ex)
        {
            return ex.GetType().Name + ": " + ex.Message;
        }
    }

    public static bool Ready { get { return sBackend != IntPtr.Zero; } }

    public static bool Speak(string text)
    {
        if (sBackend == IntPtr.Zero) return false;
        try
        {
            // interrupt: a new line replaces the old one, as a reader does.
            return prism_backend_speak(sBackend, text, true) == OK;
        }
        catch
        {
            return false;
        }
    }
}
'@

$prismDll = Join-Path $here 'prism.dll'
$prismError = $null
if (Test-Path $prismDll) {
    $prismError = [Prism]::Start($prismDll)
} else {
    $prismError = "prism.dll not found beside this script"
}

$sapi = $null
if (-not [Prism]::Ready -and $AllowSapi) {
    try { $sapi = New-Object -ComObject SAPI.SpVoice } catch { $sapi = $null }
}

# The companion runs hidden, so Write-Output goes nowhere. Anything worth
# diagnosing later has to land in a file - a click that silently did not happen
# is exactly the sort of failure that is otherwise invisible from in-game.
function Note([string]$message) {
    try {
        $stamp = (Get-Date).ToString('HH:mm:ss')
        Add-Content -LiteralPath (Join-Path $PSScriptRoot 'companion.log') `
                    -Value "$stamp  $message" -Encoding utf8
    } catch { }
}

function Speak([string]$text) {
    if ([string]::IsNullOrWhiteSpace($text)) { return }
    Write-Output "  -> $text"
    if ([Prism]::Ready) {
        if ([Prism]::Speak($text)) { return }
    }
    if ($null -ne $sapi) {
        # 1 = async, 2 = purge before speak: interrupt, like a reader.
        [void]$sapi.Speak($text, 3)
    }
}

Write-Output "Sims 3 Access companion"
Write-Output "watching: $Folder"
if ([Prism]::Ready) {
    Write-Output "speech: Prism (your own screen reader)"
} else {
    Write-Output "speech: SAPI fallback - Prism unavailable: $prismError"
}

# Follow EVERY script log at once, not "the newest one".
#
# "The newest ScriptError file is the running session's" was wrong, and wrong in
# a way that produced total silence rather than an error. NRaas ErrorTrap writes
# ScriptError_*.xml files of its OWN while the game runs: the moment it created
# one, this loop decided that was the session's log, switched to it, and never
# looked at the file our mod was still writing speech into. The game kept
# talking; nobody was listening to the right file.
#
# Rather than find a cleverer way to guess which file is ours, follow them all
# and let the SAY lines identify themselves. A file nothing speaks from costs
# one length check per poll.
$offsets = @{}
$ours = @{}

# The first line the mod writes. Kept in one place so the two sides cannot
# drift apart silently.
$Banner = '=== Sims 3 Access ==='

# Anything already on disk belongs to a previous session - start at its end so
# the last session is not replayed.
try {
    foreach ($old in (Get-ChildItem -Path $Folder -Filter 'ScriptError_*.xml' -ErrorAction SilentlyContinue)) {
        # The real length from an open handle (see the loop below for why).
        # If the companion is started while the game is already running, the
        # mod's banner is in the part being skipped - so recognise the file as
        # ours now, or the rest of that game session would be silent.
        try {
            $fs = [System.IO.File]::Open($old.FullName, [System.IO.FileMode]::Open,
                                         [System.IO.FileAccess]::Read,
                                         [System.IO.FileShare]::ReadWrite)
            try {
                $head = New-Object byte[] ([Math]::Min(4096, $fs.Length))
                [void]$fs.Read($head, 0, $head.Length)
                if ([Text.Encoding]::ASCII.GetString($head) -like "*$Banner*") { $ours[$old.FullName] = $true }
                $offsets[$old.FullName] = $fs.Length
            } finally {
                $fs.Dispose()
            }
        } catch {
            $offsets[$old.FullName] = $old.Length
        }
    }
    if ($offsets.Count -gt 0) { Note "skipping $($offsets.Count) log(s) from before this run" }
} catch { }

while ($true) {
    Start-Sleep -Milliseconds $PollMs

    $logs = @()
    try {
        $logs = @(Get-ChildItem -Path $Folder -Filter 'ScriptError_*.xml' -ErrorAction SilentlyContinue)
    } catch {
        continue
    }

    foreach ($log in $logs) {
        $path = $log.FullName
        $from = 0
        if ($offsets.ContainsKey($path)) {
            $from = $offsets[$path]
        } else {
            # A log that appeared while we were running is this session's, so
            # read it from the very beginning - that is where the mod announces
            # itself.
            Note "following new log: $($log.Name)"
        }

        # NEVER trust the length Get-ChildItem reports. The game holds this
        # file open and writing, and Windows does not keep the directory entry's
        # size up to date while it does - so the cached length sits at whatever
        # it was when the handle opened. Short-circuiting on it meant the
        # companion decided every log was unchanged and read nothing all
        # session: speech loaded, then total silence in game. The length from an
        # OPEN handle is the real one, so open first and ask the stream.
        try {
            $fs = [System.IO.File]::Open($path, [System.IO.FileMode]::Open,
                                         [System.IO.FileAccess]::Read,
                                         [System.IO.FileShare]::ReadWrite)
        } catch {
            continue
        }
        $text = ''
        try {
            $real = $fs.Length
            if ($real -lt $from) { $from = 0 }       # truncated or replaced
            if ($real -eq $from) {
                $offsets[$path] = $from
            } else {
                [void]$fs.Seek($from, [System.IO.SeekOrigin]::Begin)
                $reader = New-Object System.IO.StreamReader($fs)
                $text = $reader.ReadToEnd()
                $offsets[$path] = $real
            }
        } finally {
            $fs.Dispose()
        }

        # Only ever speak from the mod's OWN log.
        #
        # The game's log folder is shared: NRaas ErrorTrap writes
        # ScriptError_*.xml files too, and every silence bug so far came from
        # trying to work out which file was ours by its name or its age. The
        # mod stamps this banner as the first line it writes, so the file can
        # simply say who it belongs to. A file that never shows the banner is
        # somebody else's and is read past in silence.
        if (-not $ours.ContainsKey($path)) {
            if ($text -like "*$Banner*") {
                $ours[$path] = $true
                Note "this one is ours: $($log.Name)"
            } else {
                continue
            }
        }

        foreach ($line in ($text -split "`r?`n")) {
            # "SAY " near the start, not only AT it. The game's log writer counts
            # characters but writes bytes, so a non-ASCII character on one line
            # pushes stray bytes onto the start of the next ("1SAY Repairman").
            # The mod now writes ASCII only; this keeps a slip from ever
            # silencing a line again.
            $at = $line.IndexOf('SAY ')
            if ($at -ge 0 -and $at -le 4) { Speak $line.Substring($at + 4) }
        }
    }
}
