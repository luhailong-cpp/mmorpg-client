"""将正/侧/背三视图整图按水平透明缝隙自动切分为 3 张独立方形图（供 Tripo / Meshy / 混元3D 多视图输入）。"""
from __future__ import annotations

import argparse
from pathlib import Path

import numpy as np
from PIL import Image


def split_three_views(sheet_path: Path, out_dir: Path, size: int = 1024, padding_ratio: float = 0.06) -> list[Path]:
    img = Image.open(sheet_path).convert("RGBA")
    rgba = np.array(img, dtype=np.uint8)
    alpha = rgba[:, :, 3] > 12

    # 沿水平方向寻找连续非空投影段，分离左/中/右三视图
    col_has_ink = np.any(alpha, axis=0)
    spans: list[tuple[int, int]] = []
    in_span = False
    start = 0
    for x, val in enumerate(col_has_ink):
        if val and not in_span:
            start = x
            in_span = True
        elif not val and in_span:
            if x - start >= 32:
                spans.append((start, x - 1))
            in_span = False
    if in_span and len(col_has_ink) - start >= 32:
        spans.append((start, len(col_has_ink) - 1))

    if len(spans) != 3:
        # 兜底：若中间有极少相连像素，则按等分三分切
        w = img.width
        third = w // 3
        spans = [(0, third - 1), (third, 2 * third - 1), (2 * third, w - 1)]

    # 所有视图统一共享同一纵向包围盒，确保三视图头顶与脚底高度 100% 一致
    ys = np.where(np.any(alpha, axis=1))[0]
    y0, y1 = int(ys.min()), int(ys.max())
    fig_h = max(1, y1 - y0 + 1)

    out_dir.mkdir(parents=True, exist_ok=True)
    names = ("front.png", "side.png", "back.png")
    outputs: list[Path] = []
    usable = int(round(size * (1.0 - 2.0 * padding_ratio)))

    for (x0, x1), name in zip(spans, names):
        crop = img.crop((x0, y0, x1 + 1, y1 + 1))
        scale = min(usable / float(crop.width), usable / float(fig_h))
        nw = max(1, int(round(crop.width * scale)))
        nh = max(1, int(round(crop.height * scale)))
        resized = crop.resize((nw, nh), Image.Resampling.LANCZOS)
        canvas = Image.new("RGBA", (size, size), (0, 0, 0, 0))
        paste_x = (size - nw) // 2
        paste_y = size - int(round(size * padding_ratio)) - nh
        canvas.alpha_composite(resized, dest=(paste_x, paste_y))
        out_path = out_dir / name
        canvas.save(out_path, format="PNG", optimize=True)
        outputs.append(out_path)
    return outputs


def main() -> None:
    parser = argparse.ArgumentParser(description="切分正/侧/背 A-Pose 三视图为多视图 3D 生成输入")
    parser.add_argument("--input", required=True, help="三视图整图路径")
    parser.add_argument("--output-dir", required=True, help="切分后的输出目录")
    parser.add_argument("--size", type=int, default=1024, help="输出单图尺寸（默认 1024）")
    args = parser.parse_args()
    paths = split_three_views(Path(args.input).resolve(), Path(args.output_dir).resolve(), args.size)
    for p in paths:
        print(p)


if __name__ == "__main__":
    main()
