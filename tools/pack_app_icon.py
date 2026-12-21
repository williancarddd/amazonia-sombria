#!/usr/bin/env python3
"""
Packs the master Amazônia Sombria app icon into:
  - content-src/art/ui/raw/app_icon.png (512x512 RGBA master)
  - Content/UI/Icons/app_icon.png       (256x256 RGBA runtime UI + Linux desktop icon)
  - src/AmazoniaSombria.Client/Icon.ico (multi-size Windows executable/taskbar icon)
  - src/AmazoniaSombria.Client/Icon.bmp (256x256 32-bit BGRA BMP embedded for MonoGame DesktopGL SDL_SetWindowIcon)
"""

from __future__ import annotations

import ctypes
import struct
import sys
from collections import deque
from pathlib import Path

from PIL import Image

REPO_ROOT = Path(__file__).resolve().parent.parent
RAW_OUT = REPO_ROOT / "content-src/art/ui/raw/app_icon.png"
CONTENT_PNG = REPO_ROOT / "Content/UI/Icons/app_icon.png"
CLIENT_ICO = REPO_ROOT / "src/AmazoniaSombria.Client/Icon.ico"
CLIENT_BMP = REPO_ROOT / "src/AmazoniaSombria.Client/Icon.bmp"


def remove_outer_white_background(img: Image.Image) -> Image.Image:
    """Flood-fills bright white pixels reachable from the image corners and softens the outer 1-2 px rim."""
    rgba = img.convert("RGBA")
    w, h = rgba.size
    px = rgba.load()
    visited = bytearray(w * h)
    q: deque[tuple[int, int]] = deque()

    def is_bg(r: int, g: int, b: int) -> bool:
        return r > 228 and g > 228 and b > 228

    for x in range(w):
        for y in (0, h - 1):
            r, g, b, _ = px[x, y]
            if is_bg(r, g, b):
                idx = y * w + x
                if not visited[idx]:
                    visited[idx] = 1
                    q.append((x, y))
    for y in range(h):
        for x in (0, w - 1):
            r, g, b, _ = px[x, y]
            if is_bg(r, g, b):
                idx = y * w + x
                if not visited[idx]:
                    visited[idx] = 1
                    q.append((x, y))

    while q:
        cx, cy = q.popleft()
        px[cx, cy] = (0, 0, 0, 0)
        for nx, ny in ((cx - 1, cy), (cx + 1, cy), (cx, cy - 1), (cx, cy + 1)):
            if 0 <= nx < w and 0 <= ny < h:
                idx = ny * w + nx
                if not visited[idx]:
                    r, g, b, _ = px[nx, ny]
                    if is_bg(r, g, b):
                        visited[idx] = 1
                        q.append((nx, ny))

    # Defringe outer border pixels adjacent to transparent background so no white halo survives.
    for _ in range(2):
        border: list[tuple[int, int, int, int, int]] = []
        for y in range(1, h - 1):
            for x in range(1, w - 1):
                r, g, b, a = px[x, y]
                if a == 0:
                    continue
                if px[x - 1, y][3] == 0 or px[x + 1, y][3] == 0 or px[x, y - 1][3] == 0 or px[x, y + 1][3] == 0:
                    lum = (r + g + b) // 3
                    if lum > 90:
                        new_a = max(0, min(255, int((235 - lum) * 255 / 145)))
                        border.append((x, y, r // 4, g // 4, b // 4 if new_a > 0 else 0))
                        px[x, y] = (r // 4, g // 4, b // 4, new_a) if new_a > 0 else (0, 0, 0, 0)

    # Trim tightly to the opaque medallion and center with 4% breathing room.
    bbox = rgba.getbbox()
    if bbox:
        cropped = rgba.crop(bbox)
        side = max(cropped.size)
        pad = int(round(side * 0.04))
        canvas = Image.new("RGBA", (side + pad * 2, side + pad * 2), (0, 0, 0, 0))
        canvas.paste(
            cropped,
            ((canvas.width - cropped.width) // 2, (canvas.height - cropped.height) // 2),
            cropped,
        )
        return canvas
    return rgba


def write_sdl_bgra_bmp(img: Image.Image, path: Path) -> None:
    """
    Writes a 32-bit BGRA BITMAPV4HEADER BMP (BI_BITFIELDS with explicit RGBA masks),
    which SDL2's SDL_LoadBMP_RW loads with full per-pixel alpha transparency on Linux & Windows.
    """
    rgba = img.convert("RGBA")
    w, h = rgba.size
    raw = rgba.tobytes()

    # BMP stores rows bottom-up in BGRA order.
    pixel_rows = bytearray()
    stride = w * 4
    for y in range(h - 1, -1, -1):
        row = raw[y * stride : (y + 1) * stride]
        for i in range(0, stride, 4):
            r, g, b, a = row[i], row[i + 1], row[i + 2], row[i + 3]
            pixel_rows.extend((b, g, r, a))

    dib_size = 108  # BITMAPV4HEADER
    pixel_offset = 14 + dib_size
    file_size = pixel_offset + len(pixel_rows)

    file_header = struct.pack("<2sIHHI", b"BM", file_size, 0, 0, pixel_offset)
    # BI_BITFIELDS = 3, with explicit BGRA channel masks and sRGB color space ('BGRs').
    dib_header = struct.pack(
        "<IiiHHIIiiIIIIII4s36sIII",
        dib_size,
        w,
        h,
        1,              # planes
        32,             # bpp
        3,              # BI_BITFIELDS
        len(pixel_rows),
        2835,           # 72 DPI X
        2835,           # 72 DPI Y
        0,              # colors used
        0,              # important colors
        0x00FF0000,     # Red mask
        0x0000FF00,     # Green mask
        0x000000FF,     # Blue mask
        0xFF000000,     # Alpha mask
        b"BGRs",        # LCS_sRGB
        b"\x00" * 36,   # endpoints
        0, 0, 0,        # gamma RGB
    )
    assert len(dib_header) == dib_size
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(file_header + dib_header + pixel_rows)


def verify_sdl2_loads_bmp(bmp_path: Path) -> None:
    """Verifies via the bundled libSDL2 that SDL_LoadBMP_RW parses Icon.bmp cleanly."""
    candidates = list((REPO_ROOT / "src/AmazoniaSombria.Client/bin").rglob("libSDL2-2.0.so.0"))
    if not candidates:
        print("Note: libSDL2 not found in bin/; skipping ctypes SDL_LoadBMP verification.")
        return
    sdl = ctypes.CDLL(str(candidates[0]))
    sdl.SDL_RWFromFile.argtypes = [ctypes.c_char_p, ctypes.c_char_p]
    sdl.SDL_RWFromFile.restype = ctypes.c_void_p
    sdl.SDL_LoadBMP_RW.argtypes = [ctypes.c_void_p, ctypes.c_int]
    sdl.SDL_LoadBMP_RW.restype = ctypes.c_void_p
    sdl.SDL_FreeSurface.argtypes = [ctypes.c_void_p]
    sdl.SDL_GetError.restype = ctypes.c_char_p

    rw = sdl.SDL_RWFromFile(str(bmp_path).encode("utf-8"), b"rb")
    if not rw:
        raise RuntimeError(f"SDL_RWFromFile failed: {sdl.SDL_GetError().decode()}")
    surf = sdl.SDL_LoadBMP_RW(rw, 1)
    if not surf:
        raise RuntimeError(f"SDL_LoadBMP_RW rejected {bmp_path}: {sdl.SDL_GetError().decode()}")
    sdl.SDL_FreeSurface(surf)
    print(f"Verified SDL2 SDL_LoadBMP_RW({bmp_path.name}): OK")


def main() -> None:
    if len(sys.argv) < 2:
        src = RAW_OUT
    else:
        src = Path(sys.argv[1])

    img = Image.open(src)
    if img.mode != "RGBA" or img.getpixel((0, 0))[3] > 0:
        img = remove_outer_white_background(img)

    master = img.resize((512, 512), Image.Resampling.LANCZOS)
    RAW_OUT.parent.mkdir(parents=True, exist_ok=True)
    master.save(RAW_OUT, format="PNG")

    png256 = master.resize((256, 256), Image.Resampling.LANCZOS)
    CONTENT_PNG.parent.mkdir(parents=True, exist_ok=True)
    png256.save(CONTENT_PNG, format="PNG")

    ico_sizes = [(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)]
    CLIENT_ICO.parent.mkdir(parents=True, exist_ok=True)
    master.save(CLIENT_ICO, format="ICO", sizes=ico_sizes)

    write_sdl_bgra_bmp(png256, CLIENT_BMP)
    verify_sdl2_loads_bmp(CLIENT_BMP)
    print(f"Packed: {RAW_OUT}, {CONTENT_PNG}, {CLIENT_ICO}, {CLIENT_BMP}")


if __name__ == "__main__":
    main()
