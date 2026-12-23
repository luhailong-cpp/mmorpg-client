"""《五行奇谈》Unity 2D 骨骼动画（com.unity.2d.animation）拆件处理、PSB 多层打包、30fps 关键帧预演与客户端导入管线。

功能：
1. 从原角色序列帧目录（anchor.json / animation-timing.json / candidate/）提取真实重心起伏、包围盒与 30fps 周期指标；
2. 将两张 3×2 无遮挡拆件母图（sheet_a_core_parts.png + sheet_b_limbs_weapons.png）精准切分为 13 张清洗去噪后的独立透明部件 PNG；
3. 自动组装角色自然站姿，输出：
   - 13 张单件 PNG（含精准关节锚点 pivot、透明去尘点与边缘防黑边清洗）；
   - 标准多图层 Photoshop PSB 文件（01_ice_sword_girl_rig.psb，兼容 Photoshop 与 Unity 2D PSD Importer）；
   - rig_blueprint.json（全骨骼层级、局部关节坐标、部件挂接点、SortingOrder 与 30fps Hermite 关键帧曲线数据）；
   - 30fps 前向运动学预演 GIF（idle / run / attack / cast / hit）及关节拼装质检图，用于肉眼核验零裂隙与顺畅度；
4. 可选一键同步到 Unity 客户端 Assets/Art/Characters/2DRig/<characterId>/ 并生成对应 .meta 文件。
"""
from __future__ import annotations

import argparse
import hashlib
import json
import math
from pathlib import Path
import shutil
import struct
import uuid

import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

# 3x2 网格中每格对应的部件定义（支持单格自动拆出双武器道具）
SHEET_A_GRID = [
    ("head_normal", 0, 0),
    ("head_hit", 1, 0),
    ("hair_back", 2, 0),
    ("hair_tassel", 0, 1),
    ("torso", 1, 1),
    ("skirt_front", 2, 1),
]

SHEET_B_GRID = [
    ("arm_front", 0, 0),
    ("arm_back", 1, 0),
    ("skirt_back", 2, 0),
    ("leg_front", 0, 1),
    ("leg_back", 1, 1),
    ("weapons_cell", 2, 1),  # 按连通域拆分为左=weapon_ice_sword、右=prop_talisman
]

# 角色 1024x1024 标准拼装坐标系下的骨骼层级、关节中心（像素，左上为原点）与部件目标高度/锚点
# 锚点 pivot=(px, py) 按 Unity Sprite 约定：px 从左到右 [0..1]，py 从下到上 [0..1]
DEFAULT_RIG_LAYOUT = {
    "canvasSize": 1024,
    "pixelsPerUnit": 104.0,
    "feetGroundY": 958.0,  # 脚底世界根点像素 Y（对应 Unity FeetPivotY ≈ 0.064）
    "rootX": 512.0,
    "bones": [
        {"name": "Root", "parent": None, "pos": [512.0, 958.0], "length": 80.0},
        {"name": "Bone_Pelvis", "parent": "Root", "pos": [512.0, 710.0], "length": 75.0},
        {"name": "Bone_Spine", "parent": "Bone_Pelvis", "pos": [512.0, 675.0], "length": 140.0},
        {"name": "Bone_Head", "parent": "Bone_Spine", "pos": [508.0, 514.0], "length": 230.0},
        {"name": "Bone_HairBack", "parent": "Bone_Head", "pos": [456.0, 474.0], "length": 240.0},
        {"name": "Bone_HairTassel", "parent": "Bone_Head", "pos": [378.0, 314.0], "length": 175.0},
        {"name": "Bone_ArmBack", "parent": "Bone_Spine", "pos": [538.0, 545.0], "length": 155.0},
        {"name": "Bone_Talisman", "parent": "Bone_ArmBack", "pos": [666.0, 504.0], "length": 90.0},
        {"name": "Bone_ArmFront", "parent": "Bone_Spine", "pos": [422.0, 560.0], "length": 165.0},
        {"name": "Bone_WeaponSword", "parent": "Bone_ArmFront", "pos": [562.0, 636.0], "length": 280.0},
        {"name": "Bone_SkirtBack", "parent": "Bone_Pelvis", "pos": [498.0, 668.0], "length": 195.0},
        {"name": "Bone_SkirtFront", "parent": "Bone_Pelvis", "pos": [508.0, 668.0], "length": 195.0},
        {"name": "Bone_LegBack", "parent": "Bone_Pelvis", "pos": [544.0, 742.0], "length": 215.0},
        {"name": "Bone_LegFront", "parent": "Bone_Pelvis", "pos": [478.0, 742.0], "length": 215.0},
    ],
    "parts": [
        # order 从底层到顶层严格排列（SortingGroup 内使用）
        {"id": "hair_back", "bone": "Bone_HairBack", "order": 10, "pivot": [0.74, 0.84], "targetHeight": 420, "restAngle": 0.0, "offset": [0.0, 0.0], "flipX": True},
        {"id": "skirt_back", "bone": "Bone_SkirtBack", "order": 20, "pivot": [0.54, 0.90], "targetHeight": 255, "restAngle": 0.0, "offset": [-10.0, 0.0]},
        {"id": "arm_back", "bone": "Bone_ArmBack", "order": 30, "pivot": [0.18, 0.70], "targetHeight": 205, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "prop_talisman", "bone": "Bone_Talisman", "order": 35, "pivot": [0.50, 0.22], "targetHeight": 115, "restAngle": -10.0, "offset": [0.0, 0.0]},
        {"id": "leg_back", "bone": "Bone_LegBack", "order": 40, "pivot": [0.36, 0.88], "targetHeight": 240, "restAngle": -8.0, "offset": [0.0, 0.0]},
        {"id": "leg_front", "bone": "Bone_LegFront", "order": 45, "pivot": [0.46, 0.88], "targetHeight": 245, "restAngle": 8.0, "offset": [0.0, 0.0]},
        {"id": "torso", "bone": "Bone_Spine", "order": 50, "pivot": [0.50, 0.18], "targetHeight": 230, "restAngle": 0.0, "offset": [-6.0, 12.0]},
        {"id": "skirt_front", "bone": "Bone_SkirtFront", "order": 60, "pivot": [0.52, 0.91], "targetHeight": 250, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "head_normal", "bone": "Bone_Head", "order": 70, "pivot": [0.50, 0.08], "targetHeight": 430, "restAngle": 0.0, "offset": [0.0, 14.0]},
        {"id": "hair_tassel", "bone": "Bone_HairTassel", "order": 75, "pivot": [0.62, 0.80], "targetHeight": 225, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "weapon_ice_sword", "bone": "Bone_WeaponSword", "order": 85, "pivot": [0.50, 0.17], "targetHeight": 400, "restAngle": -42.0, "offset": [0.0, 0.0]},
        {"id": "arm_front", "bone": "Bone_ArmFront", "order": 90, "pivot": [0.39, 0.85], "targetHeight": 238, "restAngle": 0.0, "offset": [0.0, 0.0]},
    ],
    "expressionSwaps": {
        "head_normal": {
            "category": "Face",
            "entries": {
                "Normal": "head_normal",
                "Hit": "head_hit",
            },
        }
    },
}

# 2 节屈膝蒙皮默认比例（Sprite 底到顶 [0..1]，与 Unity Qdao2DSkeletalRigBuilder SpriteSkin 完全一致）
BIPED_KNEE_NORM_Y = 0.48
BIPED_KNEE_BLEND_HALF = 0.12

# 3 骨柔性行波蒙皮映射（与 Unity Qdao2DSkeletalRigBuilder ConfigureThreeBoneSoftWaveSkinning 1:1 对齐）
SOFT_WAVE_BONE_PAIRS: dict[str, tuple[str, str]] = {
    "hair_back": ("Bone_HairBackMid", "Bone_HairBackTip"),
    "hair_ribbon": ("Bone_HairRibbonMid", "Bone_HairRibbonTip"),
    "hair_tassel": ("Bone_HairRibbonMid", "Bone_HairRibbonTip"),
    "skirt_front": ("Bone_SkirtFrontMid", "Bone_SkirtFrontTip"),
    "skirt_back": ("Bone_SkirtBackMid", "Bone_SkirtBackTip"),
    "skirt_left": ("Bone_SkirtLeftMid", "Bone_SkirtLeftTip"),
    "skirt_right": ("Bone_SkirtRightMid", "Bone_SkirtRightTip"),
    "skirt_center": ("Bone_SkirtCenterMid", "Bone_SkirtCenterTip"),
    "waist_ribbon": ("Bone_WaistRibbonMid", "Bone_WaistRibbonTip"),
    "cape_back": ("Bone_CapeBackMid", "Bone_CapeBackTip"),
}

# 8 相位真跑步 30fps 模板（0.533s = 16 帧 @ 30fps）：
# 蹬地腾空高点 → 落地缓冲压低 → 支撑蹬伸 + 对侧高抬屈膝 → 蹬离起跳，
# 配对称骨盆扭胯、双骨屈膝，以及与双腿严格 180° 反相的双臂大摆幅 + 肩部扭转 + 武器顺势稳态控角
_BIPED_RUN_8PHASE_ROWS = (
    # t,      pelvisPos,  lfPos,      lbPos,      afPos,      abPos,       propBob,    spine, head,  trailBack, trailFast, armF,  weap,  armB,  prop,  skF,   skB,   legF,  kneeF, legB,  kneeB
    (0.000, (10,  20), ( 58,  8), (-58,  4), (-26,  6), ( -30, -6), ( 12,  14), -19.0, 8.0, -38.0, -46.0, -64.0,  16.0,  10.0, -10.0, -28.0, -38.0,  52.0, -44.0, -46.0, -64.0),
    (0.067, ( 3, -18), ( 42,  0), (-42,  4), (-12,  2), ( -48, -8), (  6,   2), -15.0, 5.0, -30.0, -38.0, -38.0,   4.0, -22.0,   2.0, -18.0, -30.0,  30.0, -36.0, -24.0, -74.0),
    (0.133, ( 1, -10), ( 14, -2), (-14, 10), (  6, -2), ( -76,-10), ( -4,   0), -16.0, 6.0, -32.0, -40.0,  -4.0, -14.0, -60.0,  12.0, -20.0, -32.0,  -6.0, -20.0,  14.0, -78.0),
    (0.200, ( 7,  10), ( -6,  2), (  6,  8), ( 18, -4), ( -96, -8), (-10,  12), -18.0, 7.0, -36.0, -44.0,  18.0, -26.0, -84.0,  18.0, -26.0, -36.0, -38.0, -28.0,  44.0, -62.0),
    (0.267, (10,  20), ( -6,  4), (  6,  8), ( 20, -4), (-102, -6), (-12,  18), -19.0, 8.0, -38.0, -46.0,  24.0, -26.0, -90.0,  20.0, -28.0, -38.0, -46.0, -64.0,  52.0, -44.0),
    (0.333, ( 3, -18), (  4,  4), ( -4,  0), ( 10, -2), ( -78,-10), ( -4,   4), -15.0, 5.0, -30.0, -38.0,   8.0, -14.0, -62.0,  12.0, -18.0, -30.0, -24.0, -74.0,  30.0, -36.0),
    (0.400, ( 1, -10), ( 28, 10), (-28, -2), ( -8,  2), ( -48, -8), (  6,   2), -16.0, 6.0, -32.0, -40.0, -26.0,   4.0, -22.0,   0.0, -20.0, -32.0,  14.0, -78.0,  -6.0, -20.0),
    (0.467, ( 7,  10), ( 52,  8), (-52,  2), (-22,  6), ( -32, -6), ( 10,  12), -18.0, 7.0, -36.0, -44.0, -58.0,  16.0,   8.0, -10.0, -26.0, -36.0,  44.0, -62.0, -38.0, -28.0),
    (0.533, (10,  20), ( 58,  8), (-58,  4), (-26,  6), ( -30, -6), ( 12,  14), -19.0, 8.0, -38.0, -46.0, -64.0,  16.0,  10.0, -10.0, -28.0, -38.0,  52.0, -44.0, -46.0, -64.0),
)


def _compute_floating_prop_run_offsets(
    layout: dict | None,
    arm_b_deg: float,
    arm_b_pos: tuple[float, float],
    bob_xy: tuple[float, float],
) -> dict[str, list[float]]:
    """后手大幅后摆时，将悬空法印/灵珠（非手持副武器）反算稳定在胸前上方轻盈悬浮，避免随大臂力臂砸向膝盖。"""
    if not layout:
        return {}
    bones = {b["name"]: b for b in layout.get("bones", [])}
    ab = bones.get("Bone_ArmBack")
    if ab is None:
        return {}
    parts_by_bone = {p["bone"]: str(p.get("id", "")) for p in layout.get("parts", [])}
    offsets: dict[str, list[float]] = {}
    for b in layout.get("bones", []):
        if b.get("parent") != "Bone_ArmBack":
            continue
        bn = b["name"]
        pid = parts_by_bone.get(bn, "").lower()
        dx0 = float(b["pos"][0]) - float(ab["pos"][0])
        dy0_down = float(b["pos"][1]) - float(ab["pos"][1])
        # 手持副手武器或紧握在掌心的符箓（如双斧、手捏冰符）保留 0 偏移紧贴手掌
        if math.hypot(dx0, dy0_down) < 170.0 or any(w in pid for w in ("axe", "hatchet", "sword", "dagger", "shield", "weapon")):
            continue
        lx_rest, ly_rest = dx0, -dy0_down
        keep_rad = math.radians(arm_b_deg * 0.08)
        des_sx = lx_rest * math.cos(keep_rad) - ly_rest * math.sin(keep_rad) - 20.0 + bob_xy[0]
        des_sy = lx_rest * math.sin(keep_rad) + ly_rest * math.cos(keep_rad) + 20.0 + bob_xy[1]
        vx, vy = des_sx - arm_b_pos[0], des_sy - arm_b_pos[1]
        inv_rad = math.radians(-arm_b_deg)
        loc_x = vx * math.cos(inv_rad) - vy * math.sin(inv_rad)
        loc_y = vx * math.sin(inv_rad) + vy * math.cos(inv_rad)
        offsets[bn] = [round(loc_x - lx_rest, 1), round(loc_y - ly_rest, 1)]
    return offsets


def build_biped_run_clip(bone_names: list[str], layout: dict | None = None) -> dict:
    """按角色实际骨骼清单生成 8 相位 30fps 双骨屈膝 + 反相摆臂冲刺跑步动画曲线（0.533s 循环）。"""
    anim_bones = [bn for bn in bone_names if bn not in ("Root", "Bone_Pelvis", "Bone_LegFrontKnee", "Bone_LegBackKnee")]
    keyframes = []
    for row in _BIPED_RUN_8PHASE_ROWS:
        t, pel, lf_pos, lb_pos, af_pos, ab_pos, prop_bob, spine, head, tb, tf, arm_f, weap, arm_b, prop, sk_f, sk_b, leg_f, knee_f, leg_b, knee_b = row
        rot: dict[str, float] = {}
        for bn in anim_bones:
            if bn == "Bone_Spine":
                rot[bn] = spine
            elif bn == "Bone_Head":
                rot[bn] = head
            elif bn == "Bone_ArmFront":
                rot[bn] = arm_f
            elif bn == "Bone_ArmBack":
                rot[bn] = arm_b
            elif bn == "Bone_LegFront":
                rot[bn] = leg_f
            elif bn == "Bone_LegBack":
                rot[bn] = leg_b
            elif bn == "Bone_SkirtFront":
                rot[bn] = sk_f
            elif bn == "Bone_SkirtBack":
                rot[bn] = sk_b
            elif bn.startswith("Bone_Weapon"):
                rot[bn] = weap
            elif any(k in bn for k in ("Seal", "Talisman", "Prop", "Emblem", "Orb", "Scroll", "Flame")):
                rot[bn] = prop
            elif any(k in bn for k in ("Tassel", "Ribbon", "Feather", "Plume", "Tail")):
                rot[bn] = tf
            else:
                rot[bn] = tb
        rot["Bone_LegFrontKnee"] = knee_f
        rot["Bone_LegBackKnee"] = knee_b
        bone_pos: dict[str, list[float]] = {
            "Bone_LegFront": [lf_pos[0], lf_pos[1]],
            "Bone_LegBack": [lb_pos[0], lb_pos[1]],
        }
        if "Bone_ArmFront" in anim_bones:
            bone_pos["Bone_ArmFront"] = [af_pos[0], af_pos[1]]
        if "Bone_ArmBack" in anim_bones:
            bone_pos["Bone_ArmBack"] = [ab_pos[0], ab_pos[1]]
        bone_pos.update(_compute_floating_prop_run_offsets(layout, arm_b, ab_pos, prop_bob))
        keyframes.append({
            "t": t,
            "pelvisPos": [pel[0], pel[1]],
            "bonePos": bone_pos,
            "rot": rot,
        })
    return {
        "fps": 30,
        "durationSec": 0.533,
        "loop": True,
        "eventName": "",
        "eventTimeSec": -1.0,
        "expression": "Normal",
        "keyframes": keyframes,
    }


# 四足异兽 8 相位 30fps 真奔跑（Gallop，0.533s）：前腿腕膝向后收折（-Z）、后腿跗关节向前聚拢（+Z）与后蹬伸直，伴躯干俯仰与四蹄跨步位移
_QUADRUPED_RUN_8PHASE_ROWS = (
    # t,      pelvisPos,  fnPos,      ffPos,      bnPos,      bfPos,     body,  head, collar, tail,  seal,   fn,   fnK,   ff,   ffK,   bn,   bnK,   bf,   bfK
    (0.000, ( 8,  20), ( 22,  8), ( 14,  6), (-22,  4), (-16,  6),  8.0, -6.0, -10.0, -26.0,  10.0,  44.0, -14.0,  32.0, -26.0, -44.0,  -4.0, -34.0,   8.0),
    (0.067, ( 2, -12), ( 14,  2), (  4,  0), (-12,  2), ( -4,  4),  2.0, -2.0, -12.0, -18.0,  16.0,  26.0, -24.0,   8.0, -32.0, -24.0,  22.0, -10.0,  36.0),
    (0.133, ( 0, -16), ( -4, -2), (-14,  2), (  6,  4), ( 16,  8), -6.0,  5.0,  -8.0,   4.0,  22.0,  -6.0, -28.0, -22.0, -44.0,  12.0,  48.0,  26.0,  54.0),
    (0.200, ( 4,  -4), (-18,  4), (-22,  8), ( 20,  8), ( 22,  6), -10.0,  8.0,  -6.0,  16.0,  18.0, -34.0, -64.0, -44.0, -68.0,  38.0,  40.0,  44.0,  26.0),
    (0.267, ( 8,  14), (-22,  8), (-16,  6), ( 22,  6), ( 16,  4), -8.0,  6.0,  -8.0,  12.0,  12.0, -42.0, -68.0, -32.0, -60.0,  44.0,  16.0,  34.0,   6.0),
    (0.333, ( 2, -12), (-10,  4), ( -2,  2), ( 12,  0), (  4, -2), -2.0,  2.0, -12.0,  -4.0,  16.0, -18.0, -58.0,  -4.0, -48.0,  24.0,  10.0,   8.0,   4.0),
    (0.400, ( 4,   2), (  8,  4), ( 14,  6), ( -8, -2), (-16,  0),  6.0, -5.0, -10.0, -16.0,  20.0,  14.0, -44.0,  26.0, -32.0, -12.0,   2.0, -26.0,  -4.0),
    (0.467, ( 8,  18), ( 18,  8), ( 20,  8), (-20,  2), (-22,  4), 10.0, -8.0,  -8.0, -24.0,  14.0,  36.0, -24.0,  38.0, -20.0, -38.0,  -6.0, -42.0,  -2.0),
    (0.533, ( 8,  20), ( 22,  8), ( 14,  6), (-22,  4), (-16,  6),  8.0, -6.0, -10.0, -26.0,  10.0,  44.0, -14.0,  32.0, -26.0, -44.0,  -4.0, -34.0,   8.0),
)


def build_quadruped_run_clip(bone_names: list[str], layout: dict | None = None) -> dict:
    """生成四足灵宠 8 相位 30fps 双骨屈膝/屈跗奔跑动画曲线（0.533s 循环）。"""
    anim_bones = set(bone_names) - {"Root", "Bone_Pelvis"}
    keyframes = []
    for row in _QUADRUPED_RUN_8PHASE_ROWS:
        t, pel, fn_pos, ff_pos, bn_pos, bf_pos, body, head, collar, tail, seal, fn, fn_k, ff, ff_k, bn, bn_k, bf, bf_k = row
        mapping = {
            "Bone_Body": body,
            "Bone_Head": head,
            "Bone_Collar": collar,
            "Bone_Tail": tail,
            "Bone_CastSeal": seal,
            "Bone_LegFN": fn,
            "Bone_LegFF": ff,
            "Bone_LegBN": bn,
            "Bone_LegBF": bf,
        }
        rot = {k: v for k, v in mapping.items() if k in anim_bones}
        rot["Bone_LegFNKnee"] = fn_k
        rot["Bone_LegFFKnee"] = ff_k
        rot["Bone_LegBNKnee"] = bn_k
        rot["Bone_LegBFKnee"] = bf_k
        bone_pos = {
            "Bone_LegFN": [fn_pos[0], fn_pos[1]],
            "Bone_LegFF": [ff_pos[0], ff_pos[1]],
            "Bone_LegBN": [bn_pos[0], bn_pos[1]],
            "Bone_LegBF": [bf_pos[0], bf_pos[1]],
        }
        keyframes.append({"t": t, "pelvisPos": [pel[0], pel[1]], "bonePos": bone_pos, "rot": rot})
    return {
        "fps": 30,
        "durationSec": 0.533,
        "loop": True,
        "eventName": "",
        "eventTimeSec": -1.0,
        "expression": "Normal",
        "keyframes": keyframes,
    }


# 羽禽/飞鸟 8 相位 30fps 振翅疾行（0.533s）：双腿反相大步 + 禽类跗关节正向收爪（+Z）+ 双翼大幅振翅
_BIRD_RUN_8PHASE_ROWS = (
    # t,      pelvisPos,  lnPos,      lfPos,     body,  head, collar, tail,   wingN, wingF, legN,  legNK, legF,  legFK, seal
    (0.000, ( 6,  20), ( 26,  8), (-26,  4), -12.0,  9.0,  -8.0, -22.0,  38.0, -32.0,  42.0,   4.0, -38.0,  32.0,  10.0),
    (0.067, ( 2, -10), ( 16,  0), (-16,  4),  -7.0,  5.0, -12.0, -14.0,  12.0,  -8.0,  22.0,   8.0, -16.0,  52.0,  18.0),
    (0.133, ( 0,  -4), (  2, -2), ( -2, 10),  -8.0,  6.0, -10.0,  -4.0, -24.0,  24.0,  -6.0,   0.0,  12.0,  56.0,  22.0),
    (0.200, ( 4,  12), (-16,  2), ( 16,  8), -11.0,  8.0,  -6.0,  10.0, -30.0,  30.0, -30.0,  18.0,  34.0,  34.0,  16.0),
    (0.267, ( 6,  20), (-26,  4), ( 26,  8), -12.0,  9.0,  -8.0,  14.0,  34.0, -28.0, -38.0,  32.0,  42.0,   4.0,  12.0),
    (0.333, ( 2, -10), (-16,  4), ( 16,  0),  -7.0,  5.0, -12.0,   4.0,  10.0,  -6.0, -16.0,  52.0,  22.0,   8.0,  18.0),
    (0.400, ( 0,  -4), ( -2, 10), (  2, -2),  -8.0,  6.0, -10.0,  -8.0, -24.0,  24.0,  12.0,  56.0,  -6.0,   0.0,  20.0),
    (0.467, ( 4,  12), ( 16,  8), (-16,  2), -11.0,  8.0,  -6.0, -18.0, -28.0,  28.0,  34.0,  34.0, -30.0,  18.0,  14.0),
    (0.533, ( 6,  20), ( 26,  8), (-26,  4), -12.0,  9.0,  -8.0, -22.0,  38.0, -32.0,  42.0,   4.0, -38.0,  32.0,  10.0),
)


def build_bird_run_clip(bone_names: list[str], layout: dict | None = None) -> dict:
    """生成羽禽/飞鸟灵宠 8 相位 30fps 双骨屈膝振翅疾行曲线（0.533s 循环）。"""
    anim_bones = set(bone_names) - {"Root", "Bone_Pelvis"}
    keyframes = []
    for row in _BIRD_RUN_8PHASE_ROWS:
        t, pel, ln_pos, lf_pos, body, head, collar, tail, wn, wf, ln, ln_k, lf, lf_k, seal = row
        mapping = {
            "Bone_Body": body,
            "Bone_Head": head,
            "Bone_Collar": collar,
            "Bone_Tail": tail,
            "Bone_WingNear": wn,
            "Bone_WingFar": wf,
            "Bone_LegNear": ln,
            "Bone_LegFar": lf,
            "Bone_CastSeal": seal,
        }
        rot = {k: v for k, v in mapping.items() if k in anim_bones}
        rot["Bone_LegNearKnee"] = ln_k
        rot["Bone_LegFarKnee"] = lf_k
        bone_pos = {
            "Bone_LegNear": [ln_pos[0], ln_pos[1]],
            "Bone_LegFar": [lf_pos[0], lf_pos[1]],
        }
        keyframes.append({"t": t, "pelvisPos": [pel[0], pel[1]], "bonePos": bone_pos, "rot": rot})
    return {
        "fps": 30,
        "durationSec": 0.533,
        "loop": True,
        "eventName": "",
        "eventTimeSec": -1.0,
        "expression": "Normal",
        "keyframes": keyframes,
    }


# 腾龙 8 相位 30fps 游龙行波奔腾（0.533s）：躯干前/中/尾递进相位行波 + 四爪交替划动 + 祥云起伏
_DRAGON_RUN_8PHASE_ROWS = (
    # t,      pelvisPos, cloud, bodyF, bodyM, tailT, collar, head,  seal,  cFN,   cFF,   cBN,   cBF
    (0.000, ( 4,  18), -5.0,  14.0, -10.0, -22.0, -10.0, -10.0, 14.0,  26.0,  18.0, -24.0, -16.0),
    (0.067, ( 6,  28), -2.0,   9.0,  10.0, -28.0, -12.0,  -6.0, 22.0,  12.0,  -4.0,  -8.0,   6.0),
    (0.133, ( 4,  32),  2.0,  -4.0,  18.0,  -8.0, -10.0,   4.0, 28.0, -14.0, -20.0,  14.0,  22.0),
    (0.200, ( 0,  24),  5.0, -14.0,  12.0,  20.0,  -6.0,  10.0, 22.0, -26.0, -18.0,  26.0,  18.0),
    (0.267, (-2,  12),  4.0, -12.0, -10.0,  28.0,  -6.0,   8.0, 14.0, -16.0,   4.0,  12.0,  -6.0),
    (0.333, ( 0,   8),  0.0,  -2.0, -18.0,  10.0,  -8.0,   0.0, 10.0,   6.0,  18.0,  -8.0, -20.0),
    (0.400, ( 2,  10), -4.0,  10.0, -16.0, -14.0, -10.0,  -8.0, 12.0,  22.0,  22.0, -22.0, -20.0),
    (0.467, ( 4,  14), -5.0,  15.0, -14.0, -24.0, -10.0, -10.0, 14.0,  28.0,  22.0, -26.0, -20.0),
    (0.533, ( 4,  18), -5.0,  14.0, -10.0, -22.0, -10.0, -10.0, 14.0,  26.0,  18.0, -24.0, -16.0),
)


def build_dragon_run_clip(bone_names: list[str], layout: dict | None = None) -> dict:
    """生成腾龙灵宠 8 相位 30fps 游龙行波奔腾曲线（0.533s 循环）。"""
    anim_bones = set(bone_names) - {"Root", "Bone_Pelvis"}
    keyframes = []
    for row in _DRAGON_RUN_8PHASE_ROWS:
        t, pel, cloud, bf, bm, tt, col, head, seal, cfn, cff, cbn, cbf = row
        mapping = {
            "Bone_Cloud": cloud,
            "Bone_BodyFront": bf,
            "Bone_BodyMid": bm,
            "Bone_TailTip": tt,
            "Bone_Collar": col,
            "Bone_Head": head,
            "Bone_CastSeal": seal,
            "Bone_ClawFN": cfn,
            "Bone_ClawFF": cff,
            "Bone_ClawBN": cbn,
            "Bone_ClawBF": cbf,
        }
        rot = {k: v for k, v in mapping.items() if k in anim_bones}
        keyframes.append({"t": t, "pelvisPos": [pel[0], pel[1]], "rot": rot})
    return {
        "fps": 30,
        "durationSec": 0.533,
        "loop": True,
        "eventName": "",
        "eventTimeSec": -1.0,
        "expression": "Normal",
        "keyframes": keyframes,
    }


# 灵蛇/锦鲤 8 相位 30fps S 形游曳行波（0.533s）：下盘/上盘/尾梢递进相位行波 + 飘带顺势拖尾
_SERPENT_RUN_8PHASE_ROWS = (
    # t,      pelvisPos, cloud, coilL, coilU, tailT, ribbon, collar, head,  seal
    (0.000, ( 4,  16), -4.0, -16.0,  12.0,  26.0, -22.0,  -8.0, -10.0,  14.0),
    (0.067, ( 6,  26), -1.0,  -6.0,  16.0,   6.0, -26.0, -10.0,  -4.0,  22.0),
    (0.133, ( 4,  28),  2.0,  10.0,   6.0, -20.0,  -8.0,  -8.0,   6.0,  26.0),
    (0.200, ( 0,  20),  4.0,  16.0, -10.0, -30.0,  16.0,  -6.0,  10.0,  20.0),
    (0.267, (-2,  10),  4.0,  10.0, -16.0, -16.0,  24.0,  -6.0,   8.0,  12.0),
    (0.333, ( 0,   6),  0.0,  -4.0, -10.0,  12.0,  12.0,  -8.0,   0.0,  10.0),
    (0.400, ( 2,   8), -3.0, -14.0,   2.0,  28.0, -10.0, -10.0,  -8.0,  12.0),
    (0.467, ( 4,  12), -4.0, -18.0,   9.0,  30.0, -20.0,  -9.0, -10.0,  14.0),
    (0.533, ( 4,  16), -4.0, -16.0,  12.0,  26.0, -22.0,  -8.0, -10.0,  14.0),
)


def build_serpent_run_clip(bone_names: list[str], layout: dict | None = None) -> dict:
    """生成灵蛇/锦鲤灵宠 8 相位 30fps S 形游曳行波曲线（0.533s 循环）。"""
    anim_bones = set(bone_names) - {"Root", "Bone_Pelvis"}
    keyframes = []
    for row in _SERPENT_RUN_8PHASE_ROWS:
        t, pel, cloud, cl, cu, tt, rib, col, head, seal = row
        mapping = {
            "Bone_Cloud": cloud,
            "Bone_CoilLower": cl,
            "Bone_CoilUpper": cu,
            "Bone_TailTip": tt,
            "Bone_RibbonBack": rib,
            "Bone_Collar": col,
            "Bone_Head": head,
            "Bone_CastSeal": seal,
        }
        rot = {k: v for k, v in mapping.items() if k in anim_bones}
        keyframes.append({"t": t, "pelvisPos": [pel[0], pel[1]], "rot": rot})
    return {
        "fps": 30,
        "durationSec": 0.533,
        "loop": True,
        "eventName": "",
        "eventTimeSec": -1.0,
        "expression": "Normal",
        "keyframes": keyframes,
    }


def build_run_clip_for_layout(layout: dict) -> dict:
    """按骨架类型自动派发对应的 8 相位 30fps 跑步/奔腾曲线（双足/四足/羽禽/腾龙/灵蛇锦鲤）。"""
    bone_names = [b["name"] for b in layout.get("bones", [])]
    bset = set(bone_names)
    if "Bone_LegFront" in bset and "Bone_LegBack" in bset:
        return build_biped_run_clip(bone_names, layout)
    if {"Bone_LegFN", "Bone_LegFF", "Bone_LegBN", "Bone_LegBF"} <= bset:
        return build_quadruped_run_clip(bone_names, layout)
    if "Bone_WingNear" in bset and "Bone_LegNear" in bset:
        return build_bird_run_clip(bone_names, layout)
    if "Bone_BodyFront" in bset and "Bone_ClawFN" in bset:
        return build_dragon_run_clip(bone_names, layout)
    if "Bone_CoilLower" in bset and "Bone_CoilUpper" in bset:
        return build_serpent_run_clip(bone_names, layout)
    raise ValueError(f"Unsupported skeleton layout for run clip generation: {bone_names}")


# 5 套标准 30fps 关键帧曲线（角度单位：度，正值=逆时针/抬头抬手，兼容 Unity Z 轴旋转；pos 为相对 rest 的像素位移 [dx, dy_up]）
# 所有循环动画首尾帧严格一致，中间经过 Catmull-Rom / 缓动插值确保 30fps 丝滑无卡顿
DEFAULT_30FPS_CLIPS = {
    "idle": {
        "fps": 30,
        "durationSec": 1.20,
        "loop": True,
        "eventName": "",
        "eventTimeSec": -1.0,
        "expression": "Normal",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, 0], "rot": {"Bone_Spine": 0, "Bone_Head": 0, "Bone_HairBack": 0, "Bone_HairTassel": 0, "Bone_ArmFront": 0, "Bone_WeaponSword": 0, "Bone_ArmBack": 0, "Bone_Talisman": 0, "Bone_SkirtFront": 0, "Bone_SkirtBack": 0, "Bone_LegFront": 0, "Bone_LegBack": 0}},
            {"t": 0.30, "pelvisPos": [0, 5], "rot": {"Bone_Spine": 1.5, "Bone_Head": -1.2, "Bone_HairBack": -3.0, "Bone_HairTassel": -5.0, "Bone_ArmFront": 4.0, "Bone_WeaponSword": 2.5, "Bone_ArmBack": 5.0, "Bone_Talisman": -3.0, "Bone_SkirtFront": 2.0, "Bone_SkirtBack": -2.5, "Bone_LegFront": -1.0, "Bone_LegBack": 1.0}},
            {"t": 0.60, "pelvisPos": [0, 9], "rot": {"Bone_Spine": 2.5, "Bone_Head": -2.0, "Bone_HairBack": -6.0, "Bone_HairTassel": -9.0, "Bone_ArmFront": 6.5, "Bone_WeaponSword": 4.5, "Bone_ArmBack": 8.0, "Bone_Talisman": -5.0, "Bone_SkirtFront": 3.5, "Bone_SkirtBack": -4.0, "Bone_LegFront": -1.5, "Bone_LegBack": 1.5}},
            {"t": 0.90, "pelvisPos": [0, 4], "rot": {"Bone_Spine": 1.0, "Bone_Head": -0.5, "Bone_HairBack": -2.0, "Bone_HairTassel": 2.5, "Bone_ArmFront": 2.5, "Bone_WeaponSword": 1.0, "Bone_ArmBack": 3.0, "Bone_Talisman": 1.0, "Bone_SkirtFront": 1.0, "Bone_SkirtBack": -1.0, "Bone_LegFront": -0.5, "Bone_LegBack": 0.5}},
            {"t": 1.20, "pelvisPos": [0, 0], "rot": {"Bone_Spine": 0, "Bone_Head": 0, "Bone_HairBack": 0, "Bone_HairTassel": 0, "Bone_ArmFront": 0, "Bone_WeaponSword": 0, "Bone_ArmBack": 0, "Bone_Talisman": 0, "Bone_SkirtFront": 0, "Bone_SkirtBack": 0, "Bone_LegFront": 0, "Bone_LegBack": 0}},
        ],
    },
    "run": build_biped_run_clip([b["name"] for b in DEFAULT_RIG_LAYOUT["bones"]], DEFAULT_RIG_LAYOUT),
    "attack": {
        "fps": 30,
        "durationSec": 0.50,  # 15 帧 @ 30fps：蓄力 → 快速前斩命中 → 惯性缓冲回正
        "loop": False,
        "eventName": "OnAttackImpact",
        "eventTimeSec": 0.233,  # 第 7 帧命中
        "expression": "Normal",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, 0], "rot": {"Bone_Spine": 0, "Bone_Head": 0, "Bone_HairBack": 0, "Bone_HairTassel": 0, "Bone_ArmFront": 0, "Bone_WeaponSword": 0, "Bone_ArmBack": 0, "Bone_Talisman": 0, "Bone_SkirtFront": 0, "Bone_SkirtBack": 0, "Bone_LegFront": 0, "Bone_LegBack": 0}},
            {"t": 0.133, "pelvisPos": [-14, -8], "rot": {"Bone_Spine": 12, "Bone_Head": -8, "Bone_HairBack": 14, "Bone_HairTassel": 18, "Bone_ArmFront": 62, "Bone_WeaponSword": 36, "Bone_ArmBack": -18, "Bone_Talisman": -12, "Bone_SkirtFront": 8, "Bone_SkirtBack": 10, "Bone_LegFront": -12, "Bone_LegBack": 16}},
            {"t": 0.233, "pelvisPos": [26, -12], "rot": {"Bone_Spine": -18, "Bone_Head": 12, "Bone_HairBack": -28, "Bone_HairTassel": -34, "Bone_ArmFront": -48, "Bone_WeaponSword": -58, "Bone_ArmBack": 28, "Bone_Talisman": 18, "Bone_SkirtFront": -18, "Bone_SkirtBack": -24, "Bone_LegFront": 24, "Bone_LegBack": -22}},
            {"t": 0.333, "pelvisPos": [18, -6], "rot": {"Bone_Spine": -14, "Bone_Head": 10, "Bone_HairBack": -22, "Bone_HairTassel": -26, "Bone_ArmFront": -36, "Bone_WeaponSword": -42, "Bone_ArmBack": 18, "Bone_Talisman": 10, "Bone_SkirtFront": -12, "Bone_SkirtBack": -16, "Bone_LegFront": 16, "Bone_LegBack": -14}},
            {"t": 0.50, "pelvisPos": [0, 0], "rot": {"Bone_Spine": 0, "Bone_Head": 0, "Bone_HairBack": 0, "Bone_HairTassel": 0, "Bone_ArmFront": 0, "Bone_WeaponSword": 0, "Bone_ArmBack": 0, "Bone_Talisman": 0, "Bone_SkirtFront": 0, "Bone_SkirtBack": 0, "Bone_LegFront": 0, "Bone_LegBack": 0}},
        ],
    },
    "cast": {
        "fps": 30,
        "durationSec": 0.733,  # 22 帧 @ 30fps（匹配原 720ms 施法周期）
        "loop": False,
        "eventName": "OnCastRelease",
        "eventTimeSec": 0.40,  # 第 12 帧释放法术
        "expression": "Normal",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, 0], "rot": {"Bone_Spine": 0, "Bone_Head": 0, "Bone_HairBack": 0, "Bone_HairTassel": 0, "Bone_ArmFront": 0, "Bone_WeaponSword": 0, "Bone_ArmBack": 0, "Bone_Talisman": 0, "Bone_SkirtFront": 0, "Bone_SkirtBack": 0, "Bone_LegFront": 0, "Bone_LegBack": 0}},
            {"t": 0.20, "pelvisPos": [-6, 10], "rot": {"Bone_Spine": 8, "Bone_Head": 6, "Bone_HairBack": -10, "Bone_HairTassel": -14, "Bone_ArmFront": -22, "Bone_WeaponSword": -24, "Bone_ArmBack": 46, "Bone_Talisman": 20, "Bone_SkirtFront": 8, "Bone_SkirtBack": -10, "Bone_LegFront": -6, "Bone_LegBack": 8}},
            {"t": 0.40, "pelvisPos": [10, 18], "rot": {"Bone_Spine": -6, "Bone_Head": 8, "Bone_HairBack": -24, "Bone_HairTassel": -30, "Bone_ArmFront": -14, "Bone_WeaponSword": -18, "Bone_ArmBack": 64, "Bone_Talisman": 34, "Bone_SkirtFront": -10, "Bone_SkirtBack": -20, "Bone_LegFront": 10, "Bone_LegBack": -10}},
            {"t": 0.567, "pelvisPos": [4, 8], "rot": {"Bone_Spine": -2, "Bone_Head": 3, "Bone_HairBack": -12, "Bone_HairTassel": -14, "Bone_ArmFront": -6, "Bone_WeaponSword": -8, "Bone_ArmBack": 28, "Bone_Talisman": 14, "Bone_SkirtFront": -4, "Bone_SkirtBack": -8, "Bone_LegFront": 4, "Bone_LegBack": -4}},
            {"t": 0.733, "pelvisPos": [0, 0], "rot": {"Bone_Spine": 0, "Bone_Head": 0, "Bone_HairBack": 0, "Bone_HairTassel": 0, "Bone_ArmFront": 0, "Bone_WeaponSword": 0, "Bone_ArmBack": 0, "Bone_Talisman": 0, "Bone_SkirtFront": 0, "Bone_SkirtBack": 0, "Bone_LegFront": 0, "Bone_LegBack": 0}},
        ],
    },
    "hit": {
        "fps": 30,
        "durationSec": 0.30,  # 9 帧 @ 30fps（受击瞬间切 Hit 闭眼表情 + 后仰弹回）
        "loop": False,
        "eventName": "",
        "eventTimeSec": -1.0,
        "expression": "Hit",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, 0], "rot": {"Bone_Spine": 0, "Bone_Head": 0, "Bone_HairBack": 0, "Bone_HairTassel": 0, "Bone_ArmFront": 0, "Bone_WeaponSword": 0, "Bone_ArmBack": 0, "Bone_Talisman": 0, "Bone_SkirtFront": 0, "Bone_SkirtBack": 0, "Bone_LegFront": 0, "Bone_LegBack": 0}},
            {"t": 0.10, "pelvisPos": [-24, -6], "rot": {"Bone_Spine": 22, "Bone_Head": 18, "Bone_HairBack": 26, "Bone_HairTassel": 34, "Bone_ArmFront": 26, "Bone_WeaponSword": 18, "Bone_ArmBack": 24, "Bone_Talisman": -16, "Bone_SkirtFront": 14, "Bone_SkirtBack": 16, "Bone_LegFront": -16, "Bone_LegBack": 14}},
            {"t": 0.20, "pelvisPos": [-10, -2], "rot": {"Bone_Spine": 10, "Bone_Head": 8, "Bone_HairBack": 10, "Bone_HairTassel": 14, "Bone_ArmFront": 10, "Bone_WeaponSword": 6, "Bone_ArmBack": 10, "Bone_Talisman": -6, "Bone_SkirtFront": 6, "Bone_SkirtBack": 8, "Bone_LegFront": -6, "Bone_LegBack": 6}},
            {"t": 0.30, "pelvisPos": [0, 0], "rot": {"Bone_Spine": 0, "Bone_Head": 0, "Bone_HairBack": 0, "Bone_HairTassel": 0, "Bone_ArmFront": 0, "Bone_WeaponSword": 0, "Bone_ArmBack": 0, "Bone_Talisman": 0, "Bone_SkirtFront": 0, "Bone_SkirtBack": 0, "Bone_LegFront": 0, "Bone_LegBack": 0}},
        ],
    },
}


def clean_alpha_and_defringe(image: Image.Image, low_alpha: int = 4, high_alpha: int = 248) -> Image.Image:
    rgba = np.array(image.convert("RGBA"), dtype=np.uint8)
    alpha = rgba[:, :, 3]
    rgba[alpha <= low_alpha] = 0
    rgba[:, :, 3][alpha >= high_alpha] = 255
    thin = (rgba[:, :, 3] > 0) & (rgba[:, :, 3] < 48)
    if np.any(thin):
        dilated = np.array(Image.fromarray(rgba[:, :, :3], mode="RGB").filter(ImageFilter.MaxFilter(3)), dtype=np.uint8)
        for ch in range(3):
            channel = rgba[:, :, ch]
            channel[thin] = np.maximum(channel[thin], dilated[:, :, ch][thin])
    return Image.fromarray(rgba, mode="RGBA")


def despeckle_rgba(image: Image.Image) -> Image.Image:
    """Remove microscopic stray dust specks separated from the main part silhouette (guarantees SLIVERS=0)."""
    arr = np.array(image.convert("RGBA"), dtype=np.uint8)
    mask = (arr[:, :, 3] > 20).astype(np.uint8)
    num, labels, stats, _ = cv2.connectedComponentsWithStats(mask, connectivity=8)
    if num > 2:
        areas = [int(stats[i, cv2.CC_STAT_AREA]) for i in range(1, num)]
        max_area = max(areas)
        if max_area >= 400:
            dust_thresh = max(24, int(max_area * 0.002))
            for lbl in range(1, num):
                if int(stats[lbl, cv2.CC_STAT_AREA]) < dust_thresh:
                    arr[labels == lbl] = 0
    return Image.fromarray(arr, mode="RGBA")


def crop_tight_rgba(image: Image.Image, pad: int = 8) -> Image.Image:
    arr = np.array(despeckle_rgba(image), dtype=np.uint8)
    ys, xs = np.where(arr[:, :, 3] > 8)
    if xs.size == 0:
        return Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    x0 = max(0, int(xs.min()) - pad)
    y0 = max(0, int(ys.min()) - pad)
    x1 = min(arr.shape[1], int(xs.max()) + 1 + pad)
    y1 = min(arr.shape[0], int(ys.max()) + 1 + pad)
    return Image.fromarray(arr[y0:y1, x0:x1], mode="RGBA")


def extract_grid_cells(
    sheet_path: Path,
    grid_spec: list[tuple[str, int, int]] | list[list],
    weapons_cell_names: tuple[str, str] = ("weapon_ice_sword", "prop_talisman"),
) -> dict[str, Image.Image]:
    """在整张母图上先执行全图连通域聚类，再按质心归属到最近的 3×2 槽位。

    相比硬切 1/3 矩形，彻底杜绝宽摆裙尾/长飘带跨过 1/3 边界时被一刀切断或串进相邻部件的问题。
    """
    normalized_grid = [(str(item[0]), int(item[1]), int(item[2])) for item in grid_spec]
    left_weapon_name, right_prop_name = str(weapons_cell_names[0]), str(weapons_cell_names[1])

    sheet = clean_alpha_and_defringe(Image.open(sheet_path))
    rgba = np.array(sheet, dtype=np.uint8)
    h, w = rgba.shape[0], rgba.shape[1]
    cw, ch = w / 3.0, h / 2.0

    # 清除与画布边界相连的透明底雾：正常图阈值 28；若 AI 输出带半透明白雾（边界 alpha 30..115），自适应抬高阈值清雾而不伤主体实色（alpha>=200）
    border_ring = np.concatenate([rgba[0, :, 3], rgba[-1, :, 3], rgba[:, 0, 3], rgba[:, -1, 3]])
    p95_border = int(np.percentile(border_ring, 95))
    haze_thresh = max(28, min(145, p95_border + 24)) if p95_border <= 125 else 28
    border_haze = (rgba[:, :, 3] <= haze_thresh).astype(np.uint8)
    _, h_labels = cv2.connectedComponents(border_haze, connectivity=4)
    border_ids = set(
        np.unique(np.concatenate([h_labels[0, :], h_labels[-1, :], h_labels[:, 0], h_labels[:, -1]]))
    ) - {0}
    if border_ids:
        rgba[np.isin(h_labels, list(border_ids))] = 0

    mask = (rgba[:, :, 3] > max(20, haze_thresh // 3)).astype(np.uint8)
    # 轻微闭运算将极近细线并回主体，但避免把相邻格宽大部件（如相邻双头）桥接成单一连通域
    kernel = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (5, 5))
    merged = cv2.morphologyEx(mask, cv2.MORPH_CLOSE, kernel)

    # 若相邻两格物体因边缘轻触粘连成跨格超宽/超高连通域，在格缝 ±15% 区间内沿最小不透明度谷线切开
    # 仅在缝隙两侧均具备足量主体宽度（>=0.28 格宽/高）且谷底明显低于两侧峰值时才切开，避免误切跨界的单件大披风/裙摆
    num_pre, labels_pre, stats_pre, _ = cv2.connectedComponentsWithStats(merged, connectivity=8)
    for lbl in range(1, num_pre):
        bx = int(stats_pre[lbl, cv2.CC_STAT_LEFT])
        by = int(stats_pre[lbl, cv2.CC_STAT_TOP])
        bw = int(stats_pre[lbl, cv2.CC_STAT_WIDTH])
        bh = int(stats_pre[lbl, cv2.CC_STAT_HEIGHT])
        if bw > cw * 1.15:
            for col_seam in (int(round(cw)), int(round(2 * cw))):
                if bx + cw * 0.28 < col_seam < bx + bw - cw * 0.28:
                    lo = max(bx + 4, int(col_seam - cw * 0.16))
                    hi = min(bx + bw - 4, int(col_seam + cw * 0.16))
                    if hi > lo:
                        col_sums = rgba[by:by + bh, bx:bx + bw, 3].astype(np.int64).sum(axis=0)
                        rel_lo, rel_hi = lo - bx, hi - bx
                        rel_cut = rel_lo + int(np.argmin(col_sums[rel_lo:rel_hi]))
                        left_peak = int(col_sums[:rel_cut].max()) if rel_cut > 0 else 0
                        right_peak = int(col_sums[rel_cut + 1:].max()) if rel_cut + 1 < bw else 0
                        valley = int(col_sums[rel_cut])
                        if min(left_peak, right_peak) > 0 and valley <= 0.45 * min(left_peak, right_peak):
                            cut_x = bx + rel_cut
                            merged[by:by + bh, max(0, cut_x - 1):min(w, cut_x + 2)] = 0
        if bh > ch * 1.15:
            row_seam = int(round(ch))
            if by + ch * 0.28 < row_seam < by + bh - ch * 0.28:
                lo = max(by + 4, int(row_seam - ch * 0.16))
                hi = min(by + bh - 4, int(row_seam + ch * 0.16))
                if hi > lo:
                    row_sums = rgba[by:by + bh, bx:bx + bw, 3].astype(np.int64).sum(axis=1)
                    rel_lo, rel_hi = lo - by, hi - by
                    rel_cut = rel_lo + int(np.argmin(row_sums[rel_lo:rel_hi]))
                    top_peak = int(row_sums[:rel_cut].max()) if rel_cut > 0 else 0
                    bot_peak = int(row_sums[rel_cut + 1:].max()) if rel_cut + 1 < bh else 0
                    valley = int(row_sums[rel_cut])
                    if min(top_peak, bot_peak) > 0 and valley <= 0.45 * min(top_peak, bot_peak):
                        cut_y = by + rel_cut
                        merged[max(0, cut_y - 1):min(h, cut_y + 2), bx:bx + bw] = 0

    num, labels, stats, centroids = cv2.connectedComponentsWithStats(merged, connectivity=8)

    cell_centers = {name: ((col + 0.5) * cw, (row + 0.5) * ch) for name, col, row in normalized_grid}
    buckets: dict[str, list[tuple[int, int, float]]] = {name: [] for name, _, _ in normalized_grid}

    has_weapons_cell = any(name == "weapons_cell" and col == 2 and row == 1 for name, col, row in normalized_grid)
    for lbl in range(1, num):
        area = int(stats[lbl, cv2.CC_STAT_AREA])
        if area < 64:
            continue
        cx, cy = float(centroids[lbl][0]), float(centroids[lbl][1])
        # Bottom-right weapons_cell holds TWO side-by-side items whose left item can sit near x=0.60..0.67;
        # bias boundary to 0.58*w so the weapon never leaks into bottom-center leg_back!
        if has_weapons_cell and cy >= ch * 0.95 and cx >= w * 0.58:
            best_name = "weapons_cell"
        else:
            # 归属到欧氏距离最近的槽位中心
            best_name = min(
                cell_centers.keys(),
                key=lambda n: (cx - cell_centers[n][0]) ** 2 + (cy - cell_centers[n][1]) ** 2,
            )
        buckets[best_name].append((lbl, area, cx))

    out: dict[str, Image.Image] = {}
    for name, _, _ in normalized_grid:
        comps = buckets[name]
        if name == "weapons_cell":
            if len(comps) >= 2:
                top2 = sorted(comps, key=lambda c: c[1], reverse=True)[:2]
                top2.sort(key=lambda c: c[2])  # 左=主武器，右=法宝/印记
                left_lbl, left_area, left_cx = top2[0]
                right_lbl, right_area, right_cx = top2[1]
                left_arr = np.zeros_like(rgba)
                right_arr = np.zeros_like(rgba)
                left_arr[labels == left_lbl] = rgba[labels == left_lbl]
                right_arr[labels == right_lbl] = rgba[labels == right_lbl]
                # 将同格内围绕主体的辅助特效碎块（如金云火星/水滴/符光点）按包围盒边缘最近距离归并至所属主物体
                def _box_dist2(a_lbl: int, b_lbl: int) -> float:
                    ax0, ay0 = int(stats[a_lbl, cv2.CC_STAT_LEFT]), int(stats[a_lbl, cv2.CC_STAT_TOP])
                    ax1, ay1 = ax0 + int(stats[a_lbl, cv2.CC_STAT_WIDTH]), ay0 + int(stats[a_lbl, cv2.CC_STAT_HEIGHT])
                    bx0, by0 = int(stats[b_lbl, cv2.CC_STAT_LEFT]), int(stats[b_lbl, cv2.CC_STAT_TOP])
                    bx1, by1 = bx0 + int(stats[b_lbl, cv2.CC_STAT_WIDTH]), by0 + int(stats[b_lbl, cv2.CC_STAT_HEIGHT])
                    dx = max(0, ax0 - bx1, bx0 - ax1)
                    dy = max(0, ay0 - by1, by0 - ay1)
                    return float(dx * dx + dy * dy)

                min_aux_area = max(64, int(min(left_area, right_area) * 0.015))
                for lbl, area, _cx in comps:
                    if lbl in (left_lbl, right_lbl) or area < min_aux_area:
                        continue
                    if _box_dist2(lbl, left_lbl) <= _box_dist2(lbl, right_lbl):
                        left_arr[labels == lbl] = rgba[labels == lbl]
                    else:
                        right_arr[labels == lbl] = rgba[labels == lbl]
                out[left_weapon_name] = crop_tight_rgba(Image.fromarray(left_arr, mode="RGBA"), pad=8)
                out[right_prop_name] = crop_tight_rgba(Image.fromarray(right_arr, mode="RGBA"), pad=8)
            else:
                # 兜底：若合并成 1 块则退回水平分割
                arr = np.zeros_like(rgba)
                for lbl, _, _ in comps:
                    arr[labels == lbl] = rgba[labels == lbl]
                tight = crop_tight_rgba(Image.fromarray(arr, mode="RGBA"), pad=8)
                left_img, right_img = split_two_horizontal_objects(tight)
                out[left_weapon_name] = crop_tight_rgba(left_img, pad=8)
                out[right_prop_name] = crop_tight_rgba(right_img, pad=8)
        else:
            arr = np.zeros_like(rgba)
            if comps:
                max_area = max(c[1] for c in comps)
                for lbl, area, _ in comps:
                    if area >= max(64, int(max_area * 0.015)):
                        arr[labels == lbl] = rgba[labels == lbl]
            out[name] = crop_tight_rgba(Image.fromarray(arr, mode="RGBA"), pad=8)
    return out


def keep_primary_clusters(cell: Image.Image, min_ratio: float = 0.015) -> Image.Image:
    """保留占主体面积 >= min_ratio 的连通块（支持如发饰流苏或耳坠等轻分离结构，但清除孤立微小噪点）。"""
    rgba = np.array(cell.convert("RGBA"), dtype=np.uint8)
    mask = (rgba[:, :, 3] > 12).astype(np.uint8)
    # 轻微闭运算将细线/珠链归并到主体块
    kernel = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (9, 9))
    merged = cv2.morphologyEx(mask, cv2.MORPH_CLOSE, kernel)
    num, labels, stats, _ = cv2.connectedComponentsWithStats(merged, connectivity=8)
    if num <= 1:
        return cell
    areas = stats[1:, cv2.CC_STAT_AREA]
    max_area = int(areas.max())
    keep = np.zeros_like(mask, dtype=bool)
    for lbl in range(1, num):
        area = int(stats[lbl, cv2.CC_STAT_AREA])
        if area >= max(64, int(max_area * min_ratio)):
            keep |= labels == lbl
    cleaned = rgba.copy()
    cleaned[~keep] = 0
    return Image.fromarray(cleaned, mode="RGBA")


def split_two_horizontal_objects(cell: Image.Image) -> tuple[Image.Image, Image.Image]:
    """将武器格中的冰晶长剑（左）与道家蓝符（右）按连通域质心分离。"""
    rgba = np.array(cell.convert("RGBA"), dtype=np.uint8)
    mask = (rgba[:, :, 3] > 12).astype(np.uint8)
    kernel = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (7, 7))
    merged = cv2.morphologyEx(mask, cv2.MORPH_CLOSE, kernel)
    num, labels, stats, centroids = cv2.connectedComponentsWithStats(merged, connectivity=8)
    comps = []
    for lbl in range(1, num):
        area = int(stats[lbl, cv2.CC_STAT_AREA])
        if area >= 120:
            comps.append((lbl, area, float(centroids[lbl][0])))
    if len(comps) >= 2:
        # 取面积最大的两个组件，按 X 质心排序（左=冰剑，右=蓝符）
        top2 = sorted(comps, key=lambda c: c[1], reverse=True)[:2]
        top2.sort(key=lambda c: c[2])
        left_lbl, right_lbl = top2[0][0], top2[1][0]
        left_arr = rgba.copy()
        left_arr[labels != left_lbl] = 0
        right_arr = rgba.copy()
        right_arr[labels != right_lbl] = 0
        return Image.fromarray(left_arr, mode="RGBA"), Image.fromarray(right_arr, mode="RGBA")
    # 兜底：按宽 62% 处切分
    split_x = int(rgba.shape[1] * 0.62)
    return cell.crop((0, 0, split_x, cell.height)), cell.crop((split_x, 0, cell.width, cell.height))


def extract_source_kinematics(source_root: Path) -> dict:
    timing = json.loads((source_root / "animation-timing.json").read_text(encoding="utf-8"))
    anchor = json.loads((source_root / "anchor.json").read_text(encoding="utf-8"))
    cand = source_root / "candidate"
    metrics = {}
    for action, direction in (("run", "E"), ("attack", "E"), ("cast", "E"), ("hit", "E")):
        folder = cand / action / direction
        frames = sorted(folder.glob("*.png"))
        rows = []
        for f in frames:
            arr = np.array(Image.open(f).convert("RGBA"))
            ys, xs = np.where(arr[:, :, 3] > 16)
            if xs.size == 0:
                continue
            rows.append({
                "frame": f.name,
                "bbox": [int(xs.min()), int(ys.min()), int(xs.max()), int(ys.max())],
                "centroid": [round(float(xs.mean()), 2), round(float(ys.mean()), 2)],
                "heightPx": int(ys.max() - ys.min() + 1),
            })
        metrics[f"{action}/{direction}"] = {
            "frameCount": len(rows),
            "sourceFrameMs": timing[action]["frameMs"],
            "cycleMs": timing[action]["cycleMs"],
            "target30fpsFrames": max(6, int(round(timing[action]["cycleMs"] / (1000.0 / 30.0)))),
            "frames": rows,
        }
    return {
        "characterId": timing.get("characterId", source_root.name),
        "canvasSize": anchor["canvas"],
        "virtualGroundY": anchor["virtual_ground_y"],
        "unityFeetPivotY": round(1.0 - anchor["virtual_ground_y"] / anchor["canvas"][1], 5),
        "targetFps": 30,
        "sourceKinematics": metrics,
    }


def write_multilayer_psb(
    out_path: Path,
    canvas_w: int,
    canvas_h: int,
    layers: list[tuple[str, Image.Image, int, int]],
    merged_preview: Image.Image,
) -> None:
    """生成标准 Photoshop Large Document (.psb, Version 2, RGBA 8-bit, 无压缩通道)。

    兼容 Adobe Photoshop 与 Unity com.unity.2d.psdimporter（保持精确图层顺序、名称、透明通道与画布坐标）。
    """
    # 1. File Header (26 bytes): '8BPS', version=2 (PSB), 6 zero bytes, channels=4, H, W, depth=8, mode=3 (RGB)
    header = struct.pack(">4sH6sHIIHH", b"8BPS", 2, b"\x00" * 6, 4, canvas_h, canvas_w, 8, 3)
    color_mode = struct.pack(">I", 0)
    image_resources = struct.pack(">I", 0)

    # 2. Layer Info Section
    layer_records = bytearray()
    channel_blobs = bytearray()
    for name, img, left, top in layers:
        rgba = np.array(img.convert("RGBA"), dtype=np.uint8)
        lh, lw = rgba.shape[0], rgba.shape[1]
        bottom = top + lh
        right = left + lw

        # 4 channels: Alpha (-1), R (0), G (1), B (2), raw compression=0
        ch_order = ((-1, 3), (0, 0), (1, 1), (2, 2))
        ch_headers = bytearray()
        for ch_id, ch_idx in ch_order:
            plane = rgba[:, :, ch_idx].tobytes()
            ch_data = struct.pack(">H", 0) + plane
            # PSB channel length is 8-byte unsigned int
            ch_headers += struct.pack(">hQ", ch_id, len(ch_data))
            channel_blobs += ch_data

        layer_records += struct.pack(">iiiiH", top, left, bottom, right, 4)
        layer_records += ch_headers
        # Blend mode signature '8BIM', key 'norm', opacity=255, clipping=0, flags=0, filler=0
        layer_records += struct.pack(">4s4sBBBB", b"8BIM", b"norm", 255, 0, 0, 0)

        # Extra data: mask(0), blending ranges(0), Pascal name (padded to multiple of 4)
        name_bytes = name.encode("ascii", errors="replace")[:255]
        pascal = bytes([len(name_bytes)]) + name_bytes
        while len(pascal) % 4 != 0:
            pascal += b"\x00"
        extra = struct.pack(">II", 0, 0) + pascal
        layer_records += struct.pack(">I", len(extra)) + extra

    layer_info_body = struct.pack(">h", len(layers)) + bytes(layer_records) + bytes(channel_blobs)
    if len(layer_info_body) % 4 != 0:
        layer_info_body += b"\x00" * (4 - (len(layer_info_body) % 4))
    # PSB uses 8-byte length for Layer Info and Layer & Mask section
    layer_info = struct.pack(">Q", len(layer_info_body)) + layer_info_body
    global_mask = struct.pack(">I", 0)
    layer_and_mask_body = layer_info + global_mask
    layer_and_mask = struct.pack(">Q", len(layer_and_mask_body)) + layer_and_mask_body

    # 3. Merged Composite Image Data (compression=0, planar R, G, B, A)
    merged = np.array(merged_preview.convert("RGBA").resize((canvas_w, canvas_h), Image.Resampling.LANCZOS), dtype=np.uint8)
    image_data = bytearray(struct.pack(">H", 0))
    for ch_idx in (0, 1, 2, 3):
        image_data += merged[:, :, ch_idx].tobytes()

    out_path.parent.mkdir(parents=True, exist_ok=True)
    out_path.write_bytes(header + color_mode + image_resources + layer_and_mask + bytes(image_data))


def catmull_rom_eval(times: list[float], values: list[float], t: float, loop: bool) -> float:
    """C1 连续平滑插值（与 Unity 30fps 平滑 Hermite 关键帧曲线一致）。"""
    n = len(times)
    if n == 0:
        return 0.0
    if n == 1:
        return values[0]
    if t <= times[0]:
        return values[0]
    if t >= times[-1]:
        return values[-1]
    # 定位段 [i, i+1]
    i = 0
    for k in range(n - 1):
        if times[k] <= t <= times[k + 1]:
            i = k
            break
    t0, t1 = times[i], times[i + 1]
    u = (t - t0) / max(1e-6, t1 - t0)

    def val_at(idx: int) -> float:
        if loop:
            return values[idx % (n - 1)]
        return values[max(0, min(n - 1, idx))]

    p0 = val_at(i - 1)
    p1 = val_at(i)
    p2 = val_at(i + 1)
    p3 = val_at(i + 2)
    u2 = u * u
    u3 = u2 * u
    return 0.5 * (
        (2.0 * p1)
        + (-p0 + p2) * u
        + (2.0 * p0 - 5.0 * p1 + 4.0 * p2 - p3) * u2
        + (-p0 + 3.0 * p1 - 3.0 * p2 + p3) * u3
    )


def evaluate_bone_world_transforms(
    layout: dict,
    pelvis_offset: tuple[float, float] = (0.0, 0.0),
    rot_deltas: dict[str, float] | None = None,
    bone_pos_offsets: dict[str, tuple[float, float]] | None = None,
) -> dict[str, tuple[float, float, float]]:
    """前向运动学计算每根骨骼的 (world_x, world_y_down, world_angle_ccw_deg)。"""
    rot_deltas = rot_deltas or {}
    bone_pos_offsets = bone_pos_offsets or {}
    bones_by_name = {b["name"]: b for b in layout["bones"]}
    result: dict[str, tuple[float, float, float]] = {}

    for b in layout["bones"]:
        name = b["name"]
        parent = b["parent"]
        bx, by = float(b["pos"][0]), float(b["pos"][1])
        delta_deg = float(rot_deltas.get(name, 0.0))
        if parent is None:
            result[name] = (bx, by, delta_deg)
            continue
        px, py, pang = result[parent]
        pbx, pby = float(bones_by_name[parent]["pos"][0]), float(bones_by_name[parent]["pos"][1])
        lx = bx - pbx
        ly = by - pby
        if name == "Bone_Pelvis":
            lx += pelvis_offset[0]
            ly -= pelvis_offset[1]  # pelvisPos[1] 向上为正，像素坐标向下为正
        if name in bone_pos_offsets:
            lx += bone_pos_offsets[name][0]
            ly -= bone_pos_offsets[name][1]
        rad = math.radians(-pang)  # 像素坐标系 Y 向下，CCW 逆时针为 -rad
        rx = lx * math.cos(rad) - ly * math.sin(rad)
        ry = lx * math.sin(rad) + ly * math.cos(rad)
        result[name] = (px + rx, py + ry, pang + delta_deg)
    return result


def deform_leg_two_bone(
    image: Image.Image,
    pivot_norm: tuple[float, float],
    knee_deg: float,
    knee_norm_y: float = BIPED_KNEE_NORM_Y,
    blend_half: float = BIPED_KNEE_BLEND_HALF,
) -> tuple[Image.Image, tuple[float, float]]:
    """5×11 网格双骨线性蒙皮（大腿+小腿屈膝），与 Unity SpriteSkin 屈膝变形 1:1 对齐。"""
    w, h = image.size
    hip_px = (pivot_norm[0] * w, (1.0 - pivot_norm[1]) * h)
    if abs(knee_deg) < 0.1 or w < 4 or h < 4:
        return image, hip_px
    rgba = np.array(image.convert("RGBA"), dtype=np.uint8)
    pad = max(w, h)
    out_w, out_h = w + pad * 2, h + pad * 2
    kx, ky = pivot_norm[0] * w, (1.0 - knee_norm_y) * h
    cols, rows = 5, 11
    rad = math.radians(-knee_deg)
    cos_a, sin_a = math.cos(rad), math.sin(rad)
    src_pts, dst_pts = [], []
    for r in range(rows):
        v = r / (rows - 1)
        y_px = (1.0 - v) * h
        u = float(np.clip((knee_norm_y + blend_half - v) / (2.0 * blend_half), 0.0, 1.0))
        w1 = u * u * (3.0 - 2.0 * u)
        w0 = 1.0 - w1
        for c in range(cols):
            x_px = (c / (cols - 1)) * w
            dx, dy = x_px - kx, y_px - ky
            rx = kx + dx * cos_a - dy * sin_a
            ry = ky + dx * sin_a + dy * cos_a
            src_pts.append((x_px, y_px))
            dst_pts.append((w0 * x_px + w1 * rx + pad, w0 * y_px + w1 * ry + pad))
    canvas = np.zeros((out_h, out_w, 4), dtype=np.uint8)
    for r in range(rows - 1):
        for c in range(cols - 1):
            i00, i10, i01, i11 = r * cols + c, r * cols + c + 1, (r + 1) * cols + c, (r + 1) * cols + c + 1
            for tri in ((i00, i10, i11), (i00, i11, i01)):
                s_tri = np.float32([src_pts[tri[0]], src_pts[tri[1]], src_pts[tri[2]]])
                d_tri = np.float32([dst_pts[tri[0]], dst_pts[tri[1]], dst_pts[tri[2]]])
                x0 = max(0, int(math.floor(d_tri[:, 0].min())))
                y0 = max(0, int(math.floor(d_tri[:, 1].min())))
                x1 = min(out_w, int(math.ceil(d_tri[:, 0].max())) + 1)
                y1 = min(out_h, int(math.ceil(d_tri[:, 1].max())) + 1)
                if x1 <= x0 or y1 <= y0:
                    continue
                d_local = d_tri - np.float32([x0, y0])
                M = cv2.getAffineTransform(s_tri, d_local)
                warped = cv2.warpAffine(rgba, M, (x1 - x0, y1 - y0), flags=cv2.INTER_LINEAR, borderMode=cv2.BORDER_CONSTANT, borderValue=(0, 0, 0, 0))
                mask = np.zeros((y1 - y0, x1 - x0), dtype=np.uint8)
                cv2.fillConvexPoly(mask, np.int32(np.round(d_local)), 255)
                roi = canvas[y0:y1, x0:x1]
                sel = (mask > 0) & (warped[:, :, 3] > roi[:, :, 3])
                roi[sel] = warped[sel]
    ys, xs = np.where(canvas[:, :, 3] > 4)
    if xs.size == 0:
        return image, hip_px
    cx0, cy0 = max(0, int(xs.min()) - 2), max(0, int(ys.min()) - 2)
    cx1, cy1 = min(out_w, int(xs.max()) + 3), min(out_h, int(ys.max()) + 3)
    return Image.fromarray(canvas[cy0:cy1, cx0:cx1], mode="RGBA"), (pad + hip_px[0] - cx0, pad + hip_px[1] - cy0)


def deform_soft_chain_three_bone(
    image: Image.Image,
    pivot_norm: tuple[float, float],
    mid_deg: float,
    tip_deg: float,
) -> tuple[Image.Image, tuple[float, float]]:
    """7×13 网格 3 骨链式行波蒙皮（SkinBone_WaveBase -> Mid -> Tip），与 Unity SpriteSkin 1:1 对齐。"""
    w, h = image.size
    px_n, py_n = float(pivot_norm[0]), float(pivot_norm[1])
    p0 = (px_n * w, (1.0 - py_n) * h)
    if (abs(mid_deg) < 0.05 and abs(tip_deg) < 0.05) or w < 4 or h < 4:
        return image, p0
    rgba = np.array(image.convert("RGBA"), dtype=np.uint8)
    pad = max(w, h)
    out_w, out_h = w + pad * 2, h + pad * 2

    # PIL Y 向下空间下，终点 ((1 - px)*w, 0.90*h) 等价于 Unity Y 向上 ((1 - px)*w, 0.10*h)
    dx = (1.0 - px_n) * w - p0[0]
    dy = 0.90 * h - p0[1]
    if dx * dx + dy * dy < 16.0:
        dx, dy = 0.0, 0.80 * h
    len_sq = max(16.0, dx * dx + dy * dy)

    b1_x, b1_y = p0[0] + 0.45 * dx, p0[1] + 0.45 * dy
    b2_x, b2_y = p0[0] + 0.78 * dx, p0[1] + 0.78 * dy

    rad1 = math.radians(-mid_deg)
    cos1, sin1 = math.cos(rad1), math.sin(rad1)
    # 骨 2 中心先绕骨 1 旋转
    v12x, v12y = b2_x - b1_x, b2_y - b1_y
    b2w_x = b1_x + v12x * cos1 - v12y * sin1
    b2w_y = b1_y + v12x * sin1 + v12y * cos1

    rad2 = math.radians(-(mid_deg + tip_deg))
    cos2, sin2 = math.cos(rad2), math.sin(rad2)

    cols, rows = 7, 13
    src_pts, dst_pts = [], []
    for r in range(rows):
        y_px = (r / (rows - 1)) * h
        for c in range(cols):
            x_px = (c / (cols - 1)) * w
            s = ((x_px - p0[0]) * dx + (y_px - p0[1]) * dy) / len_sq
            if s <= 0.12:
                w0, w1, w2 = 1.0, 0.0, 0.0
            elif s < 0.45:
                u = (s - 0.12) / (0.45 - 0.12)
                t = u * u * (3.0 - 2.0 * u)
                w0, w1, w2 = 1.0 - t, t, 0.0
            elif s < 0.82:
                u = (s - 0.45) / (0.82 - 0.45)
                t = u * u * (3.0 - 2.0 * u)
                w0, w1, w2 = 0.0, 1.0 - t, t
            else:
                w0, w1, w2 = 0.0, 0.0, 1.0

            p1x = b1_x + (x_px - b1_x) * cos1 - (y_px - b1_y) * sin1
            p1y = b1_y + (x_px - b1_x) * sin1 + (y_px - b1_y) * cos1
            p2x = b2w_x + (x_px - b2_x) * cos2 - (y_px - b2_y) * sin2
            p2y = b2w_y + (x_px - b2_x) * sin2 + (y_px - b2_y) * cos2

            src_pts.append((x_px, y_px))
            dst_pts.append((
                w0 * x_px + w1 * p1x + w2 * p2x + pad,
                w0 * y_px + w1 * p1y + w2 * p2y + pad,
            ))

    canvas = np.zeros((out_h, out_w, 4), dtype=np.uint8)
    for r in range(rows - 1):
        for c in range(cols - 1):
            i00, i10, i01, i11 = r * cols + c, r * cols + c + 1, (r + 1) * cols + c, (r + 1) * cols + c + 1
            for tri in ((i00, i10, i11), (i00, i11, i01)):
                s_tri = np.float32([src_pts[tri[0]], src_pts[tri[1]], src_pts[tri[2]]])
                d_tri = np.float32([dst_pts[tri[0]], dst_pts[tri[1]], dst_pts[tri[2]]])
                x0 = max(0, int(math.floor(d_tri[:, 0].min())))
                y0 = max(0, int(math.floor(d_tri[:, 1].min())))
                x1 = min(out_w, int(math.ceil(d_tri[:, 0].max())) + 1)
                y1 = min(out_h, int(math.ceil(d_tri[:, 1].max())) + 1)
                if x1 <= x0 or y1 <= y0:
                    continue
                d_local = d_tri - np.float32([x0, y0])
                M = cv2.getAffineTransform(s_tri, d_local)
                warped = cv2.warpAffine(rgba, M, (x1 - x0, y1 - y0), flags=cv2.INTER_LINEAR, borderMode=cv2.BORDER_CONSTANT, borderValue=(0, 0, 0, 0))
                mask = np.zeros((y1 - y0, x1 - x0), dtype=np.uint8)
                cv2.fillConvexPoly(mask, np.int32(np.round(d_local)), 255)
                roi = canvas[y0:y1, x0:x1]
                sel = (mask > 0) & (warped[:, :, 3] > roi[:, :, 3])
                roi[sel] = warped[sel]
    ys, xs = np.where(canvas[:, :, 3] > 4)
    if xs.size == 0:
        return image, p0
    cx0, cy0 = max(0, int(xs.min()) - 2), max(0, int(ys.min()) - 2)
    cx1, cy1 = min(out_w, int(xs.max()) + 3), min(out_h, int(ys.max()) + 3)
    return Image.fromarray(canvas[cy0:cy1, cx0:cx1], mode="RGBA"), (pad + p0[0] - cx0, pad + p0[1] - cy0)


def render_rig_frame(
    layout: dict,
    part_images: dict[str, Image.Image],
    pelvis_offset: tuple[float, float] = (0.0, 0.0),
    rot_deltas: dict[str, float] | None = None,
    expression: str = "Normal",
    draw_skeleton_overlay: bool = False,
    bg_color: tuple[int, int, int, int] = (0, 0, 0, 0),
    bone_pos_offsets: dict[str, tuple[float, float]] | None = None,
    bone_scales: dict[str, tuple[float, float]] | None = None,
    sprite_swaps: dict[str, str] | None = None,
) -> tuple[Image.Image, list[tuple[str, Image.Image, int, int]]]:
    """按严格骨骼层级与排序绘制 1 帧，同时返回每层在画布中的放置坐标（供导出多层 PSB）。"""
    size = int(layout["canvasSize"])
    canvas = Image.new("RGBA", (size, size), bg_color)
    world_bones = evaluate_bone_world_transforms(layout, pelvis_offset, rot_deltas, bone_pos_offsets)
    psb_layers: list[tuple[str, Image.Image, int, int]] = []
    rot_deltas = rot_deltas or {}
    bone_scales = bone_scales or {}
    sprite_swaps = sprite_swaps or {}

    sorted_parts = sorted(layout["parts"], key=lambda p: p["order"])
    swaps = layout.get("expressionSwaps", {})
    for p in sorted_parts:
        pid = p["id"]
        sprite_key = pid
        if pid in sprite_swaps and sprite_swaps[pid] in part_images:
            sprite_key = sprite_swaps[pid]
        elif pid in swaps:
            entries = swaps[pid].get("entries", {})
            candidate = entries.get(expression)
            if candidate and candidate in part_images:
                sprite_key = candidate
        src = part_images.get(sprite_key)
        if src is None:
            continue
        bx, by, bang = world_bones[p["bone"]]
        angle_ccw = bang + float(p["restAngle"])
        # 按部件目标高度等比缩放；spriteSwaps 变体图已按 Unity PPU 实像素落盘，保持 1:1 比例与 Unity 一致
        is_sprite_swap = (pid in sprite_swaps and sprite_key == sprite_swaps[pid] and sprite_key != pid)
        target_h = float(src.height) if is_sprite_swap else float(p["targetHeight"])
        scale = target_h / max(1.0, float(src.height))
        bsx, bsy = bone_scales.get(p["bone"], (1.0, 1.0))
        sw = max(1, int(round(src.width * scale * bsx)))
        sh = max(1, int(round(src.height * scale * bsy)))
        scaled = src.resize((sw, sh), Image.Resampling.LANCZOS)

        px_norm, py_norm_bottom = float(p["pivot"][0]), float(p["pivot"][1])
        knee_key = "Bone_LegFrontKnee" if pid == "leg_front" else ("Bone_LegBackKnee" if pid == "leg_back" else None)
        soft_pair = SOFT_WAVE_BONE_PAIRS.get(pid)
        if knee_key and abs(float(rot_deltas.get(knee_key, 0.0))) >= 0.1:
            scaled, (piv_x, piv_y) = deform_leg_two_bone(scaled, (px_norm, py_norm_bottom), float(rot_deltas[knee_key]))
            sw, sh = scaled.size
        elif soft_pair and (abs(float(rot_deltas.get(soft_pair[0], 0.0))) >= 0.05 or abs(float(rot_deltas.get(soft_pair[1], 0.0))) >= 0.05):
            scaled, (piv_x, piv_y) = deform_soft_chain_three_bone(
                scaled,
                (px_norm, py_norm_bottom),
                float(rot_deltas.get(soft_pair[0], 0.0)),
                float(rot_deltas.get(soft_pair[1], 0.0)),
            )
            sw, sh = scaled.size
        else:
            # pivot 在 scaled 图像中的像素坐标（左上为原点）
            piv_x = px_norm * sw
            piv_y = (1.0 - py_norm_bottom) * sh

        # 部件局部偏移随父骨旋转
        off_x, off_y = float(p["offset"][0]), float(p["offset"][1])
        rad_b = math.radians(-bang)
        wx = bx + off_x * math.cos(rad_b) - off_y * math.sin(rad_b)
        wy = by + off_x * math.sin(rad_b) + off_y * math.cos(rad_b)

        # 使用扩大画布绕 pivot 旋转，确保 0 裁切
        pad = max(sw, sh) + 16
        temp = Image.new("RGBA", (sw + pad * 2, sh + pad * 2), (0, 0, 0, 0))
        temp.alpha_composite(scaled, dest=(pad, pad))
        center_in_temp = (pad + piv_x, pad + piv_y)
        rotated = temp.rotate(angle_ccw, resample=Image.Resampling.BICUBIC, center=center_in_temp)
        cropped_arr = np.array(rotated, dtype=np.uint8)
        ys, xs = np.where(cropped_arr[:, :, 3] > 4)
        if xs.size == 0:
            continue
        cx0, cy0, cx1, cy1 = int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1
        tight = Image.fromarray(cropped_arr[cy0:cy1, cx0:cx1], mode="RGBA")
        dest_x = int(round(wx - (center_in_temp[0] - cx0)))
        dest_y = int(round(wy - (center_in_temp[1] - cy0)))
        canvas.alpha_composite(tight, dest=(dest_x, dest_y))
        psb_layers.append((f"{p['order']:02d}_{pid}", tight, dest_x, dest_y))

    if draw_skeleton_overlay:
        draw = ImageDraw.Draw(canvas)
        ground_y = int(round(layout["feetGroundY"]))
        draw.line([(64, ground_y), (size - 64, ground_y)], fill=(220, 60, 40, 200), width=2)
        for b in layout["bones"]:
            x, y, _ = world_bones[b["name"]]
            if b["parent"]:
                px, py, _ = world_bones[b["parent"]]
                draw.line([(px, py), (x, y)], fill=(40, 230, 140, 230), width=3)
            r = 7 if b["name"] in ("Root", "Bone_Pelvis", "Bone_Head") else 5
            draw.ellipse([x - r, y - r, x + r, y + r], fill=(255, 220, 40, 255), outline=(25, 25, 25, 255), width=2)
    return canvas, psb_layers


def render_30fps_clip_gif(
    layout: dict,
    part_images: dict[str, Image.Image],
    clip_name: str,
    clip_spec: dict,
    out_gif: Path,
    preview_size: int = 384,
) -> list[Image.Image]:
    fps = int(clip_spec["fps"])
    duration = float(clip_spec["durationSec"])
    loop = bool(clip_spec["loop"])
    kfs = clip_spec["keyframes"]
    times = [float(k["t"]) for k in kfs]
    bone_names = list(dict.fromkeys(bn for k in kfs for bn in (k.get("rot") or {}).keys()))

    frame_count = max(2, int(round(duration * fps)))
    sample_times = [duration * (i / frame_count) for i in range(frame_count)] if loop else [
        duration * (i / max(1, frame_count - 1)) for i in range(frame_count)
    ]

    gif_frames: list[Image.Image] = []
    rgba_frames: list[Image.Image] = []
    bg = (234, 227, 214, 255)
    # 预缩放至 preview_size 渲染 GIF，速度提升 ~6 倍且观感完全一致
    scale_ratio = preview_size / float(layout["canvasSize"])
    small_layout = json.loads(json.dumps(layout))
    small_layout["canvasSize"] = preview_size
    small_layout["feetGroundY"] *= scale_ratio
    small_layout["rootX"] *= scale_ratio
    for b in small_layout["bones"]:
        b["pos"] = [b["pos"][0] * scale_ratio, b["pos"][1] * scale_ratio]
        b["length"] *= scale_ratio
    for p in small_layout["parts"]:
        p["targetHeight"] *= scale_ratio
        p["offset"] = [p["offset"][0] * scale_ratio, p["offset"][1] * scale_ratio]

    pos_bone_names = sorted({bn for k in kfs for bn in (k.get("bonePos") or {}).keys()})
    scale_bone_names = sorted({bn for k in kfs for bn in (k.get("boneScale") or {}).keys()})
    for idx, t in enumerate(sample_times):
        px = catmull_rom_eval(times, [float(k["pelvisPos"][0]) for k in kfs], t, loop) * scale_ratio
        py = catmull_rom_eval(times, [float(k["pelvisPos"][1]) for k in kfs], t, loop) * scale_ratio
        bpos = {
            bn: (
                catmull_rom_eval(times, [float((k.get("bonePos") or {}).get(bn, [0.0, 0.0])[0]) for k in kfs], t, loop) * scale_ratio,
                catmull_rom_eval(times, [float((k.get("bonePos") or {}).get(bn, [0.0, 0.0])[1]) for k in kfs], t, loop) * scale_ratio,
            )
            for bn in pos_bone_names
        }
        bscales = {
            bn: (
                max(0.25, catmull_rom_eval(times, [float((k.get("boneScale") or {}).get(bn, [1.0, 1.0])[0]) for k in kfs], t, loop)),
                max(0.25, catmull_rom_eval(times, [float((k.get("boneScale") or {}).get(bn, [1.0, 1.0])[1]) for k in kfs], t, loop)),
            )
            for bn in scale_bone_names
        }
        rots = {bn: catmull_rom_eval(times, [float((k.get("rot") or {}).get(bn, 0.0)) for k in kfs], t, loop) for bn in bone_names}
        # Evaluate step-wise SpriteSwap slot assignments at time t
        active_swaps: dict[str, str] = {}
        for k in kfs:
            if float(k["t"]) <= t + 1e-5 and k.get("spriteSwaps"):
                for pid, sp_id in k["spriteSwaps"].items():
                    active_swaps[pid] = sp_id
        expr = clip_spec.get("expression", "Normal")
        if clip_name == "hit" and (idx == 0 or idx == len(sample_times) - 1):
            expr = "Normal"
        frame_img, _ = render_rig_frame(
            small_layout,
            part_images,
            (px, py),
            rots,
            expression=expr,
            bg_color=bg,
            bone_pos_offsets=bpos,
            bone_scales=bscales,
            sprite_swaps=active_swaps,
        )
        rgba_frames.append(frame_img)
        gif_frames.append(frame_img.convert("P", palette=Image.Palette.ADAPTIVE))

    out_gif.parent.mkdir(parents=True, exist_ok=True)
    frame_ms = max(20, int(round(1000.0 / fps)))
    gif_frames[0].save(
        out_gif,
        save_all=True,
        append_images=gif_frames[1:],
        duration=frame_ms,
        loop=0,
        optimize=False,
    )
    return rgba_frames


def write_unity_meta(path: Path, project_root: Path, is_sprite: bool = False, pivot: tuple[float, float] = (0.5, 0.5), ppu: float = 104.0) -> None:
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
    elif path.suffix.lower() == ".png" and is_sprite:
        body = (
            "TextureImporter:\n  externalObjects: {}\n  serializedVersion: 13\n"
            "  mipmaps:\n    enableMipMap: 0\n    sRGBTexture: 1\n"
            "  isReadable: 0\n  textureType: 8\n  textureShape: 1\n"
            "  singleChannelComponent: 0\n  maxTextureSize: 1024\n"
            "  textureSettings:\n    serializedVersion: 2\n"
            "    filterMode: 1\n    aniso: 1\n    mipBias: 0\n    wrapU: 1\n    wrapV: 1\n    wrapW: 1\n"
            "  alphaUsage: 1\n  alphaIsTransparency: 1\n  nPOTScale: 0\n"
            "  spriteMode: 1\n"
            f"  spritePixelsToUnits: {ppu}\n"
            "  spriteBorder: {x: 0, y: 0, z: 0, w: 0}\n"
            f"  spritePivot: {{x: {pivot[0]:.4f}, y: {pivot[1]:.4f}}}\n"
            "  spriteExtrude: 1\n  spriteMeshType: 1\n  alignment: 9\n"
            "  userData: unity-2d-rig-v1\n  assetBundleName: \n  assetBundleVariant: \n"
        )
    else:
        body = "TextScriptImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n"
    target.write_text(f"fileFormatVersion: 2\nguid: {guid}\n{body}", encoding="utf-8")


def load_rig_profile(profile_path: Path | None = None) -> dict:
    """加载角色 2D 骨骼拆件配置；未指定时回退至默认 01_ice_sword_girl 模板保持完全向后兼容。"""
    if profile_path is None:
        return {
            "characterId": "01_ice_sword_girl",
            "psbFilename": "01_ice_sword_girl_rig.psb",
            "sheetAGrid": [list(item) for item in SHEET_A_GRID],
            "sheetBGrid": [list(item) for item in SHEET_B_GRID],
            "weaponsCellNames": ["weapon_ice_sword", "prop_talisman"],
            "layout": json.loads(json.dumps(DEFAULT_RIG_LAYOUT)),
            "clips": json.loads(json.dumps(DEFAULT_30FPS_CLIPS)),
        }
    data = json.loads(profile_path.read_text(encoding="utf-8"))
    char_id = str(data["characterId"])
    data.setdefault("psbFilename", f"{char_id}_rig.psb")
    data.setdefault("weaponsCellNames", ["weapon_ice_sword", "prop_talisman"])
    return data


def _paste_character_with_shadow(
    bg_rgba: Image.Image,
    char_tight: Image.Image,
    feet_x: int,
    feet_y: int,
    target_height: int,
    flip_x: bool = False,
) -> None:
    """将拼装角色按真实比例与暖棕接地投影合成到游戏场景中，用于视角/贴地/画风融合肉眼质检。"""
    sprite = char_tight.transpose(Image.Transpose.FLIP_LEFT_RIGHT) if flip_x else char_tight
    scale = target_height / max(1.0, float(sprite.height))
    sw = max(1, int(round(sprite.width * scale)))
    sh = max(1, int(round(sprite.height * scale)))
    resized = sprite.resize((sw, sh), Image.Resampling.LANCZOS)

    # 暖棕柔和接地椭圆影（对齐 BattleUnitView.cs 的 Color(0.16, 0.12, 0.08, 0.60)）
    shadow_w = max(32, int(round(sw * 0.62)))
    shadow_h = max(14, int(round(target_height * 0.15)))
    shadow_layer = Image.new("RGBA", (shadow_w + 24, shadow_h + 24), (0, 0, 0, 0))
    sdraw = ImageDraw.Draw(shadow_layer)
    sdraw.ellipse([12, 12, 12 + shadow_w, 12 + shadow_h], fill=(41, 31, 20, 156))
    shadow_layer = shadow_layer.filter(ImageFilter.GaussianBlur(radius=4))
    bg_rgba.alpha_composite(
        shadow_layer,
        dest=(feet_x - shadow_layer.width // 2, feet_y - shadow_layer.height // 2),
    )

    dest_x = feet_x - sw // 2
    dest_y = feet_y - sh + max(4, int(round(target_height * 0.03)))
    bg_rgba.alpha_composite(resized, dest=(dest_x, dest_y))


def render_scene_composites(
    character_id: str,
    assembled_rgba: Image.Image,
    previews_dir: Path,
    tianyong_bg: Path | None = None,
    battle_bg: Path | None = None,
) -> list[str]:
    """可选：将拼装成品直接叠入天墉城广场与 5v5 战斗台截图，核验贴地感、2.5D 透视与画风融合。"""
    tight = crop_tight_rgba(assembled_rgba, pad=4)
    outputs: list[str] = []

    if tianyong_bg is not None and tianyong_bg.is_file():
        bg = Image.open(tianyong_bg).convert("RGBA")
        bw, bh = bg.size
        # 放置在天墉城中心广场青石地砖空位，匹配大世界角色比例
        _paste_character_with_shadow(bg, tight, int(bw * 0.44), int(bh * 0.60), int(bh * 0.185), flip_x=False)
        _paste_character_with_shadow(bg, tight, int(bw * 0.56), int(bh * 0.63), int(bh * 0.195), flip_x=True)
        # 裁切中心 1280x720 广场特写区便于清晰对照
        cx0 = max(0, (bw - 1280) // 2)
        cy0 = max(0, int(bh * 0.14))
        crop_box = (cx0, cy0, min(bw, cx0 + 1280), min(bh, cy0 + 720))
        view = bg.crop(crop_box)
        draw = ImageDraw.Draw(view)
        draw.rectangle([16, 16, 510, 48], fill=(28, 22, 18, 205))
        draw.text((26, 25), f"Tianyong Plaza QA | {character_id} (2.5D 3/4 SE + SW Mirror)", fill=(252, 244, 226, 255))
        out_path = previews_dir / "tianyong_scene_preview.png"
        view.save(out_path, format="PNG", optimize=True)
        outputs.append(str(out_path))

    if battle_bg is not None and battle_bg.is_file():
        bg = Image.open(battle_bg).convert("RGBA")
        bw, bh = bg.size
        # 放置在战斗台中央开阔空位（左前 SE + 右前 SW 镜像），同比例直观对比周围老角色与灵宠
        _paste_character_with_shadow(bg, tight, int(bw * 0.41), int(bh * 0.72), int(bh * 0.215), flip_x=False)
        _paste_character_with_shadow(bg, tight, int(bw * 0.58), int(bh * 0.44), int(bh * 0.205), flip_x=True)
        draw = ImageDraw.Draw(bg)
        draw.rectangle([16, 16, 520, 48], fill=(28, 22, 18, 205))
        draw.text((26, 25), f"5v5 Battle Arena QA | {character_id} (3/4 SE Front + SW Mirror)", fill=(252, 244, 226, 255))
        out_path = previews_dir / "battle_arena_preview.png"
        bg.save(out_path, format="PNG", optimize=True)
        outputs.append(str(out_path))

    return outputs


def build_rig_package(
    source_root: Path | None,
    sheet_a: Path,
    sheet_b: Path,
    output_dir: Path,
    unity_project_root: Path | None = None,
    profile_path: Path | None = None,
    profile: dict | None = None,
    tianyong_bg: Path | None = None,
    battle_bg: Path | None = None,
    unity_art_subdir: str = "Characters/2DRig",
) -> dict:
    prof = json.loads(json.dumps(profile)) if profile is not None else load_rig_profile(profile_path)
    character_id = str(prof["characterId"])
    psb_filename = str(prof.get("psbFilename", f"{character_id}_rig.psb"))
    sheet_a_grid = prof["sheetAGrid"]
    sheet_b_grid = prof["sheetBGrid"]
    weapons_cell_names = tuple(prof.get("weaponsCellNames", ["weapon_ice_sword", "prop_talisman"]))
    layout = json.loads(json.dumps(prof["layout"]))
    clips = json.loads(json.dumps(prof["clips"]))

    output_dir.mkdir(parents=True, exist_ok=True)
    parts_dir = output_dir / "parts"
    parts_dir.mkdir(parents=True, exist_ok=True)
    previews_dir = output_dir / "previews"
    previews_dir.mkdir(parents=True, exist_ok=True)

    # 1. 可选：提取原序列帧运动学规格
    kinematics = (
        extract_source_kinematics(source_root)
        if source_root is not None and (source_root / "animation-timing.json").is_file()
        else {}
    )
    if kinematics:
        (output_dir / "rig_motion_spec.json").write_text(json.dumps(kinematics, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    # 2. 切分并清洗全部 13 个部件（Sheet A: 6 件, Sheet B: 7 件）
    parts = {}
    parts.update(extract_grid_cells(sheet_a, sheet_a_grid, weapons_cell_names=weapons_cell_names))
    parts.update(extract_grid_cells(sheet_b, sheet_b_grid, weapons_cell_names=weapons_cell_names))

    # 建立表情替换件到主件的继承映射（如 head_hit -> head_normal），确保尺寸与枢轴 100% 对齐
    part_meta_by_id = {p["id"]: p for p in layout["parts"]}
    swap_parent_by_alt: dict[str, str] = {}
    for base_id, swap_spec in layout.get("expressionSwaps", {}).items():
        for alt_id in swap_spec.get("entries", {}).values():
            if alt_id != base_id:
                swap_parent_by_alt[alt_id] = base_id

    normalized_parts: dict[str, Image.Image] = {}
    part_records = []

    for pid, img in sorted(parts.items()):
        cfg = part_meta_by_id.get(pid)
        if cfg is None and pid in swap_parent_by_alt:
            cfg = part_meta_by_id.get(swap_parent_by_alt[pid])
        target_h = float(cfg["targetHeight"]) if cfg else float(img.height)
        if cfg and cfg.get("flipX"):
            img = img.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
        scale = target_h / max(1.0, float(img.height))
        nw = max(1, int(round(img.width * scale)))
        nh = max(1, int(round(img.height * scale)))
        norm_img = despeckle_rgba(clean_alpha_and_defringe(img.resize((nw, nh), Image.Resampling.LANCZOS)))
        normalized_parts[pid] = norm_img
        out_png = parts_dir / f"{pid}.png"
        norm_img.save(out_png, format="PNG", optimize=True)
        pivot = cfg["pivot"] if cfg else [0.5, 0.5]
        part_records.append({
            "id": pid,
            "file": f"parts/{pid}.png",
            "width": nw,
            "height": nh,
            "pivot": pivot,
            "sha256": hashlib.sha256(out_png.read_bytes()).hexdigest(),
        })

    # 3. 拼装自然站姿并导出标准多层 .psb + 骨骼质检图
    assembled_rgba, psb_layers = render_rig_frame(layout, normalized_parts, bg_color=(0, 0, 0, 0))
    assembled_rgba.save(previews_dir / "assembled_neutral.png", format="PNG", optimize=True)
    # 将所有非默认表情层写入 PSB 顶部，方便 Photoshop / Unity 2D PSD Importer 一次导入
    for base_id, swap_spec in layout.get("expressionSwaps", {}).items():
        base_cfg = part_meta_by_id.get(base_id)
        base_order = int(base_cfg["order"]) if base_cfg else 70
        for expr_label, alt_id in swap_spec.get("entries", {}).items():
            if alt_id == base_id or alt_id not in normalized_parts:
                continue
            _, alt_layers = render_rig_frame(layout, normalized_parts, expression=expr_label, bg_color=(0, 0, 0, 0))
            for lname, limg, lx, ly in alt_layers:
                if lname.endswith(f"_{base_id}"):
                    psb_layers.append((f"{base_order + 1:02d}_{alt_id}", limg, lx, ly))
                    break

    psb_path = output_dir / psb_filename
    write_multilayer_psb(psb_path, layout["canvasSize"], layout["canvasSize"], psb_layers, assembled_rgba)

    debug_img, _ = render_rig_frame(layout, normalized_parts, draw_skeleton_overlay=True, bg_color=(234, 227, 214, 255))
    debug_img.save(previews_dir / "assembled_rig_debug.png", format="PNG", optimize=True)

    # 4. 渲染 5 套 30fps 流畅骨骼动画预演 GIF + 关键帧横向对比图
    strip_rows = []
    for clip_name, clip_spec in clips.items():
        frames = render_30fps_clip_gif(layout, normalized_parts, clip_name, clip_spec, previews_dir / f"{clip_name}_30fps.gif", preview_size=320)
        # 每段动作等间距抽 6 帧拼成 30fps 运动轨迹审阅条
        picks = [frames[min(len(frames) - 1, int(round(i * (len(frames) - 1) / 5.0)))] for i in range(6)]
        strip_rows.append((clip_name, picks))

    tile = 240
    strip_img = Image.new("RGBA", (tile * 6, tile * len(strip_rows)), (234, 227, 214, 255))
    sdraw = ImageDraw.Draw(strip_img)
    for r_idx, (cname, picks) in enumerate(strip_rows):
        for c_idx, frm in enumerate(picks):
            ox, oy = c_idx * tile, r_idx * tile
            strip_img.alpha_composite(frm.resize((tile, tile), Image.Resampling.LANCZOS), dest=(ox, oy))
            label = f"{cname} 30fps #{c_idx + 1}/6"
            sdraw.rectangle([ox + 4, oy + 4, ox + 148, oy + 22], fill=(28, 22, 18, 190))
            sdraw.text((ox + 8, oy + 7), label, fill=(252, 244, 226, 255))
    strip_img.save(previews_dir / "motion_30fps_strip.png", format="PNG", optimize=True)

    # 4.5 可选：生成实景贴地融合质检图（天墉城 + 5v5 战斗台）
    scene_previews = render_scene_composites(
        character_id=character_id,
        assembled_rgba=assembled_rgba,
        previews_dir=previews_dir,
        tianyong_bg=tianyong_bg,
        battle_bg=battle_bg,
    )

    # 5. 输出完整 rig_blueprint.json（供 Unity C# 编辑器一键构建 Prefab + SpriteLibrary + 30fps AnimationClips）
    blueprint = {
        "schemaVersion": 1,
        "characterId": character_id,
        "targetFps": 30,
        "layout": layout,
        "partAssets": part_records,
        "clips": clips,
    }
    bp_path = output_dir / "rig_blueprint.json"
    bp_path.write_text(json.dumps(blueprint, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    # 6. 可选同步到 Unity 客户端 Assets/Art/<unity_art_subdir>/<characterId>/
    installed_root = None
    if unity_project_root is not None:
        sub_parts = [p for p in Path(unity_art_subdir).parts if p not in ("", ".")]
        art_parent = unity_project_root / "Assets" / "Art"
        ensure_dirs = []
        cur = art_parent
        for sp in sub_parts:
            cur = cur / sp
            ensure_dirs.append(cur)
        dst_root = cur / character_id
        dst_parts = dst_root / "Parts"
        ensure_dirs.extend([dst_root, dst_parts])
        for parent_dir in ensure_dirs:
            parent_dir.mkdir(parents=True, exist_ok=True)
            write_unity_meta(parent_dir, unity_project_root, is_sprite=False)

        pivot_lookup = {rec["id"]: tuple(rec["pivot"]) for rec in part_records}
        for rec in part_records:
            src_png = output_dir / rec["file"]
            dst_png = dst_parts / f"{rec['id']}.png"
            shutil.copy2(src_png, dst_png)
            write_unity_meta(dst_png, unity_project_root, is_sprite=True, pivot=pivot_lookup[rec["id"]], ppu=layout["pixelsPerUnit"])

        dst_bp = dst_root / "rig_blueprint.json"
        shutil.copy2(bp_path, dst_bp)
        write_unity_meta(dst_bp, unity_project_root, is_sprite=False)
        installed_root = str(dst_root.relative_to(unity_project_root).as_posix())

    return {
        "characterId": character_id,
        "partCount": len(part_records),
        "psbPath": str(psb_path),
        "psbBytes": psb_path.stat().st_size,
        "blueprintPath": str(bp_path),
        "clips30fps": list(clips.keys()),
        "scenePreviews": scene_previews,
        "installedToUnity": installed_root,
    }


def main() -> None:
    parser = argparse.ArgumentParser(description="《五行奇谈》Unity 2D 骨骼动画拆件、PSB 与 30fps 预演打包器")
    parser.add_argument("--profile", default="", help="可选：角色骨骼配置 JSON 路径（默认 01_ice_sword_girl）")
    parser.add_argument("--source-root", default="", help="可选：原角色动作交付根目录（含 candidate/anchor.json）")
    parser.add_argument("--sheet-a", required=True, help="Sheet A 核心拆件图路径")
    parser.add_argument("--sheet-b", required=True, help="Sheet B 四肢武器拆件图路径")
    parser.add_argument("--output-dir", required=True, help="输出目录")
    parser.add_argument("--sync-unity-root", default="", help="可选：同步拆件与蓝图到 mmorpg-client 根目录并补齐 .meta")
    parser.add_argument("--unity-art-subdir", default="Characters/2DRig", help="同步至 Assets/Art/ 下的子目录（角色用 Characters/2DRig，宠物用 Pets/2DRig）")
    parser.add_argument("--composite-tianyong", default="", help="可选：天墉城实景背景截图路径，输出广场融合质检图")
    parser.add_argument("--composite-battle", default="", help="可选：5v5 战斗台背景截图路径，输出战斗融合质检图")
    args = parser.parse_args()

    profile_path = Path(args.profile).resolve() if args.profile else None
    source_root = Path(args.source_root).resolve() if args.source_root else None
    unity_root = Path(args.sync_unity_root).resolve() if args.sync_unity_root else None
    tianyong_bg = Path(args.composite_tianyong).resolve() if args.composite_tianyong else None
    battle_bg = Path(args.composite_battle).resolve() if args.composite_battle else None
    summary = build_rig_package(
        source_root=source_root,
        sheet_a=Path(args.sheet_a).resolve(),
        sheet_b=Path(args.sheet_b).resolve(),
        output_dir=Path(args.output_dir).resolve(),
        unity_project_root=unity_root,
        profile_path=profile_path,
        tianyong_bg=tianyong_bg,
        battle_bg=battle_bg,
        unity_art_subdir=args.unity_art_subdir,
    )
    print(json.dumps(summary, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
