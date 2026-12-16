#!/usr/bin/env python3
"""Helper utility for the `art` role: safe JPEG previews, PNG alpha cleanup, and size optimization.

Protects Antigravity (`agy`) sessions from hitting the 24 MiB inline media limit
(`request inline media budget exceeded`) by converting heavy generated PNGs (2-5 MB)
into lightweight JPEG previews (<= 768 px, quality=75, ~70-120 KB) before `read_file`,
and by printing exact alpha/bounding-box/size diagnostics to stdout (0 bytes inline media).

Usage:
  python .claude/crew/tools/art_preview.py preview <input_img> [--out <preview.jpg>] [--max-size 768] [--quality 75] [--bg dark|checkerboard|light]
  python .claude/crew/tools/art_preview.py optimize <input_png> <output_png> [--max-size 1024] [--alpha-threshold 10] [--max-kb 2048]
  python .claude/crew/tools/art_preview.py inspect <input_img>
"""

from __future__ import annotations

import argparse
import sys
from pathlib import Path

try:
    from PIL import Image, ImageDraw
except ImportError as exc:
    print(f"Pillow (PIL) is required: {exc}", file=sys.stderr)
    raise SystemExit(2) from exc

MAX_PREVIEW_BYTES = 250 * 1024  # keep well below the 350 KB read_file hook limit


def _alpha_metrics(im: Image.Image) -> dict:
    rgba = im.convert("RGBA")
    alpha = rgba.getchannel("A")
    hist = alpha.histogram()
    total = max(1, rgba.width * rgba.height)
    transparent = hist[0]
    dirty_low = sum(hist[1:11])  # alpha in 1..10 (halo/noise)
    semi = sum(hist[11:245])
    opaque = sum(hist[245:256])
    bbox = alpha.point(lambda v: 255 if v > 10 else 0).getbbox()
    return {
        "transparent_pct": 100.0 * transparent / total,
        "dirty_low_px": dirty_low,
        "semi_pct": 100.0 * semi / total,
        "opaque_pct": 100.0 * opaque / total,
        "bbox": bbox,
    }


def _print_metrics(path: Path, im: Image.Image) -> None:
    size_kb = path.stat().st_size / 1024.0
    m = _alpha_metrics(im)
    print(f"File: {path}")
    print(f"Size: {im.width}x{im.height} px | Mode: {im.mode} | Disk: {size_kb:.1f} KB")
    print(
        f"Alpha: transparent={m['transparent_pct']:.1f}%, opaque={m['opaque_pct']:.1f}%, "
        f"semi={m['semi_pct']:.1f}%, dirty(1..10)={m['dirty_low_px']} px"
    )
    print(f"Opaque BBox (alpha>10): {m['bbox']}")


def _make_background(size: tuple[int, int], mode: str) -> Image.Image:
    w, h = size
    if mode == "light":
        return Image.new("RGBA", (w, h), (235, 240, 246, 255))
    if mode == "dark":
        return Image.new("RGBA", (w, h), (16, 24, 38, 255))
    # Subtle dark-blue checkerboard ideal for Ori-style bioluminescence & alpha edge checks.
    bg = Image.new("RGBA", (w, h), (18, 26, 42, 255))
    draw = ImageDraw.Draw(bg)
    step = 16
    alt = (30, 42, 66, 255)
    for y in range(0, h, step):
        for x in range(0, w, step):
            if ((x // step) + (y // step)) % 2 == 1:
                draw.rectangle((x, y, x + step - 1, y + step - 1), fill=alt)
    return bg


def cmd_inspect(args: argparse.Namespace) -> int:
    src = Path(args.input).resolve()
    if not src.is_file():
        print(f"File not found: {src}", file=sys.stderr)
        return 2
    with Image.open(src) as im:
        _print_metrics(src, im)
    return 0


def cmd_preview(args: argparse.Namespace) -> int:
    src = Path(args.input).resolve()
    if not src.is_file():
        print(f"File not found: {src}", file=sys.stderr)
        return 2

    if args.out:
        out_path = Path(args.out)
    else:
        repo_root = Path(__file__).resolve().parents[3]
        out_dir = repo_root / "sandbox" / "art" / "previews"
        out_dir.mkdir(parents=True, exist_ok=True)
        out_path = out_dir / f"{src.stem}_preview.jpg"
    out_path.parent.mkdir(parents=True, exist_ok=True)

    with Image.open(src) as im:
        _print_metrics(src, im)
        rgba = im.convert("RGBA")
        max_side = max(rgba.width, rgba.height)
        if max_side > args.max_size:
            scale = args.max_size / float(max_side)
            new_size = (max(1, int(round(rgba.width * scale))), max(1, int(round(rgba.height * scale))))
            rgba = rgba.resize(new_size, Image.Resampling.LANCZOS)

        bg = _make_background(rgba.size, args.bg)
        composited = Image.alpha_composite(bg, rgba).convert("RGB")

        quality = args.quality
        while quality >= 40:
            composited.save(out_path, format="JPEG", quality=quality, optimize=True)
            if out_path.stat().st_size <= MAX_PREVIEW_BYTES:
                break
            quality -= 10

    prev_kb = out_path.stat().st_size / 1024.0
    print(f"Preview saved: {out_path} ({composited.width}x{composited.height}, quality={quality}, {prev_kb:.1f} KB)")
    return 0


def cmd_optimize(args: argparse.Namespace) -> int:
    src = Path(args.input).resolve()
    dst = Path(args.output)
    if not src.is_file():
        print(f"File not found: {src}", file=sys.stderr)
        return 2
    dst.parent.mkdir(parents=True, exist_ok=True)

    with Image.open(src) as im:
        rgba = im.convert("RGBA")
        if args.max_size and max(rgba.width, rgba.height) > args.max_size:
            scale = args.max_size / float(max(rgba.width, rgba.height))
            new_size = (max(1, int(round(rgba.width * scale))), max(1, int(round(rgba.height * scale))))
            rgba = rgba.resize(new_size, Image.Resampling.LANCZOS)

        if args.alpha_threshold > 0:
            r, g, b, a = rgba.split()
            thresh = args.alpha_threshold
            a = a.point(lambda v: 0 if v <= thresh else v)
            rgba = Image.merge("RGBA", (r, g, b, a))

        rgba.save(dst, format="PNG", optimize=True, compress_level=9)

    out_kb = dst.stat().st_size / 1024.0
    in_kb = src.stat().st_size / 1024.0
    print(f"Optimized PNG: {dst} ({rgba.width}x{rgba.height}, {in_kb:.1f} KB -> {out_kb:.1f} KB)")
    if args.max_kb and out_kb > args.max_kb:
        print(
            f"ERROR: Optimized PNG ({out_kb:.1f} KB) exceeds limit ({args.max_kb} KB). "
            f"Reduce --max-size or split sprite sheet.",
            file=sys.stderr,
        )
        return 1
    return 0


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Art preview & PNG optimization tool (24 MiB context protection).")
    sub = parser.add_subparsers(dest="cmd", required=True)

    p_ins = sub.add_parser("inspect", help="Print image dimensions, disk size, and alpha metrics (0 media bytes).")
    p_ins.add_argument("input", help="Source image path.")
    p_ins.set_defaults(func=cmd_inspect)

    p_prev = sub.add_parser("preview", help="Create lightweight JPEG preview (<=768px, ~70-120KB) for read_file.")
    p_prev.add_argument("input", help="Source image path.")
    p_prev.add_argument("--out", help="Output JPEG path (default: sandbox/art/previews/<stem>_preview.jpg).")
    p_prev.add_argument("--max-size", type=int, default=768, help="Max width/height in px (default: 768).")
    p_prev.add_argument("--quality", type=int, default=75, help="JPEG quality (default: 75).")
    p_prev.add_argument(
        "--bg",
        choices=("checkerboard", "dark", "light"),
        default="checkerboard",
        help="Composite background for alpha channel (default: checkerboard).",
    )
    p_prev.set_defaults(func=cmd_preview)

    p_opt = sub.add_parser("optimize", help="Clean dirty alpha, downscale (Lanczos), and save optimized PNG.")
    p_opt.add_argument("input", help="Source PNG path.")
    p_opt.add_argument("output", help="Destination PNG path.")
    p_opt.add_argument("--max-size", type=int, default=1024, help="Max width/height in px (default: 1024; 0 disables).")
    p_opt.add_argument("--alpha-threshold", type=int, default=10, help="Zero out alpha <= threshold (default: 10).")
    p_opt.add_argument("--max-kb", type=int, default=2048, help="Max allowed output PNG size in KB (default: 2048).")
    p_opt.set_defaults(func=cmd_optimize)

    args = parser.parse_args(argv)
    return args.func(args)


if __name__ == "__main__":
    raise SystemExit(main())
