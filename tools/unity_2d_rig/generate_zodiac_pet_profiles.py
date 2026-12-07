#!/usr/bin/env python3
"""Generate Unity 2D Skeletal Rig profiles for all 12 Chinese Zodiac Mythical Beasts (Base + Spring = 24 Pet Rigs).

Supports 4 anatomy-authentic 30fps skeletal templates (zero engine changes needed):
1. Quadruped Mythical Beast (10 parts): Rat, Ox, Snow-White Tiger, Moon Rabbit, Celestial Horse, Goat, Fortune Dog, Fortune Pig.
2. Serpentine Floating Cloud Dragon (10 parts): Azure Cloud Dragon (3-segment undulating body + cloud bed + 4 mini claws).
3. Serpentine Floating Cloud Jade Serpent (8 parts): Jade Cloud Serpent (coiling cloud-gliding body + cloud bed + spirit ribbons).
4. Winged Avian Phoenix-Rooster (9 parts): Golden Dawn Phoenix-Rooster (independent flapping near/far wings + fan tail).
5. Bipedal Spirit Monkey (13 parts): Immortal Peach Spirit Monkey (reuses proven bipedal mascot rig with peach branch & seal).
"""
from __future__ import annotations

import copy
import json
from pathlib import Path

BASE_DIR = Path(__file__).resolve().parent
CHAR_PROFILES_DIR = BASE_DIR / "profiles"
PET_PROFILES_DIR = BASE_DIR / "pet_profiles"

# 1. Perfected Quadruped 10-Part Template (CastSeal cleanly cleared at [856, 396] for wide ears/bows)
QUADRUPED_LAYOUT = {
    "canvasSize": 1024,
    "pixelsPerUnit": 116.0,
    "feetGroundY": 920.0,
    "rootX": 512.0,
    "bones": [
        {"name": "Root", "parent": None, "pos": [512.0, 920.0], "length": 80.0},
        {"name": "Bone_Pelvis", "parent": "Root", "pos": [488.0, 706.0], "length": 90.0},
        {"name": "Bone_Body", "parent": "Bone_Pelvis", "pos": [504.0, 692.0], "length": 180.0},
        {"name": "Bone_Head", "parent": "Bone_Body", "pos": [592.0, 566.0], "length": 210.0},
        {"name": "Bone_Collar", "parent": "Bone_Body", "pos": [568.0, 622.0], "length": 95.0},
        {"name": "Bone_Tail", "parent": "Bone_Pelvis", "pos": [384.0, 682.0], "length": 200.0},
        {"name": "Bone_CastSeal", "parent": "Bone_Head", "pos": [856.0, 396.0], "length": 88.0},
        {"name": "Bone_LegFF", "parent": "Bone_Body", "pos": [588.0, 738.0], "length": 170.0},
        {"name": "Bone_LegBF", "parent": "Bone_Pelvis", "pos": [442.0, 742.0], "length": 170.0},
        {"name": "Bone_LegFN", "parent": "Bone_Body", "pos": [546.0, 744.0], "length": 170.0},
        {"name": "Bone_LegBN", "parent": "Bone_Pelvis", "pos": [406.0, 746.0], "length": 170.0},
    ],
    "parts": [
        {"id": "tail", "bone": "Bone_Tail", "order": 10, "pivot": [0.82, 0.34], "targetHeight": 265, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "leg_back_far", "bone": "Bone_LegBF", "order": 20, "pivot": [0.48, 0.86], "targetHeight": 195, "restAngle": 6.0, "offset": [0.0, 0.0]},
        {"id": "leg_front_far", "bone": "Bone_LegFF", "order": 25, "pivot": [0.46, 0.86], "targetHeight": 198, "restAngle": -6.0, "offset": [0.0, 0.0]},
        {"id": "leg_back_near", "bone": "Bone_LegBN", "order": 30, "pivot": [0.48, 0.86], "targetHeight": 200, "restAngle": -6.0, "offset": [0.0, 0.0]},
        {"id": "leg_front_near", "bone": "Bone_LegFN", "order": 35, "pivot": [0.46, 0.86], "targetHeight": 202, "restAngle": 6.0, "offset": [0.0, 0.0]},
        {"id": "torso_body", "bone": "Bone_Body", "order": 45, "pivot": [0.48, 0.48], "targetHeight": 260, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "collar_ornament", "bone": "Bone_Collar", "order": 60, "pivot": [0.50, 0.65], "targetHeight": 145, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "head_normal", "bone": "Bone_Head", "order": 75, "pivot": [0.46, 0.22], "targetHeight": 355, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "prop_cast_seal", "bone": "Bone_CastSeal", "order": 90, "pivot": [0.50, 0.50], "targetHeight": 108, "restAngle": 0.0, "offset": [0.0, 0.0]},
    ],
    "expressionSwaps": {
        "head_normal": {"category": "Face", "entries": {"Normal": "head_normal", "Hit": "head_hit"}}
    },
}

QUADRUPED_CLIPS = {
    "idle": {
        "fps": 30, "durationSec": 1.20, "loop": True, "eventName": "", "eventTimeSec": -1.0, "expression": "Normal",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, 0], "rot": {"Bone_Body": 0, "Bone_Head": 0, "Bone_Collar": 0, "Bone_Tail": 0, "Bone_CastSeal": 0, "Bone_LegFN": 0, "Bone_LegFF": 0, "Bone_LegBN": 0, "Bone_LegBF": 0}},
            {"t": 0.30, "pelvisPos": [0, 7], "rot": {"Bone_Body": 1.8, "Bone_Head": -2.5, "Bone_Collar": -2.0, "Bone_Tail": 11.0, "Bone_CastSeal": 8.0, "Bone_LegFN": -2.0, "Bone_LegFF": 2.0, "Bone_LegBN": 2.0, "Bone_LegBF": -2.0}},
            {"t": 0.60, "pelvisPos": [0, 11], "rot": {"Bone_Body": 2.6, "Bone_Head": -4.0, "Bone_Collar": -3.5, "Bone_Tail": -10.0, "Bone_CastSeal": 16.0, "Bone_LegFN": -3.0, "Bone_LegFF": 3.0, "Bone_LegBN": 3.0, "Bone_LegBF": -3.0}},
            {"t": 0.90, "pelvisPos": [0, 5], "rot": {"Bone_Body": 1.0, "Bone_Head": -1.5, "Bone_Collar": -1.0, "Bone_Tail": 7.0, "Bone_CastSeal": 6.0, "Bone_LegFN": -1.0, "Bone_LegFF": 1.0, "Bone_LegBN": 1.0, "Bone_LegBF": -1.0}},
            {"t": 1.20, "pelvisPos": [0, 0], "rot": {"Bone_Body": 0, "Bone_Head": 0, "Bone_Collar": 0, "Bone_Tail": 0, "Bone_CastSeal": 0, "Bone_LegFN": 0, "Bone_LegFF": 0, "Bone_LegBN": 0, "Bone_LegBF": 0}},
        ],
    },
    "run": {
        "fps": 30, "durationSec": 0.60, "loop": True, "eventName": "", "eventTimeSec": -1.0, "expression": "Normal",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, -8], "rot": {"Bone_Body": 10, "Bone_Head": -8, "Bone_Collar": -8, "Bone_Tail": -22, "Bone_CastSeal": 12, "Bone_LegFN": 34, "Bone_LegFF": 26, "Bone_LegBN": -32, "Bone_LegBF": -26}},
            {"t": 0.15, "pelvisPos": [0, 18], "rot": {"Bone_Body": 4, "Bone_Head": -3, "Bone_Collar": -12, "Bone_Tail": -14, "Bone_CastSeal": 24, "Bone_LegFN": 8, "Bone_LegFF": -6, "Bone_LegBN": -6, "Bone_LegBF": 8}},
            {"t": 0.30, "pelvisPos": [0, -8], "rot": {"Bone_Body": -10, "Bone_Head": 9, "Bone_Collar": -6, "Bone_Tail": 14, "Bone_CastSeal": 18, "Bone_LegFN": -30, "Bone_LegFF": -24, "Bone_LegBN": 32, "Bone_LegBF": 24}},
            {"t": 0.45, "pelvisPos": [0, 16], "rot": {"Bone_Body": -3, "Bone_Head": 3, "Bone_Collar": -10, "Bone_Tail": -8, "Bone_CastSeal": 10, "Bone_LegFN": -6, "Bone_LegFF": 8, "Bone_LegBN": 6, "Bone_LegBF": -8}},
            {"t": 0.60, "pelvisPos": [0, -8], "rot": {"Bone_Body": 10, "Bone_Head": -8, "Bone_Collar": -8, "Bone_Tail": -22, "Bone_CastSeal": 12, "Bone_LegFN": 34, "Bone_LegFF": 26, "Bone_LegBN": -32, "Bone_LegBF": -26}},
        ],
    },
    "attack": {
        "fps": 30, "durationSec": 0.50, "loop": False, "eventName": "OnAttackImpact", "eventTimeSec": 0.233, "expression": "Normal",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, 0], "rot": {"Bone_Body": 0, "Bone_Head": 0, "Bone_Collar": 0, "Bone_Tail": 0, "Bone_CastSeal": 0, "Bone_LegFN": 0, "Bone_LegFF": 0, "Bone_LegBN": 0, "Bone_LegBF": 0}},
            {"t": 0.133, "pelvisPos": [-20, -14], "rot": {"Bone_Body": 14, "Bone_Head": 10, "Bone_Collar": 8, "Bone_Tail": 24, "Bone_CastSeal": -16, "Bone_LegFN": -20, "Bone_LegFF": -16, "Bone_LegBN": 22, "Bone_LegBF": 18}},
            {"t": 0.233, "pelvisPos": [34, 16], "rot": {"Bone_Body": -18, "Bone_Head": -16, "Bone_Collar": -18, "Bone_Tail": -30, "Bone_CastSeal": 32, "Bone_LegFN": 44, "Bone_LegFF": 38, "Bone_LegBN": -40, "Bone_LegBF": -34}},
            {"t": 0.367, "pelvisPos": [14, -4], "rot": {"Bone_Body": -8, "Bone_Head": -6, "Bone_Collar": -8, "Bone_Tail": -12, "Bone_CastSeal": 12, "Bone_LegFN": 16, "Bone_LegFF": 12, "Bone_LegBN": -14, "Bone_LegBF": -12}},
            {"t": 0.50, "pelvisPos": [0, 0], "rot": {"Bone_Body": 0, "Bone_Head": 0, "Bone_Collar": 0, "Bone_Tail": 0, "Bone_CastSeal": 0, "Bone_LegFN": 0, "Bone_LegFF": 0, "Bone_LegBN": 0, "Bone_LegBF": 0}},
        ],
    },
    "cast": {
        "fps": 30, "durationSec": 0.733, "loop": False, "eventName": "OnCastRelease", "eventTimeSec": 0.40, "expression": "Normal",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, 0], "rot": {"Bone_Body": 0, "Bone_Head": 0, "Bone_Collar": 0, "Bone_Tail": 0, "Bone_CastSeal": 0, "Bone_LegFN": 0, "Bone_LegFF": 0, "Bone_LegBN": 0, "Bone_LegBF": 0}},
            {"t": 0.20, "pelvisPos": [-8, 16], "rot": {"Bone_Body": 22, "Bone_Head": -10, "Bone_Collar": -10, "Bone_Tail": -20, "Bone_CastSeal": 42, "Bone_LegFN": 38, "Bone_LegFF": 32, "Bone_LegBN": -16, "Bone_LegBF": -12}},
            {"t": 0.40, "pelvisPos": [8, 28], "rot": {"Bone_Body": 28, "Bone_Head": 12, "Bone_Collar": -16, "Bone_Tail": -32, "Bone_CastSeal": 85, "Bone_LegFN": 50, "Bone_LegFF": 44, "Bone_LegBN": -22, "Bone_LegBF": -18}},
            {"t": 0.567, "pelvisPos": [4, 10], "rot": {"Bone_Body": 10, "Bone_Head": 4, "Bone_Collar": -6, "Bone_Tail": -12, "Bone_CastSeal": 30, "Bone_LegFN": 18, "Bone_LegFF": 14, "Bone_LegBN": -8, "Bone_LegBF": -6}},
            {"t": 0.733, "pelvisPos": [0, 0], "rot": {"Bone_Body": 0, "Bone_Head": 0, "Bone_Collar": 0, "Bone_Tail": 0, "Bone_CastSeal": 0, "Bone_LegFN": 0, "Bone_LegFF": 0, "Bone_LegBN": 0, "Bone_LegBF": 0}},
        ],
    },
    "hit": {
        "fps": 30, "durationSec": 0.30, "loop": False, "eventName": "", "eventTimeSec": -1.0, "expression": "Hit",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, 0], "rot": {"Bone_Body": 0, "Bone_Head": 0, "Bone_Collar": 0, "Bone_Tail": 0, "Bone_CastSeal": 0, "Bone_LegFN": 0, "Bone_LegFF": 0, "Bone_LegBN": 0, "Bone_LegBF": 0}},
            {"t": 0.10, "pelvisPos": [-26, 8], "rot": {"Bone_Body": 18, "Bone_Head": 20, "Bone_Collar": 16, "Bone_Tail": 28, "Bone_CastSeal": -24, "Bone_LegFN": 24, "Bone_LegFF": 20, "Bone_LegBN": -18, "Bone_LegBF": -14}},
            {"t": 0.20, "pelvisPos": [-10, 2], "rot": {"Bone_Body": 8, "Bone_Head": 9, "Bone_Collar": 8, "Bone_Tail": 12, "Bone_CastSeal": -10, "Bone_LegFN": 10, "Bone_LegFF": 8, "Bone_LegBN": -8, "Bone_LegBF": -6}},
            {"t": 0.30, "pelvisPos": [0, 0], "rot": {"Bone_Body": 0, "Bone_Head": 0, "Bone_Collar": 0, "Bone_Tail": 0, "Bone_CastSeal": 0, "Bone_LegFN": 0, "Bone_LegFF": 0, "Bone_LegBN": 0, "Bone_LegBF": 0}},
        ],
    },
}

# 2. Floating Cloud Dragon Template (35-zodiac-dragon)
DRAGON_LAYOUT = {
    "canvasSize": 1024,
    "pixelsPerUnit": 114.0,
    "feetGroundY": 920.0,
    "rootX": 512.0,
    "bones": [
        {"name": "Root", "parent": None, "pos": [512.0, 920.0], "length": 80.0},
        {"name": "Bone_Pelvis", "parent": "Root", "pos": [500.0, 668.0], "length": 90.0},
        {"name": "Bone_Cloud", "parent": "Bone_Pelvis", "pos": [506.0, 822.0], "length": 180.0},
        {"name": "Bone_BodyFront", "parent": "Bone_Pelvis", "pos": [534.0, 646.0], "length": 165.0},
        {"name": "Bone_BodyMid", "parent": "Bone_Pelvis", "pos": [420.0, 694.0], "length": 165.0},
        {"name": "Bone_TailTip", "parent": "Bone_BodyMid", "pos": [310.0, 650.0], "length": 190.0},
        {"name": "Bone_Collar", "parent": "Bone_BodyFront", "pos": [578.0, 578.0], "length": 100.0},
        {"name": "Bone_Head", "parent": "Bone_BodyFront", "pos": [592.0, 526.0], "length": 210.0},
        {"name": "Bone_CastSeal", "parent": "Bone_Head", "pos": [852.0, 392.0], "length": 88.0},
        {"name": "Bone_ClawFF", "parent": "Bone_BodyFront", "pos": [610.0, 696.0], "length": 115.0},
        {"name": "Bone_ClawFN", "parent": "Bone_BodyFront", "pos": [556.0, 706.0], "length": 115.0},
        {"name": "Bone_ClawBF", "parent": "Bone_BodyMid", "pos": [448.0, 742.0], "length": 110.0},
        {"name": "Bone_ClawBN", "parent": "Bone_BodyMid", "pos": [400.0, 750.0], "length": 110.0},
    ],
    "parts": [
        {"id": "cloud_base", "bone": "Bone_Cloud", "order": 8, "pivot": [0.50, 0.45], "targetHeight": 195, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "tail_tip", "bone": "Bone_TailTip", "order": 15, "pivot": [0.80, 0.38], "targetHeight": 245, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "claw_back_far", "bone": "Bone_ClawBF", "order": 22, "pivot": [0.46, 0.85], "targetHeight": 122, "restAngle": -6.0, "offset": [0.0, 0.0]},
        {"id": "claw_front_far", "bone": "Bone_ClawFF", "order": 26, "pivot": [0.45, 0.85], "targetHeight": 128, "restAngle": -10.0, "offset": [0.0, 0.0]},
        {"id": "body_mid", "bone": "Bone_BodyMid", "order": 35, "pivot": [0.62, 0.50], "targetHeight": 225, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "claw_back_near", "bone": "Bone_ClawBN", "order": 42, "pivot": [0.46, 0.85], "targetHeight": 125, "restAngle": 8.0, "offset": [0.0, 0.0]},
        {"id": "body_front", "bone": "Bone_BodyFront", "order": 50, "pivot": [0.46, 0.48], "targetHeight": 238, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "claw_front_near", "bone": "Bone_ClawFN", "order": 56, "pivot": [0.45, 0.85], "targetHeight": 130, "restAngle": 10.0, "offset": [0.0, 0.0]},
        {"id": "collar_mane", "bone": "Bone_Collar", "order": 64, "pivot": [0.50, 0.62], "targetHeight": 148, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "head_normal", "bone": "Bone_Head", "order": 75, "pivot": [0.46, 0.22], "targetHeight": 355, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "prop_cast_seal", "bone": "Bone_CastSeal", "order": 90, "pivot": [0.50, 0.50], "targetHeight": 115, "restAngle": 0.0, "offset": [0.0, 0.0]},
    ],
    "expressionSwaps": {
        "head_normal": {"category": "Face", "entries": {"Normal": "head_normal", "Hit": "head_hit"}}
    },
}

DRAGON_CLIPS = {
    "idle": {
        "fps": 30, "durationSec": 1.40, "loop": True, "eventName": "", "eventTimeSec": -1.0, "expression": "Normal",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, 0], "rot": {"Bone_Cloud": 0, "Bone_BodyFront": 0, "Bone_BodyMid": 0, "Bone_TailTip": 0, "Bone_Collar": 0, "Bone_Head": 0, "Bone_CastSeal": 0, "Bone_ClawFN": 0, "Bone_ClawFF": 0, "Bone_ClawBN": 0, "Bone_ClawBF": 0}},
            {"t": 0.35, "pelvisPos": [0, 18], "rot": {"Bone_Cloud": -2.5, "Bone_BodyFront": 4.5, "Bone_BodyMid": -6.0, "Bone_TailTip": 14.0, "Bone_Collar": -3.0, "Bone_Head": -5.0, "Bone_CastSeal": 12.0, "Bone_ClawFN": -10.0, "Bone_ClawFF": 8.0, "Bone_ClawBN": 10.0, "Bone_ClawBF": -8.0}},
            {"t": 0.70, "pelvisPos": [0, 26], "rot": {"Bone_Cloud": 0.0, "Bone_BodyFront": 6.5, "Bone_BodyMid": -10.0, "Bone_TailTip": -14.0, "Bone_Collar": -4.0, "Bone_Head": -7.0, "Bone_CastSeal": 22.0, "Bone_ClawFN": -14.0, "Bone_ClawFF": 12.0, "Bone_ClawBN": 14.0, "Bone_ClawBF": -12.0}},
            {"t": 1.05, "pelvisPos": [0, 12], "rot": {"Bone_Cloud": 2.5, "Bone_BodyFront": 2.5, "Bone_BodyMid": 5.0, "Bone_TailTip": 10.0, "Bone_Collar": -1.5, "Bone_Head": -2.5, "Bone_CastSeal": 8.0, "Bone_ClawFN": -6.0, "Bone_ClawFF": 5.0, "Bone_ClawBN": 6.0, "Bone_ClawBF": -5.0}},
            {"t": 1.40, "pelvisPos": [0, 0], "rot": {"Bone_Cloud": 0, "Bone_BodyFront": 0, "Bone_BodyMid": 0, "Bone_TailTip": 0, "Bone_Collar": 0, "Bone_Head": 0, "Bone_CastSeal": 0, "Bone_ClawFN": 0, "Bone_ClawFF": 0, "Bone_ClawBN": 0, "Bone_ClawBF": 0}},
        ],
    },
    "run": {
        "fps": 30, "durationSec": 0.70, "loop": True, "eventName": "", "eventTimeSec": -1.0, "expression": "Normal",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, 12], "rot": {"Bone_Cloud": -4, "Bone_BodyFront": 10, "Bone_BodyMid": -14, "Bone_TailTip": 24, "Bone_Collar": -8, "Bone_Head": -10, "Bone_CastSeal": 16, "Bone_ClawFN": 22, "Bone_ClawFF": 16, "Bone_ClawBN": -22, "Bone_ClawBF": -16}},
            {"t": 0.175, "pelvisPos": [0, 34], "rot": {"Bone_Cloud": 0, "Bone_BodyFront": -6, "Bone_BodyMid": 12, "Bone_TailTip": -22, "Bone_Collar": -12, "Bone_Head": 6, "Bone_CastSeal": 28, "Bone_ClawFN": -16, "Bone_ClawFF": -12, "Bone_ClawBN": 18, "Bone_ClawBF": 12}},
            {"t": 0.35, "pelvisPos": [0, 10], "rot": {"Bone_Cloud": 4, "Bone_BodyFront": -10, "Bone_BodyMid": 16, "Bone_TailTip": -26, "Bone_Collar": -6, "Bone_Head": 10, "Bone_CastSeal": 18, "Bone_ClawFN": -24, "Bone_ClawFF": -18, "Bone_ClawBN": 24, "Bone_ClawBF": 18}},
            {"t": 0.525, "pelvisPos": [0, 30], "rot": {"Bone_Cloud": 0, "Bone_BodyFront": 6, "Bone_BodyMid": -10, "Bone_TailTip": 18, "Bone_Collar": -10, "Bone_Head": -6, "Bone_CastSeal": 10, "Bone_ClawFN": 14, "Bone_ClawFF": 10, "Bone_ClawBN": -14, "Bone_ClawBF": -10}},
            {"t": 0.70, "pelvisPos": [0, 12], "rot": {"Bone_Cloud": -4, "Bone_BodyFront": 10, "Bone_BodyMid": -14, "Bone_TailTip": 24, "Bone_Collar": -8, "Bone_Head": -10, "Bone_CastSeal": 16, "Bone_ClawFN": 22, "Bone_ClawFF": 16, "Bone_ClawBN": -22, "Bone_ClawBF": -16}},
        ],
    },
    "attack": {
        "fps": 30, "durationSec": 0.50, "loop": False, "eventName": "OnAttackImpact", "eventTimeSec": 0.233, "expression": "Normal",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, 0], "rot": {"Bone_Cloud": 0, "Bone_BodyFront": 0, "Bone_BodyMid": 0, "Bone_TailTip": 0, "Bone_Collar": 0, "Bone_Head": 0, "Bone_CastSeal": 0, "Bone_ClawFN": 0, "Bone_ClawFF": 0, "Bone_ClawBN": 0, "Bone_ClawBF": 0}},
            {"t": 0.133, "pelvisPos": [-22, 10], "rot": {"Bone_Cloud": 6, "Bone_BodyFront": 18, "Bone_BodyMid": -16, "Bone_TailTip": 26, "Bone_Collar": 8, "Bone_Head": 12, "Bone_CastSeal": -18, "Bone_ClawFN": -26, "Bone_ClawFF": -20, "Bone_ClawBN": 20, "Bone_ClawBF": 16}},
            {"t": 0.233, "pelvisPos": [38, 22], "rot": {"Bone_Cloud": -8, "Bone_BodyFront": -22, "Bone_BodyMid": 18, "Bone_TailTip": -34, "Bone_Collar": -16, "Bone_Head": -18, "Bone_CastSeal": 40, "Bone_ClawFN": 46, "Bone_ClawFF": 40, "Bone_ClawBN": -34, "Bone_ClawBF": -28}},
            {"t": 0.367, "pelvisPos": [14, 8], "rot": {"Bone_Cloud": -3, "Bone_BodyFront": -8, "Bone_BodyMid": 8, "Bone_TailTip": -14, "Bone_Collar": -6, "Bone_Head": -6, "Bone_CastSeal": 16, "Bone_ClawFN": 16, "Bone_ClawFF": 12, "Bone_ClawBN": -12, "Bone_ClawBF": -10}},
            {"t": 0.50, "pelvisPos": [0, 0], "rot": {"Bone_Cloud": 0, "Bone_BodyFront": 0, "Bone_BodyMid": 0, "Bone_TailTip": 0, "Bone_Collar": 0, "Bone_Head": 0, "Bone_CastSeal": 0, "Bone_ClawFN": 0, "Bone_ClawFF": 0, "Bone_ClawBN": 0, "Bone_ClawBF": 0}},
        ],
    },
    "cast": {
        "fps": 30, "durationSec": 0.733, "loop": False, "eventName": "OnCastRelease", "eventTimeSec": 0.40, "expression": "Normal",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, 0], "rot": {"Bone_Cloud": 0, "Bone_BodyFront": 0, "Bone_BodyMid": 0, "Bone_TailTip": 0, "Bone_Collar": 0, "Bone_Head": 0, "Bone_CastSeal": 0, "Bone_ClawFN": 0, "Bone_ClawFF": 0, "Bone_ClawBN": 0, "Bone_ClawBF": 0}},
            {"t": 0.20, "pelvisPos": [-6, 26], "rot": {"Bone_Cloud": -4, "Bone_BodyFront": 22, "Bone_BodyMid": -18, "Bone_TailTip": -24, "Bone_Collar": -10, "Bone_Head": -10, "Bone_CastSeal": 48, "Bone_ClawFN": 34, "Bone_ClawFF": 28, "Bone_ClawBN": -16, "Bone_ClawBF": -14}},
            {"t": 0.40, "pelvisPos": [10, 40], "rot": {"Bone_Cloud": 4, "Bone_BodyFront": 28, "Bone_BodyMid": -22, "Bone_TailTip": -36, "Bone_Collar": -14, "Bone_Head": 12, "Bone_CastSeal": 90, "Bone_ClawFN": 48, "Bone_ClawFF": 42, "Bone_ClawBN": -22, "Bone_ClawBF": -18}},
            {"t": 0.567, "pelvisPos": [4, 16], "rot": {"Bone_Cloud": 2, "Bone_BodyFront": 10, "Bone_BodyMid": -8, "Bone_TailTip": -14, "Bone_Collar": -6, "Bone_Head": 4, "Bone_CastSeal": 32, "Bone_ClawFN": 18, "Bone_ClawFF": 14, "Bone_ClawBN": -8, "Bone_ClawBF": -6}},
            {"t": 0.733, "pelvisPos": [0, 0], "rot": {"Bone_Cloud": 0, "Bone_BodyFront": 0, "Bone_BodyMid": 0, "Bone_TailTip": 0, "Bone_Collar": 0, "Bone_Head": 0, "Bone_CastSeal": 0, "Bone_ClawFN": 0, "Bone_ClawFF": 0, "Bone_ClawBN": 0, "Bone_ClawBF": 0}},
        ],
    },
    "hit": {
        "fps": 30, "durationSec": 0.30, "loop": False, "eventName": "", "eventTimeSec": -1.0, "expression": "Hit",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, 0], "rot": {"Bone_Cloud": 0, "Bone_BodyFront": 0, "Bone_BodyMid": 0, "Bone_TailTip": 0, "Bone_Collar": 0, "Bone_Head": 0, "Bone_CastSeal": 0, "Bone_ClawFN": 0, "Bone_ClawFF": 0, "Bone_ClawBN": 0, "Bone_ClawBF": 0}},
            {"t": 0.10, "pelvisPos": [-26, 12], "rot": {"Bone_Cloud": 8, "Bone_BodyFront": 20, "Bone_BodyMid": 16, "Bone_TailTip": 30, "Bone_Collar": 16, "Bone_Head": 22, "Bone_CastSeal": -24, "Bone_ClawFN": 24, "Bone_ClawFF": 20, "Bone_ClawBN": -18, "Bone_ClawBF": -14}},
            {"t": 0.20, "pelvisPos": [-10, 4], "rot": {"Bone_Cloud": 3, "Bone_BodyFront": 8, "Bone_BodyMid": 6, "Bone_TailTip": 12, "Bone_Collar": 6, "Bone_Head": 9, "Bone_CastSeal": -10, "Bone_ClawFN": 10, "Bone_ClawFF": 8, "Bone_ClawBN": -8, "Bone_ClawBF": -6}},
            {"t": 0.30, "pelvisPos": [0, 0], "rot": {"Bone_Cloud": 0, "Bone_BodyFront": 0, "Bone_BodyMid": 0, "Bone_TailTip": 0, "Bone_Collar": 0, "Bone_Head": 0, "Bone_CastSeal": 0, "Bone_ClawFN": 0, "Bone_ClawFF": 0, "Bone_ClawBN": 0, "Bone_ClawBF": 0}},
        ],
    },
}

# 3. Floating Cloud Jade Serpent Template (36-zodiac-snake)
SNAKE_LAYOUT = {
    "canvasSize": 1024,
    "pixelsPerUnit": 116.0,
    "feetGroundY": 920.0,
    "rootX": 512.0,
    "bones": [
        {"name": "Root", "parent": None, "pos": [512.0, 920.0], "length": 80.0},
        {"name": "Bone_Pelvis", "parent": "Root", "pos": [504.0, 710.0], "length": 85.0},
        {"name": "Bone_Cloud", "parent": "Bone_Pelvis", "pos": [508.0, 842.0], "length": 180.0},
        {"name": "Bone_CoilLower", "parent": "Bone_Pelvis", "pos": [482.0, 748.0], "length": 175.0},
        {"name": "Bone_TailTip", "parent": "Bone_CoilLower", "pos": [358.0, 720.0], "length": 185.0},
        {"name": "Bone_CoilUpper", "parent": "Bone_Pelvis", "pos": [532.0, 650.0], "length": 165.0},
        {"name": "Bone_RibbonBack", "parent": "Bone_CoilUpper", "pos": [448.0, 578.0], "length": 180.0},
        {"name": "Bone_Collar", "parent": "Bone_CoilUpper", "pos": [562.0, 594.0], "length": 95.0},
        {"name": "Bone_Head", "parent": "Bone_CoilUpper", "pos": [572.0, 534.0], "length": 215.0},
        {"name": "Bone_CastSeal", "parent": "Bone_Head", "pos": [846.0, 404.0], "length": 88.0},
    ],
    "parts": [
        {"id": "cloud_base", "bone": "Bone_Cloud", "order": 8, "pivot": [0.50, 0.44], "targetHeight": 185, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "spirit_ribbon_left", "bone": "Bone_RibbonBack", "order": 15, "pivot": [0.72, 0.52], "targetHeight": 240, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "tail_tip", "bone": "Bone_TailTip", "order": 22, "pivot": [0.80, 0.42], "targetHeight": 210, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "coil_lower", "bone": "Bone_CoilLower", "order": 35, "pivot": [0.50, 0.50], "targetHeight": 235, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "coil_upper", "bone": "Bone_CoilUpper", "order": 50, "pivot": [0.48, 0.42], "targetHeight": 225, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "collar_ribbon", "bone": "Bone_Collar", "order": 64, "pivot": [0.50, 0.65], "targetHeight": 135, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "head_normal", "bone": "Bone_Head", "order": 76, "pivot": [0.46, 0.22], "targetHeight": 355, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "prop_cast_seal", "bone": "Bone_CastSeal", "order": 90, "pivot": [0.50, 0.50], "targetHeight": 112, "restAngle": 0.0, "offset": [0.0, 0.0]},
    ],
    "expressionSwaps": {
        "head_normal": {"category": "Face", "entries": {"Normal": "head_normal", "Hit": "head_hit"}}
    },
}

SNAKE_CLIPS = {
    "idle": {
        "fps": 30, "durationSec": 1.40, "loop": True, "eventName": "", "eventTimeSec": -1.0, "expression": "Normal",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, 0], "rot": {"Bone_Cloud": 0, "Bone_CoilLower": 0, "Bone_TailTip": 0, "Bone_CoilUpper": 0, "Bone_RibbonBack": 0, "Bone_Collar": 0, "Bone_Head": 0, "Bone_CastSeal": 0}},
            {"t": 0.35, "pelvisPos": [0, 14], "rot": {"Bone_Cloud": -2.0, "Bone_CoilLower": -4.0, "Bone_TailTip": 14.0, "Bone_CoilUpper": 5.5, "Bone_RibbonBack": -10.0, "Bone_Collar": -2.5, "Bone_Head": -6.0, "Bone_CastSeal": 12.0}},
            {"t": 0.70, "pelvisPos": [0, 22], "rot": {"Bone_Cloud": 0.0, "Bone_CoilLower": -6.0, "Bone_TailTip": -14.0, "Bone_CoilUpper": 7.5, "Bone_RibbonBack": 10.0, "Bone_Collar": -3.5, "Bone_Head": -8.0, "Bone_CastSeal": 22.0}},
            {"t": 1.05, "pelvisPos": [0, 10], "rot": {"Bone_Cloud": 2.0, "Bone_CoilLower": 3.5, "Bone_TailTip": 9.0, "Bone_CoilUpper": -3.5, "Bone_RibbonBack": -6.0, "Bone_Collar": 1.5, "Bone_Head": 3.0, "Bone_CastSeal": 8.0}},
            {"t": 1.40, "pelvisPos": [0, 0], "rot": {"Bone_Cloud": 0, "Bone_CoilLower": 0, "Bone_TailTip": 0, "Bone_CoilUpper": 0, "Bone_RibbonBack": 0, "Bone_Collar": 0, "Bone_Head": 0, "Bone_CastSeal": 0}},
        ],
    },
    "run": {
        "fps": 30, "durationSec": 0.66, "loop": True, "eventName": "", "eventTimeSec": -1.0, "expression": "Normal",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, 10], "rot": {"Bone_Cloud": -4, "Bone_CoilLower": -12, "Bone_TailTip": 26, "Bone_CoilUpper": 14, "Bone_RibbonBack": -22, "Bone_Collar": -8, "Bone_Head": -12, "Bone_CastSeal": 16}},
            {"t": 0.165, "pelvisPos": [0, 28], "rot": {"Bone_Cloud": 0, "Bone_CoilLower": 10, "Bone_TailTip": -20, "Bone_CoilUpper": -8, "Bone_RibbonBack": -14, "Bone_Collar": -10, "Bone_Head": 8, "Bone_CastSeal": 26}},
            {"t": 0.33, "pelvisPos": [0, 10], "rot": {"Bone_Cloud": 4, "Bone_CoilLower": 14, "Bone_TailTip": -26, "Bone_CoilUpper": -12, "Bone_RibbonBack": 16, "Bone_Collar": -6, "Bone_Head": 12, "Bone_CastSeal": 18}},
            {"t": 0.495, "pelvisPos": [0, 26], "rot": {"Bone_Cloud": 0, "Bone_CoilLower": -8, "Bone_TailTip": 18, "Bone_CoilUpper": 10, "Bone_RibbonBack": -16, "Bone_Collar": -8, "Bone_Head": -8, "Bone_CastSeal": 10}},
            {"t": 0.66, "pelvisPos": [0, 10], "rot": {"Bone_Cloud": -4, "Bone_CoilLower": -12, "Bone_TailTip": 26, "Bone_CoilUpper": 14, "Bone_RibbonBack": -22, "Bone_Collar": -8, "Bone_Head": -12, "Bone_CastSeal": 16}},
        ],
    },
    "attack": {
        "fps": 30, "durationSec": 0.50, "loop": False, "eventName": "OnAttackImpact", "eventTimeSec": 0.233, "expression": "Normal",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, 0], "rot": {"Bone_Cloud": 0, "Bone_CoilLower": 0, "Bone_TailTip": 0, "Bone_CoilUpper": 0, "Bone_RibbonBack": 0, "Bone_Collar": 0, "Bone_Head": 0, "Bone_CastSeal": 0}},
            {"t": 0.133, "pelvisPos": [-22, 6], "rot": {"Bone_Cloud": 6, "Bone_CoilLower": -14, "Bone_TailTip": 24, "Bone_CoilUpper": 22, "Bone_RibbonBack": 22, "Bone_Collar": 10, "Bone_Head": 16, "Bone_CastSeal": -18}},
            {"t": 0.233, "pelvisPos": [36, 18], "rot": {"Bone_Cloud": -8, "Bone_CoilLower": 18, "Bone_TailTip": -32, "Bone_CoilUpper": -26, "Bone_RibbonBack": -30, "Bone_Collar": -18, "Bone_Head": -22, "Bone_CastSeal": 38}},
            {"t": 0.367, "pelvisPos": [14, 6], "rot": {"Bone_Cloud": -3, "Bone_CoilLower": 8, "Bone_TailTip": -14, "Bone_CoilUpper": -10, "Bone_RibbonBack": -12, "Bone_Collar": -6, "Bone_Head": -8, "Bone_CastSeal": 14}},
            {"t": 0.50, "pelvisPos": [0, 0], "rot": {"Bone_Cloud": 0, "Bone_CoilLower": 0, "Bone_TailTip": 0, "Bone_CoilUpper": 0, "Bone_RibbonBack": 0, "Bone_Collar": 0, "Bone_Head": 0, "Bone_CastSeal": 0}},
        ],
    },
    "cast": {
        "fps": 30, "durationSec": 0.733, "loop": False, "eventName": "OnCastRelease", "eventTimeSec": 0.40, "expression": "Normal",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, 0], "rot": {"Bone_Cloud": 0, "Bone_CoilLower": 0, "Bone_TailTip": 0, "Bone_CoilUpper": 0, "Bone_RibbonBack": 0, "Bone_Collar": 0, "Bone_Head": 0, "Bone_CastSeal": 0}},
            {"t": 0.20, "pelvisPos": [-6, 22], "rot": {"Bone_Cloud": -4, "Bone_CoilLower": -14, "Bone_TailTip": -22, "Bone_CoilUpper": 20, "Bone_RibbonBack": -24, "Bone_Collar": -10, "Bone_Head": -12, "Bone_CastSeal": 48}},
            {"t": 0.40, "pelvisPos": [8, 36], "rot": {"Bone_Cloud": 4, "Bone_CoilLower": -18, "Bone_TailTip": -32, "Bone_CoilUpper": 26, "Bone_RibbonBack": -36, "Bone_Collar": -14, "Bone_Head": 12, "Bone_CastSeal": 88}},
            {"t": 0.567, "pelvisPos": [4, 14], "rot": {"Bone_Cloud": 2, "Bone_CoilLower": -6, "Bone_TailTip": -12, "Bone_CoilUpper": 10, "Bone_RibbonBack": -14, "Bone_Collar": -5, "Bone_Head": 4, "Bone_CastSeal": 30}},
            {"t": 0.733, "pelvisPos": [0, 0], "rot": {"Bone_Cloud": 0, "Bone_CoilLower": 0, "Bone_TailTip": 0, "Bone_CoilUpper": 0, "Bone_RibbonBack": 0, "Bone_Collar": 0, "Bone_Head": 0, "Bone_CastSeal": 0}},
        ],
    },
    "hit": {
        "fps": 30, "durationSec": 0.30, "loop": False, "eventName": "", "eventTimeSec": -1.0, "expression": "Hit",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, 0], "rot": {"Bone_Cloud": 0, "Bone_CoilLower": 0, "Bone_TailTip": 0, "Bone_CoilUpper": 0, "Bone_RibbonBack": 0, "Bone_Collar": 0, "Bone_Head": 0, "Bone_CastSeal": 0}},
            {"t": 0.10, "pelvisPos": [-24, 10], "rot": {"Bone_Cloud": 8, "Bone_CoilLower": 14, "Bone_TailTip": 28, "Bone_CoilUpper": 20, "Bone_RibbonBack": 26, "Bone_Collar": 14, "Bone_Head": 22, "Bone_CastSeal": -22}},
            {"t": 0.20, "pelvisPos": [-10, 4], "rot": {"Bone_Cloud": 3, "Bone_CoilLower": 6, "Bone_TailTip": 12, "Bone_CoilUpper": 8, "Bone_RibbonBack": 10, "Bone_Collar": 6, "Bone_Head": 9, "Bone_CastSeal": -10}},
            {"t": 0.30, "pelvisPos": [0, 0], "rot": {"Bone_Cloud": 0, "Bone_CoilLower": 0, "Bone_TailTip": 0, "Bone_CoilUpper": 0, "Bone_RibbonBack": 0, "Bone_Collar": 0, "Bone_Head": 0, "Bone_CastSeal": 0}},
        ],
    },
}

# 4. Winged Avian Phoenix-Rooster Template (40-zodiac-rooster)
AVIAN_LAYOUT = {
    "canvasSize": 1024,
    "pixelsPerUnit": 116.0,
    "feetGroundY": 920.0,
    "rootX": 512.0,
    "bones": [
        {"name": "Root", "parent": None, "pos": [512.0, 920.0], "length": 80.0},
        {"name": "Bone_Pelvis", "parent": "Root", "pos": [504.0, 714.0], "length": 85.0},
        {"name": "Bone_Body", "parent": "Bone_Pelvis", "pos": [514.0, 690.0], "length": 175.0},
        {"name": "Bone_WingFar", "parent": "Bone_Body", "pos": [562.0, 648.0], "length": 150.0},
        {"name": "Bone_Tail", "parent": "Bone_Pelvis", "pos": [392.0, 684.0], "length": 220.0},
        {"name": "Bone_LegFar", "parent": "Bone_Pelvis", "pos": [540.0, 756.0], "length": 165.0},
        {"name": "Bone_LegNear", "parent": "Bone_Pelvis", "pos": [482.0, 758.0], "length": 165.0},
        {"name": "Bone_Collar", "parent": "Bone_Body", "pos": [556.0, 608.0], "length": 95.0},
        {"name": "Bone_Head", "parent": "Bone_Body", "pos": [566.0, 556.0], "length": 215.0},
        {"name": "Bone_WingNear", "parent": "Bone_Body", "pos": [472.0, 660.0], "length": 165.0},
        {"name": "Bone_CastSeal", "parent": "Bone_Head", "pos": [846.0, 404.0], "length": 88.0},
    ],
    "parts": [
        {"id": "wing_far", "bone": "Bone_WingFar", "order": 12, "pivot": [0.22, 0.58], "targetHeight": 190, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "tail_plume", "bone": "Bone_Tail", "order": 18, "pivot": [0.80, 0.34], "targetHeight": 300, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "leg_far", "bone": "Bone_LegFar", "order": 25, "pivot": [0.46, 0.88], "targetHeight": 180, "restAngle": -6.0, "offset": [0.0, 0.0]},
        {"id": "leg_near", "bone": "Bone_LegNear", "order": 32, "pivot": [0.46, 0.88], "targetHeight": 184, "restAngle": 6.0, "offset": [0.0, 0.0]},
        {"id": "torso_body", "bone": "Bone_Body", "order": 45, "pivot": [0.48, 0.48], "targetHeight": 255, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "collar_ruff", "bone": "Bone_Collar", "order": 58, "pivot": [0.50, 0.62], "targetHeight": 140, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "head_normal", "bone": "Bone_Head", "order": 72, "pivot": [0.46, 0.20], "targetHeight": 355, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "wing_near", "bone": "Bone_WingNear", "order": 82, "pivot": [0.76, 0.62], "targetHeight": 195, "restAngle": 0.0, "offset": [0.0, 0.0]},
        {"id": "prop_cast_seal", "bone": "Bone_CastSeal", "order": 92, "pivot": [0.50, 0.50], "targetHeight": 108, "restAngle": 0.0, "offset": [0.0, 0.0]},
    ],
    "expressionSwaps": {
        "head_normal": {"category": "Face", "entries": {"Normal": "head_normal", "Hit": "head_hit"}}
    },
}

AVIAN_CLIPS = {
    "idle": {
        "fps": 30, "durationSec": 1.20, "loop": True, "eventName": "", "eventTimeSec": -1.0, "expression": "Normal",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, 0], "rot": {"Bone_Body": 0, "Bone_Head": 0, "Bone_Collar": 0, "Bone_Tail": 0, "Bone_WingNear": 0, "Bone_WingFar": 0, "Bone_LegNear": 0, "Bone_LegFar": 0, "Bone_CastSeal": 0}},
            {"t": 0.30, "pelvisPos": [0, 8], "rot": {"Bone_Body": 2.0, "Bone_Head": -3.5, "Bone_Collar": -2.0, "Bone_Tail": 10.0, "Bone_WingNear": 14.0, "Bone_WingFar": -12.0, "Bone_LegNear": -2.0, "Bone_LegFar": 2.0, "Bone_CastSeal": 10.0}},
            {"t": 0.60, "pelvisPos": [0, 12], "rot": {"Bone_Body": 3.0, "Bone_Head": -5.0, "Bone_Collar": -3.0, "Bone_Tail": -8.0, "Bone_WingNear": -6.0, "Bone_WingFar": 6.0, "Bone_LegNear": -3.0, "Bone_LegFar": 3.0, "Bone_CastSeal": 18.0}},
            {"t": 0.90, "pelvisPos": [0, 5], "rot": {"Bone_Body": 1.0, "Bone_Head": -1.5, "Bone_Collar": -1.0, "Bone_Tail": 6.0, "Bone_WingNear": 8.0, "Bone_WingFar": -6.0, "Bone_LegNear": -1.0, "Bone_LegFar": 1.0, "Bone_CastSeal": 7.0}},
            {"t": 1.20, "pelvisPos": [0, 0], "rot": {"Bone_Body": 0, "Bone_Head": 0, "Bone_Collar": 0, "Bone_Tail": 0, "Bone_WingNear": 0, "Bone_WingFar": 0, "Bone_LegNear": 0, "Bone_LegFar": 0, "Bone_CastSeal": 0}},
        ],
    },
    "run": {
        "fps": 30, "durationSec": 0.56, "loop": True, "eventName": "", "eventTimeSec": -1.0, "expression": "Normal",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, -6], "rot": {"Bone_Body": -8, "Bone_Head": 6, "Bone_Collar": -6, "Bone_Tail": -18, "Bone_WingNear": 34, "Bone_WingFar": -28, "Bone_LegNear": 32, "Bone_LegFar": -30, "Bone_CastSeal": 12}},
            {"t": 0.14, "pelvisPos": [0, 20], "rot": {"Bone_Body": -4, "Bone_Head": 3, "Bone_Collar": -10, "Bone_Tail": -10, "Bone_WingNear": -20, "Bone_WingFar": 22, "Bone_LegNear": 4, "Bone_LegFar": -4, "Bone_CastSeal": 22}},
            {"t": 0.28, "pelvisPos": [0, -6], "rot": {"Bone_Body": -8, "Bone_Head": 6, "Bone_Collar": -6, "Bone_Tail": 12, "Bone_WingNear": 34, "Bone_WingFar": -28, "Bone_LegNear": -30, "Bone_LegFar": 32, "Bone_CastSeal": 16}},
            {"t": 0.42, "pelvisPos": [0, 18], "rot": {"Bone_Body": -4, "Bone_Head": 3, "Bone_Collar": -10, "Bone_Tail": -6, "Bone_WingNear": -18, "Bone_WingFar": 20, "Bone_LegNear": -4, "Bone_LegFar": 4, "Bone_CastSeal": 10}},
            {"t": 0.56, "pelvisPos": [0, -6], "rot": {"Bone_Body": -8, "Bone_Head": 6, "Bone_Collar": -6, "Bone_Tail": -18, "Bone_WingNear": 34, "Bone_WingFar": -28, "Bone_LegNear": 32, "Bone_LegFar": -30, "Bone_CastSeal": 12}},
        ],
    },
    "attack": {
        "fps": 30, "durationSec": 0.50, "loop": False, "eventName": "OnAttackImpact", "eventTimeSec": 0.233, "expression": "Normal",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, 0], "rot": {"Bone_Body": 0, "Bone_Head": 0, "Bone_Collar": 0, "Bone_Tail": 0, "Bone_WingNear": 0, "Bone_WingFar": 0, "Bone_LegNear": 0, "Bone_LegFar": 0, "Bone_CastSeal": 0}},
            {"t": 0.133, "pelvisPos": [-18, 12], "rot": {"Bone_Body": 16, "Bone_Head": 10, "Bone_Collar": 8, "Bone_Tail": 22, "Bone_WingNear": 52, "Bone_WingFar": -44, "Bone_LegNear": -18, "Bone_LegFar": 14, "Bone_CastSeal": -16}},
            {"t": 0.233, "pelvisPos": [34, 24], "rot": {"Bone_Body": -20, "Bone_Head": -16, "Bone_Collar": -16, "Bone_Tail": -30, "Bone_WingNear": -36, "Bone_WingFar": 38, "Bone_LegNear": 36, "Bone_LegFar": -30, "Bone_CastSeal": 36}},
            {"t": 0.367, "pelvisPos": [14, 6], "rot": {"Bone_Body": -8, "Bone_Head": -6, "Bone_Collar": -6, "Bone_Tail": -12, "Bone_WingNear": -12, "Bone_WingFar": 14, "Bone_LegNear": 14, "Bone_LegFar": -12, "Bone_CastSeal": 14}},
            {"t": 0.50, "pelvisPos": [0, 0], "rot": {"Bone_Body": 0, "Bone_Head": 0, "Bone_Collar": 0, "Bone_Tail": 0, "Bone_WingNear": 0, "Bone_WingFar": 0, "Bone_LegNear": 0, "Bone_LegFar": 0, "Bone_CastSeal": 0}},
        ],
    },
    "cast": {
        "fps": 30, "durationSec": 0.733, "loop": False, "eventName": "OnCastRelease", "eventTimeSec": 0.40, "expression": "Normal",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, 0], "rot": {"Bone_Body": 0, "Bone_Head": 0, "Bone_Collar": 0, "Bone_Tail": 0, "Bone_WingNear": 0, "Bone_WingFar": 0, "Bone_LegNear": 0, "Bone_LegFar": 0, "Bone_CastSeal": 0}},
            {"t": 0.20, "pelvisPos": [-6, 22], "rot": {"Bone_Body": 18, "Bone_Head": -12, "Bone_Collar": -10, "Bone_Tail": -18, "Bone_WingNear": 58, "Bone_WingFar": -52, "Bone_LegNear": 22, "Bone_LegFar": -16, "Bone_CastSeal": 46}},
            {"t": 0.40, "pelvisPos": [8, 34], "rot": {"Bone_Body": 24, "Bone_Head": 14, "Bone_Collar": -14, "Bone_Tail": -30, "Bone_WingNear": -28, "Bone_WingFar": 32, "Bone_LegNear": 28, "Bone_LegFar": -20, "Bone_CastSeal": 88}},
            {"t": 0.567, "pelvisPos": [4, 12], "rot": {"Bone_Body": 8, "Bone_Head": 5, "Bone_Collar": -5, "Bone_Tail": -10, "Bone_WingNear": 12, "Bone_WingFar": -10, "Bone_LegNear": 10, "Bone_LegFar": -8, "Bone_CastSeal": 30}},
            {"t": 0.733, "pelvisPos": [0, 0], "rot": {"Bone_Body": 0, "Bone_Head": 0, "Bone_Collar": 0, "Bone_Tail": 0, "Bone_WingNear": 0, "Bone_WingFar": 0, "Bone_LegNear": 0, "Bone_LegFar": 0, "Bone_CastSeal": 0}},
        ],
    },
    "hit": {
        "fps": 30, "durationSec": 0.30, "loop": False, "eventName": "", "eventTimeSec": -1.0, "expression": "Hit",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, 0], "rot": {"Bone_Body": 0, "Bone_Head": 0, "Bone_Collar": 0, "Bone_Tail": 0, "Bone_WingNear": 0, "Bone_WingFar": 0, "Bone_LegNear": 0, "Bone_LegFar": 0, "Bone_CastSeal": 0}},
            {"t": 0.10, "pelvisPos": [-24, 10], "rot": {"Bone_Body": 18, "Bone_Head": 20, "Bone_Collar": 14, "Bone_Tail": 26, "Bone_WingNear": 44, "Bone_WingFar": -38, "Bone_LegNear": 20, "Bone_LegFar": -16, "Bone_CastSeal": -22}},
            {"t": 0.20, "pelvisPos": [-10, 4], "rot": {"Bone_Body": 8, "Bone_Head": 9, "Bone_Collar": 6, "Bone_Tail": 12, "Bone_WingNear": 18, "Bone_WingFar": -14, "Bone_LegNear": 8, "Bone_LegFar": -6, "Bone_CastSeal": -10}},
            {"t": 0.30, "pelvisPos": [0, 0], "rot": {"Bone_Body": 0, "Bone_Head": 0, "Bone_Collar": 0, "Bone_Tail": 0, "Bone_WingNear": 0, "Bone_WingFar": 0, "Bone_LegNear": 0, "Bone_LegFar": 0, "Bone_CastSeal": 0}},
        ],
    },
}

QUADRUPED_ZODIAC = [
    ("31-zodiac-rat", 240), ("31-zodiac-rat-spring", 240),
    ("32-zodiac-ox", 230), ("32-zodiac-ox-spring", 230),
    ("33-zodiac-tiger", 255), ("33-zodiac-tiger-spring", 255),
    ("34-zodiac-rabbit", 210), ("34-zodiac-rabbit-spring", 210),
    ("37-zodiac-horse", 285), ("37-zodiac-horse-spring", 285),
    ("38-zodiac-goat", 215), ("38-zodiac-goat-spring", 215),
    ("41-zodiac-dog", 245), ("41-zodiac-dog-spring", 245),
    ("42-zodiac-pig", 195), ("42-zodiac-pig-spring", 195),
]

DRAGON_ZODIAC = ["35-zodiac-dragon", "35-zodiac-dragon-spring"]
SNAKE_ZODIAC = ["36-zodiac-snake", "36-zodiac-snake-spring"]
AVIAN_ZODIAC = ["40-zodiac-rooster", "40-zodiac-rooster-spring"]
BIPEDAL_ZODIAC = [
    ("39-zodiac-monkey", "01_sun_wukong.json", "weapon_peach_branch", "prop_peach_seal", 380, -34.0),
    ("39-zodiac-monkey-spring", "01_sun_wukong.json", "weapon_peach_branch", "prop_peach_seal", 380, -34.0),
]


def write_profile(slug: str, data: dict, kind: str) -> None:
    out = PET_PROFILES_DIR / f"{slug}.json"
    out.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"WROTE pet_profiles/{out.name} ({kind})")


def main() -> None:
    PET_PROFILES_DIR.mkdir(parents=True, exist_ok=True)

    CAST_SEAL_OVERRIDES = {
        "35-zodiac-dragon-spring": [896.0, 372.0],
        "42-zodiac-pig": [902.0, 366.0],
        "42-zodiac-pig-spring": [908.0, 366.0],
    }

    for slug, tail_h in QUADRUPED_ZODIAC:
        layout = copy.deepcopy(QUADRUPED_LAYOUT)
        for p in layout["parts"]:
            if p["id"] == "tail":
                p["targetHeight"] = tail_h
        if slug in CAST_SEAL_OVERRIDES:
            for b in layout["bones"]:
                if b["name"] == "Bone_CastSeal":
                    b["pos"] = list(CAST_SEAL_OVERRIDES[slug])
        write_profile(slug, {
            "characterId": slug,
            "psbFilename": f"{slug}_rig.psb",
            "sheetAGrid": [
                ["head_normal", 0, 0], ["head_hit", 1, 0], ["tail", 2, 0],
                ["torso_body", 0, 1], ["collar_ornament", 1, 1], ["prop_cast_seal", 2, 1],
            ],
            "sheetBGrid": [
                ["leg_front_near", 0, 0], ["leg_front_far", 1, 0], ["head_crest", 2, 0],
                ["leg_back_near", 0, 1], ["leg_back_far", 1, 1], ["saddle_charm", 2, 1],
            ],
            "layout": layout,
            "clips": copy.deepcopy(QUADRUPED_CLIPS),
        }, "zodiac-quadruped")

    for slug in DRAGON_ZODIAC:
        layout = copy.deepcopy(DRAGON_LAYOUT)
        if slug in CAST_SEAL_OVERRIDES:
            for b in layout["bones"]:
                if b["name"] == "Bone_CastSeal":
                    b["pos"] = list(CAST_SEAL_OVERRIDES[slug])
        write_profile(slug, {
            "characterId": slug,
            "psbFilename": f"{slug}_rig.psb",
            "sheetAGrid": [
                ["head_normal", 0, 0], ["head_hit", 1, 0], ["tail_tip", 2, 0],
                ["body_front", 0, 1], ["body_mid", 1, 1], ["prop_cast_seal", 2, 1],
            ],
            "sheetBGrid": [
                ["claw_front_near", 0, 0], ["claw_front_far", 1, 0], ["cloud_base", 2, 0],
                ["claw_back_near", 0, 1], ["claw_back_far", 1, 1], ["collar_mane", 2, 1],
            ],
            "layout": layout,
            "clips": copy.deepcopy(DRAGON_CLIPS),
        }, "zodiac-dragon")

    for slug in SNAKE_ZODIAC:
        write_profile(slug, {
            "characterId": slug,
            "psbFilename": f"{slug}_rig.psb",
            "sheetAGrid": [
                ["head_normal", 0, 0], ["head_hit", 1, 0], ["tail_tip", 2, 0],
                ["coil_upper", 0, 1], ["coil_lower", 1, 1], ["prop_cast_seal", 2, 1],
            ],
            "sheetBGrid": [
                ["cloud_base", 0, 0], ["collar_ribbon", 1, 0], ["lotus_crown", 2, 0],
                ["spirit_ribbon_left", 0, 1], ["spirit_ribbon_right", 1, 1], ["back_aura", 2, 1],
            ],
            "layout": copy.deepcopy(SNAKE_LAYOUT),
            "clips": copy.deepcopy(SNAKE_CLIPS),
        }, "zodiac-snake")

    for slug in AVIAN_ZODIAC:
        write_profile(slug, {
            "characterId": slug,
            "psbFilename": f"{slug}_rig.psb",
            "sheetAGrid": [
                ["head_normal", 0, 0], ["head_hit", 1, 0], ["tail_plume", 2, 0],
                ["torso_body", 0, 1], ["collar_ruff", 1, 1], ["prop_cast_seal", 2, 1],
            ],
            "sheetBGrid": [
                ["wing_near", 0, 0], ["wing_far", 1, 0], ["head_comb", 2, 0],
                ["leg_near", 0, 1], ["leg_far", 1, 1], ["tail_ribbon", 2, 1],
            ],
            "layout": copy.deepcopy(AVIAN_LAYOUT),
            "clips": copy.deepcopy(AVIAN_CLIPS),
        }, "zodiac-avian")

    for slug, base_tpl, weapon_id, prop_id, weapon_h, weapon_angle in BIPEDAL_ZODIAC:
        prof = json.loads((CHAR_PROFILES_DIR / base_tpl).read_text(encoding="utf-8"))
        prof["characterId"] = slug
        prof["psbFilename"] = f"{slug}_rig.psb"
        prof["layout"]["pixelsPerUnit"] = 118.0
        old_w, old_p = prof["weaponsCellNames"]
        prof["weaponsCellNames"] = [weapon_id, prop_id]
        for p in prof["layout"]["parts"]:
            if p["id"] == old_w:
                p["id"] = weapon_id
                p["targetHeight"] = weapon_h
                p["restAngle"] = weapon_angle
            elif p["id"] == old_p:
                p["id"] = prop_id
        write_profile(slug, prof, "zodiac-bipedal-monkey")


if __name__ == "__main__":
    main()
