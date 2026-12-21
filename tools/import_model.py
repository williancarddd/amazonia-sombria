#!/usr/bin/env python3
"""Import a third-party 3D model into the game's static-model format (ESPECIFICACAO_TECNICA §8.22, §9.3).

The game loads Wavefront .obj + .mtl (ObjModelLoader.LoadWithMaterials): one texture per material (`map_Kd`),
materials whose name ends in `_cutout` are alpha-tested (leaves, thatch edges). This tool turns any model that
assimp reads (.obj, .fbx, .glb/.gltf, .dae) into that format:

- units become meters (--height or --scale), Y up, origin at the centre of the base (lowest point at y = 0);
- each textured material gets its texture copied as PNG (downsized to --max-texture), alpha-tested when the
  texture has real transparency (or forced with --cutout);
- colour-only materials (e.g. Kenney kits, `Kd` without a texture) are baked into one small palette texture,
  so every material is textured at runtime;
- textures embedded in .glb files are extracted with `assimp extract`; foreign absolute texture paths (common in
  .fbx files) can be replaced with --texture MATERIAL=FILE.

Requires `assimp` (assimp-utils) for anything but .obj. Usage:

    python3 tools/import_model.py SOURCE --name NAME --out-dir Content/Structures [--height 6 | --width 2 | --scale 0.01] \\
        [--recolor amazonia] [--tint R,G,B] [--drop-material MATERIAL ...] \\
        [--texture MATERIAL=FILE ...] [--cutout MATERIAL ...] [--max-texture 1024]
"""

from __future__ import annotations

import argparse
import io
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

from PIL import Image

SWATCH_PX = 8

# Colour-only kits (Kenney) use bright cartoon colours; "amazonia" maps their material names to the game's dark
# rainforest palette (basalt, moss, dark wood). Unlisted materials keep their own colour.
RECOLOR = {
    "amazonia": {
        "grass": (74, 98, 52), "leafsGreen": (52, 92, 46), "leafsDark": (38, 70, 40), "leafsFall": (120, 92, 46),
        "dirt": (92, 84, 74), "dirtDark": (70, 64, 58), "stone": (118, 124, 112), "stoneDark": (86, 92, 82),
        "woodBark": (92, 66, 44), "woodBarkDark": (70, 50, 34), "wood": (112, 82, 54), "woodDark": (82, 58, 38),
        "woodInner": (150, 122, 88), "woodBirch": (170, 160, 140), "water": (52, 96, 120),
        "colorTan": (214, 206, 186), "colorWhite": (226, 224, 214), "colorRed": (140, 52, 46),
        "colorRedDark": (100, 36, 32), "colorYellow": (176, 140, 60), "colorPurple": (110, 90, 130), "corn": (170, 140, 80),
    },
}


def run_assimp(source: Path, work: Path) -> Path:
    obj = work / "model.obj"
    subprocess.run(["assimp", "export", str(source), str(obj)], check=True, capture_output=True)
    # Embedded textures (.glb) are referenced as "*N" in the exported .mtl; extract them next to it.
    subprocess.run(["assimp", "extract", str(source), str(work / "tex")], check=False, capture_output=True)
    return obj


def parse_mtl(path: Path) -> dict[str, dict]:
    materials: dict[str, dict] = {}
    current = None
    if not path.exists():
        return materials
    for raw in path.read_text(encoding="utf-8", errors="replace").splitlines():
        parts = raw.strip().split(None, 1)
        if not parts:
            continue
        key, rest = parts[0], parts[1] if len(parts) > 1 else ""
        if key == "newmtl":
            current = materials.setdefault(rest.strip(), {"kd": (1.0, 1.0, 1.0), "map": None})
        elif current is not None and key == "Kd":
            current["kd"] = tuple(float(v) for v in rest.split()[:3])
        elif current is not None and key == "map_Kd":
            current["map"] = rest.strip()
    return materials


def resolve_texture(ref: str | None, base: Path) -> Path | None:
    if not ref:
        return None
    if ref.startswith("*"):  # embedded texture index from assimp
        hits = sorted(base.glob(f"tex_img{ref[1:]}.*"))
        return hits[0] if hits else None
    p = Path(ref)
    for candidate in (p, base / p, base / p.name):
        if candidate.exists():
            return candidate
    return None


def has_alpha(img: Image.Image) -> bool:
    if img.mode not in ("RGBA", "LA", "P"):
        return False
    alpha = img.convert("RGBA").getchannel("A")
    hist = alpha.histogram()
    transparent = sum(hist[:200])
    return transparent > 0.01 * img.width * img.height


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("source", type=Path)
    ap.add_argument("--name", required=True)
    ap.add_argument("--out-dir", required=True, type=Path)
    size = ap.add_mutually_exclusive_group()
    size.add_argument("--height", type=float, help="final height in meters")
    size.add_argument("--width", type=float, help="final largest horizontal extent in meters (flat models)")
    size.add_argument("--scale", type=float, default=1.0, help="uniform scale (e.g. 0.01 for centimeters)")
    ap.add_argument("--recolor", choices=sorted(RECOLOR), help="map colour-only materials to a named palette")
    ap.add_argument("--tint", help="multiply every colour and texture by R,G,B (e.g. 0.5,0.45,0.5)")
    ap.add_argument("--color", action="append", default=[], metavar="MATERIAL=R,G,B",
                    help="set a colour-only material's colour (0-255), after --recolor")
    ap.add_argument("--drop-material", action="append", default=[], metavar="MATERIAL",
                    help="leave out every face of this material (e.g. the leaves, for a dead tree)")
    ap.add_argument("--texture", action="append", default=[], metavar="MATERIAL=FILE")
    ap.add_argument("--cutout", action="append", default=[], metavar="MATERIAL")
    ap.add_argument("--max-texture", type=int, default=1024)
    args = ap.parse_args()

    work = Path(tempfile.mkdtemp(prefix="import_model_"))
    try:
        src_obj = args.source if args.source.suffix.lower() == ".obj" else run_assimp(args.source, work)
        base = src_obj.parent
        lines = src_obj.read_text(encoding="utf-8", errors="replace").splitlines()

        mtl_file = next((base / l.split(None, 1)[1].strip() for l in lines if l.startswith("mtllib ")), None)
        materials = parse_mtl(mtl_file) if mtl_file else {}
        overrides = dict(t.split("=", 1) for t in args.texture)

        positions, texcoords, normals = [], [], []
        groups: dict[str, list[list[str]]] = {}
        current = "default"
        for raw in lines:
            parts = raw.split()
            if not parts:
                continue
            if parts[0] == "v":
                positions.append([float(v) for v in parts[1:4]])
            elif parts[0] == "vt":
                texcoords.append([float(v) for v in parts[1:3]])
            elif parts[0] == "vn":
                normals.append(parts[1:4])
            elif parts[0] == "usemtl":
                current = raw.split(None, 1)[1].strip()
            elif parts[0] == "f":
                if current not in args.drop_material:
                    groups.setdefault(current, []).append(parts[1:])
        if not positions:
            sys.exit(f"{args.source}: no geometry")

        used = {int(c.split("/")[0]) - 1 for faces in groups.values() for f in faces for c in f}
        xs, ys, zs = zip(*(positions[i] for i in used))
        if args.height:
            scale = args.height / (max(ys) - min(ys))
        elif args.width:
            scale = args.width / max(max(xs) - min(xs), max(zs) - min(zs))
        else:
            scale = args.scale
        tint = tuple(float(v) for v in args.tint.split(",")) if args.tint else (1.0, 1.0, 1.0)
        recolor = dict(RECOLOR.get(args.recolor, {})) if args.recolor else {}
        for spec in args.color:
            name, rgb = spec.split("=", 1)
            recolor[name] = tuple(int(v) for v in rgb.split(","))
        cx, cz, y0 = (max(xs) + min(xs)) / 2, (max(zs) + min(zs)) / 2, min(ys)
        positions = [[(x - cx) * scale, (y - y0) * scale, (z - cz) * scale] for x, y, z in positions]

        args.out_dir.mkdir(parents=True, exist_ok=True)
        out_materials: list[tuple[str, str]] = []  # (material name, texture file)
        renamed: dict[str, str] = {}
        palette_colors: list[tuple[int, int, int]] = []
        palette_of: dict[str, int] = {}

        for mtl in groups:
            info = materials.get(mtl, {"kd": (1.0, 1.0, 1.0), "map": None})
            tex_path = Path(overrides[mtl]) if mtl in overrides else resolve_texture(info["map"], base)
            safe = "".join(c if c.isalnum() else "_" for c in mtl).strip("_") or "material"
            if tex_path is None:
                base_rgb = recolor.get(mtl) or tuple(c * 255 for c in info["kd"])
                kd = tuple(max(0, min(255, round(c * t))) for c, t in zip(base_rgb, tint))
                palette_of[mtl] = len(palette_colors)
                palette_colors.append(kd)
                continue
            img = Image.open(tex_path)
            img.load()
            cutout = mtl in args.cutout or has_alpha(img)
            img = img.convert("RGBA" if cutout else "RGB")
            if args.tint:
                bands = list(img.split())
                for i in range(3):
                    bands[i] = bands[i].point(lambda v, t=tint[i]: max(0, min(255, round(v * t))))
                img = Image.merge(img.mode, bands)
            if max(img.size) > args.max_texture:
                ratio = args.max_texture / max(img.size)
                img = img.resize((max(1, round(img.width * ratio)), max(1, round(img.height * ratio))), Image.LANCZOS)
            out_name = f"{safe}_cutout" if cutout else safe
            tex_file = f"{args.name}_{out_name}.png"
            buffer = io.BytesIO()
            img.save(buffer, format="PNG")
            data = buffer.getvalue()
            # Models sharing a texture (one pack, several trees) reuse the existing identical file.
            same = next((f for f in sorted(args.out_dir.glob("*.png"))
                         if f.stat().st_size == len(data) and f.read_bytes() == data), None)
            if same is not None:
                tex_file = same.name
            else:
                (args.out_dir / tex_file).write_bytes(data)
            renamed[mtl] = out_name
            out_materials.append((out_name, tex_file))

        palette_uv: dict[int, int] = {}
        if palette_colors:
            cols = 8
            rows = (len(palette_colors) + cols - 1) // cols
            pal = Image.new("RGB", (cols * SWATCH_PX, rows * SWATCH_PX))
            for i, rgb in enumerate(palette_colors):
                x0, y0p = (i % cols) * SWATCH_PX, (i // cols) * SWATCH_PX
                pal.paste(rgb, (x0, y0p, x0 + SWATCH_PX, y0p + SWATCH_PX))
                # OBJ vt is bottom-origin; the loader flips it.
                u = (x0 + SWATCH_PX / 2) / pal.width
                v = 1 - (y0p + SWATCH_PX / 2) / pal.height
                texcoords.append([u, v])
                palette_uv[i] = len(texcoords)  # 1-based OBJ index
            pal_file = f"{args.name}_palette.png"
            pal.save(args.out_dir / pal_file)
            out_materials.append(("palette", pal_file))

        obj_lines = [f"# {args.name}: imported by tools/import_model.py from {args.source.name}", f"mtllib {args.name}.mtl"]
        # Keep only the vertices some face uses (dropped materials leave orphans that would inflate the bounds).
        kept = sorted(used)
        remap = {old + 1: new + 1 for new, old in enumerate(kept)}
        obj_lines += [f"v {positions[i][0]:.5f} {positions[i][1]:.5f} {positions[i][2]:.5f}" for i in kept]
        obj_lines += [f"vt {u:.6f} {v:.6f}" for u, v in texcoords]
        obj_lines += [f"vn {' '.join(n)}" for n in normals]

        def emit(name: str, faces: list[list[str]], uv_override: int | None) -> None:
            obj_lines.append(f"usemtl {name}")
            for face in faces:
                corners = []
                for corner in face:
                    p = corner.split("/")
                    t = str(uv_override) if uv_override is not None else (p[1] if len(p) > 1 else "")
                    n = p[2] if len(p) > 2 else ""
                    v = remap[int(p[0])]
                    corners.append(f"{v}/{t}/{n}" if n else f"{v}/{t}")
                obj_lines.append("f " + " ".join(corners))

        triangles = {}
        for mtl, faces in groups.items():
            if mtl in renamed:
                emit(renamed[mtl], faces, None)
                triangles[renamed[mtl]] = triangles.get(renamed[mtl], 0) + sum(len(f) - 2 for f in faces)
            else:
                emit("palette", faces, palette_uv[palette_of[mtl]])
                triangles["palette"] = triangles.get("palette", 0) + sum(len(f) - 2 for f in faces)

        (args.out_dir / f"{args.name}.obj").write_text("\n".join(obj_lines) + "\n", encoding="utf-8")
        mtl_lines = [f"# {args.name}: materials ending in _cutout are alpha-tested"]
        for name, tex in out_materials:
            mtl_lines += [f"newmtl {name}", "Kd 1 1 1", f"map_Kd {tex}", ""]
        (args.out_dir / f"{args.name}.mtl").write_text("\n".join(mtl_lines), encoding="utf-8")

        xs, ys, zs = zip(*(positions[i] for i in used))
        print(f"{args.name}: {max(xs) - min(xs):.1f} x {max(ys):.1f} x {max(zs) - min(zs):.1f} m (w x h x d), scale {scale:g}")
        for name, count in triangles.items():
            print(f"  {name}: {count} triangles")
        return 0
    finally:
        shutil.rmtree(work, ignore_errors=True)


if __name__ == "__main__":
    sys.exit(main())
