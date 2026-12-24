"""Bake authentic painterly textures directly from Zhao Yun Style 7 turnaround art (dir_S.png, dir_N.png)
with exact inverse-spherical projection for the 3D chibi face so 3D likeness matches 2D 1:1.

Outputs repo-relative PNGs into tools/experimental/img2threejs_zhao_yun/baked_textures/.
"""
from __future__ import annotations

import math
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageEnhance


ROOT = Path(__file__).resolve().parents[3]  # mmorpg-client/
DIR_S = ROOT / "Assets/Art/Characters/2DRig/xl_02_zhao_yun/directions/dir_S.png"
DIR_N = ROOT / "Assets/Art/Characters/2DRig/xl_02_zhao_yun/directions/dir_N.png"
OUT_DIR = Path(__file__).resolve().parent / "baked_textures"


def bilinear_sample(arr: np.ndarray, sx: np.ndarray, sy: np.ndarray) -> np.ndarray:
    h, w = arr.shape[:2]
    sx = np.clip(sx, 0.0, w - 1.001)
    sy = np.clip(sy, 0.0, h - 1.001)
    x0 = np.floor(sx).astype(np.int32)
    y0 = np.floor(sy).astype(np.int32)
    x1 = np.minimum(x0 + 1, w - 1)
    y1 = np.minimum(y0 + 1, h - 1)
    fx = (sx - x0)[..., None]
    fy = (sy - y0)[..., None]
    c00 = arr[y0, x0]
    c10 = arr[y0, x1]
    c01 = arr[y1, x0]
    c11 = arr[y1, x1]
    return (c00 * (1 - fx) + c10 * fx) * (1 - fy) + (c01 * (1 - fx) + c11 * fx) * fy


def bake_face_texture(im_s: Image.Image) -> Image.Image:
    """Inverse-spherical projection of dir_S.png's painted chibi face onto a 1024x1024 head UV map.

    Matches buildChibiHeadGeometry(rx, ry, rz) in createZhaoYunModel.mjs where u=0.5 faces +Z,
    u > 0.5 is viewer's right (+X), v_img=0 is top pole, v_img=1 is bottom pole.
    """
    src = np.asarray(im_s.convert("RGB"), dtype=np.float32)

    # Sample authentic forehead/cheek porcelain skin color from clean mid-face pixels in dir_S
    skin_patch = src[352:364, 540:572]
    skin_mid = np.median(skin_patch.reshape(-1, 3), axis=0)  # ~[252, 232, 220]
    skin_hi = np.clip(skin_mid * np.array([1.01, 1.01, 1.00]), 0, 255)
    skin_low = np.clip(skin_mid * np.array([0.96, 0.89, 0.86]), 0, 255)

    # Clean forehead hair wisps inside dir_S face box BEFORE projecting:
    # Keep eyebrows (y=302..323), huge amber eyes (y=318..354), blush, nose, mouth 100% untouched!
    cleaned = src.copy()
    yy_src, xx_src = np.mgrid[0:src.shape[0], 0:src.shape[1]]
    lum = 0.299 * src[:, :, 0] + 0.587 * src[:, :, 1] + 0.114 * src[:, :, 2]
    # Exact eyebrow top curve: slopes gently down from outer brow (x=482/630, y=300) to inner brow (x=540/572, y=316)
    dx_abs = np.abs(xx_src - 556.0)
    brow_top_y = np.where(
        dx_abs < 14.0,
        325.0,  # clean central hair tips dipping between inner brows
        317.0 - np.clip((dx_abs - 14.0) / 56.0, 0.0, 1.0) * 18.0
    )
    in_forehead_above = (yy_src < brow_top_y) & (dx_abs <= 95.0) & (yy_src >= 245)
    # Side hair curls encroaching outside the outer eye corners (dx_abs > 74)
    in_side_hair = (dx_abs > 74.0) & (yy_src >= 295) & (yy_src <= 385)
    is_hair_px = ((lum < 224.0) & in_forehead_above) | ((lum < 215.0) & in_side_hair)

    hair_mask_img = Image.fromarray((is_hair_px.astype(np.uint8) * 255), mode="L")
    hair_mask_img = hair_mask_img.filter(ImageFilter.MaxFilter(5)).filter(ImageFilter.GaussianBlur(2.2))
    hm = (np.asarray(hair_mask_img, dtype=np.float32) / 255.0)[..., None]
    cleaned = cleaned * (1.0 - hm) + skin_mid[None, None, :] * hm

    # Also clean cheek-edge dark hair/outline beyond inner cheek contour so side-views are pure seamless skin
    # Clean face interior ellipse in dir_S: centered (556, 344), rx_px=86, ry_px=47
    W, H = 1024, 1024
    py, px = np.mgrid[0:H, 0:W].astype(np.float32)
    u = (px + 0.5) / W
    v_img = (py + 0.5) / H

    # Smooth warm porcelain skin base across the whole head sphere
    base = np.zeros((H, W, 3), dtype=np.float32)
    t_top = np.clip(v_img, 0.0, 1.0)[..., None]
    base = skin_hi[None, None, :] * (1.0 - 0.5 * t_top) + skin_low[None, None, :] * (0.5 * t_top)
    # Slight warm top-forehead tint
    base = base * (1.0 - 0.04 * np.exp(-((v_img - 0.34) / 0.09) ** 2)[..., None])

    # Inverse-spherical coordinates matching buildChibiHeadGeometry(rx=0.295, ry=0.268, rz=0.255)
    phi = (u - 0.5) * (2.0 * math.pi)
    theta = v_img * math.pi
    sin_t = np.sin(theta)
    nx = np.sin(phi) * sin_t
    ny = np.cos(theta)
    nz = np.cos(phi) * sin_t

    # Apply the exact vertex deformation from buildChibiHeadGeometry so projection is distortion-free!
    lower_t = np.maximum(0.0, -ny)
    cheek_swell = 1.0 + 0.085 * np.exp(-(((ny + 0.28) / 0.26) ** 2))
    chin_pinch = 1.0 - 0.28 * np.power(lower_t, 2.0)
    x_def = nx * cheek_swell * chin_pinch
    y_def = ny * np.where(ny < 0.0, 0.96, 1.03)

    # Exact 1:1 square-pixel aspect projection matching buildChibiHeadGeometry(rx=0.295, ry=0.268):
    # px_per_world = 254 px/u -> half_w_px = 0.295 * 254 = 75.0, px_per_y = 0.268 * 254 = 68.0
    # Zero horizontal compression so anime eyes & heroic brows keep exact 1:1 dir_S.png width!
    cx_src = 556.0
    half_w_px = 75.0
    eye_y_def = -0.14
    px_per_y = 68.0

    sx = cx_src + x_def * half_w_px
    sy = 336.0 - (y_def - eye_y_def) * px_per_y

    sampled = bilinear_sample(cleaned, sx, sy)

    # Smooth feather mask strictly on the front face (nz > 0.25) covering brows, eyes, blush, nose, mouth
    dx_n = (sx - 556.0) / 76.5
    dy_n = (sy - 340.0) / 42.5
    chin_narrow = 1.0 - 0.34 * np.clip((sy - 350.0) / 34.0, 0.0, 1.0)
    ell_r = np.sqrt((dx_n / np.maximum(0.45, chin_narrow)) ** 2 + dy_n ** 2)
    mask_face = np.clip((1.00 - ell_r) / 0.16, 0.0, 1.0)
    mask_top = np.clip((sy - 296.0) / 10.0, 0.0, 1.0)
    mask_bot = np.clip((381.0 - sy) / 8.0, 0.0, 1.0)
    mask_front = np.clip((nz - 0.24) / 0.18, 0.0, 1.0)

    alpha = (mask_face * mask_top * mask_bot * mask_front)[..., None]
    edge_dark = (ell_r > 0.78) & ((0.299 * sampled[:, :, 0] + 0.587 * sampled[:, :, 1] + 0.114 * sampled[:, :, 2]) < 185.0)
    alpha = np.where(edge_dark[..., None], 0.0, alpha)

    # Smooth alpha slightly for zero transition seam
    alpha_img = Image.fromarray((np.clip(alpha[:, :, 0], 0, 1) * 255).astype(np.uint8), mode="L")
    alpha_img = alpha_img.filter(ImageFilter.GaussianBlur(2.2))
    alpha_s = (np.asarray(alpha_img, dtype=np.float32) / 255.0)[..., None]

    out = base * (1.0 - alpha_s) + sampled * alpha_s
    img = Image.fromarray(np.clip(out, 0, 255).astype(np.uint8), mode="RGB")
    # Crisp micro-sharpen so the amber eye highlights & lashes sparkle cleanly at game zoom!
    img = ImageEnhance.Sharpness(img).enhance(1.22)
    return img


def bake_tabard_texture(im_s: Image.Image) -> Image.Image:
    """Perspective-unwarp and cleanly frame the authentic golden-dragon royal-blue front tabard from dir_S.png."""
    # Exact inner blue-and-gold dragon quadrilateral inside dir_S.png (excludes belt buckle & silver side trim!)
    # Quad corners in dir_S: TL=(568, 608), TR=(604, 608), BR=(618, 728), BL=(560, 712)
    src_quad = (567, 608, 560, 714, 619, 730, 604, 608)  # PIL QUAD order: NW, SW, SE, NE
    inner = im_s.convert("RGB").transform((416, 908), Image.Transform.QUAD, src_quad, resample=Image.Resampling.BICUBIC)
    inner = ImageEnhance.Contrast(inner).enhance(1.08)
    inner = ImageEnhance.Sharpness(inner).enhance(1.30)

    canvas = Image.new("RGB", (512, 1024), (44, 78, 186))
    canvas.paste(inner, (48, 58))

    d = ImageDraw.Draw(canvas)
    d.rectangle([0, 0, 511, 1023], outline=(245, 240, 236), width=32)
    d.rectangle([32, 32, 479, 991], outline=(218, 188, 118), width=14)
    d.rectangle([46, 46, 465, 977], outline=(248, 229, 174), width=4)
    d.rectangle([0, 0, 511, 1023], outline=(105, 98, 124), width=4)
    return canvas


def bake_cape_outer_texture(im_n: Image.Image) -> Image.Image:
    """Build 1024x1024 painterly ivory silk cape with the REAL silver-gold coiled cloud dragon from dir_N.png."""
    W, H = 1024, 1024
    # Warm ivory watercolor silk base with soft vertical folds
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    u = xx / W
    v = yy / H
    # Base ivory gradient (#FDFBFA -> #F2ECEA)
    r = 253.0 - 11.0 * v
    g = 250.0 - 14.0 * v
    b = 249.0 - 13.0 * v
    # Gentle painterly lilac-grey drapery waves
    fold = np.sin(u * math.pi * 6.0 + v * 1.4) * 0.5 + 0.5
    shade = 1.0 - (0.045 * (1.0 - fold) * (0.35 + 0.65 * v))
    rgb = np.stack([r * shade, g * shade * 0.995, b * (shade * 1.005)], axis=-1)
    canvas = Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8), mode="RGB")

    # Crop the clean silver-gold coiled dragon + clouds from dir_N.png (x=526..746, y=514..658)
    dragon_crop = im_n.convert("RGB").crop((526, 514, 748, 656))
    # Rotate slightly so dragon coils gracefully across the wide cape back
    dragon_big = dragon_crop.resize((640, 412), Image.Resampling.LANCZOS)
    dragon_big = ImageEnhance.Sharpness(dragon_big).enhance(1.25)

    # Blend seamlessly via soft-edged mask + exclude diagonal lower-left fold edge from dir_N crop
    d_arr = np.asarray(dragon_big, dtype=np.float32)
    dh, dw = d_arr.shape[:2]
    dy, dx = np.mgrid[0:dh, 0:dw].astype(np.float32)
    edge_x = np.minimum(dx / 46.0, (dw - 1 - dx) / 46.0)
    edge_y = np.minimum(dy / 40.0, (dh - 1 - dy) / 40.0)
    mask = np.clip(np.minimum(edge_x, edge_y), 0.0, 1.0)
    # Fade out lower-left diagonal hem fold line (below line from (0,190) to (380,412))
    diag_dist = (190.0 + 0.58 * dx) - dy
    mask *= np.clip(diag_dist / 36.0, 0.0, 1.0)
    is_blue_corner = (d_arr[:, :, 2] - d_arr[:, :, 0]) > 18.0
    mask = np.where(is_blue_corner, 0.0, mask)
    mask_img = Image.fromarray((mask * 255).astype(np.uint8), mode="L").filter(ImageFilter.GaussianBlur(7.0))
    m = (np.asarray(mask_img, dtype=np.float32) / 255.0)[..., None]

    c_arr = np.asarray(canvas, dtype=np.float32)
    ox, oy = 185, 290
    patch = c_arr[oy:oy + dh, ox:ox + dw]
    c_arr[oy:oy + dh, ox:ox + dw] = patch * (1.0 - m) + d_arr * m
    canvas = Image.fromarray(np.clip(c_arr, 0, 255).astype(np.uint8), mode="RGB")

    # Delicate antique gold hem + soft ink border
    draw = ImageDraw.Draw(canvas)
    draw.rectangle([0, 962, 1024, 1024], fill=(224, 200, 144))
    draw.line([(0, 962), (1024, 962)], fill=(150, 128, 86), width=6)
    draw.line([(0, 976), (1024, 976)], fill=(246, 232, 188), width=4)
    draw.line([(0, 1018), (1024, 1018)], fill=(116, 102, 82), width=6)
    return canvas


def bake_cape_inner_texture(im_n: Image.Image) -> Image.Image:
    """Painterly watercolor sapphire-blue inner cape with golden cloud scrolls."""
    # Sample pure clean gouache royal-blue patch from dir_N.png (zero white corner!)
    src_blue = im_n.convert("RGB").crop((548, 654, 616, 698)).resize((512, 512), Image.Resampling.BICUBIC)
    b_arr = np.asarray(src_blue, dtype=np.float32)
    b_arr = np.clip(b_arr * np.array([0.92, 0.96, 1.05]), 28, 235)
    canvas = Image.fromarray(b_arr.astype(np.uint8), mode="RGB")

    # Extract pure golden cloud ornament (warm gold has R>165, G>140, R-B>30; excludes white hem where B>180)
    cloud_strip = im_n.convert("RGB").crop((570, 706, 722, 774)).resize((512, 160), Image.Resampling.LANCZOS)
    cloud_arr = np.asarray(cloud_strip, dtype=np.float32)
    gold_score = np.clip((cloud_arr[:, :, 0] - cloud_arr[:, :, 2] - 26.0) / 48.0, 0.0, 1.0)
    gold_score *= np.clip((cloud_arr[:, :, 0] - 135.0) / 45.0, 0.0, 1.0)
    gmask = Image.fromarray((gold_score * 255).astype(np.uint8), mode="L").filter(ImageFilter.GaussianBlur(1.4))
    gm = (np.asarray(gmask, dtype=np.float32) / 255.0)[..., None]

    c_arr = np.asarray(canvas, dtype=np.float32)
    oy = 316
    c_arr[oy:oy + 160, :] = c_arr[oy:oy + 160, :] * (1.0 - gm) + cloud_arr * gm
    canvas = Image.fromarray(np.clip(c_arr, 0, 255).astype(np.uint8), mode="RGB")

    d = ImageDraw.Draw(canvas)
    d.rectangle([0, 474, 512, 512], fill=(224, 198, 134))
    d.line([(0, 474), (512, 474)], fill=(134, 112, 72), width=4)
    return canvas


def bake_scale_armor_texture() -> Image.Image:
    """Soft pearl-silver watercolor fish-scale armor matching dir_S.png (delicate lines, zero dark brick look!)."""
    w, h = 512, 512
    im = Image.new("RGB", (w, h), (222, 220, 232))
    draw = ImageDraw.Draw(im)

    cols, rows = 8, 10
    sw = w / cols
    sh = h / rows

    for r in range(-1, rows + 2):
        offset = 0.0 if (r % 2 == 0) else sw * 0.5
        for c in range(-1, cols + 2):
            cx = c * sw + offset
            cy = r * sh
            rx = sw * 0.54
            ry = sh * 0.72
            # Soft layered pearl-white scale with subtle lilac shadow under overlap
            bbox_shadow = [cx - rx, cy - ry * 0.40, cx + rx, cy + ry * 1.06]
            draw.pieslice(bbox_shadow, 0, 180, fill=(208, 206, 222))
            bbox_main = [cx - rx, cy - ry * 0.55, cx + rx, cy + ry * 0.96]
            draw.pieslice(bbox_main, 0, 180, fill=(247, 246, 251))
            draw.rectangle([cx - rx, cy - ry * 0.45, cx + rx, cy + ry * 0.22], fill=(244, 242, 249))
            # Soft warm ivory top highlight inside each scale
            bbox_hi = [cx - rx * 0.65, cy - ry * 0.20, cx + rx * 0.65, cy + ry * 0.65]
            draw.pieslice(bbox_hi, 15, 165, fill=(255, 254, 255))
            # Delicate hand-inked lilac-slate scale rim (NOT harsh dark grey!)
            draw.arc(bbox_main, 0, 180, fill=(138, 134, 156), width=3)

    return im.filter(ImageFilter.GaussianBlur(0.4))


def bake_hair_texture() -> Image.Image:
    """Warm glossy chestnut-espresso hair matching dir_S.png's rich silky brown tones."""
    w, h = 512, 512
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    v = yy / h
    # Base chestnut-espresso (#483330) with rich rosy-chestnut anime hair halo around v=0.38..0.52!
    halo = np.exp(-((v - 0.42) / 0.13) ** 2)
    root_dark = np.exp(-((v - 0.0) / 0.18) ** 2)
    r = 78.0 + 62.0 * halo - 22.0 * root_dark
    g = 56.0 + 46.0 * halo - 18.0 * root_dark
    b = 54.0 + 44.0 * halo - 15.0 * root_dark

    # Fine multi-frequency silky strand sheen
    strands = (
        np.sin(xx * 0.24 + np.sin(v * 6.0) * 1.8) * 0.5
        + np.sin(xx * 0.61 - v * 3.5) * 0.35
        + np.sin(xx * 1.15 + v * 4.2) * 0.15
    )
    r += strands * (14.0 + 16.0 * halo)
    g += strands * (11.0 + 13.0 * halo)
    b += strands * (10.0 + 12.0 * halo)

    rgb = np.stack([r, g, b], axis=-1)
    return Image.fromarray(np.clip(rgb, 24, 215).astype(np.uint8), mode="RGB")


def bake_ribbon_texture() -> Image.Image:
    """Split royal-blue + ivory silk hair ribbon with golden auspicious clouds."""
    w, h = 256, 512
    im = Image.new("RGB", (w, h), (48, 84, 198))
    d = ImageDraw.Draw(im)
    # Soft ivory left stripe + antique gold inner & outer trims
    d.rectangle([0, 0, 62, h], fill=(248, 245, 242))
    d.rectangle([58, 0, 72, h], fill=(228, 196, 120))
    d.rectangle([236, 0, 256, h], fill=(228, 196, 120))
    # Crisp cloud scrollwork near lower tail
    for y in range(260, 490, 64):
        d.arc([110, y, 196, y + 48], 20, 320, fill=(242, 214, 138), width=7)
        d.arc([136, y + 14, 214, y + 52], 180, 360, fill=(242, 214, 138), width=6)
    return im


def bake_cloth_ivory_texture() -> Image.Image:
    """Soft painterly ivory silk with subtle lilac-grey folds & pale gold damask hem."""
    w, h = 512, 512
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    u = xx / w
    v = yy / h
    fold = 0.5 + 0.5 * np.sin(u * math.pi * 8.0 + v * 1.2)
    shade = 1.0 - 0.055 * (1.0 - fold) - 0.03 * v
    r = 251.0 * shade
    g = 247.0 * shade
    b = 246.0 * (shade + 0.012 * (1.0 - fold))
    im = Image.fromarray(np.clip(np.stack([r, g, b], axis=-1), 0, 255).astype(np.uint8), mode="RGB")
    d = ImageDraw.Draw(im)
    # Subtle pale champagne-silver cloud damask band near bottom
    for x in range(16, 512, 74):
        d.arc([x, 424, x + 54, 466], 20, 310, fill=(216, 206, 196), width=5)
    d.rectangle([0, 488, 512, 512], fill=(228, 212, 174))
    return im


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    im_s = Image.open(DIR_S).convert("RGBA")
    im_n = Image.open(DIR_N).convert("RGBA")

    outputs = {
        "tex_face.png": bake_face_texture(im_s),
        "tex_tabard.png": bake_tabard_texture(im_s),
        "tex_cape_outer.png": bake_cape_outer_texture(im_n),
        "tex_cape_inner.png": bake_cape_inner_texture(im_n),
        "tex_scale_armor.png": bake_scale_armor_texture(),
        "tex_hair.png": bake_hair_texture(),
        "tex_ribbon.png": bake_ribbon_texture(),
        "tex_cloth_ivory.png": bake_cloth_ivory_texture(),
    }
    for name, img in outputs.items():
        p = OUT_DIR / name
        img.save(p)
        print(f"Baked {name}: {img.size} -> {p.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
