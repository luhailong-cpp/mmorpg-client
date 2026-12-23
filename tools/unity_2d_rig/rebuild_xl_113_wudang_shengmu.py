#!/usr/bin/env python3
"""Rebuild xl_113_wudang_shengmu (无当圣母) 5 canonical views (SE, NE, E, S, N) 2D Skeletal Rig:
  1. Dual crescent moon spirit scimitars (weapon_main + mirrored weapon_offhand) parented
     directly to left and right arm fist bones in every canonical view (N/NE/E/SE/S -> 8 dirs).
  2. Multi-panel split flowing skirts (skirt_left / skirt_right / skirt_center|front / skirt_back /
     waist_ribbon) + detached waving back hair (hair_back) & crown ribbon (hair_ribbon), with baked
     left ribbon stripped cleanly from NE head_normal & head_hit.
  3. True 30fps multi-phase traveling-wave animations on all soft parts via 3-bone SpriteSkin chains
     (Base -> Mid -55deg lag -> Tip -110deg lag) across idle, run, and SE/NE combat (attack/cast/hit).
  4. Uniform 845px crown-to-sole normalization, 0px boot-sole ground contact, anatomical arm span
     scaling, SIFT/body calibration to directions/dir_*.png, and full Unity .meta sync.
"""
from __future__ import annotations

import json
import math
from pathlib import Path
import shutil
import sys
from typing import Iterable

import cv2
import numpy as np
from PIL import Image, ImageDraw

SCRIPT_DIR = Path(__file__).resolve().parent
sys.path.insert(0, str(SCRIPT_DIR))
import build_2d_rig_assets as rb  # noqa: E402
import run_style7_8dir_skeletal_pipeline as s7_rig  # noqa: E402
import run_style7_plan_a_pro_rig as plan_a  # noqa: E402

CHARACTER_ID = "xl_113_wudang_shengmu"
IMAGE_HERO_DIR = Path(r"F:\work\image\designs\three-classics-xianling-2d-rig") / CHARACTER_ID
CLIENT_ROOT = SCRIPT_DIR.parent.parent
UNITY_HERO_DIR = CLIENT_ROOT / "Assets" / "Art" / "Characters" / "2DRig" / CHARACTER_ID
VERIFY_DIR = CLIENT_ROOT / ".codex-artifacts" / "xl_113_rig_verify"

PPU = 104.0
CANVAS_SIZE = 1024
FEET_GROUND_Y = 945.0
ROOT_X = 512.0

# Soft parts in blueprint rendering order + their 3-bone SpriteSkin bone triplets
SOFT_PART_BONES: dict[str, tuple[str, str, str]] = {
    "hair_back": ("Bone_HairBack", "Bone_HairBackMid", "Bone_HairBackTip"),
    "hair_ribbon": ("Bone_HairRibbon", "Bone_HairRibbonMid", "Bone_HairRibbonTip"),
    "skirt_back": ("Bone_SkirtBack", "Bone_SkirtBackMid", "Bone_SkirtBackTip"),
    "skirt_left": ("Bone_SkirtLeft", "Bone_SkirtLeftMid", "Bone_SkirtLeftTip"),
    "skirt_right": ("Bone_SkirtRight", "Bone_SkirtRightMid", "Bone_SkirtRightTip"),
    "skirt_center": ("Bone_SkirtCenter", "Bone_SkirtCenterMid", "Bone_SkirtCenterTip"),
    "skirt_front": ("Bone_SkirtFront", "Bone_SkirtFrontMid", "Bone_SkirtFrontTip"),
    "waist_ribbon": ("Bone_WaistRibbon", "Bone_WaistRibbonMid", "Bone_WaistRibbonTip"),
}

STALE_PART_STEMS = (
    "weapon_moon_fan",
    "cape_back",
    "hair_tassel",
)


def clean_part(img: Image.Image, low_alpha: int = 12) -> Image.Image:
    """Apply clean alpha defringe (removing 1/255 haze), despeckle, primary cluster filter, and tight crop."""
    return rb.crop_tight_rgba(
        rb.keep_primary_clusters(
            rb.despeckle_rgba(rb.clean_alpha_and_defringe(img, low_alpha=low_alpha))
        )
    )


def strip_baked_ne_head_ribbon(head_img: Image.Image) -> Image.Image:
    """Strip the baked protruding blue left ribbon + tassel from legacy NE head_normal/head_hit."""
    arr = np.array(head_img.convert("RGBA"), dtype=np.uint8)
    h, w = arr.shape[:2]
    r = arr[:, :, 0].astype(np.int16)
    g = arr[:, :, 1].astype(np.int16)
    b = arr[:, :, 2].astype(np.int16)
    a = arr[:, :, 3]

    ys_grid, xs_grid = np.mgrid[0:h, 0:w]
    left_zone = (xs_grid < int(round(0.46 * w))) & (ys_grid > int(round(0.34 * h)))
    purple_blue = left_zone & (a > 20) & ((b - r) >= 6)

    if np.any(purple_blue):
        kernel = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (13, 13))
        dil = cv2.dilate(purple_blue.astype(np.uint8) * 255, kernel, iterations=2) > 0
        # Preserve solid brown hair core inside the bun while stripping cream/gold ribbon edge
        solid_hair = (a > 20) & ((r - b) >= 14) & (xs_grid >= int(round(0.35 * w))) & (ys_grid <= int(round(0.64 * h)))
        strip_mask = dil & left_zone & (~solid_hair)
        # Also remove narrow ribbon stem/tassel halo on the far left
        far_left_ribbon = dil & (xs_grid < int(round(0.30 * w))) & (ys_grid > int(round(0.34 * h)))
        arr[strip_mask | far_left_ribbon] = 0

    cleaned = rb.keep_primary_clusters(rb.despeckle_rgba(Image.fromarray(arr, mode="RGBA")), min_ratio=0.12)
    return rb.crop_tight_rgba(cleaned)


def pad_sprite_horizontal_for_pivot(
    img: Image.Image,
    measured_hip_x_norm: float,
    target_pivot_x_norm: float,
) -> Image.Image:
    """Pad transparent border horizontally so a lifted-leg gait swap shares the standing hip X pivot."""
    w, h = img.size
    hip_x_px = measured_hip_x_norm * w
    if abs(measured_hip_x_norm - target_pivot_x_norm) < 0.03:
        return img
    if measured_hip_x_norm > target_pivot_x_norm:
        new_w = max(w + 2, int(round(hip_x_px / max(0.05, target_pivot_x_norm))))
        out = Image.new("RGBA", (new_w, h), (0, 0, 0, 0))
        out.alpha_composite(img, dest=(0, 0))
        return out
    pad_l = max(0, int(round((target_pivot_x_norm * w - hip_x_px) / max(0.05, 1.0 - target_pivot_x_norm))))
    out = Image.new("RGBA", (w + pad_l, h), (0, 0, 0, 0))
    out.alpha_composite(img, dest=(pad_l, 0))
    return out


def measure_distal_fist_norm(arm_img: Image.Image, fist_side: str, fallback: tuple[float, float]) -> tuple[float, float]:
    """Locate the gripping fist centroid in the distal 18% horizontal band (immune to sleeve ruffles)."""
    arr = np.array(arm_img.convert("RGBA"), dtype=np.uint8)
    mask = arr[:, :, 3] > 36
    h, w = mask.shape
    if not mask.any():
        return fallback
    ys, xs = np.where(mask)
    band = (xs <= int(round(0.18 * w))) if fist_side == "left" else (xs >= int(round(0.82 * w)))
    if np.count_nonzero(band) < 20:
        band = (xs <= int(round(0.24 * w))) if fist_side == "left" else (xs >= int(round(0.76 * w)))
    if np.count_nonzero(band) < 12:
        return fallback
    fx = float(np.median(xs[band])) / max(1.0, float(w))
    fy_bottom = 1.0 - float(np.median(ys[band])) / max(1.0, float(h))
    return round(fx, 4), round(fy_bottom, 4)


def compute_arm_target_height_by_span(
    arm_img: Image.Image,
    shoulder_pivot: tuple[float, float],
    fist_norm: tuple[float, float],
    desired_span_px: float,
) -> int:
    """Scale arm sprite by true shoulder-to-fist vector span so diagonal arms never bloat or shrink."""
    px, py = shoulder_pivot
    fx, fy = fist_norm
    span_src = math.hypot((fx - px) * arm_img.width, (py - fy) * arm_img.height)
    scale = desired_span_px / max(12.0, span_src)
    return max(56, int(round(arm_img.height * scale)))


def extract_all_view_sources() -> dict[str, dict[str, Image.Image]]:
    """Extract and clean parts for all 5 canonical views plus the authentic dual crescent blades."""
    ne_b = rb.extract_grid_cells(
        IMAGE_HERO_DIR / "rig_NE/sheets/sheet_b_limbs_weapons.png",
        [
            ("arm_front", 0, 0),
            ("arm_back", 1, 0),
            ("skirt_back", 2, 0),
            ("leg_front", 0, 1),
            ("leg_back", 1, 1),
            ("weapon_main", 2, 1),
        ],
    )
    weapon_main = clean_part(ne_b["weapon_main"], low_alpha=12)
    weapon_offhand = weapon_main.transpose(Image.Transpose.FLIP_LEFT_RIGHT)

    # ── SE ──
    se_a = rb.extract_grid_cells(
        IMAGE_HERO_DIR / "rig_SE/sheets/sheet_a_core_parts.png",
        [
            ("head_normal", 0, 0),
            ("head_hit", 1, 0),
            ("hair_back", 2, 0),
            ("hair_ribbon", 0, 1),
            ("torso", 1, 1),
            ("unused_skirt", 2, 1),
        ],
    )
    se_b = rb.extract_grid_cells(
        IMAGE_HERO_DIR / "rig_SE/sheets/sheet_b_limbs_weapons.png",
        [
            ("old_af", 0, 0),
            ("old_ab", 1, 0),
            ("skirt_back", 2, 0),
            ("leg_front", 0, 1),
            ("leg_back", 1, 1),
            ("old_wp", 2, 1),
        ],
    )
    se_supp = rb.extract_grid_cells(
        IMAGE_HERO_DIR / "rig_SE/sheets/supp_SE_arms_skirts.png",
        [
            ("arm_front", 0, 0),
            ("arm_back", 1, 0),
            ("skirt_center", 2, 0),
            ("skirt_left", 0, 1),
            ("skirt_right", 1, 1),
            ("waist_ribbon", 2, 1),
        ],
    )
    se_parts = {
        "head_normal": clean_part(se_a["head_normal"]),
        "head_hit": clean_part(se_a["head_hit"]),
        "hair_back": clean_part(se_a["hair_back"]),
        "hair_ribbon": clean_part(se_a["hair_ribbon"]),
        "torso": clean_part(se_a["torso"]),
        "skirt_back": clean_part(se_b["skirt_back"]),
        "leg_front": clean_part(se_b["leg_front"]),
        "leg_back": clean_part(se_b["leg_back"]),
        "arm_front": clean_part(se_supp["arm_front"]),
        "arm_back": clean_part(se_supp["arm_back"]),
        "skirt_center": clean_part(se_supp["skirt_center"]),
        "skirt_left": clean_part(se_supp["skirt_left"]),
        "skirt_right": clean_part(se_supp["skirt_right"]),
        "waist_ribbon": clean_part(se_supp["waist_ribbon"]),
        "weapon_main": weapon_main.copy(),
        "weapon_offhand": weapon_offhand.copy(),
    }

    # ── NE ──
    ne_a = rb.extract_grid_cells(
        IMAGE_HERO_DIR / "rig_NE/sheets/sheet_a_core_parts.png",
        [
            ("head_normal", 0, 0),
            ("head_hit", 1, 0),
            ("unused_cape", 2, 0),
            ("unused_hair", 0, 1),
            ("torso", 1, 1),
            ("unused_skirt", 2, 1),
        ],
    )
    ne_supp = rb.extract_grid_cells(
        IMAGE_HERO_DIR / "rig_NE/sheets/supp_NE_arms_skirts_hair.png",
        [
            ("hair_back", 0, 0),
            ("hair_ribbon", 1, 0),
            ("arm_front", 2, 0),
            ("arm_back", 0, 1),
            ("skirt_left", 1, 1),
            ("skirt_right", 2, 1),
        ],
    )
    ne_parts = {
        "head_normal": strip_baked_ne_head_ribbon(clean_part(ne_a["head_normal"])),
        "head_hit": strip_baked_ne_head_ribbon(clean_part(ne_a["head_hit"])),
        "torso": s7_rig.infill_enclosed_torso_armhole(clean_part(ne_a["torso"])),
        "skirt_back": clean_part(ne_b["skirt_back"]),
        "leg_front": clean_part(ne_b["leg_front"]),
        "leg_back": clean_part(ne_b["leg_back"]),
        "hair_back": clean_part(ne_supp["hair_back"]),
        "hair_ribbon": clean_part(ne_supp["hair_ribbon"]),
        "arm_front": clean_part(ne_supp["arm_front"]),
        "arm_back": clean_part(ne_supp["arm_back"]),
        "skirt_left": clean_part(ne_supp["skirt_left"]),
        "skirt_right": clean_part(ne_supp["skirt_right"]),
        "weapon_main": weapon_main.copy(),
        "weapon_offhand": weapon_offhand.copy(),
    }

    # ── E ──
    e_a = rb.extract_grid_cells(
        IMAGE_HERO_DIR / "rig_E/sheets/planA_E_sheet_a.png",
        [
            ("old_head", 0, 0),
            ("old_cape", 1, 0),
            ("torso", 2, 0),
            ("old_skirt", 0, 1),
            ("arm_front", 1, 1),
            ("arm_back", 2, 1),
        ],
    )
    e_b = rb.extract_grid_cells(
        IMAGE_HERO_DIR / "rig_E/sheets/planA_E_sheet_b.png",
        [
            ("leg_front", 0, 0),
            ("leg_front_lift", 1, 0),
            ("leg_back", 2, 0),
            ("leg_back_lift", 0, 1),
            ("old_sb", 1, 1),
            ("old_wp", 2, 1),
        ],
    )
    e_supp = rb.extract_grid_cells(
        IMAGE_HERO_DIR / "rig_E/sheets/supp_E_hair_skirts.png",
        [
            ("head_normal", 0, 0),
            ("hair_back", 1, 0),
            ("hair_ribbon", 2, 0),
            ("skirt_back", 0, 1),
            ("skirt_front", 1, 1),
            ("waist_ribbon", 2, 1),
        ],
    )
    e_lf_lift = pad_sprite_horizontal_for_pivot(clean_part(e_b["leg_front_lift"]), 0.65, 0.48)
    e_lb_lift = pad_sprite_horizontal_for_pivot(clean_part(e_b["leg_back_lift"]), 0.59, 0.44)
    e_parts = {
        "torso": s7_rig.infill_enclosed_torso_armhole(clean_part(e_a["torso"])),
        "arm_front": clean_part(e_a["arm_front"]),
        "arm_back": clean_part(e_a["arm_back"]),
        "leg_front": clean_part(e_b["leg_front"]),
        "leg_front_lift": e_lf_lift,
        "leg_back": clean_part(e_b["leg_back"]),
        "leg_back_lift": e_lb_lift,
        "head_normal": clean_part(e_supp["head_normal"]),
        "hair_back": clean_part(e_supp["hair_back"]),
        "hair_ribbon": clean_part(e_supp["hair_ribbon"]),
        "skirt_back": clean_part(e_supp["skirt_back"]),
        "skirt_front": clean_part(e_supp["skirt_front"]),
        "waist_ribbon": clean_part(e_supp["waist_ribbon"]),
        "weapon_main": weapon_main.copy(),
        "weapon_offhand": weapon_offhand.copy(),
    }

    # ── S ──
    s_a = rb.extract_grid_cells(
        IMAGE_HERO_DIR / "rig_S/sheets/planA_S_sheet_a.png",
        [
            ("old_head", 0, 0),
            ("skirt_back", 1, 0),
            ("torso", 2, 0),
            ("old_sf", 0, 1),
            ("old_af", 1, 1),
            ("old_ab", 2, 1),
        ],
    )
    s_b = rb.extract_grid_cells(
        IMAGE_HERO_DIR / "rig_S/sheets/planA_S_sheet_b.png",
        [
            ("leg_front", 0, 0),
            ("leg_front_forward", 1, 0),
            ("leg_front_lift", 2, 0),
            ("leg_back", 0, 1),
            ("leg_back_forward", 1, 1),
            ("leg_back_lift", 2, 1),
        ],
    )
    s_supp = rb.extract_grid_cells(
        IMAGE_HERO_DIR / "rig_S/sheets/supp_S_head_hair_arms_skirts.png",
        [
            ("head_normal", 0, 0),
            ("hair_back", 1, 0),
            ("hair_ribbon", 2, 0),
            ("arms_pair", 0, 1),
            ("skirt_left", 1, 1),
            ("skirt_right", 2, 1),
        ],
    )
    s_arm_l, s_arm_r = rb.split_two_horizontal_objects(clean_part(s_supp["arms_pair"]))
    s_parts = {
        "skirt_back": clean_part(s_a["skirt_back"]),
        "torso": clean_part(s_a["torso"]),
        "leg_front": clean_part(s_b["leg_front"]),
        "leg_front_forward": clean_part(s_b["leg_front_forward"]),
        "leg_front_lift": clean_part(s_b["leg_front_lift"]),
        "leg_back": clean_part(s_b["leg_back"]),
        "leg_back_forward": clean_part(s_b["leg_back_forward"]),
        "leg_back_lift": clean_part(s_b["leg_back_lift"]),
        "head_normal": clean_part(s_supp["head_normal"]),
        "hair_back": clean_part(s_supp["hair_back"]),
        "hair_ribbon": clean_part(s_supp["hair_ribbon"]),
        "arm_front": clean_part(s_arm_l),
        "arm_back": clean_part(s_arm_r),
        "skirt_left": clean_part(s_supp["skirt_left"]),
        "skirt_right": clean_part(s_supp["skirt_right"]),
        "weapon_main": weapon_main.copy(),
        "weapon_offhand": weapon_offhand.copy(),
    }

    # ── N ──
    n_a = rb.extract_grid_cells(
        IMAGE_HERO_DIR / "rig_N/sheets/planA_N_sheet_a.png",
        [
            ("old_head", 0, 0),
            ("hair_ribbon", 1, 0),
            ("torso", 2, 0),
            ("old_sf", 0, 1),
            ("arm_front", 1, 1),
            ("arm_back", 2, 1),
        ],
    )
    n_b = rb.extract_grid_cells(
        IMAGE_HERO_DIR / "rig_N/sheets/planA_N_sheet_b.png",
        [
            ("leg_front", 0, 0),
            ("leg_front_forward", 1, 0),
            ("leg_front_lift", 2, 0),
            ("leg_back", 0, 1),
            ("leg_back_forward", 1, 1),
            ("leg_back_lift", 2, 1),
        ],
    )
    n_supp = rb.extract_grid_cells(
        IMAGE_HERO_DIR / "rig_N/sheets/supp_N_head_hair_skirts.png",
        [
            ("head_normal", 0, 0),
            ("hair_back", 1, 0),
            ("skirt_back", 2, 0),
            ("skirt_left", 0, 1),
            ("skirt_right", 1, 1),
            ("waist_ribbon", 2, 1),
        ],
    )
    n_parts = {
        "hair_ribbon": clean_part(n_a["hair_ribbon"]),
        "torso": clean_part(n_a["torso"]),
        "arm_front": clean_part(n_a["arm_front"]),
        "arm_back": clean_part(n_a["arm_back"]),
        "leg_front": clean_part(n_b["leg_front"]),
        "leg_front_forward": clean_part(n_b["leg_front_forward"]),
        "leg_front_lift": clean_part(n_b["leg_front_lift"]),
        "leg_back": clean_part(n_b["leg_back"]),
        "leg_back_forward": clean_part(n_b["leg_back_forward"]),
        "leg_back_lift": clean_part(n_b["leg_back_lift"]),
        "head_normal": clean_part(n_supp["head_normal"]),
        "hair_back": clean_part(n_supp["hair_back"]),
        "skirt_back": clean_part(n_supp["skirt_back"]),
        "skirt_left": clean_part(n_supp["skirt_left"]),
        "skirt_right": clean_part(n_supp["skirt_right"]),
        "waist_ribbon": clean_part(n_supp["waist_ribbon"]),
        "weapon_main": weapon_main.copy(),
        "weapon_offhand": weapon_offhand.copy(),
    }

    return {"SE": se_parts, "NE": ne_parts, "E": e_parts, "S": s_parts, "N": n_parts}


def _arm_hand_specs(dir_tag: str) -> list[dict]:
    """Per-view anatomical shoulder pivots, distal fist sides, arm spans, and dual-blade handedness."""
    if dir_tag == "SE":
        return [
            {"arm_id": "arm_front", "arm_bone": "Bone_ArmFront", "pivot": (0.72, 0.72), "fist_side": "left",
             "fist_fb": (0.11, 0.14), "span_px": 146.0, "arm_rest": 0.0, "arm_order": 86,
             "wp_id": "weapon_offhand", "wp_bone": "Bone_WeaponOffhand", "wp_pivot": [0.550, 0.285], "wp_rest": 122.0, "wp_order": 84},
            {"arm_id": "arm_back", "arm_bone": "Bone_ArmBack", "pivot": (0.28, 0.42), "fist_side": "right",
             "fist_fb": (0.89, 0.87), "span_px": 144.0, "arm_rest": 0.0, "arm_order": 30,
             "wp_id": "weapon_main", "wp_bone": "Bone_WeaponSword", "wp_pivot": [0.450, 0.285], "wp_rest": -50.0, "wp_order": 28},
        ]
    if dir_tag == "NE":
        return [
            {"arm_id": "arm_front", "arm_bone": "Bone_ArmFront", "pivot": (0.28, 0.57), "fist_side": "right",
             "fist_fb": (0.89, 0.82), "span_px": 140.0, "arm_rest": 0.0, "arm_order": 24,
             "wp_id": "weapon_main", "wp_bone": "Bone_WeaponSword", "wp_pivot": [0.450, 0.285], "wp_rest": -46.0, "wp_order": 22},
            {"arm_id": "arm_back", "arm_bone": "Bone_ArmBack", "pivot": (0.72, 0.72), "fist_side": "left",
             "fist_fb": (0.11, 0.15), "span_px": 146.0, "arm_rest": 0.0, "arm_order": 84,
             "wp_id": "weapon_offhand", "wp_bone": "Bone_WeaponOffhand", "wp_pivot": [0.550, 0.285], "wp_rest": 124.0, "wp_order": 82},
        ]
    if dir_tag == "E":
        return [
            {"arm_id": "arm_back", "arm_bone": "Bone_ArmBack", "pivot": (0.28, 0.52), "fist_side": "right",
             "fist_fb": (0.89, 0.38), "span_px": 134.0, "arm_rest": 24.0, "arm_order": 28,
             "wp_id": "weapon_main", "wp_bone": "Bone_WeaponSword", "wp_pivot": [0.450, 0.285], "wp_rest": -50.0, "wp_order": 26},
            {"arm_id": "arm_front", "arm_bone": "Bone_ArmFront", "pivot": (0.30, 0.58), "fist_side": "right",
             "fist_fb": (0.89, 0.31), "span_px": 146.0, "arm_rest": -16.0, "arm_order": 88,
             "wp_id": "weapon_offhand", "wp_bone": "Bone_WeaponOffhand", "wp_pivot": [0.550, 0.285], "wp_rest": 120.0, "wp_order": 86},
        ]
    if dir_tag == "S":
        return [
            {"arm_id": "arm_front", "arm_bone": "Bone_ArmFront", "pivot": (0.68, 0.72), "fist_side": "left",
             "fist_fb": (0.12, 0.13), "span_px": 146.0, "arm_rest": 0.0, "arm_order": 64,
             "wp_id": "weapon_offhand", "wp_bone": "Bone_WeaponOffhand", "wp_pivot": [0.550, 0.285], "wp_rest": 124.0, "wp_order": 62},
            {"arm_id": "arm_back", "arm_bone": "Bone_ArmBack", "pivot": (0.32, 0.60), "fist_side": "right",
             "fist_fb": (0.89, 0.45), "span_px": 144.0, "arm_rest": 22.0, "arm_order": 66,
             "wp_id": "weapon_main", "wp_bone": "Bone_WeaponSword", "wp_pivot": [0.450, 0.285], "wp_rest": -44.0, "wp_order": 65},
        ]
    # N
    return [
        {"arm_id": "arm_front", "arm_bone": "Bone_ArmFront", "pivot": (0.72, 0.70), "fist_side": "left",
         "fist_fb": (0.11, 0.43), "span_px": 142.0, "arm_rest": 22.0, "arm_order": 44,
         "wp_id": "weapon_offhand", "wp_bone": "Bone_WeaponOffhand", "wp_pivot": [0.550, 0.285], "wp_rest": 44.0, "wp_order": 40},
        {"arm_id": "arm_back", "arm_bone": "Bone_ArmBack", "pivot": (0.28, 0.70), "fist_side": "right",
         "fist_fb": (0.89, 0.43), "span_px": 142.0, "arm_rest": -26.0, "arm_order": 46,
         "wp_id": "weapon_main", "wp_bone": "Bone_WeaponSword", "wp_pivot": [0.450, 0.285], "wp_rest": -126.0, "wp_order": 42},
    ]


def _soft_part_specs(dir_tag: str) -> dict[str, dict]:
    """Exact pivots, sorting orders, baseline heights (at ~845px torso scale), and parent offsets."""
    if dir_tag == "SE":
        return {
            "hair_back": {"parent": "Bone_Head", "pivot": [0.82, 0.84], "order": 8, "h_ratio": 1.38, "dx": -18.0, "dy": -46.0},
            "hair_ribbon": {"parent": "Bone_Head", "pivot": [0.90, 0.88], "order": 12, "h_ratio": 1.02, "dx": -30.0, "dy": -132.0},
            "skirt_back": {"parent": "Bone_Pelvis", "pivot": [0.60, 0.88], "order": 18, "h_ratio": 1.08, "dx": -8.0, "dy": -24.0},
            "skirt_left": {"parent": "Bone_Pelvis", "pivot": [0.86, 0.86], "order": 56, "h_ratio": 1.14, "dx": -8.0, "dy": -22.0},
            "skirt_right": {"parent": "Bone_Pelvis", "pivot": [0.18, 0.86], "order": 58, "h_ratio": 1.12, "dx": 14.0, "dy": -22.0},
            "skirt_center": {"parent": "Bone_Pelvis", "pivot": [0.50, 0.88], "order": 60, "h_ratio": 0.92, "dx": 4.0, "dy": -22.0},
            "waist_ribbon": {"parent": "Bone_Pelvis", "pivot": [0.14, 0.88], "order": 62, "h_ratio": 0.82, "dx": -4.0, "dy": -18.0},
        }
    if dir_tag == "NE":
        return {
            "hair_back": {"parent": "Bone_Head", "pivot": [0.82, 0.84], "order": 72, "h_ratio": 1.28, "dx": 0.0, "dy": -48.0},
            "hair_ribbon": {"parent": "Bone_Head", "pivot": [0.89, 0.86], "order": 80, "h_ratio": 0.94, "dx": -14.0, "dy": -134.0},
            "skirt_back": {"parent": "Bone_Pelvis", "pivot": [0.62, 0.86], "order": 54, "h_ratio": 1.16, "dx": -10.0, "dy": -20.0},
            "skirt_left": {"parent": "Bone_Pelvis", "pivot": [0.86, 0.86], "order": 56, "h_ratio": 1.14, "dx": -8.0, "dy": -20.0},
            "skirt_right": {"parent": "Bone_Pelvis", "pivot": [0.22, 0.86], "order": 58, "h_ratio": 1.12, "dx": 12.0, "dy": -20.0},
        }
    if dir_tag == "E":
        return {
            "hair_back": {"parent": "Bone_Head", "pivot": [0.82, 0.86], "order": 8, "h_ratio": 1.40, "dx": -12.0, "dy": -46.0},
            "hair_ribbon": {"parent": "Bone_Head", "pivot": [0.88, 0.78], "order": 12, "h_ratio": 0.96, "dx": -6.0, "dy": -124.0},
            "skirt_back": {"parent": "Bone_Pelvis", "pivot": [0.82, 0.86], "order": 18, "h_ratio": 1.14, "dx": -2.0, "dy": -24.0},
            "skirt_front": {"parent": "Bone_Pelvis", "pivot": [0.72, 0.86], "order": 60, "h_ratio": 1.14, "dx": 4.0, "dy": -24.0},
            "waist_ribbon": {"parent": "Bone_Pelvis", "pivot": [0.16, 0.88], "order": 62, "h_ratio": 0.82, "dx": -10.0, "dy": -16.0},
        }
    if dir_tag == "S":
        return {
            "hair_back": {"parent": "Bone_Head", "pivot": [0.72, 0.86], "order": 8, "h_ratio": 1.44, "dx": -4.0, "dy": -40.0},
            "hair_ribbon": {"parent": "Bone_Head", "pivot": [0.86, 0.84], "order": 12, "h_ratio": 1.00, "dx": -14.0, "dy": -126.0},
            "skirt_back": {"parent": "Bone_Pelvis", "pivot": [0.54, 0.88], "order": 18, "h_ratio": 0.96, "dx": 0.0, "dy": -30.0},
            "skirt_left": {"parent": "Bone_Pelvis", "pivot": [0.82, 0.86], "order": 56, "h_ratio": 1.06, "dx": -26.0, "dy": -26.0, "rest": -7.0},
            "skirt_right": {"parent": "Bone_Pelvis", "pivot": [0.18, 0.86], "order": 58, "h_ratio": 1.06, "dx": 26.0, "dy": -26.0, "rest": 7.0},
        }
    # N
    return {
        "hair_back": {"parent": "Bone_Head", "pivot": [0.36, 0.87], "order": 72, "h_ratio": 1.42, "dx": -18.0, "dy": -26.0},
        "hair_ribbon": {"parent": "Bone_Head", "pivot": [0.14, 0.90], "order": 80, "h_ratio": 1.02, "dx": 24.0, "dy": -132.0},
        "skirt_back": {"parent": "Bone_Pelvis", "pivot": [0.50, 0.88], "order": 54, "h_ratio": 1.14, "dx": 0.0, "dy": -24.0},
        "skirt_left": {"parent": "Bone_Pelvis", "pivot": [0.82, 0.86], "order": 56, "h_ratio": 1.18, "dx": -8.0, "dy": -24.0},
        "skirt_right": {"parent": "Bone_Pelvis", "pivot": [0.18, 0.86], "order": 58, "h_ratio": 1.18, "dx": 8.0, "dy": -24.0},
        "waist_ribbon": {"parent": "Bone_Pelvis", "pivot": [0.52, 0.88], "order": 60, "h_ratio": 0.86, "dx": 0.0, "dy": -22.0},
    }


def build_base_layout(dir_tag: str, raw_parts: dict[str, Image.Image]) -> tuple[dict, list[dict]]:
    """Construct complete dual-blade + 3-bone soft-wave layout calibrated to dir_{dir_tag}.png."""
    is_back = dir_tag in ("N", "NE")
    arm_specs = _arm_hand_specs(dir_tag)
    soft_specs = _soft_part_specs(dir_tag)

    bones = [
        {"name": "Root", "parent": None, "pos": [ROOT_X, FEET_GROUND_Y], "length": 80.0},
        {"name": "Bone_Pelvis", "parent": "Root", "pos": [ROOT_X, 665.0], "length": 75.0},
        {"name": "Bone_Spine", "parent": "Bone_Pelvis", "pos": [ROOT_X, 645.0], "length": 140.0},
        {"name": "Bone_Head", "parent": "Bone_Spine", "pos": [ROOT_X, 468.0], "length": 230.0},
    ]
    for sp_id, s_cfg in soft_specs.items():
        if sp_id not in raw_parts:
            continue
        bname = SOFT_PART_BONES[sp_id][0]
        bones.append({"name": bname, "parent": s_cfg["parent"], "pos": [ROOT_X + s_cfg["dx"], 580.0], "length": 210.0})

    for ac in arm_specs:
        bones.append({"name": ac["arm_bone"], "parent": "Bone_Spine", "pos": [ROOT_X, 490.0], "length": 150.0})
    for ac in arm_specs:
        bones.append({"name": ac["wp_bone"], "parent": ac["arm_bone"], "pos": [ROOT_X, 560.0], "length": 240.0})

    bones.append({"name": "Bone_LegBack", "parent": "Bone_Pelvis", "pos": [ROOT_X + 34.0, 680.0], "length": 225.0})
    bones.append({"name": "Bone_LegFront", "parent": "Bone_Pelvis", "pos": [ROOT_X - 34.0, 680.0], "length": 225.0})

    leg_front_piv = [0.46, 0.88] if dir_tag in ("SE", "NE", "E") else [0.50, 0.90]
    leg_back_piv = [0.42, 0.88] if dir_tag in ("SE", "NE", "E") else [0.50, 0.90]
    parts = [
        {"id": "leg_back", "bone": "Bone_LegBack", "order": 34 if is_back else 36, "pivot": leg_back_piv,
         "targetHeight": 290, "restAngle": -4.0 if dir_tag == "E" else 0.0, "offset": [0.0, 0.0]},
        {"id": "leg_front", "bone": "Bone_LegFront", "order": 38 if is_back else 42, "pivot": leg_front_piv,
         "targetHeight": 290, "restAngle": 4.0 if dir_tag == "E" else 0.0, "offset": [0.0, 0.0]},
        {"id": "torso", "bone": "Bone_Spine", "order": 50, "pivot": [0.50, 0.16],
         "targetHeight": 245, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "head_normal", "bone": "Bone_Head", "order": 78 if is_back else 76, "pivot": [0.50, 0.12],
         "targetHeight": 380, "restAngle": 0.0, "offset": [0.0, 0.0]},
    ]
    for sp_id, s_cfg in soft_specs.items():
        if sp_id not in raw_parts:
            continue
        parts.append({
            "id": sp_id,
            "bone": SOFT_PART_BONES[sp_id][0],
            "order": s_cfg["order"],
            "pivot": list(s_cfg["pivot"]),
            "targetHeight": 280,
            "restAngle": float(s_cfg.get("rest", 0.0)),
            "offset": [0.0, 0.0],
        })
    for ac in arm_specs:
        parts.append({
            "id": ac["arm_id"],
            "bone": ac["arm_bone"],
            "order": ac["arm_order"],
            "pivot": list(ac["pivot"]),
            "targetHeight": 180,
            "restAngle": ac["arm_rest"],
            "offset": [0.0, 0.0],
        })
        parts.append({
            "id": ac["wp_id"],
            "bone": ac["wp_bone"],
            "order": ac["wp_order"],
            "pivot": list(ac["wp_pivot"]),
            "targetHeight": 368,
            "restAngle": ac["wp_rest"],
            "offset": [0.0, 0.0],
        })

    expr_swaps = {}
    if "head_hit" in raw_parts:
        expr_swaps["head_normal"] = {"category": "Face", "entries": {"Normal": "head_normal", "Hit": "head_hit"}}

    layout = {
        "canvasSize": CANVAS_SIZE,
        "pixelsPerUnit": PPU,
        "feetGroundY": FEET_GROUND_Y,
        "rootX": ROOT_X,
        "bones": bones,
        "parts": parts,
        "expressionSwaps": expr_swaps,
    }

    # 1. Calibrate head chin/skull and SIFT-align core parts to dir_{tag}.png
    s7_rig._calibrate_head_spec_in_layout(
        layout,
        raw_parts["head_normal"],
        desired_skull_px=242.0,
        head_bone_y=470.0,
        use_skin_center=(dir_tag in ("S", "SE")),
        is_back_view=(dir_tag == "N"),
    )
    ref_dir_png = IMAGE_HERO_DIR / "directions" / f"dir_{dir_tag}.png"
    s7_rig._sift_align_layout_to_design(layout, raw_parts, ref_dir_png, dir_tag)

    bmap = {b["name"]: b for b in layout["bones"]}
    pmap = {p["id"]: p for p in layout["parts"]}

    # 2. Enforce clean anatomical torso/collar/shoulder/waist/skirt/hair alignment
    t_spec = pmap["torso"]
    t_b = bmap["Bone_Spine"]
    t_h = float(np.clip(float(t_spec["targetHeight"]), 225.0, 295.0))
    t_spec["targetHeight"] = int(round(t_h))
    t_im = raw_parts["torso"]
    t_w = t_h * (t_im.width / max(1.0, float(t_im.height)))
    # Re-anchor spine near hip/waist and keep body centered at ROOT_X
    torso_bot = float(t_b["pos"][1]) + float(t_spec["pivot"][1]) * t_h
    torso_top = torso_bot - t_h
    torso_cx = float(np.clip(float(t_b["pos"][0]), ROOT_X - 18.0, ROOT_X + 18.0))
    t_b["pos"] = [round(torso_cx, 1), float(t_b["pos"][1])]

    # Head solidly overlapping collar (>= 40px)
    hb = bmap["Bone_Head"]
    hb["pos"][1] = round(torso_top + 42.0, 1)
    if dir_tag in ("S", "N"):
        hb["pos"][0] = ROOT_X
    head_x, head_y = float(hb["pos"][0]), float(hb["pos"][1])

    # Pelvis right inside torso lower waist
    pelvis_y = round(torso_bot - 14.0, 1)
    bmap["Bone_Pelvis"]["pos"] = [round(torso_cx, 1), pelvis_y]

    # Legs seated comfortably under pelvis/skirts
    lf_b, lb_b = bmap["Bone_LegFront"], bmap["Bone_LegBack"]
    hip_y = round(torso_bot - 16.0, 1)
    lf_h = float(pmap["leg_front"]["targetHeight"])
    lb_h = float(pmap["leg_back"]["targetHeight"])
    target_lh = float(np.clip(max(lf_h, lb_h), 265.0, 340.0))
    pmap["leg_front"]["targetHeight"] = int(round(target_lh))
    pmap["leg_back"]["targetHeight"] = int(round(target_lh))
    if dir_tag == "SE":
        lf_b["pos"] = [round(torso_cx - 32.0, 1), hip_y]
        lb_b["pos"] = [round(torso_cx + 30.0, 1), round(hip_y - 10.0, 1)]
    elif dir_tag == "NE":
        lb_b["pos"] = [round(torso_cx - 32.0, 1), hip_y]
        lf_b["pos"] = [round(torso_cx + 30.0, 1), round(hip_y - 10.0, 1)]
    elif dir_tag == "E":
        lf_b["pos"] = [round(torso_cx - 12.0, 1), hip_y]
        lb_b["pos"] = [round(torso_cx + 16.0, 1), round(hip_y - 8.0, 1)]
    elif dir_tag == "S":
        lf_b["pos"] = [round(torso_cx - 32.0, 1), hip_y]
        lb_b["pos"] = [round(torso_cx + 32.0, 1), hip_y]
    else:  # N
        lf_b["pos"] = [round(torso_cx - 42.0, 1), hip_y]
        lb_b["pos"] = [round(torso_cx + 42.0, 1), hip_y]

    # Dual arms placed cleanly on upper shoulders & scaled by anatomical shoulder-to-fist span
    sh_y = round(torso_top + t_h * 0.22, 1)
    sh_dx_table = {
        "SE": {"Bone_ArmFront": -max(44.0, t_w * 0.28), "Bone_ArmBack": max(42.0, t_w * 0.25)},
        "NE": {"Bone_ArmFront": max(34.0, t_w * 0.24), "Bone_ArmBack": -max(42.0, t_w * 0.28)},
        "E":  {"Bone_ArmFront": -max(16.0, t_w * 0.14), "Bone_ArmBack": max(24.0, t_w * 0.22)},
        "S":  {"Bone_ArmFront": -max(58.0, t_w * 0.30), "Bone_ArmBack": max(58.0, t_w * 0.30)},
        "N":  {"Bone_ArmFront": -max(68.0, t_w * 0.34), "Bone_ArmBack": max(70.0, t_w * 0.35)},
    }[dir_tag]
    for ac in arm_specs:
        arm_id = ac["arm_id"]
        arm_im = raw_parts[arm_id]
        fx, fy = measure_distal_fist_norm(arm_im, ac["fist_side"], ac["fist_fb"])
        ac["fist_norm"] = (fx, fy)
        pmap[arm_id]["targetHeight"] = compute_arm_target_height_by_span(
            arm_im, ac["pivot"], (fx, fy), ac["span_px"]
        )
        pmap[arm_id]["restAngle"] = ac["arm_rest"]
        bmap[ac["arm_bone"]]["pos"] = [round(torso_cx + sh_dx_table[ac["arm_bone"]], 1), sh_y]

    # Weapons proportional to body
    for ac in arm_specs:
        pmap[ac["wp_id"]]["targetHeight"] = 355

    # Soft hair/ribbon/skirts anchored cleanly at skull or waist belt
    for sp_id, s_cfg in soft_specs.items():
        if sp_id not in pmap:
            continue
        pmap[sp_id]["targetHeight"] = max(110, int(round(t_h * s_cfg["h_ratio"])))
        bname = SOFT_PART_BONES[sp_id][0]
        if s_cfg["parent"] == "Bone_Head":
            bmap[bname]["pos"] = [round(head_x + s_cfg["dx"], 1), round(head_y + s_cfg["dy"], 1)]
        else:
            bmap[bname]["pos"] = [round(torso_cx + s_cfg["dx"], 1), round(torso_bot + s_cfg["dy"], 1)]

    # 3. Uniform height normalization (~845px crown to sole) & 0.0px boot grounding
    s7_rig._normalize_rig_height_and_ground(layout, raw_parts, dir_tag, target_body_h=845.0)
    return layout, arm_specs


def lock_weapons_to_fists(
    layout: dict,
    arm_specs: list[dict],
    scaled_parts: dict[str, Image.Image],
) -> None:
    """Place each weapon bone at the EXACT scaled+rotated fist center of its parent arm."""
    bmap = {b["name"]: b for b in layout["bones"]}
    pmap = {p["id"]: p for p in layout["parts"]}
    for ac in arm_specs:
        arm_id = ac["arm_id"]
        arm_bone = bmap[ac["arm_bone"]]
        arm_spec = pmap[arm_id]
        arm_img = scaled_parts[arm_id]
        wp_bone = bmap[ac["wp_bone"]]
        wp_spec = pmap[ac["wp_id"]]

        px, py = float(arm_spec["pivot"][0]), float(arm_spec["pivot"][1])
        fx, fy = ac["fist_norm"]
        dx = (fx - px) * arm_img.width
        dy = (py - fy) * arm_img.height
        rad = math.radians(-float(arm_spec.get("restAngle", 0.0)))
        rdx = dx * math.cos(rad) - dy * math.sin(rad)
        rdy = dx * math.sin(rad) + dy * math.cos(rad)

        wp_bone["pos"] = [round(float(arm_bone["pos"][0]) + rdx, 1), round(float(arm_bone["pos"][1]) + rdy, 1)]
        wp_spec["offset"] = [0.0, 0.0]


def _wave_rot_pair(
    phi: float,
    root_amp: float,
    mid_amp: float,
    tip_amp: float,
    root_bias: float = 0.0,
    mid_bias: float = 0.0,
    tip_bias: float = 0.0,
    mid_lag_deg: float = 55.0,
    tip_lag_deg: float = 110.0,
) -> tuple[float, float, float]:
    """Return sinusoidal traveling wave angles (root, mid, tip) with progressive phase lag."""
    r = root_bias + root_amp * math.sin(phi)
    m = mid_bias + mid_amp * math.sin(phi - math.radians(mid_lag_deg))
    t = tip_bias + tip_amp * math.sin(phi - math.radians(tip_lag_deg))
    return round(r, 2), round(m, 2), round(t, 2)


def _apply_soft_wave_to_rot(
    rot: dict[str, float],
    active_soft_ids: Iterable[str],
    phi: float,
    dir_tag: str,
    mode: str,
) -> None:
    """Populate both root and 3-bone *Mid/*Tip wave keys on every soft part present in the view."""
    is_left_trailing = dir_tag in ("SE", "NE", "E")
    trail_sign = -1.0 if is_left_trailing else 1.0

    for sp_id in active_soft_ids:
        b_root, b_mid, b_tip = SOFT_PART_BONES[sp_id]
        if mode == "idle":
            if sp_id == "hair_back":
                r, m, t = _wave_rot_pair(phi, 4.2, 8.2, 13.5, root_bias=0.8 * trail_sign, mid_bias=1.2 * trail_sign)
            elif sp_id == "hair_ribbon":
                r, m, t = _wave_rot_pair(phi + 0.5, 6.0, 11.2, 17.5, mid_lag_deg=60.0, tip_lag_deg=120.0)
            elif sp_id == "waist_ribbon":
                r, m, t = _wave_rot_pair(phi + 1.1, 5.2, 9.6, 15.0, mid_lag_deg=55.0, tip_lag_deg=115.0)
            elif sp_id == "skirt_left":
                r, m, t = _wave_rot_pair(phi, 3.6, 7.0, 11.2)
            elif sp_id == "skirt_right":
                r, m, t = _wave_rot_pair(phi + math.radians(70.0), 3.6, 7.0, 11.2)
            elif sp_id in ("skirt_center", "skirt_front"):
                r, m, t = _wave_rot_pair(phi + math.radians(35.0), 3.2, 6.4, 10.2)
            else:  # skirt_back
                r, m, t = _wave_rot_pair(phi + math.radians(105.0), 4.0, 7.6, 12.2)
        else:  # run: 2-beat cadence matched to footstep frequency + directional breeze bias
            p2 = phi * 2.0
            if sp_id == "hair_back":
                r, m, t = _wave_rot_pair(
                    p2 - 0.3, 8.8, 15.2, 22.0,
                    root_bias=8.0 * trail_sign, mid_bias=6.5 * trail_sign, tip_bias=4.5 * trail_sign,
                )
            elif sp_id == "hair_ribbon":
                r, m, t = _wave_rot_pair(
                    p2 + 0.4, 11.5, 18.2, 26.0,
                    root_bias=10.0 * trail_sign, mid_bias=8.0 * trail_sign, tip_bias=6.0 * trail_sign,
                    mid_lag_deg=60.0, tip_lag_deg=120.0,
                )
            elif sp_id == "waist_ribbon":
                r, m, t = _wave_rot_pair(
                    p2 + 0.8, 13.5, 20.0, 26.0,
                    root_bias=-8.0 if dir_tag == "E" else 0.0,
                )
            elif sp_id == "skirt_left":
                r, m, t = _wave_rot_pair(phi, 13.0, 18.5, 24.5, root_bias=-4.0 if is_left_trailing else -5.0)
            elif sp_id == "skirt_right":
                r, m, t = _wave_rot_pair(phi + math.pi, 13.0, 18.5, 24.5, root_bias=5.0)
            elif sp_id in ("skirt_center", "skirt_front"):
                r, m, t = _wave_rot_pair(phi + 0.7, 11.5, 17.0, 23.0, root_bias=9.0 * trail_sign if dir_tag in ("E", "SE", "NE") else 0.0)
            else:  # skirt_back
                r, m, t = _wave_rot_pair(p2 + 0.2, 12.5, 18.5, 25.5, root_bias=9.0 * trail_sign)
        rot[b_root] = r
        rot[b_mid] = m
        rot[b_tip] = t


def build_idle_clip(layout: dict, dir_tag: str) -> dict:
    """9-keyframe 1.44s 30fps breathing & 360-deg traveling-wave cloth/hair idle."""
    active_soft = [p["id"] for p in layout["parts"] if p["id"] in SOFT_PART_BONES]
    has_gait_swaps = dir_tag in ("E", "S", "N")
    duration = 1.44
    kfs = []
    for i in range(9):
        t = round(duration * (i / 8.0), 4)
        phi = 2.0 * math.pi * (i / 8.0)
        breath = 0.5 - 0.5 * math.cos(phi)  # 0 -> 1 -> 0
        rot: dict[str, float] = {
            "Bone_Spine": round(1.8 * math.sin(phi), 2),
            "Bone_Head": round(-1.2 * math.sin(phi - 0.4), 2),
            "Bone_ArmFront": round(4.5 * math.sin(phi - 0.2), 2),
            "Bone_ArmBack": round(-4.5 * math.sin(phi - 0.2), 2),
            "Bone_WeaponSword": round(3.5 * math.sin(phi - 0.9), 2),
            "Bone_WeaponOffhand": round(-3.5 * math.sin(phi - 0.9), 2),
            "Bone_LegFront": 0.0,
            "Bone_LegBack": 0.0,
        }
        _apply_soft_wave_to_rot(rot, active_soft, phi, dir_tag, mode="idle")
        kf = {
            "t": t,
            "pelvisPos": [0.0, round(6.0 * breath, 2)],
            "rot": rot,
        }
        if has_gait_swaps:
            kf["spriteSwaps"] = {"leg_front": "leg_front", "leg_back": "leg_back"}
        kfs.append(kf)
    # Lock exact periodic boundary key 8 == key 0
    kfs[-1]["pelvisPos"] = list(kfs[0]["pelvisPos"])
    kfs[-1]["rot"] = dict(kfs[0]["rot"])
    return {
        "fps": 30,
        "durationSec": duration,
        "loop": True,
        "eventName": "",
        "eventTimeSec": -1.0,
        "expression": "Normal",
        "keyframes": kfs,
    }


def build_run_clip(layout: dict, dir_tag: str, scaled_parts: dict[str, Image.Image]) -> dict:
    """Grounded 0.467s 30fps run with counter-phase dual blades and traveling-wave skirts/hair."""
    bone_names = [b["name"] for b in layout["bones"]]
    if dir_tag in ("SE", "NE"):
        base = s7_rig.build_directional_run_clip(bone_names, dir_tag)
    else:
        base = plan_a._plan_a_run_clip(bone_names, dir_tag)

    active_soft = [p["id"] for p in layout["parts"] if p["id"] in SOFT_PART_BONES]
    kfs = base["keyframes"]
    for idx, kf in enumerate(kfs):
        phi = 2.0 * math.pi * ((idx % 8) / 8.0)
        rot = kf["rot"]
        # Crisp counter-phase dual-blade swing & secondary wrist lag
        swing = math.sin(phi)
        wrist = math.sin(phi - math.radians(50.0))
        if dir_tag == "SE":
            rot["Bone_ArmFront"] = round(-26.0 * swing, 2)
            rot["Bone_ArmBack"] = round(24.0 * swing, 2)
        elif dir_tag == "NE":
            rot["Bone_ArmFront"] = round(-22.0 * swing, 2)
            rot["Bone_ArmBack"] = round(24.0 * swing, 2)
        elif dir_tag == "E":
            rot["Bone_ArmFront"] = round(-28.0 * swing, 2)
            rot["Bone_ArmBack"] = round(26.0 * swing, 2)
        elif dir_tag == "S":
            rot["Bone_ArmFront"] = round(24.0 * swing, 2)
            rot["Bone_ArmBack"] = round(24.0 * swing, 2)
        else:  # N
            rot["Bone_ArmFront"] = round(-24.0 * swing, 2)
            rot["Bone_ArmBack"] = round(-24.0 * swing, 2)
        rot["Bone_WeaponSword"] = round(14.0 * wrist, 2)
        rot["Bone_WeaponOffhand"] = round(-14.0 * wrist, 2)
        _apply_soft_wave_to_rot(rot, active_soft, phi, dir_tag, mode="run")

    kfs[-1]["rot"] = dict(kfs[0]["rot"])
    s7_rig._ground_run_clip_to_shadow(layout, scaled_parts, base, dir_tag)
    return base


def _fill_combat_soft_wave(
    rot: dict[str, float],
    active_soft: Iterable[str],
    hair_vals: tuple[float, float, float],
    ribbon_vals: tuple[float, float, float],
    skirt_l_vals: tuple[float, float, float],
    skirt_r_vals: tuple[float, float, float],
    skirt_c_vals: tuple[float, float, float],
    skirt_b_vals: tuple[float, float, float],
    waist_vals: tuple[float, float, float],
) -> None:
    mapping = {
        "hair_back": hair_vals,
        "hair_ribbon": ribbon_vals,
        "skirt_left": skirt_l_vals,
        "skirt_right": skirt_r_vals,
        "skirt_center": skirt_c_vals,
        "skirt_front": skirt_c_vals,
        "skirt_back": skirt_b_vals,
        "waist_ribbon": waist_vals,
    }
    for sp_id in active_soft:
        vals = mapping.get(sp_id)
        if not vals:
            continue
        b_r, b_m, b_t = SOFT_PART_BONES[sp_id]
        rot[b_r], rot[b_m], rot[b_t] = vals


def build_combat_clips(layout: dict, dir_tag: str) -> dict[str, dict]:
    """Dual-blade attack (0.50s), cast (0.733s), and hit (0.30s) clips with hair/skirt whip & overshoot."""
    active_soft = [p["id"] for p in layout["parts"] if p["id"] in SOFT_PART_BONES]

    def _kf(
        t: float,
        pel: tuple[float, float],
        sp: float,
        hd: float,
        af: float,
        ab: float,
        ws: float,
        wo: float,
        lf: float,
        lb: float,
        hair: tuple[float, float, float],
        rib: tuple[float, float, float],
        sk_l: tuple[float, float, float],
        sk_r: tuple[float, float, float],
        sk_c: tuple[float, float, float],
        sk_b: tuple[float, float, float],
        wst: tuple[float, float, float],
    ) -> dict:
        rot = {
            "Bone_Spine": sp,
            "Bone_Head": hd,
            "Bone_ArmFront": af,
            "Bone_ArmBack": ab,
            "Bone_WeaponSword": ws,
            "Bone_WeaponOffhand": wo,
            "Bone_LegFront": lf,
            "Bone_LegBack": lb,
        }
        _fill_combat_soft_wave(rot, active_soft, hair, rib, sk_l, sk_r, sk_c, sk_b, wst)
        return {"t": t, "pelvisPos": [pel[0], pel[1]], "rot": rot}

    # Note: for SE/NE right-facing vectors:
    # - Bone_ArmBack (points up-right): +Z winds up/back over shoulder, -Z slashes forward-down.
    # - Bone_ArmFront (points down-left): -Z draws back/up behind hip, +Z whips down-right cross-slash!
    atk_sign = 1.0 if dir_tag == "SE" else 0.9
    attack = {
        "fps": 30,
        "durationSec": 0.500,
        "loop": False,
        "eventName": "OnAttackImpact",
        "eventTimeSec": 0.233,
        "expression": "Normal",
        "keyframes": [
            _kf(0.000, (0, 0), 0, 0, 0, 0, 0, 0, 0, 0,
                (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0)),
            _kf(0.100, (-12, -5), 11 * atk_sign, -7, -34, 38, 22, -18, -10, 14,
                (8, 12, 16), (10, 15, 20), (-8, -10, -12), (8, 10, 12), (6, 9, 12), (8, 12, 16), (10, 14, 18)),
            _kf(0.167, (6, -9), 2, -2, 18, -8, 10, 8, 6, -4,
                (4, 14, 22), (6, 18, 26), (-14, -18, -22), (12, 16, 20), (-8, -12, -16), (-6, 8, 18), (6, 16, 24)),
            _kf(0.233, (26, -10), -18 * atk_sign, 11, 80, -28, -24, 24, 22, -20,
                (-16, -24, -30), (-20, -28, -36), (-18, -24, -30), (16, 22, 28), (-14, -20, -26), (-18, -26, -34), (-16, -24, -32)),
            _kf(0.333, (16, -4), -12 * atk_sign, 7, 54, -20, -16, 16, 14, -12,
                (-14, -22, -32), (-16, -26, -38), (-10, -18, -26), (10, 16, 24), (-8, -16, -22), (-14, -24, -32), (-12, -20, -28)),
            _kf(0.417, (4, 1), -3, 2, 14, -12, -8, 6, 4, -3,
                (6, -10, -18), (8, -12, -20), (4, -8, -12), (-4, 8, 12), (4, -6, -10), (6, -8, -14), (6, -8, -14)),
            _kf(0.500, (0, 0), 0, 0, 0, 0, 0, 0, 0, 0,
                (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0)),
        ],
    }

    # Cast: levitating dual-moon celestial invocation (both arms raised in crescent arc + billowing silk wave)
    cast = {
        "fps": 30,
        "durationSec": 0.733,
        "loop": False,
        "eventName": "OnCastRelease",
        "eventTimeSec": 0.400,
        "expression": "Normal",
        "keyframes": [
            _kf(0.000, (0, 0), 0, 0, 0, 0, 0, 0, 0, 0,
                (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0)),
            _kf(0.167, (-4, -6), 6, -4, -18, 22, 14, -12, -6, 6,
                (6, 10, 14), (8, 12, 18), (-10, -14, -18), (10, 14, 18), (4, 8, 12), (6, 10, 14), (8, 12, 16)),
            _kf(0.300, (4, 14), -4, 6, -42, 46, 28, -26, 6, -6,
                (-12, -18, -24), (-16, -24, -30), (-16, -22, -28), (18, 24, 30), (-8, -14, -18), (-14, -20, -26), (14, 20, 28)),
            _kf(0.400, (8, 22), -7, 9, -56, 58, 36, -34, 10, -10,
                (-18, -26, -34), (-22, -30, -38), (-20, -28, -34), (22, 28, 34), (-12, -18, -24), (-20, -28, -36), (18, 26, 34)),
            _kf(0.533, (4, 10), -3, 4, -28, 30, 16, -16, 4, -4,
                (-10, -18, -28), (-12, -22, -32), (-10, -16, -24), (10, 16, 24), (-6, -10, -16), (-10, -18, -28), (10, 16, 24)),
            _kf(0.633, (1, 2), 1, 0, -8, 10, 4, -4, 0, 0,
                (5, -6, -14), (6, -8, -18), (4, -6, -12), (-4, 6, 12), (4, -4, -10), (4, -6, -14), (-6, 8, 12)),
            _kf(0.733, (0, 0), 0, 0, 0, 0, 0, 0, 0, 0,
                (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0)),
        ],
    }

    # Hit: guard recoil + head_hit wince + whip-back settle
    hit = {
        "fps": 30,
        "durationSec": 0.300,
        "loop": False,
        "eventName": "",
        "eventTimeSec": -1.0,
        "expression": "Hit",
        "keyframes": [
            _kf(0.000, (0, 0), 0, 0, 0, 0, 0, 0, 0, 0,
                (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0)),
            _kf(0.067, (-18, -5), 16, 14, -22, 24, 16, 14, -12, 10,
                (14, 18, 22), (18, 24, 28), (10, 14, 18), (10, 14, 18), (10, 14, 18), (12, 18, 24), (14, 20, 26)),
            _kf(0.133, (-24, -6), 20, 17, -28, 30, 20, 18, -16, 14,
                (18, 24, 32), (22, 30, 36), (14, 20, 26), (12, 18, 24), (14, 20, 26), (16, 24, 32), (18, 26, 34)),
            _kf(0.217, (-9, -2), 7, 6, -10, 12, 8, 6, -5, 5,
                (-6, 10, 20), (-8, 12, 24), (-4, 8, 16), (-4, 8, 14), (-4, 8, 16), (-6, 10, 20), (-6, 12, 22)),
            _kf(0.300, (0, 0), 0, 0, 0, 0, 0, 0, 0, 0,
                (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0)),
        ],
    }

    return {"attack": attack, "cast": cast, "hit": hit}


def pack_view(dir_tag: str, raw_parts: dict[str, Image.Image]) -> tuple[dict, dict[str, Image.Image]]:
    """Build complete parts + blueprint + metas + previews for one canonical direction."""
    layout, arm_specs = build_base_layout(dir_tag, raw_parts)
    part_by_id = {p["id"]: p for p in layout["parts"]}

    out_dir = IMAGE_HERO_DIR / f"rig_{dir_tag}"
    parts_dir = out_dir / "parts"
    previews_dir = out_dir / "previews"
    unity_dir = UNITY_HERO_DIR / f"rig_{dir_tag}"
    unity_parts_dir = unity_dir / "Parts"
    for d in (out_dir, parts_dir, previews_dir, unity_dir, unity_parts_dir):
        d.mkdir(parents=True, exist_ok=True)
    rb.write_unity_meta(unity_dir, CLIENT_ROOT, is_sprite=False)
    rb.write_unity_meta(unity_parts_dir, CLIENT_ROOT, is_sprite=False)

    # Clean up stale parts from old single-blade / merged-skirt rigs
    expected_part_ids = set(part_by_id.keys())
    if "head_hit" in raw_parts:
        expected_part_ids.add("head_hit")
    for base_leg in ("leg_front", "leg_back"):
        for suffix in ("_forward", "_lift"):
            if f"{base_leg}{suffix}" in raw_parts:
                expected_part_ids.add(f"{base_leg}{suffix}")

    for folder in (parts_dir, unity_parts_dir):
        for p in folder.glob("*.png"):
            if p.stem not in expected_part_ids or p.stem in STALE_PART_STEMS:
                p.unlink(missing_ok=True)
                Path(str(p) + ".meta").unlink(missing_ok=True)

    scaled_parts: dict[str, Image.Image] = {}
    part_assets: list[dict] = []

    def _save_part(pid: str, src_img: Image.Image, target_h: int, pivot: list[float]) -> None:
        sc = target_h / max(1.0, float(src_img.height))
        nw = max(8, int(round(src_img.width * sc)))
        nh = max(8, int(round(src_img.height * sc)))
        scaled = src_img.resize((nw, nh), Image.Resampling.LANCZOS)
        dst_img_path = parts_dir / f"{pid}.png"
        dst_unity_path = unity_parts_dir / f"{pid}.png"
        scaled.save(dst_img_path, format="PNG", optimize=True)
        shutil.copy2(dst_img_path, dst_unity_path)
        rb.write_unity_meta(dst_unity_path, CLIENT_ROOT, is_sprite=True, pivot=(float(pivot[0]), float(pivot[1])), ppu=PPU)
        scaled_parts[pid] = scaled
        part_assets.append({
            "id": pid,
            "file": f"parts/{pid}.png",
            "width": nw,
            "height": nh,
            "pivot": [float(pivot[0]), float(pivot[1])],
        })

    for pid, spec in part_by_id.items():
        if pid in raw_parts:
            _save_part(pid, raw_parts[pid], int(spec["targetHeight"]), spec["pivot"])

    if "head_hit" in raw_parts and "head_normal" in part_by_id:
        hs = part_by_id["head_normal"]
        _save_part("head_hit", raw_parts["head_hit"], int(hs["targetHeight"]), hs["pivot"])

    # Gait SpriteSwap variants for E / S / N (preserve raw thigh pixel width ratio cleanly)
    for base_leg in ("leg_front", "leg_back"):
        base_spec = part_by_id.get(base_leg)
        base_raw = raw_parts.get(base_leg)
        if base_spec is None or base_raw is None:
            continue
        base_scale = float(base_spec["targetHeight"]) / max(1.0, float(base_raw.height))
        for suffix in ("_forward", "_lift"):
            vid = f"{base_leg}{suffix}"
            if vid not in raw_parts:
                continue
            vim = raw_parts[vid]
            th = max(24, int(round(vim.height * base_scale)))
            _save_part(vid, vim, th, base_spec["pivot"])

    # Lock BOTH weapons onto their exact scaled & rotated parent fist pixels
    lock_weapons_to_fists(layout, arm_specs, scaled_parts)

    clips: dict[str, dict] = {
        "idle": build_idle_clip(layout, dir_tag),
        "run": build_run_clip(layout, dir_tag, scaled_parts),
    }
    if dir_tag in ("SE", "NE"):
        clips.update(build_combat_clips(layout, dir_tag))

    blueprint = {
        "schemaVersion": 2,
        "characterId": f"{CHARACTER_ID}_{dir_tag}",
        "targetFps": 30,
        "layout": layout,
        "partAssets": part_assets,
        "clips": clips,
    }
    bp_text = json.dumps(blueprint, ensure_ascii=False, indent=2) + "\n"
    (out_dir / "rig_blueprint.json").write_text(bp_text, encoding="utf-8")
    unity_bp = unity_dir / "rig_blueprint.json"
    unity_bp.write_text(bp_text, encoding="utf-8")
    rb.write_unity_meta(unity_bp, CLIENT_ROOT, is_sprite=False)

    neutral, _ = rb.render_rig_frame(layout, scaled_parts)
    neutral.save(previews_dir / "assembled_neutral.png")
    debug, _ = rb.render_rig_frame(layout, scaled_parts, draw_skeleton_overlay=True, bg_color=(238, 232, 220, 255))
    debug.save(previews_dir / "assembled_rig_debug.png")

    print(f"[REBUILD {dir_tag}] parts={len(part_assets)} clips={list(clips.keys())}", flush=True)
    return blueprint, scaled_parts


def render_verification_outputs(cache: dict[str, tuple[dict, dict[str, Image.Image]]]) -> None:
    """Render P7 3-row 8-direction comparison PNG and 30fps GIFs under .codex-artifacts."""
    VERIFY_DIR.mkdir(parents=True, exist_ok=True)
    dirs8 = [
        ("N", "N", False), ("NE", "NE", False), ("E", "E", False), ("SE", "SE", False),
        ("S", "S", False), ("SW", "SE", True), ("W", "E", True), ("NW", "NE", True),
    ]
    cell = 280
    hdr = 34
    sheet = Image.new("RGBA", (cell * 8, cell * 3 + hdr), (242, 240, 234, 255))
    draw = ImageDraw.Draw(sheet)
    row_titles = ["ROW 1: DESIGN MASTER (dir_*)", "ROW 2: DUAL-BLADE NEUTRAL RIG", "ROW 3: RUN MID-STRIDE + WAVE"]
    for idx, title in enumerate(row_titles):
        draw.rectangle([4, hdr + idx * cell + 4, 260, hdr + idx * cell + 24], fill=(32, 26, 22, 200))
        draw.text((10, hdr + idx * cell + 8), title, fill=(252, 246, 232, 255))

    def _fit_cell(im_1024: Image.Image) -> Image.Image:
        return im_1024.resize((cell, cell), Image.Resampling.LANCZOS)

    def _render_ground(im_1024: Image.Image) -> Image.Image:
        bg = Image.new("RGBA", (CANVAS_SIZE, CANVAS_SIZE), (0, 0, 0, 0))
        bd = ImageDraw.Draw(bg)
        bd.ellipse([392, 916, 632, 974], fill=(40, 45, 60, 72))
        bd.line([(40, int(FEET_GROUND_Y)), (984, int(FEET_GROUND_Y))], fill=(210, 80, 70, 140), width=3)
        bg.alpha_composite(im_1024)
        return bg

    for col, (dname, canon, flip) in enumerate(dirs8):
        draw.rectangle([col * cell + 4, 4, (col + 1) * cell - 4, hdr - 4], fill=(42, 34, 30, 220))
        draw.text((col * cell + 116, 11), dname, fill=(255, 242, 210, 255))

        ref_path = IMAGE_HERO_DIR / "directions" / f"dir_{canon}.png"
        if ref_path.is_file():
            ref_im = Image.open(ref_path).convert("RGBA")
            if flip:
                ref_im = ref_im.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
            sheet.alpha_composite(_fit_cell(ref_im), dest=(col * cell, hdr))

        bp, parts = cache[canon]
        layout = bp["layout"]
        neut, _ = rb.render_rig_frame(layout, parts)
        if flip:
            neut = neut.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
        sheet.alpha_composite(_fit_cell(_render_ground(neut)), dest=(col * cell, hdr + cell))

        kfs = bp["clips"]["run"]["keyframes"]
        kf_mid = kfs[0]
        run_im, _ = rb.render_rig_frame(
            layout,
            parts,
            pelvis_offset=tuple(kf_mid.get("pelvisPos", [0.0, 0.0])),
            rot_deltas=kf_mid.get("rot", {}),
            bone_pos_offsets=kf_mid.get("bonePos", {}),
            sprite_swaps=kf_mid.get("spriteSwaps", {}),
        )
        if flip:
            run_im = run_im.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
        sheet.alpha_composite(_fit_cell(_render_ground(run_im)), dest=(col * cell, hdr + cell * 2))

    compare_png = VERIFY_DIR / "p7_8dir_design_vs_rig.png"
    sheet.save(compare_png, format="PNG", optimize=True)
    print(f"[QA PNG] Saved -> {compare_png}", flush=True)

    gif_targets = [
        ("SE", "idle"), ("SE", "run"), ("SE", "attack"), ("SE", "cast"),
        ("S", "run"), ("N", "run"), ("E", "run"), ("NE", "run"),
    ]
    for canon, clip_name in gif_targets:
        bp, parts = cache[canon]
        if clip_name in bp["clips"]:
            rb.render_30fps_clip_gif(
                bp["layout"], parts, clip_name, bp["clips"][clip_name], VERIFY_DIR / f"{canon}_{clip_name}.gif", preview_size=360
            )


def main() -> None:
    rb.write_unity_meta(UNITY_HERO_DIR, CLIENT_ROOT, is_sprite=False)
    all_raw = extract_all_view_sources()
    cache: dict[str, tuple[dict, dict[str, Image.Image]]] = {}
    for tag in ("SE", "NE", "E", "S", "N"):
        cache[tag] = pack_view(tag, all_raw[tag])
    render_verification_outputs(cache)


if __name__ == "__main__":
    main()
