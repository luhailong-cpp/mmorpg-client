"""《五行奇谈》3D→2D 序列帧后处理、锚点对齐、验收拼图与客户端标准交付打包器。

核心职责（纯 Python + Pillow + NumPy，不依赖 Blender）：
1. 透明通道清洗：去除不可见漏透明噪点（alpha <= 3 → 0）、锁定实心区（alpha >= 250 → 255）、抑制边缘暗晕；
2. 脚底基线精确锁死：以 Blender 数学投影脚底点（或基准静帧实测脚底）统一对齐至 FeetPivotY = 0.08，
   并输出全序列脚底偏差审计（目标 ≤ 1px，杜绝滑步与跳帧）；
3. 全员可见身高归一化：将人物中性待机高度归一化至目标画布占比（默认 0.74），保证 20 单位同屏身高齐平；
4. 双端分辨率打包：支持 1024 原精或 512 小游戏显存友好版（Lanczos3 降采样 + 自动换算 pixelsPerUnit）；
5. 产出客户端兼容 manifest.json（含 battleEastDirection/battleWestDirection）、Contact Sheet、动态 GIF
   以及可选叠图至天墉城 / 战斗八卦台实机底图的透视核验合成图。
"""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
import uuid

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

DEFAULT_FEET_PIVOT_Y = 0.08
DEFAULT_TARGET_VISIBLE_HEIGHT_RATIO = 0.74
REFERENCE_PPU_1024 = 104.0


def clean_alpha_and_defringe(image: Image.Image, low_alpha: int = 3, high_alpha: int = 250) -> Image.Image:
    """清理不可见半透明尘点，同时在低 Alpha 边缘消除背景混色杂边。"""
    rgba = np.array(image.convert("RGBA"), dtype=np.uint8)
    alpha = rgba[:, :, 3]
    low_mask = alpha <= low_alpha
    rgba[low_mask] = 0
    high_mask = alpha >= high_alpha
    rgba[:, :, 3][high_mask] = 255

    # 对剩余极薄边缘（alpha 4..48）按最近不透明色回填 RGB，防止双线性过滤出现黑边
    thin_mask = (rgba[:, :, 3] > 0) & (rgba[:, :, 3] < 48)
    if np.any(thin_mask):
        rgb_img = Image.fromarray(rgba[:, :, :3], mode="RGB")
        dilated = np.array(rgb_img.filter(ImageFilter.MaxFilter(3)), dtype=np.uint8)
        for ch in range(3):
            channel = rgba[:, :, ch]
            channel[thin_mask] = np.maximum(channel[thin_mask], dilated[:, :, ch][thin_mask])
    return Image.fromarray(rgba, mode="RGBA")


def measure_opaque_bounds(image: Image.Image, alpha_threshold: int = 8) -> tuple[int, int, int, int] | None:
    """返回实像素包围盒 (min_x, min_y, max_x, max_y)，坐标均为闭区间像素索引。"""
    alpha = np.array(image.convert("RGBA"), dtype=np.uint8)[:, :, 3]
    ys, xs = np.where(alpha > alpha_threshold)
    if xs.size == 0:
        return None
    return int(xs.min()), int(ys.min()), int(xs.max()), int(ys.max())


def align_and_normalize_frame(
    image: Image.Image,
    target_size: int,
    feet_pivot_y: float,
    scale_factor: float,
    source_foot_x: float,
    source_foot_y: float,
) -> Image.Image:
    """按统一缩放因子高质量重采样，并将 (source_foot_x, source_foot_y) 精确贴齐至目标脚底锚点。"""
    cleaned = clean_alpha_and_defringe(image)
    src_w, src_h = cleaned.size
    scaled_w = max(1, int(round(src_w * scale_factor)))
    scaled_h = max(1, int(round(src_h * scale_factor)))
    resized = cleaned.resize((scaled_w, scaled_h), Image.Resampling.LANCZOS)
    resized = clean_alpha_and_defringe(resized)

    target_foot_x = target_size * 0.5
    target_foot_y = target_size * (1.0 - feet_pivot_y)
    # 像素行索引 source_foot_y 覆盖区间 [y, y+1)，缩放后底边对应 (y + 1) * scale - 1，避免上下缩放半像素漂移
    resized_foot_x = (source_foot_x + 0.5) * scale_factor
    resized_foot_y = (source_foot_y + 1.0) * scale_factor - 1.0
    paste_x = int(round(target_foot_x - resized_foot_x))
    paste_y = int(round(target_foot_y - resized_foot_y))

    canvas = Image.new("RGBA", (target_size, target_size), (0, 0, 0, 0))
    canvas.alpha_composite(resized, dest=(paste_x, paste_y))
    return canvas


def sha256_file(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def build_contact_sheet(
    frames: list[tuple[str, Path]],
    tile_size: int = 256,
    columns: int = 4,
    bg_color: tuple[int, int, int, int] = (232, 224, 210, 255),
) -> Image.Image:
    """生成带脚底基线辅助线的可视化验收拼图。"""
    if not frames:
        return Image.new("RGBA", (tile_size, tile_size), bg_color)
    cols = max(1, min(columns, len(frames)))
    rows = (len(frames) + cols - 1) // cols
    sheet = Image.new("RGBA", (cols * tile_size, rows * tile_size), bg_color)
    draw = ImageDraw.Draw(sheet)
    for idx, (label, path) in enumerate(frames):
        r, c = divmod(idx, cols)
        ox, oy = c * tile_size, r * tile_size
        # 交替棋盘底色便于检查透明边缘是否干净
        cell_bg = bg_color if (r + c) % 2 == 0 else (222, 214, 198, 255)
        draw.rectangle([ox, oy, ox + tile_size - 1, oy + tile_size - 1], fill=cell_bg)
        # 绘制脚底基线（底部往上 8%）
        foot_y = oy + int(round(tile_size * (1.0 - DEFAULT_FEET_PIVOT_Y)))
        draw.line([(ox + 8, foot_y), (ox + tile_size - 8, foot_y)], fill=(180, 72, 52, 160), width=1)
        im = Image.open(path).convert("RGBA").resize((tile_size, tile_size), Image.Resampling.LANCZOS)
        sheet.alpha_composite(im, dest=(ox, oy))
        draw.rectangle([ox + 4, oy + 4, ox + min(tile_size - 4, 8 + len(label) * 7), oy + 22], fill=(32, 26, 22, 185))
        draw.text((ox + 8, oy + 7), label, fill=(250, 244, 232, 255))
    return sheet


def build_animated_gif(frame_paths: list[Path], out_gif: Path, duration_ms: int, size: int = 256) -> None:
    if not frame_paths:
        return
    frames = []
    bg_color = (232, 224, 210, 255)
    for p in frame_paths:
        bg = Image.new("RGBA", (size, size), bg_color)
        fg = Image.open(p).convert("RGBA").resize((size, size), Image.Resampling.LANCZOS)
        bg.alpha_composite(fg)
        frames.append(bg.convert("P", palette=Image.Palette.ADAPTIVE))
    frames[0].save(
        out_gif,
        save_all=True,
        append_images=frames[1:],
        duration=max(20, int(round(duration_ms))),
        loop=0,
        optimize=False,
    )


def composite_onto_background(
    bg_path: Path,
    placements: list[tuple[Path, str, float, float, int]],
    out_path: Path,
) -> None:
    """将渲染帧连同暖棕接触阴影直接叠合到实机地图/战斗台截图中，用于俯角与融合度肉眼验收。"""
    canvas = Image.open(bg_path).convert("RGBA")
    w, h = canvas.size
    draw = ImageDraw.Draw(canvas)
    for sprite_path, label, norm_x, norm_y, target_px_height in placements:
        sp = Image.open(sprite_path).convert("RGBA")
        scale = target_px_height / float(sp.height)
        sw = max(1, int(round(sp.width * scale)))
        sh = max(1, int(round(sp.height * scale)))
        sp_resized = sp.resize((sw, sh), Image.Resampling.LANCZOS)

        foot_x = int(round(w * norm_x))
        foot_y = int(round(h * norm_y))

        # 绘制柔和暖棕接触阴影（偏右下，匹配地图左上暖日光）
        shadow_layer = Image.new("RGBA", (w, h), (0, 0, 0, 0))
        sdraw = ImageDraw.Draw(shadow_layer)
        rx = int(round(target_px_height * 0.24))
        ry = int(round(target_px_height * 0.085))
        sdraw.ellipse(
            [foot_x - rx + 6, foot_y - ry + 3, foot_x + rx + 6, foot_y + ry + 3],
            fill=(41, 31, 20, 148),
        )
        shadow_layer = shadow_layer.filter(ImageFilter.GaussianBlur(radius=4))
        canvas.alpha_composite(shadow_layer)

        paste_x = foot_x - sw // 2
        paste_y = foot_y - int(round(sh * (1.0 - DEFAULT_FEET_PIVOT_Y)))
        canvas.alpha_composite(sp_resized, dest=(paste_x, paste_y))

        if label:
            tw = 10 + len(label) * 7
            draw.rectangle([foot_x - tw // 2, foot_y + 10, foot_x + tw // 2, foot_y + 28], fill=(28, 22, 18, 195))
            draw.text((foot_x - tw // 2 + 5, foot_y + 13), label, fill=(252, 242, 214, 255))
    canvas.save(out_path)


def install_packed_to_client(packed_dir: Path, project_root: Path, execute: bool = False) -> dict:
    """将已验收打包目录安全导入 mmorpg-client 归档动作目录并补齐全部 .meta（默认只读预检）。"""
    import shutil

    manifest_path = packed_dir / "manifest.json"
    if not manifest_path.is_file():
        raise FileNotFoundError(f"缺少打包清单: {manifest_path}")
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    char_id = manifest["characterId"]
    frame_size = int(manifest.get("frameWidth", 512))
    expected_hashes: dict[str, str] = manifest.get("frameSha256", {})
    if not expected_hashes:
        raise ValueError("manifest.json 缺少 frameSha256 校验表")

    # 写入前整批核验所有源文件完整性与哈希
    for rel, expected in expected_hashes.items():
        src = packed_dir / rel
        if not src.is_file():
            raise FileNotFoundError(f"缺少打包帧文件: {src}")
        actual = sha256_file(src)
        if actual != expected:
            raise ValueError(f"帧哈希不一致: {rel} expected={expected} actual={actual}")

    target_root = project_root / "Assets" / "Resources" / "World" / "Characters" / "QdaoArchivedActions20261005" / char_id
    if not execute:
        return {
            "mode": "dry_run",
            "characterId": char_id,
            "verifiedFrames": len(expected_hashes),
            "targetRoot": str(target_root.relative_to(project_root).as_posix()),
        }

    target_root.mkdir(parents=True, exist_ok=True)
    write_unity_meta(target_root, project_root, frame_size)

    created_dirs: set[Path] = {target_root}
    for rel in sorted(expected_hashes.keys()):
        src = packed_dir / rel
        dst = target_root / rel
        dst.parent.mkdir(parents=True, exist_ok=True)
        cur = dst.parent
        while cur != target_root and cur not in created_dirs:
            write_unity_meta(cur, project_root, frame_size)
            created_dirs.add(cur)
            cur = cur.parent
        shutil.copy2(src, dst)
        write_unity_meta(dst, project_root, frame_size)

    # 运行清单剔除 frameSha256 大字典以保持运行时 TextAsset 轻量
    runtime_manifest = {k: v for k, v in manifest.items() if k != "frameSha256"}
    dst_manifest = target_root / "manifest.json"
    dst_manifest.write_text(json.dumps(runtime_manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    write_unity_meta(dst_manifest, project_root, frame_size)
    return {
        "mode": "installed",
        "characterId": char_id,
        "installedFrames": len(expected_hashes),
        "targetRoot": str(target_root.relative_to(project_root).as_posix()),
    }


def write_unity_meta(path: Path, project_root: Path, max_texture_size: int) -> None:
    target = Path(str(path) + ".meta")
    prior = target.read_text(encoding="utf-8") if target.exists() else None
    relative = path.relative_to(project_root).as_posix()
    guid = uuid.uuid5(uuid.NAMESPACE_URL, "mmorpg-client/" + relative).hex
    if prior is not None:
        for line in prior.splitlines():
            if line.startswith("guid: "):
                guid = line[6:].strip()
                break
    if path.is_dir():
        body = "folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n"
    elif path.suffix.lower() == ".png":
        body = (
            "TextureImporter:\n  externalObjects: {}\n  serializedVersion: 13\n"
            "  mipmaps:\n    enableMipMap: 0\n    sRGBTexture: 1\n"
            "  isReadable: 0\n  textureType: 0\n  textureShape: 1\n"
            f"  maxTextureSize: {max_texture_size}\n  textureSettings:\n    serializedVersion: 2\n"
            "    filterMode: 1\n    aniso: 1\n    mipBias: 0\n    wrapU: 1\n    wrapV: 1\n    wrapW: 1\n"
            "  alphaUsage: 1\n  alphaIsTransparency: 1\n  nPOTScale: 0\n"
            "  compressionQuality: 100\n  platformSettings:\n"
            "  - serializedVersion: 4\n    buildTarget: DefaultTexturePlatform\n"
            f"    maxTextureSize: {max_texture_size}\n    resizeAlgorithm: 0\n    textureFormat: -1\n"
            "    textureCompression: 0\n    compressionQuality: 100\n    overridden: 0\n"
            "  userData: blender-3d-to-2d-v1\n  assetBundleName: \n  assetBundleVariant: \n"
        )
    else:
        body = "TextScriptImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n"
    target.write_text(f"fileFormatVersion: 2\nguid: {guid}\n{body}", encoding="utf-8")


def pack_delivery(
    raw_dir: Path,
    output_dir: Path,
    target_size: int = 512,
    feet_pivot_y: float = DEFAULT_FEET_PIVOT_Y,
    target_visible_ratio: float = DEFAULT_TARGET_VISIBLE_HEIGHT_RATIO,
    normalize_height: bool = True,
) -> dict:
    meta_path = raw_dir / "render_meta.json"
    if not meta_path.is_file():
        raise FileNotFoundError(f"缺少渲染元数据: {meta_path}")
    raw_meta = json.loads(meta_path.read_text(encoding="utf-8"))
    src_w, src_h = raw_meta["resolution"]
    proj_foot_x, proj_foot_y = raw_meta.get("projectedFootPixel", [src_w * 0.5, src_h * (1.0 - feet_pivot_y)])

    # 通过中性待机帧（优先 S 或 SE 首帧）统一测算全局缩放系数，确保全角色同屏站高一致且动作内部不缩放抖动
    ref_file = None
    for preferred_action in ("idle", "run"):
        for preferred_dir in ("S", "SE", "E"):
            for clip in raw_meta["clips"]:
                if clip["action"] == preferred_action and clip["direction"] == preferred_dir and clip["files"]:
                    ref_file = raw_dir / clip["files"][0]
                    break
            if ref_file:
                break
        if ref_file:
            break
    if ref_file is None and raw_meta["clips"] and raw_meta["clips"][0]["files"]:
        ref_file = raw_dir / raw_meta["clips"][0]["files"][0]
    if ref_file is None:
        raise ValueError("render_meta.json 中没有任何可打包的渲染帧")

    ref_bounds = measure_opaque_bounds(clean_alpha_and_defringe(Image.open(ref_file)))
    base_scale = target_size / float(src_h)
    if normalize_height and ref_bounds is not None:
        ref_visible_h = max(1, ref_bounds[3] - ref_bounds[1] + 1)
        desired_h = target_size * target_visible_ratio
        scale_factor = min(base_scale * 1.35, max(base_scale * 0.65, desired_h / ref_visible_h))
        # 以实测中性帧底边作为最终脚底标定参考（兼顾模型靴底与世界原点的细微厚度差）
        source_foot_x = float(proj_foot_x)
        source_foot_y = float(ref_bounds[3])
    else:
        scale_factor = base_scale
        source_foot_x = float(proj_foot_x)
        source_foot_y = float(proj_foot_y)

    output_dir.mkdir(parents=True, exist_ok=True)
    manifest_clips = []
    frame_sha256: dict[str, str] = {}
    audit_foot_rows: list[tuple[str, int, int]] = []
    contact_entries: list[tuple[str, Path]] = []

    expected_foot_row = int(round(target_size * (1.0 - feet_pivot_y)))

    for clip in raw_meta["clips"]:
        action = clip["action"]
        direction = clip["direction"]
        dst_clip_dir = output_dir / action / direction
        dst_clip_dir.mkdir(parents=True, exist_ok=True)
        out_paths: list[Path] = []
        for idx, rel_file in enumerate(clip["files"], start=1):
            src_img = Image.open(raw_dir / rel_file)
            aligned = align_and_normalize_frame(
                src_img,
                target_size=target_size,
                feet_pivot_y=feet_pivot_y,
                scale_factor=scale_factor,
                source_foot_x=source_foot_x,
                source_foot_y=source_foot_y,
            )
            dst_file = dst_clip_dir / f"{idx:02d}.png"
            aligned.save(dst_file, format="PNG", optimize=True)
            rel_out = dst_file.relative_to(output_dir).as_posix()
            frame_sha256[rel_out] = sha256_file(dst_file)
            out_paths.append(dst_file)
            bounds = measure_opaque_bounds(aligned)
            if bounds is not None:
                audit_foot_rows.append((rel_out, bounds[3], bounds[3] - expected_foot_row))

        if out_paths:
            contact_entries.append((f"{action}/{direction}/01", out_paths[0]))
            if len(out_paths) >= 4:
                mid = len(out_paths) // 2
                contact_entries.append((f"{action}/{direction}/{mid + 1:02d}", out_paths[mid]))

        manifest_clips.append(
            {
                "action": action,
                "direction": direction,
                "frameCount": len(out_paths),
                "frameDurationMs": float(clip["frameDurationMs"]),
                "frameDurationsMs": [float(clip["frameDurationMs"])] * len(out_paths),
                "eventFrame": int(clip.get("eventFrame", -1)),
            }
        )

    ppu = round(REFERENCE_PPU_1024 * (target_size / 1024.0), 4)
    manifest = {
        "schemaVersion": 1,
        "pipeline": "blender-3d-to-2d-v1",
        "characterId": raw_meta["characterId"],
        "pixelsPerUnit": ppu,
        "pivotX": 0.5,
        "pivotY": feet_pivot_y,
        "frameWidth": target_size,
        "frameHeight": target_size,
        "cameraPitchDeg": raw_meta.get("cameraPitchDeg", 38.0),
        "battleEastDirection": raw_meta.get("battleEastDirection", "SE"),
        "battleWestDirection": raw_meta.get("battleWestDirection", "NW"),
        "clips": manifest_clips,
        "frameSha256": frame_sha256,
    }
    manifest_path = output_dir / "manifest.json"
    manifest_path.write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    # 输出视觉验收拼图与代表动作 GIF（放在 _qa 目录避免混入运行资产）
    qa_dir = output_dir / "_qa"
    qa_dir.mkdir(parents=True, exist_ok=True)
    sheet = build_contact_sheet(contact_entries[:24], tile_size=256, columns=4)
    sheet.save(qa_dir / "contact_sheet.png")

    for preview_action, preview_dir, ms in (("run", "SE", 60), ("attack", "SE", 80), ("idle", "SE", 120)):
        clip_folder = output_dir / preview_action / preview_dir
        if clip_folder.is_dir():
            gif_frames = sorted(clip_folder.glob("*.png"))
            if len(gif_frames) > 1:
                build_animated_gif(gif_frames, qa_dir / f"preview_{preview_action}_{preview_dir}.gif", ms)

    idle_deltas = [abs(delta) for rel, _, delta in audit_foot_rows if rel.startswith("idle/")]
    audit = {
        "characterId": raw_meta["characterId"],
        "targetSize": target_size,
        "expectedFootRow": expected_foot_row,
        "scaleFactor": round(scale_factor, 5),
        "totalFrames": len(frame_sha256),
        "maxIdleFootDeltaPx": max(idle_deltas) if idle_deltas else 0,
        "manifestSha256": sha256_file(manifest_path),
    }
    (qa_dir / "pack_audit.json").write_text(json.dumps(audit, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    return audit


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="《五行奇谈》3D→2D 序列帧后处理与打包工具")
    parser.add_argument("--raw-dir", required=True, help="render_qdao_character.py 输出的原始目录")
    parser.add_argument("--output-dir", required=True, help="清洗对齐后的交付输出目录")
    parser.add_argument("--size", type=int, default=512, choices=(512, 1024), help="输出方形尺寸（512 小游戏推荐 / 1024 原精）")
    parser.add_argument("--feet-pivot-y", type=float, default=DEFAULT_FEET_PIVOT_Y, help="脚底锚点 Y 比例，默认 0.08")
    parser.add_argument("--visible-ratio", type=float, default=DEFAULT_TARGET_VISIBLE_HEIGHT_RATIO, help="站立可见占高比例")
    parser.add_argument("--no-normalize-height", action="store_true", help="禁用自动身高归一化")
    parser.add_argument("--composite-bg", default="", help="可选：大世界底图路径，生成 35°/38°/42° 透视叠图对比")
    parser.add_argument("--composite-out", default="", help="可选：大世界透视叠图输出路径")
    parser.add_argument("--composite-battle-bg", default="", help="可选：战斗八卦台底图路径，生成 SE/NW 双向斜角叠图")
    parser.add_argument("--install-to-client", action="store_true", help="预检并（配合 --execute）安装到客户端资源目录及 .meta")
    parser.add_argument("--execute", action="store_true", help="实际执行 --install-to-client 写入（否则只做只读核验）")
    return parser.parse_args()


def main() -> None:
    args = parse_args()
    raw_dir = Path(args.raw_dir).resolve()
    out_dir = Path(args.output_dir).resolve()
    audit = pack_delivery(
        raw_dir=raw_dir,
        output_dir=out_dir,
        target_size=args.size,
        feet_pivot_y=args.feet_pivot_y,
        target_visible_ratio=args.visible_ratio,
        normalize_height=not args.no_normalize_height,
    )
    print(json.dumps(audit, ensure_ascii=False, indent=2))

    if args.composite_bg:
        compare_dir = raw_dir / "_pitch_compare"
        if compare_dir.is_dir():
            se_candidates = sorted(compare_dir.glob("pitch_*_SE.png"), key=lambda p: int(p.stem.split("_")[1]))
            placements = []
            xs = (0.34, 0.50, 0.66)
            for idx, cand in enumerate(se_candidates[:3]):
                p_deg = cand.stem.split("_")[1]
                placements.append((cand, f"Pitch {p_deg}deg (SE)", xs[idx], 0.58, 220))
            if placements:
                comp_out = Path(args.composite_out).resolve() if args.composite_out else (out_dir / "_qa" / "pitch_compare_overlay.png")
                composite_onto_background(Path(args.composite_bg).resolve(), placements, comp_out)
                print(f"[QdaoPack] Composite calibration overlay -> {comp_out}")

    if args.composite_battle_bg:
        pitch_label = int(round(json.loads((raw_dir / "render_meta.json").read_text(encoding="utf-8")).get("cameraPitchDeg", 24)))
        se_frame = out_dir / "idle" / "SE" / "01.png"
        nw_frame = out_dir / "idle" / "NW" / "01.png"
        if not se_frame.is_file():
            se_frame = out_dir / "run" / "SE" / "01.png"
        if not nw_frame.is_file():
            nw_frame = out_dir / "run" / "NW" / "01.png"
        placements = []
        if se_frame.is_file():
            placements.append((se_frame, f"3D->2D SE (Enemy {pitch_label}deg)", 0.36, 0.56, 210))
        if nw_frame.is_file():
            placements.append((nw_frame, f"3D->2D NW (Friendly {pitch_label}deg)", 0.63, 0.72, 215))
        if placements:
            battle_out = out_dir / "_qa" / "battle_oblique_overlay.png"
            composite_onto_background(Path(args.composite_battle_bg).resolve(), placements, battle_out)
            print(f"[QdaoPack] Battle oblique overlay -> {battle_out}")

    if args.install_to_client:
        project_root = Path(__file__).resolve().parents[2]
        res = install_packed_to_client(out_dir, project_root, execute=args.execute)
        print(json.dumps(res, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
