#!/usr/bin/env python3
"""Style 7 Plan A Pro 2D Skeletal Rig Pipeline (True Articulated Parts + Spine-Style Gait SpriteSwaps):
  - 100% Unity 2D Cutout Skeletal Rig (ultra-low memory <1.2MB/hero, razor-sharp 1024px)
  - ZERO boneScale leg/boot compression (all sprites stay 1.0x crisp hand-painted art!)
  - Separated upper chest `torso` + independent swaying `skirt_front` (no rigid skirt welded to chest)
  - Athletic bent-elbow running arms (`~75-85 deg` bent elbows, never straight dangling sticks)
  - Hand-painted 3-state 2.5D leg gait SpriteSwaps (`Stand` / `Forward` / `Lift` bent-knee or rear boot-sole!)
    driven natively by Unity `AnimationClip` `PPtrCurve("m_Sprite")` (0 runtime overhead, WebGL2/IL2CPP native)
  - Auto palm-anchored weapon attachment (weapon locked inside the actual gripping fist!)
  - SIFT+RANSAC 1:1 design alignment + skin-centroid face centering + >=26px solid collar overlap
"""
from __future__ import annotations

import argparse
from concurrent.futures import ThreadPoolExecutor, as_completed
import json
from pathlib import Path
import shutil
import sys

import numpy as np
from PIL import Image

SCRIPT_DIR = Path(__file__).resolve().parent
sys.path.insert(0, str(SCRIPT_DIR))
import build_2d_rig_assets as rig_builder  # noqa: E402
import run_style7_xianling_8dir_pipeline as s7  # noqa: E402
import run_style7_8dir_skeletal_pipeline as s7_rig  # noqa: E402

CLIENT_ROOT = s7.CLIENT_ROOT
DEFAULT_IMAGE_REPO = s7.DEFAULT_IMAGE_REPO
STYLE7_DIR_NAME = s7.STYLE7_DIR_NAME

ART_LOCK = s7_rig.ART_STYLE_LOCK


# ── Plan A Sheet Prompts (2 clean 3x2 sheets per S / N / E direction -> high-res parts + gait swaps) ─

WINGED_HERO_IDS = {"xl_49_leizhenzi", "xl_73_dPeng_jinchi"}


def _prompt_plan_a_sheet_a(hero: dict, dir_tag: str) -> str:
    is_winged = hero["id"] in WINGED_HERO_IDS
    if dir_tag == "S":
        cape_cell = (
            "Top-Center (col 2, row 1): ONLY detached FULL SIGNATURE BACK WINGS (both wings spread cleanly behind shoulders, matching the EXACT wings, colors, and brushwork of the Reference Image, STRICTLY NO weapon fused onto the wings!); "
            if is_winged else
            "Top-Center (col 2, row 1): ONLY detached flowing BACK CAPE or SILK RIBBON matching the EXACT asymmetric sweep & silhouette of the Reference Image (NO symmetric butterfly wing redesign, STRICTLY NO weapon, NO spear, NO staff, NO sword fused onto the cape!); "
        )
        return (
            "2D skeletal animation character core & bent-elbow arms sprite sheet for PURE STRAIGHT FRONT VIEW (S, facing "
            "directly toward camera) in an EXACT 3-column x 2-row grid on a 100% pure transparent RGBA background "
            "(WIDE empty transparent margins between all 6 cells, NO grid lines, NO borders, NO text, NO letters, NO full-body figure). "
            "CRITICAL IDENTITY & SILHOUETTE LOCK: Match 100% the exact face, crown, hair, ASYMMETRIC flowing cape/wings shape, "
            f"armor, colors, and watercolor-gouache brushwork of the Reference Image (dir_S). CHARACTER: {hero['brief']}. {ART_LOCK} "
            "STRICTLY ISOLATE THESE EXACT 6 CELLS (all facing straight front S): "
            "Top-Left (col 1, row 1): ONLY detached straight-front chibi head with hair/crown/ribbons (NO neck, NO body, STRICTLY NO whisk, NO weapon, NO prop fused onto head!); "
            f"{cape_cell}"
            "Top-Right (col 3, row 1): ONLY detached SLEEVELESS UPPER CHEST ARMOR & COLLAR down to the waist belt (STRICTLY NO lower waist skirt below belt, NO arms, NO head, NO legs); "
            "Bottom-Left (col 1, row 2): ONLY detached LOWER WAIST ARMOR SKIRT / TASSETS / FRONT TABARD below the belt (NO chest, NO legs); "
            "Bottom-Center (col 2, row 2): ONLY detached LEFT ARM (viewer's left) with shoulder pauldron and ELBOW BENT ~75 DEGREES FORWARD in an athletic running ready pose with EMPTY closed fist (STRICTLY NO weapon, NO fan, NO sword, NO staff in hand!); "
            "Bottom-Right (col 3, row 2): ONLY detached RIGHT ARM (viewer's right) with shoulder pauldron and ELBOW BENT ~75 DEGREES FORWARD with EMPTY closed gripping fist (STRICTLY NO weapon, NO fan, NO spear, NO sword in hand — weapon is on Sheet B!)."
        )
    if dir_tag == "N":
        cape_cell = (
            "Top-Center (col 2, row 1): ONLY detached FULL SIGNATURE BACK WINGS seen from behind (both wings spread cleanly, matching the EXACT wings of the Reference Image, STRICTLY NO weapon fused onto the wings!); "
            if is_winged else
            "Top-Center (col 2, row 1): ONLY detached flowing BACK CAPE or SILK RIBBON matching the EXACT silhouette & rightward sweep of the Reference Image (STRICTLY NO weapon, NO spear, NO staff, NO flame tip, NO sword crossing or fused onto the cape/ribbon!); "
        )
        return (
            "2D skeletal animation character core & bent-elbow arms sprite sheet for PURE STRAIGHT BACK VIEW (N, seen "
            "directly from behind, ZERO face visible) in an EXACT 3-column x 2-row grid on a 100% pure transparent RGBA "
            "background (WIDE empty transparent margins between all 6 cells, NO grid lines, NO borders, NO text, NO full-body figure). "
            "CRITICAL IDENTITY & SILHOUETTE LOCK: Match 100% the exact back-of-head, ponytail, back cape/wings, "
            f"back armor, colors, and brushwork of the Reference Image (dir_N). CHARACTER: {hero['brief']}. {ART_LOCK} "
            "STRICTLY ISOLATE THESE EXACT 6 CELLS (all seen straight from behind N): "
            "Top-Left (col 1, row 1): ONLY detached straight-back chibi head with back of hair/crown/ponytail (ZERO face, NO body, STRICTLY NO whisk, NO weapon, NO prop fused onto head!); "
            f"{cape_cell}"
            "Top-Right (col 3, row 1): ONLY detached SLEEVELESS BACK UPPER TORSO ARMOR & COLLAR down to waist belt (NO lower skirt, NO arms, NO head); "
            "Bottom-Left (col 1, row 2): ONLY detached BACK WAIST ARMOR SKIRT / REAR TASSETS below the belt (NO chest, NO legs); "
            "Bottom-Center (col 2, row 2): ONLY detached LEFT ARM seen from behind with shoulder pauldron and ELBOW BENT ~75 DEGREES in athletic running pose (STRICTLY EMPTY hand, NO weapon!); "
            "Bottom-Right (col 3, row 2): ONLY detached RIGHT ARM seen from behind with shoulder pauldron and ELBOW BENT ~75 DEGREES in athletic running pose (STRICTLY EMPTY gripping fist, NO weapon, NO fan, NO spear!)."
        )
    # E (90-degree pure right side profile)
    cape_cell_e = (
        "Top-Center (col 2, row 1): ONLY detached FULL SIGNATURE BACK WINGS sweeping leftward behind shoulders in right-profile view (matching the EXACT wings of the Reference Image, STRICTLY NO weapon fused onto the wings!); "
        if is_winged else
        "Top-Center (col 2, row 1): ONLY detached flowing BACK CAPE or SILK RIBBON streaming left in right-profile view (STRICTLY NO weapon, NO spear, NO staff, NO sword fused onto the cape!); "
    )
    return (
        "2D skeletal animation character core & bent-elbow running arms sprite sheet for PURE 90-DEGREE RIGHT SIDE PROFILE "
        "VIEW (E, facing strictly right ->) in an EXACT 3-column x 2-row grid on a 100% pure transparent RGBA background "
        "(WIDE empty transparent margins between all 6 cells, NO grid lines, NO borders, NO text, NO full-body figure). "
        "CRITICAL IDENTITY & PROFILE LOCK: Match 100% the exact 90-degree right side profile, crown, hair, cape/wings, armor, "
        f"colors, and brushwork of the Reference Image (dir_E). CHARACTER: {hero['brief']}. {ART_LOCK} "
        "STRICTLY ISOLATE THESE EXACT 6 CELLS (all in pure 90-degree right profile E): "
        "Top-Left (col 1, row 1): ONLY detached 90-degree right-profile chibi head with hair/crown/ponytail (NO neck, NO body, STRICTLY NO whisk, NO weapon, NO blade, NO staff behind head!); "
        f"{cape_cell_e}"
        "Top-Right (col 3, row 1): ONLY detached SLEEVELESS SIDE-PROFILE UPPER CHEST ARMOR & COLLAR down to waist belt (NO lower skirt, NO arms, NO head); "
        "Bottom-Left (col 1, row 2): ONLY detached SIDE-PROFILE WAIST ARMOR SKIRT / TASSETS below belt (NO chest, NO legs); "
        "Bottom-Center (col 2, row 2): ONLY detached NEAR RIGHT ARM in right profile with shoulder pauldron and ELBOW BENT ~85 DEGREES FORWARD in athletic sprinting pose with STRICTLY EMPTY closed gripping fist (STRICTLY NO weapon, NO fan, NO spear, NO sword in hand — weapon is drawn separately on Sheet B!); "
        "Bottom-Right (col 3, row 2): ONLY detached FAR LEFT ARM in right profile with ELBOW BENT ~85 DEGREES FORWARD in athletic sprinting pose with STRICTLY EMPTY hand."
    )


def _prompt_plan_a_sheet_b(hero: dict, dir_tag: str) -> str:
    if dir_tag == "S":
        return (
            "2D skeletal animation 3-STATE RUNNING LEG GAIT SLOTS sprite sheet for PURE STRAIGHT FRONT VIEW (S, running "
            "straight TOWARD the camera at 24-degree top-down RPG angle) in an EXACT 3-column x 2-row grid on a 100% pure "
            "transparent RGBA background (WIDE empty transparent margins between all 6 cells, NO grid lines, NO borders, NO text, NO torso). "
            "CRITICAL MATCH LOCK: Every leg MUST have the EXACT SAME trouser fabric, shin/boot design, "
            "hip width, and watercolor-gouache brushwork as Reference Image 1 (dir_S) and Reference Image 2 (Sheet A). "
            "STRICT ISOLATION: Draw ONLY the bare single trouser leg & boot from upper thigh down — STRICTLY NO waist belt, "
            "NO wine gourd, NO hip pouch, NO waist skirt, NO apron, NO sash, NO weapon attached to any leg! "
            f"CHARACTER: {hero['brief']}. {ART_LOCK} "
            "STRICTLY ISOLATE THESE EXACT 6 SINGLE-LEG CELLS (top hip opening aligned cleanly at top of each cell): "
            "Top-Left (col 1, row 1): LEFT LEG (Stand) — straight neutral standing trouser & front-facing boot; "
            "Top-Center (col 2, row 1): LEFT LEG (Forward Stride) — leg stepping FORWARD toward camera, knee extended slightly forward and boot toe angled clearly downward-forward; "
            "Top-Right (col 3, row 1): LEFT LEG (Lifted Bent-Knee) — leg LIFTED HIGH MID-RUN with thigh angled toward camera and lower shin/boot clearly BENT AND TUCKED BACK behind the knee (true 2.5D foreshortened bent knee, NOT squashed!); "
            "Bottom-Left (col 1, row 2): RIGHT LEG (Stand) — straight neutral standing trouser & front-facing boot; "
            "Bottom-Center (col 2, row 2): RIGHT LEG (Forward Stride) — right leg stepping FORWARD toward camera, boot toe angled clearly downward-forward; "
            "Bottom-Right (col 3, row 2): RIGHT LEG (Lifted Bent-Knee) — right leg LIFTED HIGH MID-RUN with thigh angled toward camera and lower shin/boot clearly BENT AND TUCKED BACK behind the knee."
        )
    if dir_tag == "N":
        return (
            "2D skeletal animation 3-STATE RUNNING LEG GAIT SLOTS sprite sheet for PURE STRAIGHT BACK VIEW (N, running "
            "straight AWAY from the camera at 24-degree top-down RPG angle) in an EXACT 3-column x 2-row grid on a 100% pure "
            "transparent RGBA background (WIDE empty transparent margins between all 6 cells, NO grid lines, NO borders, NO text, NO torso). "
            "CRITICAL MATCH LOCK: Every leg MUST match the EXACT trouser, rear boot design, colors, and watercolor-gouache brushwork "
            "of Reference Image 1 (dir_N) and Reference Image 2 (Sheet A). "
            "STRICT ISOLATION: Draw ONLY the bare single trouser leg & rear boot from upper thigh down — STRICTLY NO waist belt, "
            f"NO wine gourd, NO hip pouch, NO waist skirt, NO apron, NO sash attached to any leg! CHARACTER: {hero['brief']}. {ART_LOCK} "
            "STRICTLY ISOLATE THESE EXACT 6 SINGLE-LEG CELLS (seen directly from BEHIND, hip opening at top): "
            "Top-Left (col 1, row 1): LEFT LEG (Stand) — straight neutral standing trouser & rear view of boot; "
            "Top-Center (col 2, row 1): LEFT LEG (Reaching Away) — straight leg extended stepping away from camera; "
            "Top-Right (col 3, row 1): LEFT LEG (Heel-Kick Lift) — leg BENT AT KNEE KICKING BACK TOWARD CAMERA so the BOTTOM SOLE OF THE BOOT is unmistakably visible lifted behind the thigh (iconic 2.5D back-running sole-kick pose!); "
            "Bottom-Left (col 1, row 2): RIGHT LEG (Stand) — straight neutral standing trouser & rear view of boot; "
            "Bottom-Center (col 2, row 2): RIGHT LEG (Reaching Away) — right leg extended stepping away from camera; "
            "Bottom-Right (col 3, row 2): RIGHT LEG (Heel-Kick Lift) — right leg BENT AT KNEE KICKING BACK TOWARD CAMERA showing the unmistakable BOTTOM SOLE OF THE BOOT lifted behind the thigh!"
        )
    # E (90-degree right side profile: extended + bent-knee legs + back skirt + upright unclipped weapon)
    return (
        "2D skeletal animation RUNNING LEGS, BACK SKIRT & WEAPON sprite sheet for PURE 90-DEGREE RIGHT SIDE PROFILE VIEW "
        "(E, sprinting strictly right ->) in an EXACT 3-column x 2-row grid on a 100% pure transparent RGBA background "
        "(WIDE empty transparent margins between all 6 cells, NO grid lines, NO borders, NO text, NO torso). "
        "CRITICAL MATCH LOCK: Match 100% the exact trouser, boot, armor hem, iconic weapon, colors, and brushwork of "
        f"Reference Image 1 (dir_E) and Reference Image 2 (Sheet A). CHARACTER: {hero['brief']}. {ART_LOCK} "
        "STRICTLY ISOLATE THESE EXACT 6 CELLS (pure 90-degree right side profile ->): "
        "Top-Left (col 1, row 1): ONLY detached NEAR RIGHT LEG standing/extended in right profile (upright, clean boot toe pointing right); "
        "Top-Center (col 2, row 1): ONLY detached NEAR RIGHT LEG BENT ~65 DEGREES AT THE KNEE in an athletic right-profile running stride (thigh forward-down, shin bent cleanly backward, boot heel lifted); "
        "Top-Right (col 3, row 1): ONLY detached FAR LEFT LEG standing/extended in right profile (upright, boot toe pointing right); "
        "Bottom-Left (col 1, row 2): ONLY detached FAR LEFT LEG BENT ~65 DEGREES AT THE KNEE in an athletic right-profile running stride (shin bent cleanly backward, boot heel lifted); "
        "Bottom-Center (col 2, row 2): ONLY detached lower back skirt / armor hem seen in right profile; "
        "Bottom-Right (col 3, row 2): ONLY the single detached iconic main weapon standing STRICTLY VERTICAL UPRIGHT at compact full length with generous transparent margin above top tip and below bottom butt (NEVER cropped)."
    )


# ── Auto Palm-Center Detector (Locks Weapon Directly Inside the Actual Gripping Fist!) ────────────

def _detect_hand_offset_from_pivot(arm_img: Image.Image, pivot: list[float], prefer_right: bool) -> tuple[float, float]:
    """Return (dx, dy_down) in scaled pixels from the arm's shoulder pivot to the gripping hand/fist.
    Geometrically invariant: the gripping fist is always the distal extremity farthest from the shoulder pivot.
    """
    arr = np.array(arm_img.convert("RGBA"), dtype=np.uint8)
    mask = arr[:, :, 3] > 28
    h, w = mask.shape
    ys, xs = np.where(mask)
    if xs.size == 0:
        return (40.0 if prefer_right else -40.0, h * 0.62)
    piv_x = float(pivot[0]) * w
    piv_y = (1.0 - float(pivot[1])) * h
    # Restrict search to forward/outer side of shoulder pivot so long trailing sleeves never fool the fist detector!
    side_mask = (xs >= piv_x) if prefer_right else (xs <= piv_x)
    sxs = xs[side_mask] if np.count_nonzero(side_mask) >= 32 else xs
    sys_ = ys[side_mask] if np.count_nonzero(side_mask) >= 32 else ys
    dist2 = (sxs.astype(np.float32) - piv_x) ** 2 + (sys_.astype(np.float32) - piv_y) ** 2
    thresh = float(np.percentile(dist2, 92))
    sel = dist2 >= thresh
    hx = float(np.median(sxs[sel]))
    hy = float(np.median(sys_[sel]))
    return round(hx - piv_x, 1), round(hy - piv_y, 1)


# ── Plan A Layouts (Separated Chest + Swaying Waist Skirt + Bent Arms + Leg Gait Swap Slots) ──────

def _plan_a_layout(dir_tag: str) -> dict:
    is_back = (dir_tag == "N")
    # E (90-degree pure right side profile)
    if dir_tag == "E":
        return {
            "canvasSize": 1024, "pixelsPerUnit": 104.0, "feetGroundY": 945.0, "rootX": 512.0,
            "bones": [
                {"name": "Root", "parent": None, "pos": [512.0, 945.0], "length": 80.0},
                {"name": "Bone_Pelvis", "parent": "Root", "pos": [512.0, 690.0], "length": 70.0},
                {"name": "Bone_Spine", "parent": "Bone_Pelvis", "pos": [512.0, 635.0], "length": 130.0},
                {"name": "Bone_Head", "parent": "Bone_Spine", "pos": [512.0, 470.0], "length": 230.0},
                {"name": "Bone_CapeBack", "parent": "Bone_Spine", "pos": [472.0, 505.0], "length": 240.0},
                {"name": "Bone_ArmBack", "parent": "Bone_Spine", "pos": [536.0, 520.0], "length": 160.0},
                {"name": "Bone_ArmFront", "parent": "Bone_Spine", "pos": [488.0, 522.0], "length": 165.0},
                {"name": "Bone_WeaponSword", "parent": "Bone_ArmFront", "pos": [600.0, 590.0], "length": 280.0},
                {"name": "Bone_SkirtFront", "parent": "Bone_Pelvis", "pos": [512.0, 650.0], "length": 175.0},
                {"name": "Bone_LegBack", "parent": "Bone_Pelvis", "pos": [526.0, 705.0], "length": 240.0},
                {"name": "Bone_LegFront", "parent": "Bone_Pelvis", "pos": [496.0, 705.0], "length": 240.0},
            ],
            "parts": [
                {"id": "cape_back", "bone": "Bone_CapeBack", "order": 10, "pivot": [0.78, 0.84], "targetHeight": 450, "restAngle": 0.0, "offset": [0.0, 0.0]},
                {"id": "arm_back", "bone": "Bone_ArmBack", "order": 28, "pivot": [0.24, 0.78], "targetHeight": 235, "restAngle": 0.0, "offset": [0.0, 0.0]},
                {"id": "leg_back", "bone": "Bone_LegBack", "order": 36, "pivot": [0.44, 0.90], "targetHeight": 290, "restAngle": -4.0, "offset": [0.0, 0.0]},
                {"id": "leg_front", "bone": "Bone_LegFront", "order": 42, "pivot": [0.48, 0.90], "targetHeight": 295, "restAngle": 4.0, "offset": [0.0, 0.0]},
                {"id": "torso", "bone": "Bone_Spine", "order": 52, "pivot": [0.50, 0.16], "targetHeight": 225, "restAngle": 0.0, "offset": [0.0, 0.0]},
                {"id": "skirt_front", "bone": "Bone_SkirtFront", "order": 60, "pivot": [0.50, 0.90], "targetHeight": 235, "restAngle": 0.0, "offset": [0.0, 0.0]},
                {"id": "head_normal", "bone": "Bone_Head", "order": 72, "pivot": [0.50, 0.12], "targetHeight": 480, "restAngle": 0.0, "offset": [0.0, 0.0]},
                {"id": "weapon_main", "bone": "Bone_WeaponSword", "order": 82, "pivot": [0.50, 0.24], "targetHeight": 440, "restAngle": -48.0, "offset": [0.0, 0.0]},
                {"id": "arm_front", "bone": "Bone_ArmFront", "order": 90, "pivot": [0.26, 0.82], "targetHeight": 245, "restAngle": 0.0, "offset": [0.0, 0.0]},
            ],
            "expressionSwaps": {},
        }
    # S (front) or N (back)
    cape_order = 68 if is_back else 10
    arm_f_order = 44 if is_back else 62
    arm_b_order = 46 if is_back else 64
    head_order = 78 if is_back else 74
    weapon_order = 34 if is_back else 68
    weapon_parent = "Bone_ArmFront" if is_back else "Bone_ArmBack"
    weapon_pos = [368.0, 628.0] if is_back else [668.0, 628.0]
    weapon_rest = 38.0 if is_back else -24.0
    return {
        "canvasSize": 1024, "pixelsPerUnit": 104.0, "feetGroundY": 945.0, "rootX": 512.0,
        "bones": [
            {"name": "Root", "parent": None, "pos": [512.0, 945.0], "length": 80.0},
            {"name": "Bone_Pelvis", "parent": "Root", "pos": [512.0, 688.0], "length": 70.0},
            {"name": "Bone_Spine", "parent": "Bone_Pelvis", "pos": [512.0, 635.0], "length": 130.0},
            {"name": "Bone_Head", "parent": "Bone_Spine", "pos": [512.0, 470.0], "length": 230.0},
            {"name": "Bone_CapeBack", "parent": "Bone_Spine", "pos": [512.0, 496.0], "length": 250.0},
            {"name": "Bone_ArmFront", "parent": "Bone_Spine", "pos": [422.0, 505.0], "length": 160.0},
            {"name": "Bone_ArmBack", "parent": "Bone_Spine", "pos": [602.0, 505.0], "length": 160.0},
            {"name": "Bone_WeaponSword", "parent": weapon_parent, "pos": weapon_pos, "length": 280.0},
            {"name": "Bone_SkirtFront", "parent": "Bone_Pelvis", "pos": [512.0, 646.0], "length": 180.0},
            {"name": "Bone_LegFront", "parent": "Bone_Pelvis", "pos": [456.0, 704.0], "length": 240.0},
            {"name": "Bone_LegBack", "parent": "Bone_Pelvis", "pos": [568.0, 704.0], "length": 240.0},
        ],
        "parts": [
            {"id": "cape_back", "bone": "Bone_CapeBack", "order": cape_order, "pivot": [0.58 if not is_back else 0.42, 0.88], "targetHeight": 460, "restAngle": 0.0, "offset": [0.0, 0.0]},
            {"id": "leg_front", "bone": "Bone_LegFront", "order": 36, "pivot": [0.50, 0.90], "targetHeight": 290, "restAngle": 0.0, "offset": [0.0, 0.0]},
            {"id": "leg_back", "bone": "Bone_LegBack", "order": 38, "pivot": [0.50, 0.90], "targetHeight": 290, "restAngle": 0.0, "offset": [0.0, 0.0]},
            {"id": "torso", "bone": "Bone_Spine", "order": 50, "pivot": [0.50, 0.16], "targetHeight": 225, "restAngle": 0.0, "offset": [0.0, 0.0]},
            {"id": "skirt_front", "bone": "Bone_SkirtFront", "order": 56, "pivot": [0.50, 0.90], "targetHeight": 240, "restAngle": 0.0, "offset": [0.0, 0.0]},
            {"id": "arm_front", "bone": "Bone_ArmFront", "order": arm_f_order, "pivot": [0.76 if is_back else 0.72, 0.80 if is_back else 0.84], "targetHeight": 235, "restAngle": 62.0 if is_back else 0.0, "offset": [0.0, 0.0]},
            {"id": "arm_back", "bone": "Bone_ArmBack", "order": arm_b_order, "pivot": [0.24 if is_back else 0.28, 0.80 if is_back else 0.84], "targetHeight": 235, "restAngle": -62.0 if is_back else 0.0, "offset": [0.0, 0.0]},
            {"id": "head_normal", "bone": "Bone_Head", "order": head_order, "pivot": [0.50, 0.12], "targetHeight": 480, "restAngle": 0.0, "offset": [0.0, 0.0]},
            {"id": "weapon_main", "bone": "Bone_WeaponSword", "order": weapon_order, "pivot": [0.50, 0.26], "targetHeight": 440, "restAngle": weapon_rest, "offset": [0.0, 0.0]},
        ],
        "expressionSwaps": {},
    }


# ── Plan A 30fps Idle & Gait-SpriteSwap Run Clips (ZERO boneScale compression!) ───────────────────

def _plan_a_idle_clip(bone_names: list[str], dir_tag: str) -> dict:
    clip = s7_rig._make_idle_clip(bone_names, dir_tag)
    # Explicitly lock standing leg sprites in Idle so Idle -> Run -> Idle always restores standing boots!
    for kf in clip["keyframes"]:
        kf["spriteSwaps"] = {"leg_front": "leg_front", "leg_back": "leg_back"}
    return clip


def _plan_a_run_clip(bone_names: list[str], dir_tag: str) -> dict:
    """True athletic 8-phase 30fps SPRINT cycle (0.467s snappy cadence, ZERO double-stance walking pause,
    strong airborne spring bounce, vigorous counter-phase pumping arms & wide scissor / high-knee / sole-kick legs!).
    """
    anim_bones = [bn for bn in bone_names if bn not in ("Root", "Bone_Pelvis")]
    is_back = (dir_tag == "N")

    if dir_tag in ("S", "N"):
        # TRUE 3-STATE SMOOTH RUNNING (uses ALL 3 gait poses: lift 0.84x -> stand 1.00x -> forward 1.04x,
        # ZERO flat double-standing frames, composed P3 upper body ±2.2 deg torso / ∓1.0 deg head,
        # shoulders locked <=6px to collar, smooth sinusoidal 10px bounce!):
        # Columns: t, pel(x,y), lfPos, lbPos, afPos, abPos, sp, hd, af, ab, wp, lf_rot, lb_rot, sk_rot, cape_rot, lf_sp, lb_sp
        rows = [
            (0.0000, ( 3,  5.0), ( -3,  26), (  3,   4), ( -2,  -6), (  2,   6),  2.2, -1.0, -22.0,  22.0, -12.0,  4.5, -4.0,  10.0, -14.0, "leg_front_lift",    "leg_back_forward"),
            (0.0583, ( 2,  0.5), ( -2,  10), (  2,   4), ( -1,  -3), (  1,   3),  1.4, -0.6, -13.0,  13.0,  -7.0,  2.5, -2.5,   6.5,  -9.0, "leg_front",         "leg_back_forward"),
            (0.1167, ( 0, -5.0), (  2,   4), ( -2,   8), (  1,   3), ( -1,  -3), -1.2,  0.5,  10.0, -10.0,   5.5, -2.5,  2.5,  -5.5,   7.5, "leg_front_forward", "leg_back"),
            (0.1750, (-2,  0.5), (  3,   4), ( -3,  20), (  2,   5), ( -2,  -5), -1.9,  0.8,  18.0, -18.0,   9.5, -3.5,  4.0,  -8.5,  12.0, "leg_front_forward", "leg_back_lift"),
            (0.2333, (-3,  5.0), (  3,   4), ( -3,  26), (  2,   6), ( -2,  -6), -2.2,  1.0,  22.0, -22.0,  12.0, -4.0,  4.5, -10.0,  14.0, "leg_front_forward", "leg_back_lift"),
            (0.2917, (-2,  0.5), (  2,   4), ( -2,  10), (  1,   3), ( -1,  -3), -1.4,  0.6,  13.0, -13.0,   7.0, -2.5,  2.5,  -6.5,   9.0, "leg_front",         "leg_back_lift"),
            (0.3500, ( 0, -5.0), ( -2,   8), (  2,   4), ( -1,  -3), (  1,   3),  1.2, -0.5, -10.0,  10.0,  -5.5,  2.5, -2.5,   5.5,  -7.5, "leg_front_lift",    "leg_back"),
            (0.4083, ( 2,  0.5), ( -3,  20), (  3,   4), ( -2,  -5), (  2,   5),  1.9, -0.8, -18.0,  18.0,  -9.5,  4.0, -3.5,   8.5, -12.0, "leg_front_lift",    "leg_back_forward"),
            (0.4667, ( 3,  5.0), ( -3,  26), (  3,   4), ( -2,  -6), (  2,   6),  2.2, -1.0, -22.0,  22.0, -12.0,  4.5, -4.0,  10.0, -14.0, "leg_front_lift",    "leg_back_forward"),
        ]
    else:
        # PURE 90-DEG EAST (E) ATHLETIC SPRINT (0.467s cadence):
        # Smooth -7.4..-8.6 deg forward lean + fluid chibi stride (+26/-20 deg; lifted sprite already has 65-deg knee bend!)
        # -> eliminates 64-111px torso pogo jackhammering and 0.175s swap angle pop!
        rows = [
            (0.0000, ( 4,  5.5), ( 10,  -4), (-10,   6), ( -6,   2), (  6,   1),  -8.6,  5.4, -34.0,  30.0,  18.0,  26.0, -20.0, -18.0, -26.0, "leg_front",      "leg_back_lift"),
            (0.0583, ( 2, -1.5), (  5,  -4), ( -5,   8), ( -3,   1), (  3,   0),  -7.4,  4.6, -18.0,  16.0,   9.0,  11.0,  -8.0, -13.0, -19.0, "leg_front",      "leg_back_lift"),
            (0.1167, ( 0, -5.5), ( -5,  -4), (  5,  10), (  3,  -1), ( -3,   1),  -8.0,  5.0,  11.0, -12.0,  -5.0, -11.0,  14.0, -15.0, -22.0, "leg_front",      "leg_back_lift"),
            (0.1750, ( 3,  2.0), ( -9,   5), (  9,  -3), (  5,  -2), ( -5,   2),  -8.6,  5.4,  25.0, -30.0, -12.0, -19.0,  24.0, -19.0, -27.0, "leg_front_lift", "leg_back"),
            (0.2333, ( 4,  5.5), (-10,   6), ( 10,  -4), (  6,  -2), ( -6,   2),  -8.6,  5.4,  30.0, -34.0, -14.0, -20.0,  26.0, -18.0, -26.0, "leg_front_lift", "leg_back"),
            (0.2917, ( 2, -1.5), ( -5,   8), (  5,  -4), (  3,   0), ( -3,   1),  -7.4,  4.6,  16.0, -18.0,  -7.0,  -8.0,  11.0, -13.0, -19.0, "leg_front_lift", "leg_back"),
            (0.3500, ( 0, -5.5), (  5,  10), ( -5,  -4), ( -3,   1), (  3,  -1),  -8.0,  5.0, -12.0,  11.0,   6.0,  14.0, -11.0, -15.0, -22.0, "leg_front_lift", "leg_back"),
            (0.4083, ( 3,  2.0), (  9,  -3), ( -9,   5), ( -5,   2), (  5,  -2),  -8.6,  5.4, -30.0,  25.0,  15.0,  24.0, -19.0, -19.0, -27.0, "leg_front",      "leg_back_lift"),
            (0.4667, ( 4,  5.5), ( 10,  -4), (-10,   6), ( -6,   2), (  6,   1),  -8.6,  5.4, -34.0,  30.0,  18.0,  26.0, -20.0, -18.0, -26.0, "leg_front",      "leg_back_lift"),
        ]

    kfs = []
    for (t, pel, lf_p, lb_p, af_p, ab_p, sp, hd, af, ab, wp, lf_r, lb_r, sk_r, cp_r, lf_sp, lb_sp) in rows:
        rot = {}
        for bn in anim_bones:
            if bn == "Bone_Spine": rot[bn] = sp
            elif bn == "Bone_Head": rot[bn] = hd
            elif bn == "Bone_ArmFront": rot[bn] = af
            elif bn == "Bone_ArmBack": rot[bn] = ab
            elif bn == "Bone_LegFront": rot[bn] = lf_r
            elif bn == "Bone_LegBack": rot[bn] = lb_r
            elif bn == "Bone_SkirtFront": rot[bn] = sk_r
            elif bn == "Bone_SkirtBack": rot[bn] = sk_r * 1.15
            elif bn.startswith("Bone_Weapon"): rot[bn] = wp
            elif any(k in bn for k in ("Cape", "Hair", "Tail", "Ribbon", "Tassel")):
                rot[bn] = cp_r * (1.2 if is_back else 1.0)
            else:
                rot[bn] = 0.0
        kfs.append({
            "t": t,
            "pelvisPos": [pel[0], pel[1]],
            "bonePos": {
                "Bone_LegFront": [lf_p[0], lf_p[1]],
                "Bone_LegBack": [lb_p[0], lb_p[1]],
                "Bone_ArmFront": [af_p[0], af_p[1]],
                "Bone_ArmBack": [ab_p[0], ab_p[1]],
            },
            "spriteSwaps": {
                "leg_front": lf_sp,
                "leg_back": lb_sp,
            },
            "rot": rot,
        })
    return {"fps": 30, "durationSec": 0.467, "loop": True, "eventName": "", "eventTimeSec": -1.0, "expression": "Normal", "keyframes": kfs}


# ── Plan A Packer for S / N / E (2 sheets -> articulated parts + gait SpriteSwap assets) ──────────

def pack_plan_a_direction(
    cid: str,
    dir_tag: str,
    sheet_a: Path,
    sheet_b: Path,
    hero_dir: Path,
    unity_sub_dir: Path,
) -> dict:
    grid_a = [
        ("head_normal", 0, 0),
        ("cape_back", 1, 0),
        ("torso", 2, 0),
        ("skirt_front", 0, 1),
        ("arm_front", 1, 1),
        ("arm_back", 2, 1),
    ]
    if dir_tag in ("S", "N"):
        grid_b = [
            ("leg_front", 0, 0),
            ("leg_front_forward", 1, 0),
            ("leg_front_lift", 2, 0),
            ("leg_back", 0, 1),
            ("leg_back_forward", 1, 1),
            ("leg_back_lift", 2, 1),
        ]
    else:  # E
        grid_b = [
            ("leg_front", 0, 0),
            ("leg_front_lift", 1, 0),
            ("leg_back", 2, 0),
            ("leg_back_lift", 0, 1),
            ("skirt_back", 1, 1),
            ("weapon_main", 2, 1),
        ]

    raw_a = rig_builder.extract_grid_cells(sheet_a, grid_a)
    raw_b = rig_builder.extract_grid_cells(sheet_b, grid_b)

    parts_raw: dict[str, Image.Image] = {}
    for k, im in raw_a.items():
        cleaned_a = s7_rig._clean_crop(im)
        if k == "torso" and dir_tag == "E":
            cleaned_a = s7_rig.infill_enclosed_torso_armhole(cleaned_a)
        parts_raw[k] = cleaned_a
    for k, im in raw_b.items():
        parts_raw[k] = s7_rig._clean_crop(im)

    # Guard against baked-in weapon/fan contaminating arm_back or arm_front on N/S:
    if dir_tag in ("S", "N") and "arm_front" in parts_raw and "arm_back" in parts_raw:
        af, ab = parts_raw["arm_front"], parts_raw["arm_back"]
        af_box, ab_box = af.width * af.height, ab.width * ab.height
        if ab.height > af.height * 1.22 or ab.width > af.width * 1.25 or ab_box > af_box * 1.32:
            parts_raw["arm_back"] = af.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
        elif af.height > ab.height * 1.22 or af.width > ab.width * 1.25 or af_box > ab_box * 1.32:
            parts_raw["arm_front"] = ab.transpose(Image.Transpose.FLIP_LEFT_RIGHT)

    # Ensure crisp upright unclipped weapon on S / N / E
    e_weapon = hero_dir / "rig_E" / "parts" / "weapon_main.png"
    if "weapon_main" not in parts_raw or parts_raw["weapon_main"].width > parts_raw["weapon_main"].height * 0.55:
        if e_weapon.is_file():
            parts_raw["weapon_main"] = s7_rig._clean_crop(Image.open(e_weapon).convert("RGBA"))

    layout = _plan_a_layout(dir_tag)
    s7_rig._calibrate_head_spec_in_layout(
        layout,
        parts_raw["head_normal"],
        desired_skull_px=245.0,
        head_bone_y=470.0,
        use_skin_center=(dir_tag == "S"),
        is_back_view=(dir_tag == "N"),
    )

    ref_dir_png = hero_dir / "directions" / f"dir_{dir_tag}.png"
    s7_rig._sift_align_layout_to_design(layout, parts_raw, ref_dir_png, dir_tag)
    if cid in WINGED_HERO_IDS:
        for p in layout["parts"]:
            if p["id"] == "cape_back":
                p["targetHeight"] = max(int(p["targetHeight"]), 500)
                if dir_tag in ("S", "N"):
                    p["pivot"] = [0.50, 0.52]
                    for b in layout["bones"]:
                        if b["name"] == "Bone_CapeBack":
                            b["pos"] = [512.0, 520.0]

    # On N (back view), seat head firmly into collar AND bent-elbow arms cleanly beside waist/ribs!
    if dir_tag == "N":
        bmap = {b["name"]: b for b in layout["bones"]}
        pmap = {p["id"]: p for p in layout["parts"]}
        if "torso" in pmap and "Bone_Spine" in bmap and "Bone_Head" in bmap:
            t_spec = pmap["torso"]
            t_top = float(bmap["Bone_Spine"]["pos"][1]) - (1.0 - float(t_spec["pivot"][1])) * float(t_spec["targetHeight"])
            min_head_y = round(t_top + 36.0, 1)
            if float(bmap["Bone_Head"]["pos"][1]) < min_head_y:
                bmap["Bone_Head"]["pos"] = [bmap["Bone_Head"]["pos"][0], min_head_y]
        if "Bone_Head" in bmap and "Bone_ArmFront" in bmap and "Bone_ArmBack" in bmap:
            sh_y = round(float(bmap["Bone_Head"]["pos"][1]) + 46.0, 1)
            bmap["Bone_ArmFront"]["pos"] = [round(512.0 - 86.0, 1), sh_y]
            bmap["Bone_ArmBack"]["pos"] = [round(512.0 + 86.0, 1), sh_y]
            for pid, ang in (("arm_front", 28.0), ("arm_back", -28.0)):
                if pid in pmap:
                    pmap[pid]["restAngle"] = ang
                    pmap[pid]["targetHeight"] = min(int(pmap[pid]["targetHeight"]), 220)

    # Match exact uniform 845px height of all 5 approved dir_*.png design masters & exact 0px ground contact!
    s7_rig._normalize_rig_height_and_ground(layout, parts_raw, dir_tag, target_body_h=845.0)

    out_dir = hero_dir / f"rig_{dir_tag}"
    parts_out = out_dir / "parts"
    parts_out.mkdir(parents=True, exist_ok=True)
    previews_out = out_dir / "previews"
    previews_out.mkdir(parents=True, exist_ok=True)
    unity_parts = unity_sub_dir / "Parts"
    unity_parts.mkdir(parents=True, exist_ok=True)
    if dir_tag == "E":
        (unity_parts / "skirt_back.png").unlink(missing_ok=True)

    part_by_id = {p["id"]: p for p in layout["parts"]}
    bone_by_name = {b["name"]: b for b in layout["bones"]}
    part_assets = []
    part_images: dict[str, Image.Image] = {}

    # 1. Scale & save primary layout parts (with wide-fan projected width cap so open fans never cover the face!)
    is_wide_fan = False
    if "weapon_main" in part_by_id and "weapon_main" in parts_raw:
        wim = parts_raw["weapon_main"]
        if wim.width > wim.height * 0.62:
            is_wide_fan = True
            wth = int(part_by_id["weapon_main"]["targetHeight"])
            w_proj = wth * (wim.width / max(1.0, float(wim.height)))
            if w_proj > 240.0:
                part_by_id["weapon_main"]["targetHeight"] = max(140, int(round(240.0 * wim.height / max(1.0, float(wim.width)))))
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

    # 2. Scale & save leg gait swap variants (`*_forward` & `*_lift`) matched to parent leg width/scale!
    # Crucially: `*_lift` (bent-knee / kicked-up heel) is naturally ~78-84% the vertical height of standing leg
    # because the knee is genuinely bent! Scale by MATCHING HIP WIDTH (or 0.84x standing leg height) so the thigh
    # thickness stays 100% identical to the standing leg with ZERO distortion!
    for base_leg in ("leg_front", "leg_back"):
        base_spec = part_by_id.get(base_leg)
        base_img = part_images.get(base_leg)
        if base_spec is None or base_img is None:
            continue
        for suffix, h_ratio in (("_forward", 1.04), ("_lift", 0.84)):
            vid = base_leg + suffix
            if vid not in parts_raw:
                continue
            im = parts_raw[vid]
            # Preserve exact thigh/boot scale ratio without stretching
            th = max(24, int(round(float(base_spec["targetHeight"]) * h_ratio)))
            scale = th / max(1, im.height)
            nw = max(8, int(round(im.width * scale)))
            nh = max(8, int(round(im.height * scale)))
            scaled = im.resize((nw, nh), Image.Resampling.LANCZOS)
            pfile = parts_out / f"{vid}.png"
            scaled.save(pfile)
            shutil.copy2(pfile, unity_parts / f"{vid}.png")
            part_images[vid] = scaled
            part_assets.append({
                "id": vid,
                "file": f"parts/{vid}.png",
                "width": nw,
                "height": nh,
                "pivot": base_spec["pivot"],
            })

    # 3. Lock weapon bone DIRECTLY into the actual gripping hand pixel of its parent arm (accounting for arm restAngle)!
    if "Bone_WeaponSword" in bone_by_name:
        wb = bone_by_name["Bone_WeaponSword"]
        parent_arm = wb.get("parent", "Bone_ArmBack")
        arm_pid = "arm_back" if parent_arm == "Bone_ArmBack" else "arm_front"
        arm_spec = part_by_id.get(arm_pid)
        arm_img = part_images.get(arm_pid)
        arm_b = bone_by_name.get(parent_arm)
        if arm_b is not None and arm_spec is not None and arm_img is not None:
            prefer_right = (parent_arm == "Bone_ArmBack") or (dir_tag == "E")
            dx, dy = _detect_hand_offset_from_pivot(arm_img, arm_spec["pivot"], prefer_right=prefer_right)
            # Rotate local (dx, dy_down) by arm's restAngle (CCW in Unity -> -rad in image Y-down coords)
            import math
            rad = math.radians(-float(arm_spec.get("restAngle", 0.0)))
            rdx = dx * math.cos(rad) - dy * math.sin(rad)
            rdy = dx * math.sin(rad) + dy * math.cos(rad)
            wx = float(arm_b["pos"][0]) + rdx
            wy = float(arm_b["pos"][1]) + rdy
            if dir_tag == "E":
                wx += 26.0 if is_wide_fan else 14.0  # push weapon grip cleanly forward; wide fans clear face!
                if is_wide_fan:
                    wy += 30.0
                    if "weapon_main" in part_by_id:
                        part_by_id["weapon_main"]["restAngle"] = -68.0
                # Hard chin/nose clearance on E so scepters/staves NEVER overlap the profile face!
                if "Bone_Head" in bone_by_name:
                    hx, hy = float(bone_by_name["Bone_Head"]["pos"][0]), float(bone_by_name["Bone_Head"]["pos"][1])
                    wx = max(wx, hx + (62.0 if is_wide_fan else 50.0))
                    wy = max(wy, hy + (140.0 if is_wide_fan else 115.0))
            wb["pos"] = [round(wx, 1), round(wy, 1)]

    bone_names = [b["name"] for b in layout["bones"]]
    clips = {
        "idle": _plan_a_idle_clip(bone_names, dir_tag),
        "run": _plan_a_run_clip(bone_names, dir_tag),
    }
    # Physically ground every running keyframe to the exact shadow plane (0px on planted stride, 9px crisp flight)!
    s7_rig._ground_run_clip_to_shadow(layout, part_images, clips["run"], dir_tag)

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
    print(f"  [PLAN-A PACKED] {cid} {dir_tag} ({len(part_assets)} parts + gait SpriteSwaps)", flush=True)
    return blueprint


def render_hero_plan_a_qa(cid: str, image_repo: Path, qa_dir: Path) -> dict:
    """Render an 8-direction unified height & ground-contact lineup + 5-view verification metrics for one hero."""
    from PIL import ImageDraw
    unity_hero = CLIENT_ROOT / "Assets" / "Art" / "Characters" / "2DRig" / cid
    qa_dir.mkdir(parents=True, exist_ok=True)
    views = ["N", "NE", "E", "SE", "S"]
    dirs8 = [
        ("N", "N", False), ("NE", "NE", False), ("E", "E", False), ("SE", "SE", False),
        ("S", "S", False), ("SW", "SE", True), ("W", "E", True), ("NW", "NE", True),
    ]

    def _load_parts(rdir: Path, bp: dict) -> dict[str, Image.Image]:
        out = {}
        for p in bp["partAssets"]:
            fn = Path(p["file"]).name
            pp = rdir / "Parts" / fn
            if not pp.exists():
                pp = rdir / "parts" / fn
            if pp.exists():
                out[p["id"]] = Image.open(pp).convert("RGBA")
        return out

    def _draw_shadow(im_1024: Image.Image) -> Image.Image:
        bg = Image.new("RGBA", im_1024.size, (0, 0, 0, 0))
        d = ImageDraw.Draw(bg)
        d.ellipse([392, 916, 632, 974], fill=(40, 45, 60, 72))
        d.line([(40, 945), (984, 945)], fill=(210, 80, 70, 130), width=3)
        bg.alpha_composite(im_1024)
        return bg

    cache_bp, cache_parts = {}, {}
    metrics = {}
    for v in views:
        rdir = unity_hero / f"rig_{v}"
        bp = json.loads((rdir / "rig_blueprint.json").read_text(encoding="utf-8"))
        parts = _load_parts(rdir, bp)
        cache_bp[v], cache_parts[v] = bp, parts
        layout = bp["layout"]
        body_parts = {k: im for k, im in parts.items() if k in ("head_normal", "torso", "skirt_front", "leg_front", "leg_back")}
        leg_parts = {k: im for k, im in parts.items() if k.startswith("leg_")}
        bneut, _ = rig_builder.render_rig_frame(layout, body_parts)
        bys, _ = np.where(np.array(bneut)[:, :, 3] > 20)
        fg = float(layout["feetGroundY"])
        body_h = int(bys.max() - bys.min()) if bys.size else 0
        neut_gap = round(fg - int(bys.max()), 1) if bys.size else 999.0
        gaps = []
        for kf in bp["clips"]["run"]["keyframes"][:-1]:
            img, _ = rig_builder.render_rig_frame(
                layout, leg_parts,
                pelvis_offset=tuple(kf.get("pelvisPos", [0, 0])),
                rot_deltas=kf.get("rot", {}),
                bone_pos_offsets=kf.get("bonePos", {}),
                sprite_swaps=kf.get("spriteSwaps", {}),
            )
            ry, _ = np.where(np.array(img)[:, :, 3] > 20)
            gaps.append(round(fg - int(ry.max()), 1) if ry.size else 999.0)
        metrics[v] = {"body_H": body_h, "neut_gap": neut_gap, "run_gaps": gaps}
        print(f"  [VERIFY {cid} {v:2s}] body_H={body_h}px neut_gap={neut_gap:+.1f}px run_gaps={gaps}", flush=True)

    cell8 = 260
    lineup = Image.new("RGBA", (cell8 * 8, cell8 * 2 + 40), (242, 244, 248, 255))
    ldraw = ImageDraw.Draw(lineup)
    for col, (dname, canon, flip) in enumerate(dirs8):
        bp = cache_bp[canon]
        layout, parts = bp["layout"], cache_parts[canon]
        kf0 = bp["clips"]["run"]["keyframes"][0]
        neut, _ = rig_builder.render_rig_frame(layout, parts)
        run0, _ = rig_builder.render_rig_frame(
            layout, parts,
            pelvis_offset=tuple(kf0.get("pelvisPos", [0, 0])),
            rot_deltas=kf0.get("rot", {}),
            bone_pos_offsets=kf0.get("bonePos", {}),
            sprite_swaps=kf0.get("spriteSwaps", {}),
        )
        if flip:
            neut = neut.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
            run0 = run0.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
        for row, (lbl, im) in enumerate([(f"{dname} Neutral", neut), (f"{dname} Sprint", run0)]):
            g = _draw_shadow(im).resize((cell8, cell8), Image.Resampling.LANCZOS)
            lineup.alpha_composite(g, (col * cell8, 20 + row * cell8))
            ldraw.text((col * cell8 + 8, 4 + row * cell8), lbl, fill=(30, 35, 55, 255))
    for row in (0, 1):
        y_g = 20 + row * cell8 + int(round(945 * cell8 / 1024))
        y_top = 20 + row * cell8 + int(round(100 * cell8 / 1024))
        ldraw.line([(0, y_g), (cell8 * 8, y_g)], fill=(210, 60, 60, 170), width=1)
        ldraw.line([(0, y_top), (cell8 * 8, y_top)], fill=(60, 120, 210, 140), width=1)
    lineup_path = qa_dir / f"{cid}_8dir_height_ground_check.png"
    lineup.save(lineup_path)
    return {"cid": cid, "qa_lineup": str(lineup_path), "metrics": metrics}


def run_hero_plan_a(image_repo: Path, cid: str, stages: set[str], dirs: list[str], qa_out: Path | None = None) -> None:
    hero = s7.HERO_BY_ID[cid]
    hero_dir = image_repo / "designs" / STYLE7_DIR_NAME / cid
    dirs_dir = hero_dir / "directions"
    unity_hero = CLIENT_ROOT / "Assets" / "Art" / "Characters" / "2DRig" / cid

    # Full resumable mode: auto-generate master -> dirs8 -> sync_unity -> SE/NE battle sheets -> Plan A E/S/N sheets -> pack -> QA!
    if "full" in stages:
        if not (hero_dir / "master.png").is_file():
            s7.run_masters_se(image_repo, [hero], workers=1)
        if not all((dirs_dir / f"dir_{d}.png").is_file() for d in ("N", "NE", "E", "SE", "S")):
            s7.run_dirs8(image_repo, [hero], workers=1)
        s7.run_sync_unity(image_repo, [hero])

        # Ensure SE & NE combat+run 2-sheet art exist (skip if already generated!)
        se_prof = s7_rig._resolve_base_se_profile(cid)
        ne_prof = s7_rig._strip_floating_medallion_and_tune_diagonal(se_prof, is_ne=True)
        sh_se_a = hero_dir / "rig_SE" / "sheets" / "sheet_a_core_parts.png"
        sh_se_b = hero_dir / "rig_SE" / "sheets" / "sheet_b_limbs_weapons.png"
        sh_ne_a = hero_dir / "rig_NE" / "sheets" / "sheet_a_core_parts.png"
        sh_ne_b = hero_dir / "rig_NE" / "sheets" / "sheet_b_limbs_weapons.png"

        def _gen_battle(tag: str) -> None:
            if tag == "SE":
                s7.call_image_api(s7_rig._prompt_se_sheet_a(hero, se_prof), [dirs_dir / "dir_SE.png"], sh_se_a, size="1536x1024")
                s7.call_image_api(s7_rig._prompt_se_sheet_b(hero), [dirs_dir / "dir_SE.png", sh_se_a], sh_se_b, size="1536x1024")
            else:
                s7.call_image_api(s7_rig._prompt_ne_sheet_a(hero, ne_prof), [dirs_dir / "dir_NE.png"], sh_ne_a, size="1536x1024")
                s7.call_image_api(s7_rig._prompt_ne_sheet_b(hero), [dirs_dir / "dir_NE.png", sh_ne_a], sh_ne_b, size="1536x1024")

        with ThreadPoolExecutor(max_workers=2) as ex:
            for f in as_completed([ex.submit(_gen_battle, t) for t in ("SE", "NE")]):
                f.result()

    if "sheets" in stages or "full" in stages:
        def _gen_dir(d: str) -> None:
            ref_dir = hero_dir / "directions" / f"dir_{d}.png"
            sh_a = hero_dir / f"rig_{d}" / "sheets" / f"planA_{d}_sheet_a.png"
            sh_b = hero_dir / f"rig_{d}" / "sheets" / f"planA_{d}_sheet_b.png"
            s7.call_image_api(_prompt_plan_a_sheet_a(hero, d), [ref_dir], sh_a, size="1536x1024")
            s7.call_image_api(_prompt_plan_a_sheet_b(hero, d), [ref_dir, sh_a], sh_b, size="1536x1024")

        with ThreadPoolExecutor(max_workers=2) as ex:
            futs = [ex.submit(_gen_dir, d) for d in dirs]
            for f in as_completed(futs):
                f.result()

    if "pack" in stages or "full" in stages:
        # Pack E first so upright unclipped weapon_main.png is ready for S/N/SE/NE if needed
        ordered = [d for d in ("E", "S", "N") if d in dirs]
        for d in ordered:
            sh_a = hero_dir / f"rig_{d}" / "sheets" / f"planA_{d}_sheet_a.png"
            sh_b = hero_dir / f"rig_{d}" / "sheets" / f"planA_{d}_sheet_b.png"
            pack_plan_a_direction(cid, d, sh_a, sh_b, hero_dir, unity_hero / f"rig_{d}")

        # Pack SE / NE with uniform 845px height, 0px ground lock, low NE spear carry & duplicate-hair guard
        se_prof = s7_rig._resolve_base_se_profile(cid)
        for d in ("SE", "NE"):
            sh_a = hero_dir / f"rig_{d}" / "sheets" / "sheet_a_core_parts.png"
            sh_b = hero_dir / f"rig_{d}" / "sheets" / "sheet_b_limbs_weapons.png"
            if sh_a.is_file() and sh_b.is_file():
                s7_rig._pack_two_sheet_battle_rig(cid, d, se_prof, sh_a, sh_b, hero_dir / f"rig_{d}", unity_hero / f"rig_{d}")

        if qa_out is not None:
            render_hero_plan_a_qa(cid, image_repo, qa_out)

        # Print exact .generation.json provenance summary for all sheets of this hero
        receipts = sorted(hero_dir.rglob("*.generation.json"))
        channels = set()
        models = set()
        for r in receipts:
            try:
                jd = json.loads(r.read_text(encoding="utf-8"))
                ch = f"OpenAI API Key (Slot {jd.get('key_slot')} / {jd.get('key_masked')})" if jd.get("used_openai_api_key") else "local_codex_cli"
                channels.add(ch)
                models.add(f"{jd.get('model_requested')} / {jd.get('quality_requested')}")
            except Exception:
                pass
        print(f"  [PROVENANCE {cid}] receipts={len(receipts)} channels={sorted(channels)} models={sorted(models)}", flush=True)


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--stage", choices=["sheets", "pack", "all", "full"], default="all")
    ap.add_argument("--only", required=True)
    ap.add_argument("--dirs", default="E,S,N")
    ap.add_argument("--qa-out", default="")
    ap.add_argument("--image-repo", default=str(DEFAULT_IMAGE_REPO))
    args = ap.parse_args()

    image_repo = Path(args.image_repo).resolve()
    stages = {"sheets", "pack"} if args.stage == "all" else {args.stage}
    dirs = [d.strip().upper() for d in args.dirs.split(",") if d.strip()]
    cids = [c.strip() for c in args.only.split(",") if c.strip()]
    qa_out = Path(args.qa_out).resolve() if args.qa_out else None

    print(f"=== Style 7 Plan A Pro 2D Rig Pipeline: heroes={cids}, dirs={dirs}, stages={sorted(stages)} ===", flush=True)
    for cid in cids:
        run_hero_plan_a(image_repo, cid, stages, dirs, qa_out=qa_out)
    return 0


if __name__ == "__main__":
    sys.exit(main())
