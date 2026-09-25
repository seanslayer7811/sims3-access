"""Pull The Sims 3's own .NET assemblies out of its packages.

The game's gameplay code does not ship as DLLs on disk. It lives inside
gameplay.package, scripts.package and simcore.package as S3SA resources
(type 0x073FAA07), and those are *encrypted* - which is why searching the raw
bytes for a PE header finds nothing but noise.

The format, confirmed against the real files before a line of this was written:

    BYTE  version                 1 pre-EP2, 2 after
    if version >= 2:
        DWORD strlen              in UTF-16 characters
        WCHAR[strlen] gameversion
    DWORD checksum_typeid         always 0x2BC4F79F
    BYTE[64] checksum
    WORD  block_count
    BYTE[block_count * 8] table   the decryption table
    BYTE[...] data                512 bytes per NON-ZERO block

The last line is the part that catches you out. A block whose table entry has
bit 0 set decrypts to 512 zero bytes and is NOT stored, so the payload is
shorter than block_count * 512. That discrepancy - always an exact multiple of
512 - is what confirmed the layout.

The cipher is a byte-wise XOR against the table itself, walking the table by an
amount taken from each ciphertext byte. Transcribed from s3pi's own
ScriptResource.cs so it matches the tool modders already trust:

    seed = sum of the table read as little-endian u64s
    seed &= len(table) - 1
    for each stored block, for each byte:
        plain = cipher ^ table[seed]
        seed  = (seed + cipher) % len(table)

Run it with ordinary Python 3:

    python extract_assemblies.py <output dir> [path to The Sims 3]

The game folder defaults to the usual Steam location; pass your own if the game
lives elsewhere. Files are named after each assembly's real identity (SimIFace,
UI, Sims3GameplaySystems and so on), which is what the build references.
"""
import os
import struct
import subprocess
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.dirname(
    os.path.abspath(__file__))), 'tools'))
import dbpf  # noqa: E402  - the Sims 4 reader, which reads Sims 3 packages too

S3SA = 0x073FAA07
CHECKSUM_TYPEID = 0x2BC4F79F
BLOCK = 512

DEFAULT_GAME = r"C:\Program Files (x86)\Steam\steamapps\common\The Sims 3"
PACKAGES = ('gameplay.package', 'scripts.package', 'simcore.package')


def decrypt(table, data):
    """The S3SA cipher, transcribed from s3pi's ScriptResource.decrypt."""
    blocks = len(table) // 8
    seed = 0
    for i in range(0, len(table), 8):
        seed += struct.unpack_from('<Q', table, i)[0]
    seed &= len(table) - 1

    out = bytearray()
    read = 0
    for i in range(blocks):
        # Bit 0 of the block's first table byte means "512 zeros, not stored".
        if table[i * 8] & 1:
            out.extend(b'\0' * BLOCK)
            continue
        chunk = bytearray(data[read:read + BLOCK])
        read += BLOCK
        for j in range(len(chunk)):
            cipher = chunk[j]
            chunk[j] = cipher ^ table[seed]
            seed = (seed + cipher) % len(table)
        out.extend(chunk)
    return bytes(out)


def unwrap(blob):
    """(gameversion, cleartext) for one S3SA resource."""
    version = blob[0]
    off = 1
    gameversion = ''
    if version >= 2:
        count = struct.unpack_from('<I', blob, off)[0]
        off += 4
        gameversion = blob[off:off + count * 2].decode('utf-16-le', 'replace')
        off += count * 2
    typeid = struct.unpack_from('<I', blob, off)[0]
    off += 4
    if typeid != CHECKSUM_TYPEID:
        raise ValueError('checksum type 0x{:08X}, expected 0x{:08X} - the '
                         'header is not where we think'.format(
                             typeid, CHECKSUM_TYPEID))
    off += 64                                    # checksum, not verified
    blocks = struct.unpack_from('<H', blob, off)[0]
    off += 2
    table = blob[off:off + blocks * 8]
    off += blocks * 8
    return gameversion, decrypt(table, blob[off:])


def assembly_name(data):
    """The assembly's own name, read out of its metadata strings heap."""
    mark = data.find(b'BSJB')
    if mark < 0:
        return None
    # Good enough to label the file: the module name appears as a
    # null-terminated ASCII string shortly after the metadata root.
    window = data[mark:mark + 4096]
    for candidate in window.split(b'\0'):
        text = candidate.decode('ascii', 'ignore')
        if text.endswith('.dll') and len(text) > 4:
            return text[:-4]
    return None


def rename_by_identity(out_dir):
    """Give each file the assembly's own name, which is what csc references.

    The name is read by the .NET loader rather than guessed from the bytes: the
    module name does appear in the metadata strings heap, but not reliably
    enough to find by scanning, and a wrong name here produces a mod the game
    silently refuses to load.
    """
    script = (
        "Get-ChildItem -LiteralPath '%s' -Filter *.dll | ForEach-Object { "
        "try { $n = [Reflection.AssemblyName]::GetAssemblyName($_.FullName).Name; "
        "$t = Join-Path (Split-Path $_.FullName) ($n + '.dll'); "
        "if ($_.FullName -ne $t) { Move-Item -LiteralPath $_.FullName -Destination $t -Force }; "
        "Write-Output ($_.Name + ' -> ' + $n + '.dll') } catch { } }" % os.path.abspath(out_dir))
    try:
        out = subprocess.check_output(
            ['powershell', '-NoProfile', '-Command', script],
            stderr=subprocess.STDOUT, universal_newlines=True)
    except Exception as ex:
        print('could not rename by assembly name (%s);' % ex)
        print('the files are still valid, but the build expects real names.')
        return
    for line in out.splitlines():
        if line.strip():
            print('  ' + line.strip())


def main(argv):
    out_dir = argv[0] if argv else 'assemblies'
    game = argv[1] if len(argv) > 1 else DEFAULT_GAME
    if not os.path.isdir(out_dir):
        os.makedirs(out_dir)
    if not os.path.isdir(os.path.join(game, 'Game', 'Bin')):
        print('No Sims 3 install at: ' + game)
        print('Pass the game folder as the second argument.')
        return 1
    total = 0
    for name in PACKAGES:
        path = os.path.join(game, 'Game', 'Bin', name)
        if not os.path.isfile(path):
            print('missing:', path)
            continue
        for entry in [e for e in dbpf.read_index(path) if e.type == S3SA]:
            blob = dbpf.read_resource(path, entry)
            try:
                gameversion, clear = unwrap(blob)
            except Exception as ex:
                print('  {} {:016X}: {}'.format(name, entry.instance, ex))
                continue
            label = assembly_name(clear) or '{}_{:016X}'.format(
                name.split('.')[0], entry.instance)
            target = os.path.join(out_dir, label + '.dll')
            with open(target, 'wb') as handle:
                handle.write(clear)
            total += 1
            print('  {:<24} {:>10,} bytes  {}'.format(
                label + '.dll', len(clear),
                'game ' + gameversion if gameversion else ''))
    print('{} assemblies written to {}'.format(total, out_dir))
    rename_by_identity(out_dir)
    return 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
