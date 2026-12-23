#!/usr/bin/env python3
"""Style 7 (xl_) TRUE 5-View 2D Skeletal Rig Pipeline (v2 — Perspective-Accurate 8-Dir Running + 2-Dir Combat):
  - 8-Direction REAL SKELETAL RUNNING (N, NE, E, SE, S + mirrored SW, W, NW)
    * 5 COMPLETELY DISTINCT 30fps directional run curves (E / SE / NE / S / N) with 2.5D boneScale foreshortening
    * Auto-chin & skull-normalized head anchoring + deep collar overlap -> ZERO head detachment
    * Anchored pelvis/hip stride (no floating detached thighs) & ZERO sideways knee kink in S/N
  - 2-Direction REAL SKELETAL COMBAT ONLY:
    * SE (Enemy facing bottom-right) & NW (= NE horizontal mirror, Ally facing top-left)
    * E / S / N carry ONLY idle + run clips (lean memory, battle strictly 2-dir)

Per hero (7 API calls total, 100% resumable, NO side-profile template bias):
  - rig_SE : 2 sheets (sheet_a + sheet_b) -> 11 parts (no fake floating medallion), 5 clips @ 30fps
  - rig_NE : 2 sheets (sheet_a + sheet_b) -> 11 back-3/4 parts, 5 clips @ 30fps
  - rig_E  : 1 sheet  (3x2) -> 8 pure-East profile parts, 2 clips @ 30fps (idle/run)
  - rig_S  : 1 sheet  (3x2) -> 8 pure-South front parts, 2 clips @ 30fps (idle/run)
  - rig_N  : 1 sheet  (3x2) -> 8 pure-North back parts, 2 clips @ 30fps (idle/run)
"""
from __future__ import annotations

import argparse
from concurrent.futures import ThreadPoolExecutor, as_completed
import copy
import json
import math
from pathlib import Path
import shutil
import sys

import cv2
import numpy as np
from PIL import Image

SCRIPT_DIR = Path(__file__).resolve().parent
sys.path.insert(0, str(SCRIPT_DIR))
import build_2d_rig_assets as rig_builder  # noqa: E402
import run_style7_xianling_8dir_pipeline as s7  # noqa: E402

CLIENT_ROOT = s7.CLIENT_ROOT
DEFAULT_IMAGE_REPO = s7.DEFAULT_IMAGE_REPO
STYLE7_DIR_NAME = s7.STYLE7_DIR_NAME

ART_STYLE_LOCK = (
    "Match 100% the EXACT Chinese watercolor & soft luminous gouache painting technique, whisper-fine warm-brown "
    "contours, feathery hair strands, luminous crystalline eyes, armor details, colors, and proportions of the "
    "Reference Image (the character design master). STRICTLY NO thick black comic outlines, NO flat cel-shading, "
    "NO grid lines, NO borders, NO text, NO letters, NO shadows, NO ground, NO full-body character figure."
)


# ── Auto-Chin & Skull-Normalized Head Calibration (Eliminates Head Detachment & Ponytail Drift!) ─

def _analyze_head_chin_and_skull(
    head_img: Image.Image,
    use_skin_center: bool = False,
    is_back_view: bool = False,
) -> tuple[float, float, float]:
    """Return (chin_pivot_x_norm, chin_pivot_y_norm_bottom, skull_height_ratio).

    - On front / front-3/4 views (S / SE), uses porcelain face skin-color centroid inside the
      lower 65% of the head to lock cx_face DEAD-CENTER on the nose & chin (eliminating the
      42px hair/ponytail shift seen on Zhao Yun!).
    - On back / side views (N / NE / E), uses OpenCV distanceTransform maximum inscribed circle.
    - Then scans straight down in a narrow band below cx to find the EXACT chin bottom edge.
    """
    arr = np.array(head_img.convert("RGBA"), dtype=np.uint8)
    mask = (arr[:, :, 3] > 24).astype(np.uint8)
    if not mask.any():
        return 0.50, 0.12, 1.0
    h, w = mask.shape

    dist = cv2.distanceTransform(mask, cv2.DIST_L2, 5)
    # On straight-back N view with waist-length draping hair (h > 1.25 * w), the widest inscribed circle
    # can land in the middle of the flowing hair instead of the skull, stacking the hair like a tower!
    if is_back_view and float(h) > 1.25 * float(w):
        dist_upper = dist.copy()
        skull_band_y = max(16, min(int(h * 0.55), int(w * 0.85)))
        dist_upper[skull_band_y:, :] = 0.0
        _, max_r, _, max_loc = cv2.minMaxLoc(dist_upper)
    else:
        _, max_r, _, max_loc = cv2.minMaxLoc(dist)
    cx_skull, cy_skull = float(max_loc[0]), float(max_loc[1])
    r_skull = max(8.0, float(max_r))

    skin_bot_y: float | None = None
    if use_skin_center:
        r = arr[:, :, 0].astype(np.int16)
        g = arr[:, :, 1].astype(np.int16)
        b = arr[:, :, 2].astype(np.int16)
        a = arr[:, :, 3]
        # Covers porcelain AND warm ruddy complexions (e.g., Guan Yu's iconic ruddy face!)
        skin = (a > 200) & (r > 180) & (g > 125) & (b > 95) & (r - b > 14) & (r >= g) & (g >= b - 12)
        skin[: int(h * 0.25), :] = False
        s_ys, s_xs = np.where(skin)
        if s_xs.size >= 600:
            cx_skull = float(np.median(s_xs))
            cy_skull = float(np.median(s_ys))
            skin_bot_y = float(np.percentile(s_ys, 96))

    # True chin sits at the LOWEST opaque pixel directly below cx_skull — EXCEPT on long-beard heroes
    # (Guan Yu, Huang Zhong, Jiang Ziya, Taishang Laojun...) where the lowest pixel is the beard tip!
    # When a beard hangs >14% below face skin bottom, anchor chin to true jaw (skin_bot_y) so beard drapes over chest!
    chin_x_norm = float(np.clip(cx_skull / max(1.0, float(w)), 0.22, 0.78))
    band_x0 = max(0, int(round(cx_skull - r_skull * 0.14)))
    band_x1 = min(w, int(round(cx_skull + r_skull * 0.14)) + 1)
    band_ys = np.where(mask[:, band_x0:band_x1].any(axis=1))[0]
    if band_ys.size > 0:
        # Cap at skull lower edge so long beards (SE) or dangling back ponytails (NE) drape over armor instead of floating the head!
        true_chin_y = min(float(band_ys.max()), cy_skull + r_skull * 1.08)
    else:
        true_chin_y = min(float(h - 1), cy_skull + r_skull * 0.86)
    if skin_bot_y is not None and (true_chin_y - skin_bot_y) > 0.14 * float(h):
        chin_y_px = min(float(h - 1), skin_bot_y + 0.03 * float(h))
        chin_y_bottom = float(np.clip((float(h) - chin_y_px) / max(1.0, float(h)), 0.04, 0.62))
    else:
        chin_y_px = max(cy_skull, true_chin_y - r_skull * 0.08)
        max_pivot_y = 0.68 if (is_back_view and float(h) > 1.25 * float(w)) else 0.45
        chin_y_bottom = float(np.clip((float(h) - chin_y_px) / max(1.0, float(h)), 0.04, max_pivot_y))

    skull_diam = 2.0 * r_skull
    skull_ratio = float(np.clip(skull_diam / max(1.0, float(h)), 0.36, 0.95))
    return round(chin_x_norm, 4), round(chin_y_bottom, 4), round(skull_ratio, 4)


def _calibrate_head_spec_in_layout(
    layout: dict,
    head_img: Image.Image,
    desired_skull_px: float = 245.0,
    head_bone_y: float = 556.0,
    use_skin_center: bool = False,
    is_back_view: bool = False,
) -> None:
    """Seat Bone_Head firmly into the collar & calibrate head pivot/scale."""
    chin_x, chin_y, skull_ratio = _analyze_head_chin_and_skull(
        head_img, use_skin_center=use_skin_center, is_back_view=is_back_view
    )
    target_h = int(round(np.clip(desired_skull_px / skull_ratio, 330.0, 560.0)))
    for b in layout.get("bones", []):
        if b["name"] == "Bone_Head":
            b["pos"] = [512.0, head_bone_y]
    for p in layout.get("parts", []):
        if p["id"] in ("head_normal", "head_hit"):
            p["pivot"] = [chin_x, chin_y]
            p["targetHeight"] = target_h
            p["offset"] = [0.0, 0.0]


# ── Spine-Animation-AI SIFT + RANSAC Auto-Alignment directly onto Approved Design Masters ─────────

def _sift_align_layout_to_design(
    layout: dict,
    parts_raw: dict[str, Image.Image],
    ref_png: Path,
    dir_tag: str,
) -> dict:
    """Apply spine-animation-ai SIFT + RANSAC similarity alignment (cv2.estimateAffinePartial2D)
    to lock every part's EXACT scale and every bone's EXACT position directly to the approved
    1024x1024 directional design master (dir_{N,NE,E,SE,S}.png) — eliminating body disproportion!
    """
    if not ref_png.is_file():
        return layout
    ref_rgba = np.array(Image.open(ref_png).convert("RGBA"), dtype=np.uint8)
    ref_mask = (ref_rgba[:, :, 3] > 24).astype(np.uint8) * 255
    ys_ref, xs_ref = np.where(ref_mask > 0)
    if xs_ref.size == 0:
        return layout

    ref_h_opaque = float(ys_ref.max() - ys_ref.min() + 1)
    ref_bottom_y = float(ys_ref.max())
    # Measure body center X from the lower 55% (torso + legs, ignoring side hair/weapons)
    lower_y0 = int(ys_ref.min() + ref_h_opaque * 0.45)
    _, lower_xs = np.where(ref_mask[lower_y0 : int(ys_ref.max()) + 1, :] > 0)
    ref_body_cx = float(np.median(lower_xs)) if lower_xs.size > 0 else 512.0

    # Keep figure comfortably grounded at feetGroundY=945 and height <= 865px inside 1024 canvas
    feet_y = float(layout.get("feetGroundY", 945.0))
    norm_scale = min(1.0, 860.0 / max(1.0, ref_h_opaque))

    def _to_canvas(x_ref: float, y_ref: float) -> tuple[float, float]:
        cx = 512.0 + (x_ref - ref_body_cx) * norm_scale
        cy = feet_y - (ref_bottom_y - y_ref) * norm_scale
        return cx, cy

    ref_gray = cv2.cvtColor(ref_rgba[:, :, :3], cv2.COLOR_RGB2GRAY)
    sift = cv2.SIFT_create(nfeatures=0, contrastThreshold=0.015, edgeThreshold=20)
    ref_kp, ref_des = sift.detectAndCompute(ref_gray, ref_mask)
    if ref_des is None or len(ref_kp) < 8:
        return layout
    flann = cv2.FlannBasedMatcher(dict(algorithm=1, trees=5), dict(checks=150))

    part_by_id = {p["id"]: p for p in layout["parts"]}
    bone_by_name = {b["name"]: b for b in layout["bones"]}

    # 1. Run SIFT + RANSAC per part (excluding head_hit & weapon which stays cleanly upright at hand)
    matched: dict[str, dict] = {}
    for pid, spec in part_by_id.items():
        if pid == "head_hit" or pid.startswith("weapon_") or pid not in parts_raw:
            continue
        im = parts_raw[pid]
        arr = np.array(im.convert("RGBA"), dtype=np.uint8)
        ph, pw = arr.shape[:2]
        pg = cv2.cvtColor(arr[:, :, :3], cv2.COLOR_RGB2GRAY)
        pm = (arr[:, :, 3] > 24).astype(np.uint8) * 255
        kp, des = sift.detectAndCompute(pg, pm)
        if des is None or len(kp) < 4:
            continue
        try:
            raw_matches = flann.knnMatch(des, ref_des, k=2)
        except cv2.error:
            continue
        good = [m[0] for m in raw_matches if len(m) == 2 and m[0].distance < 0.82 * m[1].distance]
        if len(good) < 5:
            continue
        src_pts = np.float32([kp[m.queryIdx].pt for m in good]).reshape(-1, 1, 2)
        dst_pts = np.float32([ref_kp[m.trainIdx].pt for m in good]).reshape(-1, 1, 2)
        M, inliers = cv2.estimateAffinePartial2D(src_pts, dst_pts, method=cv2.RANSAC, ransacReprojThreshold=8.0)
        if M is None or inliers is None:
            continue
        n_inl = int(inliers.sum())
        min_req = 12 if pid == "head_normal" else 5
        if n_inl < min_req:
            continue
        sc = float(math.hypot(M[0, 0], M[1, 0]))
        rot_deg = float(math.degrees(math.atan2(M[1, 0], M[0, 0])))
        if not (0.25 <= sc <= 3.5) or abs(rot_deg) > 32.0:
            continue
        # Map center of the part crop into normalized 1024 canvas
        center_pt = np.float32([[[pw * 0.5, ph * 0.5]]])
        ref_center = cv2.transform(center_pt, M)[0, 0]
        cx, cy = _to_canvas(float(ref_center[0]), float(ref_center[1]))
        h_scaled = float(ph) * sc * norm_scale
        w_scaled = float(pw) * sc * norm_scale
        # Sanity bounds per part category (reject off-center hair/cape/skirt SIFT mislocks like x=869 or x=280!)
        if not (90.0 <= h_scaled <= 680.0 and 120.0 <= cx <= 904.0 and 60.0 <= cy <= 960.0):
            continue
        if pid in ("hair_back", "cape_scarf", "cape_back", "skirt_front", "skirt_back") and abs(cx - 512.0) > 165.0:
            continue
        if pid == "skirt_front" and h_scaled < 190.0:
            continue
        matched[pid] = {
            "cx": cx,
            "cy": cy,
            "w": w_scaled,
            "h": h_scaled,
            "inliers": n_inl,
            "rot": rot_deg,
        }

    # 2. Apply matched boxes directly to part targetHeight and bone pivot positions
    def _apply_box(pid: str, cx: float, cy: float, w: float, h: float) -> None:
        spec = part_by_id.get(pid)
        if spec is None:
            return
        spec["targetHeight"] = int(round(np.clip(h, 90.0, 680.0)))
        spec["offset"] = [0.0, 0.0]
        px, py = float(spec["pivot"][0]), float(spec["pivot"][1])
        bx = cx + (px - 0.5) * w
        by = cy + (0.5 - py) * h
        b = bone_by_name.get(spec["bone"])
        if b is not None:
            b["pos"] = [round(bx, 1), round(by, 1)]

    # Apply core matched parts first
    for pid, m in matched.items():
        _apply_box(pid, m["cx"], m["cy"], m["w"], m["h"])

    # Determine authoritative torso frame (from matched torso or head+feet fallback).
    # Reject false tiny/low OR bloated torso matches (e.g. waist patch h<210, or torso swallowing skirt/legs h>330 / bot>feet_y-165).
    if (
        "torso" in matched
        and 210.0 <= matched["torso"]["h"] <= 330.0
        and (matched["torso"]["cy"] - matched["torso"]["h"] * 0.5) <= 580.0
        and (matched["torso"]["cy"] + matched["torso"]["h"] * 0.5) <= feet_y - 165.0
    ):
        tm = matched["torso"]
        torso_cx, torso_cy, torso_w, torso_h = tm["cx"], tm["cy"], tm["w"], tm["h"]
        torso_top = torso_cy - torso_h * 0.5
        torso_bot = torso_cy + torso_h * 0.5
    else:
        # Derive clean torso frame between matched head chin and feet
        head_chin_y = bone_by_name["Bone_Head"]["pos"][1] if "Bone_Head" in bone_by_name else 470.0
        torso_top = head_chin_y - 18.0
        torso_h = np.clip((feet_y - torso_top) * 0.64, 240.0, 440.0)
        torso_cy = torso_top + torso_h * 0.5
        torso_cx = 512.0
        torso_w = torso_h * 0.78
        torso_bot = torso_top + torso_h
        if "torso" in part_by_id and "torso" in parts_raw:
            im = parts_raw["torso"]
            tw = torso_h * (im.width / max(1.0, float(im.height)))
            _apply_box("torso", torso_cx, torso_cy, tw, torso_h)

    # Ensure head ALWAYS overlaps collar solidly (>= 38px deep into torso top -> ZERO neck gap even on low-cut robes during Sprint bounce!)
    if "Bone_Head" in bone_by_name:
        hb = bone_by_name["Bone_Head"]
        hb["pos"][1] = round(float(np.clip(hb["pos"][1], torso_top + 38.0, torso_top + 64.0)), 1)

    # 3. Synthesize any unmatched limbs (legs / arms / skirts / cape / tail) in exact proportion to matched body!
    # Legs: reject false tiny SIFT robe-fold matches (h < 215px) or upper-torso/beard false matches (cy < torso_cy + 0.10*torso_h)!
    leg_ids = [lid for lid in ("leg_front", "leg_back") if lid in part_by_id and lid in parts_raw]
    matched_legs = [
        lid for lid in leg_ids
        if lid in matched and matched[lid]["h"] >= 215.0 and matched[lid]["cy"] >= torso_cy + torso_h * 0.10
    ]
    # Prevent both legs from collapsing onto the same boot when SIFT matches identical boot silhouettes
    if len(matched_legs) == 2 and dir_tag in ("S", "N", "SE", "NE"):
        lf_cx, lb_cx = matched["leg_front"]["cx"], matched["leg_back"]["cx"]
        if abs(lf_cx - lb_cx) < 42.0:
            keep = ("leg_front" if lf_cx >= torso_cx else "leg_back") if dir_tag == "NE" else ("leg_back" if lb_cx >= torso_cx else "leg_front")
            matched_legs = [keep]
    if len(matched_legs) == 1:
        # Mirror matched partner leg symmetrically across torso_cx with identical height!
        m_id = matched_legs[0]
        u_id = leg_ids[1] if leg_ids[0] == m_id else leg_ids[0]
        mm = matched[m_id]
        im_u = parts_raw[u_id]
        uh = mm["h"]
        uw = uh * (im_u.width / max(1.0, float(im_u.height)))
        if dir_tag in ("S", "N"):
            ucx = 2.0 * torso_cx - mm["cx"]
            ucy = mm["cy"]
        elif dir_tag == "E":
            ucx = torso_cx + (18.0 if u_id == "leg_back" else -18.0)
            ucy = mm["cy"] - (8.0 if u_id == "leg_back" else -8.0)
        elif dir_tag == "SE":
            ucx = torso_cx + (34.0 if u_id == "leg_back" else -26.0)
            ucy = mm["cy"] + (-14.0 if u_id == "leg_back" else 14.0)
        else:  # NE
            ucx = torso_cx + (-34.0 if u_id == "leg_back" else 26.0)
            ucy = mm["cy"] + (14.0 if u_id == "leg_back" else -14.0)
        _apply_box(u_id, ucx, ucy, uw, uh)
    elif len(matched_legs) == 0 and leg_ids:
        # Derive leg height directly from torso waist/hem to feet_y!
        hip_y = max(torso_cy + torso_h * 0.12, feet_y - 310.0)
        lh = float(np.clip(feet_y - hip_y + 32.0, 250.0, 345.0))
        for lid in leg_ids:
            im_l = parts_raw[lid]
            lw = lh * (im_l.width / max(1.0, float(im_l.height)))
            if dir_tag in ("S", "N"):
                lcx = torso_cx + (-56.0 if lid == "leg_front" else 56.0)
                lcy = feet_y - lh * 0.5
            elif dir_tag == "E":
                lcx = torso_cx + (-18.0 if lid == "leg_front" else 22.0)
                lcy = feet_y - lh * 0.5 - (6.0 if lid == "leg_back" else 0.0)
            elif dir_tag == "SE":
                lcx = torso_cx + (-28.0 if lid == "leg_front" else 34.0)
                lcy = feet_y - lh * 0.5 - (12.0 if lid == "leg_back" else 0.0)
            else:
                lcx = torso_cx + (28.0 if lid == "leg_front" else -34.0)
                lcy = feet_y - lh * 0.5 - (12.0 if lid == "leg_front" else 0.0)
            _apply_box(lid, lcx, lcy, lw, lh)

    # Enforce level boot grounding for symmetrical straight front (S) & back (N) views
    # so SIFT never lifts one symmetric boot higher than the other in neutral stance!
    if dir_tag in ("S", "N") and len(leg_ids) == 2:
        lf_spec, lb_spec = part_by_id["leg_front"], part_by_id["leg_back"]
        lf_b, lb_b = bone_by_name["Bone_LegFront"], bone_by_name["Bone_LegBack"]
        common_lh = int(round(np.clip(max(lf_spec["targetHeight"], lb_spec["targetHeight"]), 240.0, 355.0)))
        for lid, lspec, lb in (("leg_front", lf_spec, lf_b), ("leg_back", lb_spec, lb_b)):
            lspec["targetHeight"] = common_lh
            # Place hip pivot so boot bottom rests squarely at feet_y = 945
            py = float(lspec["pivot"][1])
            lb["pos"][1] = round(feet_y - py * common_lh, 1)
            # Keep symmetric stance X around torso_cx
            dx = abs(lb["pos"][0] - torso_cx)
            dx = float(np.clip(dx, 38.0, 82.0))
            lb["pos"][0] = round(torso_cx + (-dx if lid == "leg_front" else dx), 1)
    elif dir_tag == "E" and len(leg_ids) == 2:
        # In pure side profile (E/W), keep hips tightly beneath pelvis (prevents wide archer-lunge SIFT splits)
        for lb in (bone_by_name["Bone_LegFront"], bone_by_name["Bone_LegBack"]):
            lb["pos"][0] = round(torso_cx + float(np.clip(lb["pos"][0] - torso_cx, -34.0, 34.0)), 1)
    elif dir_tag == "SE" and len(leg_ids) == 2:
        # Enforce clean 3/4 diagonal left/right leg separation (prevents both wide-lunge skirt detachment AND 1-leg stacking!)
        bone_by_name["Bone_LegFront"]["pos"][0] = round(torso_cx + float(np.clip(bone_by_name["Bone_LegFront"]["pos"][0] - torso_cx, -46.0, -18.0)), 1)
        bone_by_name["Bone_LegBack"]["pos"][0] = round(torso_cx + float(np.clip(bone_by_name["Bone_LegBack"]["pos"][0] - torso_cx, 18.0, 48.0)), 1)
    elif dir_tag == "NE" and len(leg_ids) == 2:
        bone_by_name["Bone_LegBack"]["pos"][0] = round(torso_cx + float(np.clip(bone_by_name["Bone_LegBack"]["pos"][0] - torso_cx, -46.0, -18.0)), 1)
        bone_by_name["Bone_LegFront"]["pos"][0] = round(torso_cx + float(np.clip(bone_by_name["Bone_LegFront"]["pos"][0] - torso_cx, 18.0, 48.0)), 1)
    if dir_tag in ("E", "SE", "NE") and len(leg_ids) == 2:
        # Prevent one-legged hop / flamingo SIFT locks in dir_E/SE/NE from leaving one boot floating >24px in Neutral
        lf_spec, lb_spec = part_by_id["leg_front"], part_by_id["leg_back"]
        lf_b, lb_b = bone_by_name["Bone_LegFront"], bone_by_name["Bone_LegBack"]
        if abs(int(lf_spec["targetHeight"]) - int(lb_spec["targetHeight"])) > 40:
            common_lh = int(round(np.clip(max(lf_spec["targetHeight"], lb_spec["targetHeight"]), 240.0, 345.0)))
            lf_spec["targetHeight"] = common_lh
            lb_spec["targetHeight"] = common_lh
        for lid, lspec, lb in (("leg_front", lf_spec, lf_b), ("leg_back", lb_spec, lb_b)):
            py = float(lspec["pivot"][1])
            lh_cur = float(lspec["targetHeight"])
            boot_bot = float(lb["pos"][1]) + py * lh_cur
            recede = 12.0 if ((dir_tag == "SE" and lid == "leg_back") or (dir_tag == "NE" and lid == "leg_front") or (dir_tag == "E" and lid == "leg_back")) else 0.0
            if boot_bot < feet_y - 24.0 or boot_bot > feet_y + 8.0:
                lb["pos"][1] = round((feet_y - recede) - py * lh_cur, 1)

    # Arms: anchor cleanly at matched torso shoulder height with matching body scale!
    # Reject false SIFT matches on arms (e.g. ornate pauldron matching crown/hair above collar or below waist).
    for aid in ("arm_front", "arm_back"):
        if aid in matched:
            am = matched[aid]
            if am["cy"] < torso_top + 10.0 or am["cy"] > torso_cy + torso_h * 0.35 or am["h"] < 140.0 or am["h"] > 380.0:
                matched.pop(aid, None)
    arm_ids = [aid for aid in ("arm_front", "arm_back") if aid in part_by_id and aid in parts_raw]
    matched_arms = [aid for aid in arm_ids if aid in matched]
    shoulder_y = torso_top + torso_h * 0.14
    if len(matched_arms) == 1:
        m_id = matched_arms[0]
        u_id = arm_ids[1] if arm_ids[0] == m_id else arm_ids[0]
        mm = matched[m_id]
        im_u = parts_raw[u_id]
        uh = mm["h"]
        uw = uh * (im_u.width / max(1.0, float(im_u.height)))
        if dir_tag in ("S", "N"):
            # Pull shoulders tightly into torso upper edges so pauldrons never float away from chest
            dx = float(np.clip(abs(mm["cx"] - torso_cx), torso_w * 0.24, torso_w * 0.34))
            _apply_box(m_id, torso_cx + (-dx if m_id == "arm_front" else dx), mm["cy"], mm["w"], mm["h"])
            ucx = torso_cx + (dx if m_id == "arm_front" else -dx)
            ucy = mm["cy"]
        else:
            dx = max(20.0, torso_w * 0.20)
            ucx = torso_cx + (dx if u_id == "arm_back" else -dx)
            ucy = mm["cy"]
        _apply_box(u_id, ucx, ucy, uw, uh)
    elif len(matched_arms) == 0 and arm_ids:
        ah = float(np.clip(torso_h * 0.60, 200.0, 300.0))
        for aid in arm_ids:
            im_a = parts_raw[aid]
            aw = ah * (im_a.width / max(1.0, float(im_a.height)))
            if dir_tag in ("S", "N"):
                side = -1.0 if aid == "arm_front" else 1.0
                acx = torso_cx + side * max(56.0, torso_w * 0.30)
                acy = shoulder_y + ah * 0.36
            else:
                side = -1.0 if aid == "arm_front" else 1.0
                acx = torso_cx + side * max(22.0, torso_w * 0.20)
                acy = shoulder_y + ah * 0.36
            _apply_box(aid, acx, acy, aw, ah)
    # Prevent wide outward-extended S-view arm sprites from collapsing shoulder pivots onto chest center
    if dir_tag == "S" and "Bone_ArmFront" in bone_by_name and "Bone_ArmBack" in bone_by_name:
        min_sh_dx = max(58.0, torso_w * 0.28)
        af_b, ab_b = bone_by_name["Bone_ArmFront"], bone_by_name["Bone_ArmBack"]
        if (torso_cx - af_b["pos"][0]) < min_sh_dx:
            af_b["pos"][0] = round(torso_cx - min_sh_dx, 1)
        if (ab_b["pos"][0] - torso_cx) < min_sh_dx:
            ab_b["pos"][0] = round(torso_cx + min_sh_dx, 1)
    # Keep shoulder pivots solidly in the upper torso band (never dropped down to pelvis/waist!)
    for abn in ("Bone_ArmFront", "Bone_ArmBack"):
        if abn in bone_by_name:
            bone_by_name[abn]["pos"][1] = round(
                float(np.clip(bone_by_name[abn]["pos"][1], torso_top + 14.0, torso_top + torso_h * 0.38)),
                1,
            )

    # Unmatched cape / tail / skirt: anchor cleanly to torso shoulder/waist
    for extra_id in ("cape_back", "cape_scarf", "hair_back", "monkey_tail", "hair_tassel", "skirt_front", "skirt_back"):
        if extra_id in part_by_id and extra_id not in matched and extra_id in parts_raw:
            spec = part_by_id[extra_id]
            im_e = parts_raw[extra_id]
            if extra_id in ("skirt_front", "skirt_back"):
                eh = float(np.clip(torso_h * 0.68, 200.0, 320.0))
                ew = eh * (im_e.width / max(1.0, float(im_e.height)))
                _apply_box(extra_id, torso_cx, torso_bot - eh * 0.25, ew, eh)
            elif extra_id in ("cape_back", "cape_scarf", "hair_back"):
                eh = float(np.clip(torso_h * 1.08, 300.0, 520.0))
                ew = eh * (im_e.width / max(1.0, float(im_e.height)))
                cx_e = torso_cx if dir_tag in ("S", "N") else torso_cx - ew * 0.25
                _apply_box(extra_id, cx_e, shoulder_y + eh * 0.42, ew, eh)
            elif extra_id == "monkey_tail":
                eh = float(np.clip(torso_h * 0.85, 240.0, 360.0))
                ew = eh * (im_e.width / max(1.0, float(im_e.height)))
                _apply_box(extra_id, torso_cx - torso_w * 0.45, torso_cy + torso_h * 0.05, ew, eh)

    # 4. Anchor Pelvis & Weapon cleanly to the solved limbs
    if "Bone_Pelvis" in bone_by_name and "Bone_LegFront" in bone_by_name and "Bone_LegBack" in bone_by_name:
        lf = bone_by_name["Bone_LegFront"]["pos"]
        lb = bone_by_name["Bone_LegBack"]["pos"]
        bone_by_name["Bone_Pelvis"]["pos"] = [
            round((lf[0] + lb[0]) * 0.5, 1),
            round(min(lf[1], lb[1]) - 28.0, 1),
        ]

    # Attach weapon cleanly near the gripping hand (parent arm's lower-outer region)
    for pid, spec in part_by_id.items():
        if not pid.startswith("weapon_"):
            continue
        wb = bone_by_name.get(spec["bone"])
        if wb is None:
            continue
        parent_arm_name = wb.get("parent", "Bone_ArmFront")
        arm_b = bone_by_name.get(parent_arm_name)
        arm_pid = "arm_back" if parent_arm_name == "Bone_ArmBack" else "arm_front"
        arm_spec = part_by_id.get(arm_pid)
        if arm_b is not None and arm_spec is not None:
            ah = float(arm_spec["targetHeight"])
            if dir_tag in ("S", "N"):
                wx = arm_b["pos"][0] + (62.0 if parent_arm_name == "Bone_ArmBack" else -62.0)
                wy = arm_b["pos"][1] + ah * 0.66
            else:
                wx = arm_b["pos"][0] + ah * 0.36
                wy = arm_b["pos"][1] + ah * 0.56
            wb["pos"] = [round(wx, 1), round(wy, 1)]
        spec["targetHeight"] = int(round(np.clip(ref_h_opaque * norm_scale * 0.52, 390.0, 490.0)))
        spec["offset"] = [0.0, 0.0]

    # Ground Root squarely at feet_y AND re-center entire solved skeleton around torso_cx -> 512.0
    # so the character ALWAYS stands dead-center above the contact shadow (zero off-center cape drift!).
    shift_x = 512.0 - torso_cx
    for b in layout.get("bones", []):
        if b["name"] != "Root":
            b["pos"][0] = round(float(b["pos"][0]) + shift_x, 1)
    if dir_tag in ("S", "N") and "Bone_Head" in bone_by_name:
        bone_by_name["Bone_Head"]["pos"][0] = 512.0
    for sk_b in ("Bone_Skirt", "Bone_SkirtFront"):
        if dir_tag in ("S", "N") and sk_b in bone_by_name:
            bone_by_name[sk_b]["pos"][0] = 512.0
    if "Root" in bone_by_name:
        bone_by_name["Root"]["pos"] = [512.0, feet_y]

    print(
        f"  [SIFT-ALIGN {dir_tag}] {len(matched)}/{len(part_by_id)} parts locked to design master "
        f"(matched={sorted(matched.keys())})",
        flush=True,
    )
    return layout


# ── 5 COMPLETELY DISTINCT 30fps Directional Run & Idle Curves ─────────────────────────────────────

def _make_idle_clip(bone_names: list[str], dir_tag: str) -> dict:
    """Gentle breathing idle tailored per view (N/NE/E/SE/S) with zero head separation."""
    anim_bones = [bn for bn in bone_names if bn not in ("Root", "Bone_Pelvis", "Bone_LegFrontKnee", "Bone_LegBackKnee")]
    is_back = dir_tag in ("N", "NE")
    rows = [
        (0.000, (0.0, 0.0),  0.0,  0.0,  0.0,  0.0,  0.0,  0.0),
        (0.600, (0.0, 5.0), -1.0 if dir_tag in ("E", "SE", "NE") else 0.0, 1.2, -4.0, 4.0, -3.5, 2.5),
        (1.200, (0.0, 0.0),  0.0,  0.0,  0.0,  0.0,  0.0,  0.0),
    ]
    kfs = []
    for t, pel, spine, head, arm_f, arm_b, cape, weap in rows:
        rot = {}
        for bn in anim_bones:
            if bn == "Bone_Spine": rot[bn] = spine
            elif bn == "Bone_Head": rot[bn] = head
            elif bn == "Bone_ArmFront": rot[bn] = arm_f
            elif bn == "Bone_ArmBack": rot[bn] = arm_b
            elif any(k in bn for k in ("Cape", "Hair", "Tail", "Ribbon", "Tassel", "Skirt")):
                rot[bn] = cape * (1.2 if is_back else 0.9)
            elif bn.startswith("Bone_Weapon"): rot[bn] = weap
            else: rot[bn] = 0.0
        kfs.append({"t": t, "pelvisPos": [pel[0], pel[1]], "rot": rot})
    return {"fps": 30, "durationSec": 1.2, "loop": True, "eventName": "", "eventTimeSec": -1.0, "expression": "Normal", "keyframes": kfs}


def build_directional_run_clip(bone_names: list[str], dir_tag: str) -> dict:
    """Build one of 5 genuinely distinct 8-phase 30fps directional run curves with ZERO boneScale
    compression (every limb stays 1.0x crisp rigid art — NO squashing/stretching!).
      - E  : Pure 90-deg East side sprint (anchored hip <=10px, true 8-phase 2-bone knee stride)
      - SE : True 45-deg Front-Right diagonal run (down-right stride axis, 2-bone knee, open 3/4 chest)
      - NE : True 45-deg Back-Right diagonal run (up-right receding stride axis, trailing heel kick)
      - S  : Pure South front run toward camera (ZERO scale squash, ZERO sideways knee kink; crisp stride lift + hip/shoulder sway)
      - N  : Pure North back run away from camera (ZERO scale squash, ZERO sideways knee kink; crisp alternating stride + cape bounce)
    """
    anim_bones = [bn for bn in bone_names if bn not in ("Root", "Bone_Pelvis", "Bone_LegFrontKnee", "Bone_LegBackKnee")]

    if dir_tag == "E":
        # TRUE 90-DEG EAST ATHLETIC SPRINT (0.467s snappy cadence, natural chibi stride + smooth -68 deg knee fold!)
        rows = [
            (0.000, ( 5,  5.5), ( 12,  -4), (-12,   6), (-11,   4), ( 11,   3), -8.5,  5.2, -42.0,  38.0,  16.0,  28.0, -10.0, -26.0, -66.0, -26.0),
            (0.058, ( 2, -1.5), (  6,  -5), ( -6,   8), ( -6,   2), (  6,   2), -7.2,  4.4, -22.0,  20.0,   8.0,  12.0, -16.0, -10.0, -70.0, -20.0),
            (0.117, ( 0, -5.5), ( -6,  -4), (  6,  10), (  6,  -2), ( -6,   3), -7.8,  4.8,  14.0, -14.0,  -6.0, -12.0, -20.0,  16.0, -46.0, -23.0),
            (0.175, ( 4,  2.0), (-11,   5), ( 11,  -3), ( 10,  -3), (-10,   4), -8.5,  5.2,  34.0, -36.0, -14.0, -25.0, -54.0,  27.0, -16.0, -28.0),
            (0.233, ( 5,  5.5), (-12,   6), ( 12,  -4), ( 11,  -3), (-11,   4), -8.5,  5.2,  38.0, -42.0, -16.0, -26.0, -66.0,  28.0, -10.0, -26.0),
            (0.292, ( 2, -1.5), ( -6,   8), (  6,  -5), (  6,   2), ( -6,   2), -7.2,  4.4,  20.0, -22.0,  -8.0, -10.0, -70.0,  12.0, -16.0, -20.0),
            (0.350, ( 0, -5.5), (  6,  10), ( -6,  -4), ( -6,   3), (  6,  -2), -7.8,  4.8, -14.0,  14.0,   6.0,  16.0, -46.0, -12.0, -20.0, -23.0),
            (0.408, ( 4,  2.0), ( 11,  -3), (-11,   5), (-10,   4), ( 10,  -3), -8.5,  5.2, -36.0,  34.0,  14.0,  27.0, -16.0, -25.0, -54.0, -28.0),
            (0.467, ( 5,  5.5), ( 12,  -4), (-12,   6), (-11,   4), ( 11,   3), -8.5,  5.2, -42.0,  38.0,  16.0,  28.0, -10.0, -26.0, -66.0, -26.0),
        ]
    elif dir_tag == "SE":
        # TRUE 45-DEG FRONT-RIGHT DIAGONAL ATHLETIC SPRINT (0.467s cadence, mirrors to SW):
        # Smooth -7.5..-8.8 deg forward lean + fluid 52-deg chibi scissor (+26/-25) + -64 deg knee fold
        # (eliminates 60-120px torso pogo bounce while keeping feet planted on ground shadow!)
        rows = [
            (0.0000, ( 4,  5.5), ( 10,  -8), (-10,  10), ( -6,   4), (  6,  -4),  -8.6,  5.4, -30.0,  26.0,  16.0,  26.0,  -8.0, -25.0, -62.0, -24.0),
            (0.0583, ( 2, -1.5), (  5,  -5), ( -5,   8), ( -3,   2), (  3,  -2),  -7.4,  4.6, -16.0,  14.0,   8.0,  11.0, -14.0, -10.0, -66.0, -18.0),
            (0.1167, ( 0, -5.5), ( -5,   4), (  5,  -4), (  3,  -2), ( -3,   2),  -8.0,  5.0,  11.0, -11.0,  -5.0, -11.0, -18.0,  13.0, -44.0, -21.0),
            (0.1750, ( 3,  2.0), ( -9,   9), (  9,  -7), (  5,  -3), ( -5,   4),  -8.6,  5.4,  24.0, -27.0, -11.0, -24.0, -50.0,  25.0, -14.0, -25.0),
            (0.2333, ( 4,  5.5), (-10,  10), ( 10,  -8), (  6,  -4), ( -6,   4),  -8.6,  5.4,  26.0, -30.0, -13.0, -25.0, -62.0,  26.0,  -8.0, -24.0),
            (0.2917, ( 2, -1.5), ( -5,   8), (  5,  -5), (  3,  -2), ( -3,   2),  -7.4,  4.6,  14.0, -16.0,  -6.0, -10.0, -66.0,  11.0, -14.0, -18.0),
            (0.3500, ( 0, -5.5), (  5,  -4), ( -5,   4), ( -3,   2), (  3,  -2),  -8.0,  5.0, -11.0,  11.0,   6.0,  13.0, -44.0, -11.0, -18.0, -21.0),
            (0.4083, ( 3,  2.0), (  9,  -7), ( -9,   9), ( -5,   4), (  5,  -3),  -8.6,  5.4, -27.0,  24.0,  14.0,  25.0, -14.0, -24.0, -50.0, -25.0),
            (0.4667, ( 4,  5.5), ( 10,  -8), (-10,  10), ( -6,   4), (  6,  -4),  -8.6,  5.4, -30.0,  26.0,  16.0,  26.0,  -8.0, -25.0, -62.0, -24.0),
        ]
    elif dir_tag == "NE":
        # TRUE 45-DEG BACK-RIGHT DIAGONAL ATHLETIC SPRINT (0.467s cadence, mirrors to NW):
        # Smooth -7.4..-8.6 deg forward lean + fluid 52-deg chibi scissor (+25/-26) + -64 deg trailing knee fold,
        # waist-level spear-carrying arm + zero torso pogo bounce!
        rows = [
            (0.0000, ( 4,  5.5), ( 10,   9), (-10,  -8), ( -4,  -2), (  4,   2),  -8.6,  5.2, -20.0,  18.0,  12.0,  25.0,  -8.0, -26.0, -64.0, -25.0),
            (0.0583, ( 2, -1.5), (  5,   5), ( -5,  -5), ( -2,  -1), (  2,   1),  -7.4,  4.4, -10.0,   9.0,   7.0,  10.0, -14.0, -10.0, -68.0, -19.0),
            (0.1167, ( 0, -5.5), ( -5,  -4), (  5,   4), (  2,   1), ( -2,  -1),  -8.0,  4.8,   6.0,  -9.0,  -4.0, -11.0, -20.0,  13.0, -42.0, -22.0),
            (0.1750, ( 3,  2.0), ( -9,  -7), (  9,   8), (  4,   2), ( -4,  -2),  -8.6,  5.2,  13.0, -21.0, -10.0, -25.0, -52.0,  24.0, -14.0, -26.0),
            (0.2333, ( 4,  5.5), (-10,  -8), ( 10,   9), (  4,   2), ( -4,  -2),  -8.6,  5.2,  15.0, -23.0, -12.0, -26.0, -64.0,  25.0,  -8.0, -25.0),
            (0.2917, ( 2, -1.5), ( -5,  -5), (  5,   5), (  2,   1), ( -2,  -1),  -7.4,  4.4,   7.0, -12.0,  -6.0, -10.0, -68.0,  10.0, -14.0, -19.0),
            (0.3500, ( 0, -5.5), (  5,   4), ( -5,  -4), ( -2,  -1), (  2,   1),  -8.0,  4.8,  -9.0,   7.0,   6.0,  13.0, -42.0, -11.0, -20.0, -22.0),
            (0.4083, ( 3,  2.0), (  9,   8), ( -9,  -7), ( -4,  -2), (  4,   2),  -8.6,  5.2, -16.0,  16.0,  10.0,  24.0, -14.0, -25.0, -52.0, -26.0),
            (0.4667, ( 4,  5.5), ( 10,   9), (-10,  -8), ( -4,  -2), (  4,   2),  -8.6,  5.2, -20.0,  18.0,  12.0,  25.0,  -8.0, -26.0, -64.0, -25.0),
        ]
    else:
        # Fallback pure S/N sprint curve (0.467s cadence)
        rows = [
            (0.000, ( 5,  20), ( 0,  42), ( 0, -10), ( 0, -24), ( 0,  26),  4.5, -2.0, -32.0,  32.0,  12.0,  4.0, 0.0, -4.0, 0.0, -18.0),
            (0.058, ( 2,   6), ( 0,  30), ( 0,  -8), ( 0, -16), ( 0,  18),  3.0, -1.4, -22.0,  22.0,   8.0,  2.5, 0.0, -2.5, 0.0, -12.0),
            (0.117, ( 0, -14), ( 0, -10), ( 0,  20), ( 0,  14), ( 0, -14), -2.0,  1.0,  14.0, -14.0,  -5.0, -2.5, 0.0,  3.0, 0.0,  10.0),
            (0.175, (-3,   6), ( 0, -12), ( 0,  34), ( 0,  22), ( 0, -20), -3.8,  1.6,  26.0, -26.0, -10.0, -3.5, 0.0,  4.0, 0.0,  15.0),
            (0.233, (-5,  20), ( 0, -10), ( 0,  42), ( 0,  26), ( 0, -24), -4.5,  2.0,  32.0, -32.0, -12.0, -4.0, 0.0,  4.0, 0.0,  18.0),
            (0.292, (-2,   6), ( 0,  -8), ( 0,  30), ( 0,  18), ( 0, -16), -3.0,  1.4,  22.0, -22.0,  -8.0, -2.5, 0.0,  2.5, 0.0,  12.0),
            (0.350, ( 0, -14), ( 0,  20), ( 0, -10), ( 0, -14), ( 0,  14),  2.0, -1.0, -14.0,  14.0,   5.0,  3.0, 0.0, -2.5, 0.0, -10.0),
            (0.408, ( 3,   6), ( 0,  34), ( 0, -12), ( 0, -20), ( 0,  22),  3.8, -1.6, -26.0,  26.0,  10.0,  4.0, 0.0, -3.5, 0.0, -15.0),
            (0.467, ( 5,  20), ( 0,  42), ( 0, -10), ( 0, -24), ( 0,  26),  4.5, -2.0, -32.0,  32.0,  12.0,  4.0, 0.0, -4.0, 0.0, -18.0),
        ]

    is_back = dir_tag in ("N", "NE")
    kfs = []
    for (t, pel, lf_p, lb_p, af_p, ab_p, sp, hd, af, ab, wp, lf, kf, lb, kb, trail) in rows:
        rot = {}
        for bn in anim_bones:
            if bn == "Bone_Spine": rot[bn] = sp
            elif bn == "Bone_Head": rot[bn] = hd
            elif bn == "Bone_ArmFront": rot[bn] = af
            elif bn == "Bone_ArmBack": rot[bn] = ab
            elif bn == "Bone_LegFront": rot[bn] = lf
            elif bn == "Bone_LegBack": rot[bn] = lb
            elif bn == "Bone_SkirtFront": rot[bn] = trail * 0.55
            elif bn == "Bone_SkirtBack": rot[bn] = trail * 0.85
            elif bn.startswith("Bone_Weapon"): rot[bn] = wp
            elif bn == "Bone_HairBack":
                rot[bn] = trail * 0.22
            elif any(k in bn for k in ("Cape", "Hair", "Tail", "Ribbon", "Tassel", "Plume")):
                rot[bn] = trail * (1.2 if is_back else 1.0)
            else:
                rot[bn] = 0.0
        if dir_tag in ("E", "SE", "NE"):
            rot["Bone_LegFrontKnee"] = kf
            rot["Bone_LegBackKnee"] = kb
        bone_pos = {
            "Bone_LegFront": [lf_p[0], lf_p[1]],
            "Bone_LegBack": [lb_p[0], lb_p[1]],
            "Bone_ArmFront": [af_p[0], af_p[1]],
            "Bone_ArmBack": [ab_p[0], ab_p[1]],
        }
        kfs.append({
            "t": t,
            "pelvisPos": [pel[0], pel[1]],
            "bonePos": bone_pos,
            "rot": rot,
        })
    return {"fps": 30, "durationSec": 0.467, "loop": True, "eventName": "", "eventTimeSec": -1.0, "expression": "Normal", "keyframes": kfs}


# ── Layouts for E / S / N / SE / NE (Head firmly seated into collar, NO floating medallion!) ──────

def _profile_layout_e() -> dict:
    """8-part pure East (90-deg right profile) running rig layout (mirrors cleanly to West)."""
    return {
        "canvasSize": 1024, "pixelsPerUnit": 104.0, "feetGroundY": 945.0, "rootX": 512.0,
        "bones": [
            {"name": "Root", "parent": None, "pos": [512.0, 945.0], "length": 80.0},
            {"name": "Bone_Pelvis", "parent": "Root", "pos": [512.0, 705.0], "length": 75.0},
            {"name": "Bone_Spine", "parent": "Bone_Pelvis", "pos": [512.0, 665.0], "length": 140.0},
            {"name": "Bone_Head", "parent": "Bone_Spine", "pos": [512.0, 548.0], "length": 230.0},
            {"name": "Bone_CapeBack", "parent": "Bone_Spine", "pos": [478.0, 560.0], "length": 240.0},
            {"name": "Bone_ArmBack", "parent": "Bone_Spine", "pos": [532.0, 574.0], "length": 155.0},
            {"name": "Bone_ArmFront", "parent": "Bone_Spine", "pos": [484.0, 576.0], "length": 165.0},
            {"name": "Bone_WeaponSword", "parent": "Bone_ArmFront", "pos": [592.0, 636.0], "length": 280.0},
            {"name": "Bone_LegBack", "parent": "Bone_Pelvis", "pos": [524.0, 742.0], "length": 215.0},
            {"name": "Bone_LegFront", "parent": "Bone_Pelvis", "pos": [498.0, 742.0], "length": 215.0},
        ],
        "parts": [
            {"id": "cape_back", "bone": "Bone_CapeBack", "order": 10, "pivot": [0.78, 0.80], "targetHeight": 420, "restAngle": 0.0, "offset": [0.0, 0.0]},
            {"id": "arm_back", "bone": "Bone_ArmBack", "order": 25, "pivot": [0.25, 0.78], "targetHeight": 195, "restAngle": 0.0, "offset": [0.0, 0.0]},
            {"id": "leg_back", "bone": "Bone_LegBack", "order": 35, "pivot": [0.44, 0.88], "targetHeight": 235, "restAngle": -6.0, "offset": [0.0, 0.0]},
            {"id": "leg_front", "bone": "Bone_LegFront", "order": 42, "pivot": [0.48, 0.88], "targetHeight": 240, "restAngle": 6.0, "offset": [0.0, 0.0]},
            {"id": "torso", "bone": "Bone_Spine", "order": 52, "pivot": [0.50, 0.30], "targetHeight": 335, "restAngle": 0.0, "offset": [0.0, 4.0]},
            {"id": "head_normal", "bone": "Bone_Head", "order": 70, "pivot": [0.50, 0.12], "targetHeight": 440, "restAngle": 0.0, "offset": [0.0, 0.0]},
            {"id": "weapon_main", "bone": "Bone_WeaponSword", "order": 82, "pivot": [0.50, 0.22], "targetHeight": 410, "restAngle": -34.0, "offset": [0.0, 0.0]},
            {"id": "arm_front", "bone": "Bone_ArmFront", "order": 90, "pivot": [0.35, 0.82], "targetHeight": 215, "restAngle": 0.0, "offset": [0.0, 0.0]},
        ],
        "expressionSwaps": {},
    }


def _profile_layout_front_back(is_back: bool) -> dict:
    """8-part pure South (front) or North (back) running rig layout with true collar-level head & visible shoulder arms."""
    cape_order = 68 if is_back else 10
    arm_front_order = 44 if is_back else 60
    arm_back_order = 46 if is_back else 62
    head_order = 78 if is_back else 72
    weapon_order = 24 if is_back else 66
    return {
        "canvasSize": 1024, "pixelsPerUnit": 104.0, "feetGroundY": 945.0, "rootX": 512.0,
        "bones": [
            {"name": "Root", "parent": None, "pos": [512.0, 945.0], "length": 80.0},
            {"name": "Bone_Pelvis", "parent": "Root", "pos": [512.0, 712.0], "length": 75.0},
            {"name": "Bone_Spine", "parent": "Bone_Pelvis", "pos": [512.0, 682.0], "length": 140.0},
            {"name": "Bone_Head", "parent": "Bone_Spine", "pos": [512.0, 488.0], "length": 230.0},
            {"name": "Bone_CapeBack", "parent": "Bone_Spine", "pos": [512.0, 502.0], "length": 250.0},
            {"name": "Bone_ArmFront", "parent": "Bone_Spine", "pos": [416.0, 506.0], "length": 160.0},
            {"name": "Bone_ArmBack", "parent": "Bone_Spine", "pos": [608.0, 506.0], "length": 160.0},
            {"name": "Bone_WeaponSword", "parent": "Bone_ArmBack", "pos": [654.0, 654.0], "length": 280.0},
            {"name": "Bone_LegFront", "parent": "Bone_Pelvis", "pos": [472.0, 744.0], "length": 215.0},
            {"name": "Bone_LegBack", "parent": "Bone_Pelvis", "pos": [552.0, 744.0], "length": 215.0},
        ],
        "parts": [
            {"id": "cape_back", "bone": "Bone_CapeBack", "order": cape_order, "pivot": [0.50, 0.88], "targetHeight": 430, "restAngle": 0.0, "offset": [0.0, 0.0]},
            {"id": "leg_front", "bone": "Bone_LegFront", "order": 36, "pivot": [0.50, 0.88], "targetHeight": 236, "restAngle": 0.0, "offset": [0.0, 0.0]},
            {"id": "leg_back", "bone": "Bone_LegBack", "order": 38, "pivot": [0.50, 0.88], "targetHeight": 236, "restAngle": 0.0, "offset": [0.0, 0.0]},
            {"id": "torso", "bone": "Bone_Spine", "order": 54, "pivot": [0.50, 0.30], "targetHeight": 315, "restAngle": 0.0, "offset": [0.0, 4.0]},
            {"id": "arm_front", "bone": "Bone_ArmFront", "order": arm_front_order, "pivot": [0.64, 0.84], "targetHeight": 205, "restAngle": -14.0, "offset": [0.0, 0.0]},
            {"id": "arm_back", "bone": "Bone_ArmBack", "order": arm_back_order, "pivot": [0.36, 0.84], "targetHeight": 205, "restAngle": 14.0, "offset": [0.0, 0.0]},
            {"id": "head_normal", "bone": "Bone_Head", "order": head_order, "pivot": [0.50, 0.12], "targetHeight": 440, "restAngle": 0.0, "offset": [0.0, 0.0]},
            {"id": "weapon_main", "bone": "Bone_WeaponSword", "order": weapon_order, "pivot": [0.50, 0.28], "targetHeight": 410, "restAngle": -20.0 if not is_back else 20.0, "offset": [0.0, 0.0]},
        ],
        "expressionSwaps": {},
    }


def _strip_floating_medallion_and_tune_diagonal(profile: dict, is_ne: bool) -> dict:
    """Tune SE/NE battle+run profile:
    - Strip random floating medallion prop (prop_*) so warriors don't carry a hovering sticker;
    - Seat legs at true 45-deg diagonal depth (SE: near leg lower-right, far leg higher-left; NE: reverse);
    - Re-sort layer orders cleanly for NE back-3/4 view so back cape & hair overlay torso back.
    """
    p = copy.deepcopy(profile)
    # Remove floating medallion prop bone & part (keep only real weapon)
    removed_bones = set()
    kept_parts = []
    for part in p["layout"]["parts"]:
        pid = part["id"]
        if pid.startswith("prop_"):
            removed_bones.add(part["bone"])
            continue
        kept_parts.append(part)
    p["layout"]["parts"] = kept_parts
    p["layout"]["bones"] = [b for b in p["layout"]["bones"] if b["name"] not in removed_bones]

    # Set diagonal hip stagger for unmistakable 45-deg stance
    for b in p["layout"]["bones"]:
        if b["name"] == "Bone_Head":
            b["pos"] = [512.0, 542.0]
        elif b["name"] == "Bone_LegFront":
            b["pos"] = [486.0, 746.0] if not is_ne else [528.0, 734.0]
        elif b["name"] == "Bone_LegBack":
            b["pos"] = [542.0, 734.0] if not is_ne else [486.0, 746.0]

    if is_ne:
        back_orders = {
            "arm_front": 22,
            "leg_front": 32,
            "leg_back": 36,
            "arm_back": 42,
            "skirt_back": 46,
            "torso": 52,
            "skirt_front": 58,
            "cape_scarf": 68,
            "hair_back": 72,
            "head_normal": 78,
            "monkey_tail": 82,
            "hair_tassel": 82,
        }
        for part in p["layout"]["parts"]:
            pid = part["id"]
            if pid in back_orders:
                part["order"] = back_orders[pid]
            elif pid.startswith("weapon_"):
                part["order"] = 26
    return p


# ── Prompts for all 5 directional skeletal part sheets (ZERO side-profile template bias!) ─────────

def _prompt_se_sheet_a(hero: dict, profile: dict) -> str:
    grid = [x[0] for x in profile["sheetAGrid"]]
    return (
        "2D skeletal animation character parts sprite sheet in an EXACT 3-column x 2-row grid on a 100% pure "
        "transparent RGBA background (WIDE empty transparent margins between all 6 cells, NO grid lines, NO borders, "
        "NO text, NO letters, NO full-body character figure). "
        "CRITICAL 45-DEGREE FRONT-RIGHT (SE) ANGLE LOCK: Every single part MUST strictly match the EXACT 45-degree "
        "front-right 3/4 oblique angle (SE — chest and both shoulders clearly turned 45 degrees toward bottom-right, "
        "BOTH eyes fully visible, NOT a 90-degree flat side profile!), exact armor/costume, colors, and brushwork "
        f"of the Reference Image (SE character design master). CHARACTER: {hero['brief']}. {ART_STYLE_LOCK} "
        "STRICTLY ISOLATE THESE EXACT 6 CELLS: "
        f"Top-Left (col 1, row 1): ONLY detached 45-degree front-right (SE) chibi head with normal expression ({grid[0]}, BOTH eyes clearly visible, NO body); "
        f"Top-Center (col 2, row 1): ONLY identical detached 45-degree front-right (SE) chibi head with squeezed-shut wincing hit expression ({grid[1]}, NO body); "
        f"Top-Right (col 3, row 1): ONLY detached back cape / back hair / shoulder mantle ({grid[2]}); "
        f"Bottom-Left (col 1, row 2): ONLY detached tail / back scarf / plume / ribbon accessory ({grid[3]}); "
        f"Bottom-Center (col 2, row 2): ONLY detached SLEEVELESS 45-degree front-right (SE) torso armor/tunic with BOTH chest sides visible ({grid[4]}, include short collar neck base at top so head seats cleanly, STRICTLY NO arms, NO head, NO legs); "
        f"Bottom-Right (col 3, row 2): ONLY detached 45-degree front-right waist skirt / armor tassets ({grid[5]}, NO legs)."
    )


def _prompt_se_sheet_b(hero: dict) -> str:
    return (
        "2D skeletal animation limbs & weapon parts sprite sheet in an EXACT 3-column x 2-row grid on a 100% pure "
        "transparent RGBA background (WIDE empty transparent margins between all 6 cells, NO grid lines, NO borders, "
        "NO text, NO letters, NO full-body character). "
        "CRITICAL 45-DEGREE FRONT-RIGHT (SE) ANGLE LOCK: Match 100% the exact 45-degree front-right angle, armor/cloth "
        "materials, weapon, colors, and watercolor-gouache brushwork of Reference Image 1 (SE design master) and "
        f"Reference Image 2 (SE Sheet A). CHARACTER: {hero['brief']}. {ART_STYLE_LOCK} "
        "STRICTLY ISOLATE THESE EXACT 6 CELLS (facing 45-degree front-right SE): "
        "Top-Left (col 1, row 1): ONLY detached near/front right arm + bracer/sleeve with empty gripping hand; "
        "Top-Center (col 2, row 1): ONLY detached far/back left arm + bracer/sleeve with open hand; "
        "Top-Right (col 3, row 1): ONLY detached back skirt / lower cape hem; "
        "Bottom-Left (col 1, row 2): ONLY detached near right leg with trouser & boot angled 45-deg front-right (upright, clean knee); "
        "Bottom-Center (col 2, row 2): ONLY detached far left leg with trouser & boot angled 45-deg front-right (upright, clean knee); "
        "Bottom-Right (col 3, row 2): ONLY the single detached iconic main weapon standing STRICTLY VERTICAL UPRIGHT at compact full length with generous empty transparent margin above its top tip and below its bottom butt (NEVER cropped at edges, NO medallion, NO extra floating emblem)."
    )


def _prompt_ne_sheet_a(hero: dict, profile: dict) -> str:
    grid = [x[0] for x in profile["sheetAGrid"]]
    return (
        "2D skeletal animation BACK-RIGHT 45-DEGREE 3/4 VIEW (NE — turning AWAY toward upper-right) character parts "
        "sprite sheet in an EXACT 3-column x 2-row grid on a 100% pure transparent RGBA background (WIDE empty "
        "transparent margins between all 6 cells, NO grid lines, NO borders, NO text, NO letters, NO full-body figure). "
        "CRITICAL 45-DEGREE BACK-RIGHT (NE) ANGLE LOCK: Every part MUST strictly match the EXACT 45-degree BACK-RIGHT "
        "angle of the Reference Image (NE design master — seen from BEHIND looking toward upper-right; full back of "
        "head/hair/crown visible with NO full face or eyes, full BACK armor & broad back cape visible, NOT a 90-degree "
        f"side profile!). CHARACTER: {hero['brief']}. {ART_STYLE_LOCK} "
        "STRICTLY ISOLATE THESE EXACT 6 CELLS (all seen from 45-degree BACK-RIGHT NE): "
        f"Top-Left (col 1, row 1): ONLY detached 45-degree BACK-RIGHT head seen from behind-right ({grid[0]}, back of hair/crown/plumes, NO eyes visible, NO body); "
        f"Top-Center (col 2, row 1): ONLY detached 45-degree BACK-RIGHT head slightly tilted back in hit recoil ({grid[1]}, seen from behind, NO body); "
        f"Top-Right (col 3, row 1): ONLY detached broad BACK warrior cape / back mantle seen from behind ({grid[2]}); "
        f"Bottom-Left (col 1, row 2): ONLY detached back hair ponytail / monkey tail / crown ribbons seen from behind ({grid[3]}); "
        f"Bottom-Center (col 2, row 2): ONLY detached SLEEVELESS BACK torso armor/tunic seen from behind-right ({grid[4]}, include short collar at top, NO arms, NO head, NO legs); "
        f"Bottom-Right (col 3, row 2): ONLY detached rear waist skirt / back armor flap seen from behind ({grid[5]}, NO legs)."
    )


def _prompt_ne_sheet_b(hero: dict) -> str:
    return (
        "2D skeletal animation BACK-RIGHT 45-DEGREE 3/4 VIEW (NE — turning AWAY toward upper-right) limbs & weapon "
        "parts sprite sheet in an EXACT 3-column x 2-row grid on a 100% pure transparent RGBA background (WIDE empty "
        "transparent margins between all 6 cells, NO grid lines, NO borders, NO text, NO letters, NO full-body figure). "
        "CRITICAL 45-DEGREE BACK-RIGHT (NE) ANGLE LOCK: Match 100% the BACK-RIGHT 45-degree angle, armor/cloth colors, "
        "weapon, and watercolor-gouache brushwork of Reference Image 1 (NE design master) and Reference Image 2 (NE Sheet A). "
        f"CHARACTER: {hero['brief']}. {ART_STYLE_LOCK} "
        "STRICTLY ISOLATE THESE EXACT 6 CELLS (all seen from 45-degree BACK-RIGHT NE): "
        "Top-Left (col 1, row 1): ONLY detached far/leading right arm + bracer seen from behind-right (empty hand); "
        "Top-Center (col 2, row 1): ONLY detached near/trailing left arm + bracer seen from behind-right (empty hand); "
        "Top-Right (col 3, row 1): ONLY detached lower back skirt/robe hem seen from behind; "
        "Bottom-Left (col 1, row 2): ONLY detached leading right leg + boot seen from behind-right (boot heel/back visible, upright); "
        "Bottom-Center (col 2, row 2): ONLY detached trailing left leg + boot seen from behind-right (boot heel/back visible, upright); "
        "Bottom-Right (col 3, row 2): ONLY the single detached iconic main weapon standing STRICTLY VERTICAL UPRIGHT at compact full length with generous empty transparent margin above its top tip and below its bottom butt (NEVER cropped at edges, NO medallion, NO extra emblem)."
    )


def _prompt_single_run_sheet(hero: dict, dir_tag: str) -> str:
    view_desc = {
        "E": "PURE 90-DEGREE RIGHT SIDE PROFILE VIEW (E, facing strictly right ->)",
        "S": "PURE STRAIGHT FRONT VIEW (S, facing directly toward the camera)",
        "N": "PURE STRAIGHT BACK VIEW (N, seen directly from behind, ZERO face visible)",
    }[dir_tag]
    return (
        f"2D skeletal animation character parts sprite sheet for {view_desc} in an EXACT 3-column x 2-row grid on a "
        "100% pure transparent RGBA background (WIDE empty transparent margins between all 6 cells, NO grid lines, "
        "NO borders, NO text, NO letters, NO full-body character figure). "
        f"CRITICAL VIEW & IDENTITY LOCK: Match 100% the exact {view_desc}, headgear, armor/costume, colors, weapon, "
        f"and Chinese watercolor-gouache brushwork of the Reference Image. CHARACTER: {hero['brief']}. {ART_STYLE_LOCK} "
        "STRICTLY ISOLATE THESE EXACT 6 CELLS: "
        f"Top-Left (col 1, row 1): ONLY detached head with hair/crown/plumes in {view_desc} (NO neck, NO body); "
        f"Top-Center (col 2, row 1): ONLY detached cape / back cloak / monkey tail / ribbons in {view_desc}; "
        f"Top-Right (col 3, row 1): ONLY detached SLEEVELESS torso + waist armor/skirt together in {view_desc} (include short collar at top, STRICTLY NO head, NO arms, NO legs); "
        f"Bottom-Left (col 1, row 2): TWO SEPARATED ARMS side-by-side with a WIDE empty vertical gap between them — LEFT: detached arm 1, RIGHT: detached arm 2 (both holding nothing, in {view_desc}); "
        f"Bottom-Center (col 2, row 2): TWO SEPARATED UPRIGHT LEGS WITH BOOTS side-by-side with a WIDE empty vertical gap between them — LEFT: detached leg 1, RIGHT: detached leg 2 (in {view_desc}); "
        f"Bottom-Right (col 3, row 2): ONLY detached iconic main weapon upright in {view_desc}."
    )


# ── Packers for Single-Sheet (E / S / N) and Two-Sheet Battle+Run (SE / NE) ───────────────────────

def _normalize_rig_height_and_ground(
    layout: dict,
    parts_raw: dict[str, Image.Image],
    dir_tag: str,
    target_body_h: float = 845.0,
) -> None:
    """Match the exact uniform height of all 5 approved dir_*.png design masters (all 906px -> uniform 845px
    in 1024px canvas so top crown never clips y=0) AND snap neutral boot soles to exact feetGroundY = 945.0 (0px gap).
    Uses ZERO per-part distortion and ZERO Unity Transform/boneScale scaling!
    """
    feet_y = float(layout.get("feetGroundY", 945.0))
    root_x = float(layout.get("rootX", 512.0))
    body_ids = {"head_normal", "torso", "skirt_front", "leg_front", "leg_back"}

    def _measure_body() -> tuple[float, float] | None:
        tmp_imgs: dict[str, Image.Image] = {}
        for p in layout["parts"]:
            pid = p["id"]
            if pid not in body_ids or pid not in parts_raw:
                continue
            im = parts_raw[pid]
            th = max(8, int(round(float(p["targetHeight"]))))
            sc = th / max(1, im.height)
            tmp_imgs[pid] = im.resize((max(8, int(round(im.width * sc))), th), Image.Resampling.BILINEAR)
        if not tmp_imgs:
            return None
        fr, _ = rig_builder.render_rig_frame(layout, tmp_imgs)
        ys, _ = np.where(np.array(fr)[:, :, 3] > 20)
        if ys.size == 0:
            return None
        return float(int(ys.max()) - int(ys.min())), float(int(ys.max()))

    # Systemic leg-to-waist overlap guard: prevent any white gap between waist/skirt hem and legs
    _bmap_leg = {b["name"]: b for b in layout["bones"]}
    _pmap_leg = {p["id"]: p for p in layout["parts"]}
    waist_bot = None
    torso_bot_guard = None
    for wid in ("skirt_front", "torso"):
        if wid in _pmap_leg and _pmap_leg[wid]["bone"] in _bmap_leg:
            wb = _bmap_leg[_pmap_leg[wid]["bone"]]
            wh = float(_pmap_leg[wid]["targetHeight"])
            wpiv_y = float(_pmap_leg[wid]["pivot"][1])
            cand_bot = float(wb["pos"][1]) + wpiv_y * wh
            waist_bot = cand_bot if waist_bot is None else max(waist_bot, cand_bot)
            if wid == "torso":
                torso_bot_guard = cand_bot
    if waist_bot is not None:
        max_leg_hip_y = round(waist_bot - 26.0, 1)
        if dir_tag == "E" and torso_bot_guard is not None:
            # In E side-profile, skirts may trail backward behind thighs -> tuck hips cleanly inside torso waist!
            max_leg_hip_y = min(max_leg_hip_y, round(torso_bot_guard - 12.0, 1))
        for lbn in ("Bone_LegFront", "Bone_LegBack"):
            if lbn in _bmap_leg and float(_bmap_leg[lbn]["pos"][1]) > max_leg_hip_y:
                _bmap_leg[lbn]["pos"] = [_bmap_leg[lbn]["pos"][0], max_leg_hip_y]

    # Multi-pass uniform normalization (handles super-tall plumes like Lu Bu / Wukong that clip y=0 on pass 1!)
    cur_h = 0.0
    for _pass in range(3):
        m = _measure_body()
        if m is None:
            break
        ph, pbot = m
        if _pass == 0:
            cur_h = ph
        # Shift down first if top clipped y=0 so next pass measures true unclipped height
        if pbot < feet_y - 2.0:
            shift_y = round(feet_y - pbot, 1)
            for b in layout["bones"]:
                if b.get("parent") is not None:
                    b["pos"] = [b["pos"][0], round(float(b["pos"][1]) + shift_y, 1)]
            m = _measure_body()
            if m is None:
                break
            ph, pbot = m
        if ph <= 100.0 or abs(ph - target_body_h) <= 5.0:
            break
        scale = float(np.clip(target_body_h / ph, 0.72, 1.32))
        for b in layout["bones"]:
            if b.get("parent") is None:
                continue
            bx, by = float(b["pos"][0]), float(b["pos"][1])
            b["pos"] = [
                round(root_x + (bx - root_x) * scale, 1),
                round(feet_y + (by - feet_y) * scale, 1),
            ]
        for p in layout["parts"]:
            p["targetHeight"] = max(24, int(round(float(p["targetHeight"]) * scale)))
            if p.get("offset"):
                p["offset"] = [round(float(p["offset"][0]) * scale, 1), round(float(p["offset"][1]) * scale, 1)]

    m2 = _measure_body()
    if m2 is not None:
        new_h, new_bot = m2
        dy = round(feet_y - new_bot, 1)
        if abs(dy) >= 0.5:
            for b in layout["bones"]:
                if b.get("parent") is None:
                    continue
                b["pos"] = [b["pos"][0], round(float(b["pos"][1]) + dy, 1)]
        print(f"  [UNIFORM-NORM {dir_tag}] body_H {cur_h:.0f}->{new_h:.0f}px (target {target_body_h:.0f}px), feet_dy={dy:+.1f}px", flush=True)


def _ground_run_clip_to_shadow(
    layout: dict,
    part_images: dict[str, Image.Image],
    run_clip: dict,
    dir_tag: str,
) -> None:
    """Silky-smooth 2-beat sinusoidal run grounding (ZERO 60-120px torso jackhammering, ZERO left/right limping!):
    - Locks Bone_Pelvis.y (`pelvisPos[1]`) to a pure, symmetric 2-beat cosine glide (10-11px peak-to-trough)
      calibrated by ONE constant baseline offset from mid-stance frames;
    - Absorbs per-frame leg-rotation arc residuals cleanly in `bonePos[Bone_LegFront/Back][1]` (hidden safely
      behind the >=26px waist/skirt overlap) so stance boots touch `feetGroundY = 945.0` at 0.0px and flight
      frames clear by a smooth 0 -> 1.5 -> 4.5 -> 9.0px cosine arc!
    """
    feet_y = float(layout.get("feetGroundY", 945.0))
    leg_only = {k: im for k, im in part_images.items() if k.startswith("leg_")}
    if not leg_only:
        return
    kfs = run_clip.get("keyframes", [])
    if len(kfs) < 9:
        return

    if dir_tag in ("S", "N"):
        pel_wave = [5.0, 0.5, -5.0, 0.5, 5.0, 0.5, -5.0, 0.5]
        clear_wave = [9.0, 1.5, 0.0, 3.5, 9.0, 1.5, 0.0, 3.5]
        stance_indices = (1, 2, 5, 6)
    else:
        pel_wave = [5.5, -1.5, -5.5, 2.0, 5.5, -1.5, -5.5, 2.0]
        clear_wave = [9.0, 1.5, 0.0, 4.5, 9.0, 1.5, 0.0, 4.5]
        stance_indices = (1, 2, 5, 6)

    # Single-pass exact evaluation at pel_wave (Bone_Pelvis vertical shift translates all child leg pixels rigidly 1:1!)
    raw_ybots: list[float | None] = []
    for idx in range(8):
        kf = kfs[idx]
        pel_x = float(kf.get("pelvisPos", [0.0, 0.0])[0])
        fr, _ = rig_builder.render_rig_frame(
            layout,
            leg_only,
            pelvis_offset=(pel_x, pel_wave[idx]),
            rot_deltas=kf.get("rot", {}),
            bone_pos_offsets=kf.get("bonePos", {}),
            bone_scales=kf.get("boneScale", {}),
            sprite_swaps=kf.get("spriteSwaps", {}),
        )
        ys, _ = np.where(np.array(fr)[:, :, 3] > 20)
        raw_ybots.append(float(int(ys.max())) if ys.size > 0 else None)

    stance_shifts = [
        -((feet_y - clear_wave[idx]) - raw_ybots[idx])
        for idx in stance_indices
        if raw_ybots[idx] is not None
    ]
    base_pel_y = float(np.clip(np.median(stance_shifts), -14.0, 14.0)) if stance_shifts else 0.0

    max_leg_h = max((float(im.height) for im in leg_only.values()), default=260.0)
    max_hip_down = float(np.clip(max_leg_h * 0.115, 22.0, 40.0))

    for idx in range(8):
        kf = kfs[idx]
        pel = list(kf.get("pelvisPos", [0.0, 0.0]))
        pel[1] = round(base_pel_y + pel_wave[idx], 1)
        bpos = {k: list(v) for k, v in kf.get("bonePos", {}).items()}
        if raw_ybots[idx] is not None:
            y_bot_after_base = raw_ybots[idx] - base_pel_y
            target_y = feet_y - clear_wave[idx]
            delta_down = target_y - y_bot_after_base
            hip_dy = float(np.clip(-delta_down, -max_hip_down, 20.0))
            for lbn in ("Bone_LegFront", "Bone_LegBack"):
                if lbn in bpos:
                    bpos[lbn][1] = round(float(bpos[lbn][1]) + hip_dy, 1)
            rem_down = delta_down - (-hip_dy)
            # Never dump large asymmetric leg-length residuals into Bone_Pelvis (eliminates 25-35px robe-character limping!)
            pel_corr = float(np.clip(rem_down, -1.5, 1.5))
            if abs(pel_corr) >= 0.4:
                pel[1] = round(float(pel[1]) - pel_corr, 1)
        kf["pelvisPos"] = pel
        kf["bonePos"] = bpos

    # Enforce strict loop seam equality (keyframe 8 == keyframe 0 across pelvisPos and bonePos)
    kfs[-1]["pelvisPos"] = list(kfs[0]["pelvisPos"])
    kfs[-1]["bonePos"] = {k: list(v) for k, v in kfs[0]["bonePos"].items()}


def _clean_crop(img: Image.Image) -> Image.Image:
    return rig_builder.crop_tight_rgba(
        rig_builder.keep_primary_clusters(
            rig_builder.despeckle_rgba(rig_builder.clean_alpha_and_defringe(img))
        )
    )


def infill_enclosed_torso_armhole(im: Image.Image, min_hole_px: int = 350) -> Image.Image:
    """Fill any enclosed interior transparent armhole cutout inside an E/NE sleeveless torso
    with recessed shaded inner-garment color (composited BEHIND the anti-aliased armor rim).
    """
    arr = np.array(im.convert("RGBA"), dtype=np.uint8)
    solid = arr[:, :, 3] >= 128
    h, w = solid.shape
    ext = np.zeros((h, w), dtype=bool)
    q: list[tuple[int, int]] = []
    for x in range(w):
        if not solid[0, x]:
            ext[0, x] = True
            q.append((0, x))
        if not solid[h - 1, x]:
            ext[h - 1, x] = True
            q.append((h - 1, x))
    for y in range(h):
        if not solid[y, 0] and not ext[y, 0]:
            ext[y, 0] = True
            q.append((y, 0))
        if not solid[y, w - 1] and not ext[y, w - 1]:
            ext[y, w - 1] = True
            q.append((y, w - 1))
    head = 0
    while head < len(q):
        cy, cx = q[head]
        head += 1
        for ny, nx in ((cy - 1, cx), (cy + 1, cx), (cy, cx - 1), (cy, cx + 1)):
            if 0 <= ny < h and 0 <= nx < w and not solid[ny, nx] and not ext[ny, nx]:
                ext[ny, nx] = True
                q.append((ny, nx))
    hole = (~solid) & (~ext)
    if int(hole.sum()) < min_hole_px:
        return im
    # Dilate hole slightly so semi-transparent rim fringe blends cleanly over opaque recessed fill
    import cv2
    hole_u8 = hole.astype(np.uint8) * 255
    dil = cv2.dilate(hole_u8, np.ones((7, 7), dtype=np.uint8), iterations=1) > 0
    ring = cv2.dilate(hole_u8, np.ones((21, 21), dtype=np.uint8), iterations=1) > 0
    sample_mask = ring & (arr[:, :, 3] >= 220)
    if int(sample_mask.sum()) >= 40:
        med_rgb = np.median(arr[sample_mask][:, :3].astype(np.float32), axis=0)
    else:
        opaque_mask = arr[:, :, 3] >= 220
        med_rgb = np.median(arr[opaque_mask][:, :3].astype(np.float32), axis=0) if opaque_mask.any() else np.array([60.0, 55.0, 55.0])
    recessed = np.clip(med_rgb * 0.68, 18.0, 225.0).astype(np.uint8)
    under = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    u_arr = np.zeros((h, w, 4), dtype=np.uint8)
    u_arr[dil & (~ext), :3] = recessed
    u_arr[dil & (~ext), 3] = 255
    under = Image.fromarray(u_arr, mode="RGBA")
    under.alpha_composite(im.convert("RGBA"))
    return under


def pack_single_sheet_run_rig(
    cid: str,
    dir_tag: str,
    sheet_png: Path,
    out_dir: Path,
    unity_sub_dir: Path,
) -> dict:
    """Slice 3x2 single-sheet (E / S / N) into 8 clean RGBA parts, auto-seat head, build true directional 30fps run."""
    grid = [
        ("head_normal", 0, 0),
        ("cape_back", 1, 0),
        ("torso", 2, 0),
        ("arms_pair", 0, 1),
        ("legs_pair", 1, 1),
        ("weapon_main", 2, 1),
    ]
    raw_cells = rig_builder.extract_grid_cells(sheet_png, grid)
    arm_l, arm_r = rig_builder.split_two_horizontal_objects(raw_cells["arms_pair"])
    leg_l, leg_r = rig_builder.split_two_horizontal_objects(raw_cells["legs_pair"])

    parts_raw = {
        "head_normal": _clean_crop(raw_cells["head_normal"]),
        "cape_back": _clean_crop(raw_cells["cape_back"]),
        "torso": _clean_crop(raw_cells["torso"]),
        "arm_front": _clean_crop(arm_l),
        "arm_back": _clean_crop(arm_r),
        "leg_front": _clean_crop(leg_l),
        "leg_back": _clean_crop(leg_r),
        "weapon_main": _clean_crop(raw_cells["weapon_main"]),
    }

    layout = _profile_layout_e() if dir_tag == "E" else _profile_layout_front_back(is_back=(dir_tag == "N"))
    head_y = 550.0 if dir_tag == "E" else 488.0
    _calibrate_head_spec_in_layout(layout, parts_raw["head_normal"], desired_skull_px=245.0, head_bone_y=head_y, use_skin_center=(dir_tag == "S"))
    ref_dir_png = out_dir.parent / "directions" / f"dir_{dir_tag}.png"
    _sift_align_layout_to_design(layout, parts_raw, ref_dir_png, dir_tag)

    parts_out = out_dir / "parts"
    parts_out.mkdir(parents=True, exist_ok=True)
    previews_out = out_dir / "previews"
    previews_out.mkdir(parents=True, exist_ok=True)
    unity_parts = unity_sub_dir / "Parts"
    unity_parts.mkdir(parents=True, exist_ok=True)

    part_assets = []
    part_images: dict[str, Image.Image] = {}
    part_by_id = {p["id"]: p for p in layout["parts"]}
    for pid, spec in part_by_id.items():
        im = parts_raw[pid]
        th = int(spec["targetHeight"])
        scale = th / max(1, im.height)
        nw = max(8, int(round(im.width * scale)))
        nh = max(8, int(round(im.height * scale)))
        scaled = im.resize((nw, nh), Image.Resampling.LANCZOS)
        pfile = parts_out / f"{pid}.png"
        scaled.save(pfile)
        shutil.copy2(pfile, unity_parts / f"{pid}.png")
        part_images[pid] = scaled
        part_assets.append({
            "id": pid,
            "file": f"parts/{pid}.png",
            "width": nw,
            "height": nh,
            "pivot": spec["pivot"],
        })

    bone_names = [b["name"] for b in layout["bones"]]
    clips = {
        "idle": _make_idle_clip(bone_names, dir_tag),
        "run": build_directional_run_clip(bone_names, dir_tag),
    }

    blueprint = {
        "schemaVersion": 2,
        "characterId": f"{cid}_{dir_tag}",
        "targetFps": 30,
        "layout": layout,
        "partAssets": part_assets,
        "clips": clips,
    }
    bp_text = json.dumps(blueprint, ensure_ascii=False, indent=2) + "\n"
    (out_dir / "rig_blueprint.json").write_text(bp_text, encoding="utf-8")
    (unity_sub_dir / "rig_blueprint.json").write_text(bp_text, encoding="utf-8")

    neutral, _ = rig_builder.render_rig_frame(layout, part_images)
    neutral.save(previews_out / "assembled_neutral.png")
    rig_builder.render_30fps_clip_gif(layout, part_images, "run", clips["run"], previews_out / "run_30fps.gif")
    return blueprint


def _resolve_base_se_profile(cid: str) -> dict:
    """Reuse calibrated pb_* profile geometry for Wave 1-4 heroes, or clean male/female archetype for new heroes."""
    suffix = cid[3:] if cid.startswith("xl_") else cid
    cand = SCRIPT_DIR / "profiles" / f"pb_{suffix}.json"
    if cand.is_file():
        return json.loads(cand.read_text(encoding="utf-8"))
    hero = s7.HERO_BY_ID[cid]
    fallback = "pb_06_diao_chan.json" if hero["ref_group"] == "female" else "pb_02_zhao_yun.json"
    return json.loads((SCRIPT_DIR / "profiles" / fallback).read_text(encoding="utf-8"))


def _pack_two_sheet_battle_rig(
    cid: str,
    dir_tag: str,
    profile_data: dict,
    sheet_a: Path,
    sheet_b: Path,
    out_dir: Path,
    unity_sub_dir: Path,
) -> None:
    """Pack SE / NE 2-sheet combat+run rig with:
    - Auto-chin & skull-normalized head anchoring (ZERO detachment);
    - Floating medallion stripped (clean single weapon);
    - True 45-degree SE / NE diagonal foreshortened 30fps run clip!
    """
    prof = _strip_floating_medallion_and_tune_diagonal(profile_data, is_ne=(dir_tag == "NE"))
    prof["characterId"] = f"{cid}_{dir_tag}"
    prof["psbFilename"] = f"{cid}_{dir_tag}_rig.psb"

    # Extract head_normal right now to auto-calibrate chin pivot & skull scale BEFORE packing
    raw_a = rig_builder.extract_grid_cells(sheet_a, [tuple(x) for x in prof["sheetAGrid"]])
    head_clean = _clean_crop(raw_a["head_normal"])
    _calibrate_head_spec_in_layout(prof["layout"], head_clean, desired_skull_px=245.0, head_bone_y=552.0, use_skin_center=(dir_tag == "SE"))

    # Replace generic horizontal run clip with our TRUE 45-deg diagonal SE / NE run clip!
    bone_names = [b["name"] for b in prof["layout"]["bones"]]
    prof.setdefault("clips", {})
    prof["clips"]["run"] = build_directional_run_clip(bone_names, dir_tag)

    # Resolve primary weapon part ID directly from layout so weapon_* is NEVER dropped!
    layout_weapon_ids = [p["id"] for p in prof["layout"]["parts"] if p["id"].startswith("weapon_")]
    weapon_names = list(prof.get("weaponsCellNames", []))
    primary_weapon_id = layout_weapon_ids[0] if layout_weapon_ids else (weapon_names[0] if weapon_names else "weapon_main")

    out_dir.mkdir(parents=True, exist_ok=True)
    prof_path = out_dir / f"{cid}_{dir_tag}_profile.json"
    prof_path.write_text(json.dumps(prof, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    pkg_dir = out_dir / "package"
    # Slice and clean parts directly so single-weapon bottom-right cell works cleanly without legacy weapons_cell 2-way split!
    sheet_b_grid_single = [
        ("weapon_single" if str(x[0]) == "weapons_cell" else str(x[0]), int(x[1]), int(x[2]))
        for x in prof["sheetBGrid"]
    ]
    raw_b = rig_builder.extract_grid_cells(sheet_b, sheet_b_grid_single)
    parts_raw: dict[str, Image.Image] = {}
    for k, im in raw_a.items():
        cleaned_a = _clean_crop(im)
        if k == "torso" and dir_tag in ("NE", "E"):
            cleaned_a = infill_enclosed_torso_armhole(cleaned_a)
        parts_raw[k] = cleaned_a
    for k, im in raw_b.items():
        if k in ("weapons_cell", "weapon_cell") or k.startswith("weapon_"):
            cleaned = _clean_crop(im)
            w_arr = np.array(cleaned, dtype=np.uint8)
            col_has = (w_arr[:, :, 3] > 20).any(axis=0)
            gap_run = 0
            max_gap = 0
            gap_x = -1
            for x in range(len(col_has)):
                if not col_has[x]:
                    gap_run += 1
                    if gap_run > max_gap:
                        max_gap = gap_run
                        gap_x = x - gap_run // 2
                else:
                    gap_run = 0
            if max_gap >= max(18, int(cleaned.width * 0.10)) and 0.25 * cleaned.width < gap_x < 0.85 * cleaned.width:
                left_crop = _clean_crop(cleaned.crop((0, 0, gap_x, cleaned.height)))
                right_crop = _clean_crop(cleaned.crop((gap_x, 0, cleaned.width, cleaned.height)))
                parts_raw[primary_weapon_id] = left_crop if (left_crop.width * left_crop.height >= right_crop.width * right_crop.height) else right_crop
            else:
                parts_raw[primary_weapon_id] = cleaned
            # Guard against cropped or diagonal zoomed-in weapon in sheet_b:
            # if width > 55% of height (diagonal/clipped), reuse hero's cleanest upright unclipped weapon from rig_E!
            w_cand = parts_raw[primary_weapon_id]
            e_weapon = out_dir.parent / "rig_E" / "parts" / "weapon_main.png"
            if e_weapon.is_file() and (w_cand.width > w_cand.height * 0.55):
                parts_raw[primary_weapon_id] = _clean_crop(Image.open(e_weapon).convert("RGBA"))
        else:
            parts_raw[k] = _clean_crop(im)

    parts_out = pkg_dir / "parts"
    parts_out.mkdir(parents=True, exist_ok=True)
    previews_out = pkg_dir / "previews"
    previews_out.mkdir(parents=True, exist_ok=True)
    unity_parts = unity_sub_dir / "Parts"
    if unity_parts.exists():
        # Clean stale prop_*.png from previous v1 pack
        for old_prop in unity_parts.glob("prop_*.png"):
            old_prop.unlink(missing_ok=True)
    unity_parts.mkdir(parents=True, exist_ok=True)

    layout = prof["layout"]
    ref_dir_png = out_dir.parent / "directions" / f"dir_{dir_tag}.png"
    _sift_align_layout_to_design(layout, parts_raw, ref_dir_png, dir_tag)
    # Guard against duplicate ponytail/head-ribbon in cape_scarf/hair_tassel when head_normal already includes the full ponytail!
    # Check if cape_scarf's top/center sits inside head_normal's vertical span (bone_y < Bone_Head.y + 40 and height > 240):
    _bmap_dup = {b["name"]: b for b in layout["bones"]}
    if "Bone_Head" in _bmap_dup:
        head_y = float(_bmap_dup["Bone_Head"]["pos"][1])
        keep_parts = []
        for p in layout["parts"]:
            if p["id"] in ("cape_scarf", "hair_tassel", "headband_tails") and p["bone"] in _bmap_dup:
                pb_y = float(_bmap_dup[p["bone"]]["pos"][1])
                if pb_y < head_y - 40.0 and float(p.get("targetHeight", 0)) > 170.0:
                    (unity_parts / f"{p['id']}.png").unlink(missing_ok=True)
                    (parts_out / f"{p['id']}.png").unlink(missing_ok=True)
                    print(f"  [DUP-HAIR-GUARD {dir_tag}] Dropped redundant '{p['id']}' already inside head_normal (y={pb_y:.0f} vs head_y={head_y:.0f})", flush=True)
                    continue
            keep_parts.append(p)
        layout["parts"] = keep_parts
    # Match exact uniform 845px height of all 5 approved dir_*.png design masters & exact 0px ground contact!
    _normalize_rig_height_and_ground(layout, parts_raw, dir_tag, target_body_h=845.0)
    part_assets = []
    part_images: dict[str, Image.Image] = {}
    part_by_id = {p["id"]: p for p in layout["parts"]}
    bone_by_name = {b["name"]: b for b in layout["bones"]}

    # Guard against horizontally stretched arm sprites exploding into giant hands & wide open fans obscuring the face!
    for arm_id in ("arm_front", "arm_back"):
        if arm_id in part_by_id and arm_id in parts_raw:
            aim = parts_raw[arm_id]
            ath = int(part_by_id[arm_id]["targetHeight"])
            aw_proj = ath * (aim.width / max(1.0, float(aim.height)))
            if aw_proj > 215.0:
                part_by_id[arm_id]["targetHeight"] = max(80, int(round(215.0 * aim.height / max(1.0, float(aim.width)))))
    is_wide_fan = False
    if primary_weapon_id in part_by_id and primary_weapon_id in parts_raw:
        wim = parts_raw[primary_weapon_id]
        if wim.width > wim.height * 0.62:
            is_wide_fan = True
            wth = int(part_by_id[primary_weapon_id]["targetHeight"])
            w_proj = wth * (wim.width / max(1.0, float(wim.height)))
            if w_proj > 240.0:
                part_by_id[primary_weapon_id]["targetHeight"] = max(140, int(round(240.0 * wim.height / max(1.0, float(wim.width)))))

    # Normalize & save every active layout part + head_hit (with identical head pivot & scale!)
    head_spec = part_by_id.get("head_normal")
    for pid, spec in part_by_id.items():
        if pid not in parts_raw:
            continue
        im = parts_raw[pid]
        th = int(spec["targetHeight"])
        scale = th / max(1, im.height)
        nw = max(8, int(round(im.width * scale)))
        nh = max(8, int(round(im.height * scale)))
        scaled = im.resize((nw, nh), Image.Resampling.LANCZOS)
        pfile = parts_out / f"{pid}.png"
        scaled.save(pfile)
        shutil.copy2(pfile, unity_parts / f"{pid}.png")
        part_images[pid] = scaled
        part_assets.append({
            "id": pid,
            "file": f"parts/{pid}.png",
            "width": nw,
            "height": nh,
            "pivot": spec["pivot"],
        })

    # Natural waist-height arm rest pose on SE (no open-palm hello wave) & NE (lower raised spear arm to waist-ready hold!)
    if dir_tag == "SE" and "arm_back" in part_by_id:
        part_by_id["arm_back"]["restAngle"] = -14.0
    elif dir_tag == "NE" and "arm_front" in part_by_id:
        part_by_id["arm_front"]["restAngle"] = -42.0

    # Lock primary weapon on SE / NE directly inside the gripping front fist (accounting for arm restAngle) angled cleanly outward-right!
    w_spec = part_by_id.get(primary_weapon_id)
    if w_spec is not None and w_spec.get("bone") in bone_by_name:
        wb = bone_by_name[w_spec["bone"]]
        parent_arm = wb.get("parent", "Bone_ArmFront")
        arm_pid = "arm_front" if parent_arm == "Bone_ArmFront" else "arm_back"
        arm_spec = part_by_id.get(arm_pid)
        arm_img = part_images.get(arm_pid)
        arm_b = bone_by_name.get(parent_arm)
        if arm_b is not None and arm_spec is not None and arm_img is not None:
            arr = np.array(arm_img.convert("RGBA"), dtype=np.uint8)
            mask = arr[:, :, 3] > 28
            ys, xs = np.where(mask)
            if xs.size > 0:
                piv_x = float(arm_spec["pivot"][0]) * arm_img.width
                piv_y = (1.0 - float(arm_spec["pivot"][1])) * arm_img.height
                # For SE, fist is always in lower-right quadrant (below shoulder, never shoulder pauldron near chin!)
                if dir_tag == "SE":
                    side_mask = (xs >= piv_x) & (ys >= piv_y)
                    if np.count_nonzero(side_mask) < 32:
                        side_mask = ys >= piv_y
                else:
                    side_mask = xs >= piv_x
                sxs = xs[side_mask] if np.count_nonzero(side_mask) >= 32 else xs
                sys_ = ys[side_mask] if np.count_nonzero(side_mask) >= 32 else ys
                dist2 = (sxs.astype(np.float32) - piv_x) ** 2 + (sys_.astype(np.float32) - piv_y) ** 2
                sel = dist2 >= float(np.percentile(dist2, 92))
                dx = float(np.median(sxs[sel])) - piv_x
                dy = float(np.median(sys_[sel])) - piv_y
                rad = math.radians(-float(arm_spec.get("restAngle", 0.0)))
                rdx = dx * math.cos(rad) - dy * math.sin(rad)
                rdy = dx * math.sin(rad) + dy * math.cos(rad)
                wx = float(arm_b["pos"][0]) + rdx + 6.0
                wy = float(arm_b["pos"][1]) + rdy
                # Hard chin/mouth clearance on SE so hilt/blade/ribbon/wide-fan NEVER floats across the face!
                if dir_tag == "SE" and "Bone_Head" in bone_by_name:
                    min_wy = max(float(bone_by_name["Bone_Head"]["pos"][1]) + (150.0 if is_wide_fan else 132.0), float(arm_b["pos"][1]) + 54.0)
                    wy = max(wy, min_wy)
                    wx = max(wx, float(bone_by_name["Bone_Head"]["pos"][0]) + (64.0 if is_wide_fan else 56.0))
                elif dir_tag == "NE":
                    # Keep NE weapon cleanly on the hero's forward-right side, never occluded left behind the cape!
                    ref_x = float(bone_by_name["Bone_Head"]["pos"][0]) if "Bone_Head" in bone_by_name else 512.0
                    wx = max(wx, ref_x + 48.0, 560.0)
                    wy = max(wy, float(arm_b["pos"][1]) + 85.0)
                wb["pos"] = [round(wx, 1), round(wy, 1)]
        w_spec["restAngle"] = -58.0 if dir_tag == "NE" else (-62.0 if is_wide_fan else -40.0)
        w_spec["pivot"] = [0.50, 0.42] if dir_tag == "NE" else [0.50, 0.24]
        if "head_normal" in part_by_id:
            # Ensure head_normal ALWAYS renders above torso collar (female legacy template had head=48 < torso=50!)
            part_by_id["head_normal"]["order"] = max(int(part_by_id["head_normal"].get("order", 70)), 74)
        if dir_tag == "SE":
            # Keep SE weapon cleanly above torso/arm_front(62) yet below head_normal(74) so curved ribbons NEVER occlude face!
            w_spec["order"] = 66
        for pa in part_assets:
            if pa["id"] == primary_weapon_id:
                pa["pivot"] = w_spec["pivot"]

    if "head_hit" in parts_raw and head_spec is not None:
        im = parts_raw["head_hit"]
        th = int(head_spec["targetHeight"])
        scale = th / max(1, im.height)
        nw = max(8, int(round(im.width * scale)))
        nh = max(8, int(round(im.height * scale)))
        scaled = im.resize((nw, nh), Image.Resampling.LANCZOS)
        pfile = parts_out / "head_hit.png"
        scaled.save(pfile)
        shutil.copy2(pfile, unity_parts / "head_hit.png")
        part_images["head_hit"] = scaled
        part_assets.append({
            "id": "head_hit",
            "file": "parts/head_hit.png",
            "width": nw,
            "height": nh,
            "pivot": head_spec["pivot"],
        })

    # Clean combat clips so removed medallion bone keys are stripped cleanly
    active_bones = {b["name"] for b in layout["bones"]} | {"Bone_LegFrontKnee", "Bone_LegBackKnee"}
    cleaned_clips = {}
    for cname, cspec in prof["clips"].items():
        c = copy.deepcopy(cspec)
        for kf in c.get("keyframes", []):
            if "rot" in kf and isinstance(kf["rot"], dict):
                kf["rot"] = {k: v for k, v in kf["rot"].items() if k in active_bones}
            if "bonePos" in kf and isinstance(kf["bonePos"], dict):
                kf["bonePos"] = {k: v for k, v in kf["bonePos"].items() if k in active_bones}
            if "boneScale" in kf and isinstance(kf["boneScale"], dict):
                kf["boneScale"] = {k: v for k, v in kf["boneScale"].items() if k in active_bones}
        cleaned_clips[cname] = c

    if "run" in cleaned_clips:
        _ground_run_clip_to_shadow(layout, part_images, cleaned_clips["run"], dir_tag)

    blueprint = {
        "schemaVersion": 2,
        "characterId": f"{cid}_{dir_tag}",
        "targetFps": 30,
        "layout": layout,
        "partAssets": part_assets,
        "clips": cleaned_clips,
    }
    bp_text = json.dumps(blueprint, ensure_ascii=False, indent=2) + "\n"
    (pkg_dir / "rig_blueprint.json").write_text(bp_text, encoding="utf-8")
    (unity_sub_dir / "rig_blueprint.json").write_text(bp_text, encoding="utf-8")

    neutral, _ = rig_builder.render_rig_frame(layout, part_images)
    neutral.save(previews_out / "assembled_neutral.png")
    rig_builder.render_30fps_clip_gif(layout, part_images, "run", cleaned_clips["run"], previews_out / "run_30fps.gif")


def run_hero_5view_skeletal(image_repo: Path, cid: str, stages: set[str], force_dirs: set[str] | None = None) -> dict:
    force_dirs = force_dirs or set()
    hero = s7.HERO_BY_ID[cid]
    hero_dir = image_repo / "designs" / STYLE7_DIR_NAME / cid
    dirs_dir = hero_dir / "directions"

    se_prof = _resolve_base_se_profile(cid)
    ne_prof = _strip_floating_medallion_and_tune_diagonal(se_prof, is_ne=True)

    sh_se_a = hero_dir / "rig_SE" / "sheets" / "sheet_a_core_parts.png"
    sh_se_b = hero_dir / "rig_SE" / "sheets" / "sheet_b_limbs_weapons.png"
    sh_ne_a = hero_dir / "rig_NE" / "sheets" / "sheet_a_core_parts.png"
    sh_ne_b = hero_dir / "rig_NE" / "sheets" / "sheet_b_limbs_weapons.png"
    sh_e = hero_dir / "rig_E" / "sheets" / "sheet_E_run.png"
    sh_s = hero_dir / "rig_S" / "sheets" / "sheet_S_run.png"
    sh_n = hero_dir / "rig_N" / "sheets" / "sheet_N_run.png"

    if "sheets" in stages:
        if "SE" in force_dirs:
            sh_se_a.unlink(missing_ok=True)
            sh_se_b.unlink(missing_ok=True)
        if "NE" in force_dirs:
            sh_ne_a.unlink(missing_ok=True)
            sh_ne_b.unlink(missing_ok=True)
        if "E" in force_dirs:
            sh_e.unlink(missing_ok=True)
        if "S" in force_dirs:
            sh_s.unlink(missing_ok=True)
        if "N" in force_dirs:
            sh_n.unlink(missing_ok=True)

        # ZERO side-profile template bias: use ONLY the hero's own approved directional design master!
        s7.call_image_api(_prompt_se_sheet_a(hero, se_prof), [dirs_dir / "dir_SE.png"], sh_se_a, size="1536x1024")
        s7.call_image_api(_prompt_se_sheet_b(hero), [dirs_dir / "dir_SE.png", sh_se_a], sh_se_b, size="1536x1024")
        s7.call_image_api(_prompt_ne_sheet_a(hero, ne_prof), [dirs_dir / "dir_NE.png"], sh_ne_a, size="1536x1024")
        s7.call_image_api(_prompt_ne_sheet_b(hero), [dirs_dir / "dir_NE.png", sh_ne_a], sh_ne_b, size="1536x1024")
        s7.call_image_api(_prompt_single_run_sheet(hero, "E"), [dirs_dir / "dir_E.png"], sh_e, size="1536x1024")
        s7.call_image_api(_prompt_single_run_sheet(hero, "S"), [dirs_dir / "dir_S.png"], sh_s, size="1536x1024")
        s7.call_image_api(_prompt_single_run_sheet(hero, "N"), [dirs_dir / "dir_N.png"], sh_n, size="1536x1024")

    if "pack" in stages:
        unity_hero = CLIENT_ROOT / "Assets" / "Art" / "Characters" / "2DRig" / cid
        # Pack E/S/N first so rig_E/parts/weapon_main.png is available as clean upright weapon fallback for SE/NE!
        pack_single_sheet_run_rig(cid, "E", sh_e, hero_dir / "rig_E", unity_hero / "rig_E")
        pack_single_sheet_run_rig(cid, "S", sh_s, hero_dir / "rig_S", unity_hero / "rig_S")
        pack_single_sheet_run_rig(cid, "N", sh_n, hero_dir / "rig_N", unity_hero / "rig_N")
        _pack_two_sheet_battle_rig(cid, "SE", se_prof, sh_se_a, sh_se_b, hero_dir / "rig_SE", unity_hero / "rig_SE")
        _pack_two_sheet_battle_rig(cid, "NE", se_prof, sh_ne_a, sh_ne_b, hero_dir / "rig_NE", unity_hero / "rig_NE")

    print(f"[5-VIEW RIG DONE] {cid} ({hero['zh']})", flush=True)
    return {"id": cid, "zh": hero["zh"]}


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--stage", choices=["sheets", "pack", "all"], default="all")
    ap.add_argument("--workers", type=int, default=2)
    ap.add_argument("--only", required=True, help="Comma-separated hero IDs or 'all'")
    ap.add_argument("--force-dirs", default="", help="Comma-separated directions to force regenerate sheets (e.g. NE,SE)")
    ap.add_argument("--image-repo", default=str(DEFAULT_IMAGE_REPO))
    args = ap.parse_args()

    image_repo = Path(args.image_repo).resolve()
    stages = {"sheets", "pack"} if args.stage == "all" else {args.stage}
    force_dirs = {d.strip().upper() for d in args.force_dirs.split(",") if d.strip()}
    if args.only.strip().lower() == "all":
        hero_ids = [h["id"] for h in s7.HERO_36_SPECS]
    else:
        hero_ids = [s.strip() for s in args.only.split(",") if s.strip()]

    print(f"=== Style 7 True 5-View Skeletal Rig Pipeline v2: {len(hero_ids)} hero(es), stages={sorted(stages)}, force={sorted(force_dirs)}, workers={args.workers} ===", flush=True)
    with ThreadPoolExecutor(max_workers=args.workers) as ex:
        futs = {ex.submit(run_hero_5view_skeletal, image_repo, cid, stages, force_dirs): cid for cid in hero_ids}
        for f in as_completed(futs):
            f.result()
    return 0


if __name__ == "__main__":
    sys.exit(main())
