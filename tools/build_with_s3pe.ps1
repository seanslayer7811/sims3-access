# Build the mod package using s3pi - the library S3PE itself is built on.
#
# Our own writer produces bytes that round-trip correctly and match every
# documented field, and it still has not produced a package the game will run.
# Rather than keep auditing it against one sample, this hands the job to the
# community's own code: s3pi.Package writes the DBPF header and index, and
# s3pi.ScriptResource wraps the DLL into the S3SA container. Nothing of mine is
# in the output, so if this works the difference is findable by diffing, and if
# it does not then the package was never the problem.
param(
    [Parameter(Mandatory=$true)][string]$Dll,
    [Parameter(Mandatory=$true)][string]$Out,
    [Parameter(Mandatory=$true)][string]$TypeName,   # namespace.class, for the XML instance
    [Parameter(Mandatory=$true)][string]$ScriptName  # any unique name, per the tutorial
)
$ErrorActionPreference = 'Stop'
$tools = Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) 'tools\s3pe'
if (-not (Test-Path $tools)) { $tools = "C:\Users\LCant\AppData\Local\Temp\claude\C--Users-LCant-OneDrive-Documents\8a641b86-6d2c-4b04-992a-805cdcfa859e\scratchpad\tools\s3pe" }
foreach ($n in @('s3pi.Interfaces.dll','s3pi.Package.dll','s3pi.ScriptResource.dll')) {
    [void][System.Reflection.Assembly]::LoadFrom((Join-Path $tools $n))
}

# FNV64 exactly as S3PE's own button computes it: FNV-1, lowercased.
function Get-Fnv64([string]$text) {
    $h = [uint64]14695981039346656037
    foreach ($c in $text.ToLowerInvariant().ToCharArray()) {
        $h = [uint64](($h * [uint64]1099511628211) -band [uint64]::MaxValue)
        $h = $h -bxor [uint64][int][char]$c
    }
    return $h
}

$asmInstance = Get-Fnv64 $ScriptName
$xmlInstance = Get-Fnv64 $TypeName

# Sanity check the hash against a value we have verified against a real mod.
$check = Get-Fnv64 'nraas.errortrap'
if ($check -ne [uint64]0xBE1049C3FD50BDA3) { throw "FNV64 is wrong: got 0x$($check.ToString('X16'))" }

if (Test-Path $Out) { Remove-Item $Out -Force }
$pkg = [s3pi.Package.Package]::NewPackage(0)

# --- the assembly, wrapped by s3pi's own ScriptResource -------------------
$bytes = [System.IO.File]::ReadAllBytes($Dll)
$sr = New-Object ScriptResource.ScriptResource(1, $null)
$sr.Assembly = New-Object System.IO.BinaryReader(New-Object System.IO.MemoryStream(,$bytes))
$keyAsm = New-Object s3pi.Interfaces.TGIBlock(0, $null, [uint32]0x073FAA07, [uint32]0, $asmInstance)
[void]$pkg.AddResource($keyAsm, $sr.Stream, $true)

# --- the instantiator XML, exactly as the tutorial gives it ---------------
$xml = @"
<?xml version="1.0" encoding="utf-8"?>
<base>
  <Current_Tuning>
    <kInstantiator value="True" />
  </Current_Tuning>
</base>
"@
$xmlBytes = [System.Text.Encoding]::UTF8.GetBytes($xml)
$keyXml = New-Object s3pi.Interfaces.TGIBlock(0, $null, [uint32]0x0333406C, [uint32]0, $xmlInstance)
[void]$pkg.AddResource($keyXml, (New-Object System.IO.MemoryStream(,$xmlBytes)), $true)

$pkg.SaveAs($Out)
[s3pi.Package.Package]::ClosePackage(0, $pkg)

Write-Output ("{0} -> {1} ({2:N0} bytes)" -f (Split-Path $Dll -Leaf), (Split-Path $Out -Leaf), (Get-Item $Out).Length)
Write-Output ("  S3SA   instance 0x{0}  for script name '{1}'" -f $asmInstance.ToString('X16'), $ScriptName)
Write-Output ("  tuning instance 0x{0}  for {1}" -f $xmlInstance.ToString('X16'), $TypeName)
