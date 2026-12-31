#!/usr/bin/env python3
"""Rewrite 8-bit RGBA PNGs as opaque RGB PNGs. App Store icons cannot carry an alpha channel."""
import struct
import sys
import zlib
from pathlib import Path


def read_chunks(data: bytes):
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError("not a PNG")
    pos = 8
    chunks = []
    while pos < len(data):
        length = struct.unpack(">I", data[pos : pos + 4])[0]
        ctype = data[pos + 4 : pos + 8]
        chunk = data[pos + 8 : pos + 8 + length]
        chunks.append((ctype, chunk))
        pos += 12 + length
        if ctype == b"IEND":
            break
    return chunks


def paeth(a, b, c):
    p = a + b - c
    pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
    if pa <= pb and pa <= pc:
        return a
    if pb <= pc:
        return b
    return c


def unfilter(raw: bytes, width: int, height: int, bpp: int) -> bytearray:
    stride = width * bpp
    out = bytearray(height * stride)
    src = 0
    for y in range(height):
        filter_type = raw[src]
        src += 1
        row = raw[src : src + stride]
        src += stride
        dest = y * stride
        prev = (y - 1) * stride
        for x in range(stride):
            left = out[dest + x - bpp] if x >= bpp else 0
            up = out[prev + x] if y else 0
            up_left = out[prev + x - bpp] if y and x >= bpp else 0
            value = row[x]
            if filter_type == 1:
                value = (value + left) & 255
            elif filter_type == 2:
                value = (value + up) & 255
            elif filter_type == 3:
                value = (value + ((left + up) // 2)) & 255
            elif filter_type == 4:
                value = (value + paeth(left, up, up_left)) & 255
            elif filter_type != 0:
                raise ValueError(f"unsupported PNG filter {filter_type}")
            out[dest + x] = value
    return out


def chunk(ctype: bytes, payload: bytes) -> bytes:
    crc = zlib.crc32(ctype)
    crc = zlib.crc32(payload, crc) & 0xFFFFFFFF
    return struct.pack(">I", len(payload)) + ctype + payload + struct.pack(">I", crc)


def strip(path: Path) -> bool:
    data = path.read_bytes()
    chunks = read_chunks(data)
    ihdr = next(payload for ctype, payload in chunks if ctype == b"IHDR")
    width, height, bit_depth, color_type, compression, filter_method, interlace = struct.unpack(">IIBBBBB", ihdr)
    if color_type == 2 and bit_depth == 8:
        return False
    if color_type != 6 or bit_depth != 8 or interlace != 0:
        raise ValueError(f"{path}: expected 8-bit RGBA PNG, got depth={bit_depth} color={color_type} interlace={interlace}")
    raw = zlib.decompress(b"".join(payload for ctype, payload in chunks if ctype == b"IDAT"))
    rgba = unfilter(raw, width, height, 4)
    rgb = bytearray(height * (1 + width * 3))
    for y in range(height):
        rgb[y * (1 + width * 3)] = 0
        src = y * width * 4
        dest = y * (1 + width * 3) + 1
        for x in range(width):
            alpha = rgba[src + x * 4 + 3]
            if alpha != 255:
                raise ValueError(f"{path}: pixel {x},{y} is not opaque (alpha={alpha})")
            rgb[dest + x * 3 : dest + x * 3 + 3] = rgba[src + x * 4 : src + x * 4 + 3]
    new_ihdr = struct.pack(">IIBBBBB", width, height, 8, 2, compression, filter_method, 0)
    out = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", new_ihdr) + chunk(b"IDAT", zlib.compress(bytes(rgb), 9)) + chunk(b"IEND", b"")
    path.write_bytes(out)
    return True


def main():
    roots = [Path(arg) for arg in sys.argv[1:]]
    if not roots:
        raise SystemExit("usage: StripPngAlpha.py <appiconset-dir>...")
    changed = 0
    checked = 0
    for root in roots:
        if not root.is_dir():
            continue
        for png in sorted(root.glob("*.png")):
            checked += 1
            if strip(png):
                changed += 1
    print(f"checked {checked} app icon PNGs, stripped alpha from {changed}")


if __name__ == "__main__":
    main()
