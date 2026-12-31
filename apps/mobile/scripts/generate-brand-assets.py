#!/usr/bin/env python3
"""Generate temporary neutral color tiles for OorSabha. These are not official logos.

Screens display the name as accessible text. Only launcher, splash and favicon
resources need PNGs. Regenerate with Python 3; no image dependencies required.
"""
from pathlib import Path
import struct
import zlib

OUT = Path(__file__).resolve().parents[1] / 'assets' / 'images'
PRIMARY = bytes.fromhex('176b45ff')  # Matches the adaptive icon background.
TRANSPARENT = bytes(4)


def chunk(tag, data):
    body = tag + data
    return struct.pack('>I', len(data)) + body + struct.pack('>I', zlib.crc32(body))


def write_tile(name, size, color):
    header = struct.pack('>IIBBBBB', size, size, 8, 6, 0, 0, 0)
    rows = (b'\x00' + color * size) * size
    (OUT / name).write_bytes(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', header)
                             + chunk(b'IDAT', zlib.compress(rows, 9)) + chunk(b'IEND', b''))


if __name__ == '__main__':
    OUT.mkdir(parents=True, exist_ok=True)
    write_tile('icon.png', 1024, PRIMARY)
    write_tile('adaptive-icon.png', 1024, TRANSPARENT)
    write_tile('splash-icon.png', 512, TRANSPARENT)
    write_tile('favicon.png', 64, PRIMARY)
