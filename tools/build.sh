#!/bin/sh
# Build Sims3Access.dll from src/mod, then wrap it in the .package.
#
# The output NAME is load-bearing, which is why this is a script and not a
# command typed by hand. The game finds a script assembly by hashing its file
# name, so compiling to one name and copying the file to another does not
# rename it: the identity inside the assembly is what csc /out: sets, and the
# game hashes that. Copying a .NET assembly is not renaming it.
#
# Needs:
#   - the .NET Framework 2.0 compiler, which ships with Windows
#   - tools/asm/*.dll, produced by tools/extract_assemblies.py from YOUR copy
#     of the game (EA's code: never committed here)
#   - s3pi, for the packaging step - see tools/build_with_s3pe.ps1
set -e
HERE=$(cd "$(dirname "$0")" && pwd)
ROOT=$(dirname "$HERE")
CSC='/c/Windows/Microsoft.NET/Framework/v2.0.50727/csc.exe'
ASM="$HERE/asm"
OUT="$ROOT/build"

if [ ! -f "$ASM/SimIFace.dll" ]; then
    echo "No game assemblies in tools/asm. Run:"
    echo "    python tools/extract_assemblies.py tools/asm"
    exit 1
fi

mkdir -p "$OUT"
rm -f "$OUT/Sims3Access.dll"

SRC=""
for f in "$ROOT"/src/mod/*.cs; do
    SRC="$SRC $(cygpath -w "$f")"
done

"$CSC" //nologo //target:library //optimize+ \
    //out:"$(cygpath -w "$OUT/Sims3Access.dll")" \
    //reference:"$(cygpath -w "$ASM/SimIFace.dll")" \
    //reference:"$(cygpath -w "$ASM/Sims3GameplaySystems.dll")" \
    //reference:"$(cygpath -w "$ASM/UI.dll")" \
    $SRC

echo "built $OUT/Sims3Access.dll"
echo "now package it:"
echo "  powershell -ExecutionPolicy Bypass -File tools/build_with_s3pe.ps1 \\"
echo "      -Dll build/Sims3Access.dll -Out install/Sims3Access.package \\"
echo "      -TypeName Sims3Access.Bootstrap -ScriptName Sims3Access"
