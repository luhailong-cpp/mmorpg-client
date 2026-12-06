#!/usr/bin/env python3
"""Generate Stage 3 Unity 2D Skeletal Rig profiles for all 20 Pure Q Pet appearances (16 Quadruped Beasts + 4 Bipedal Mascots)."""
from __future__ import annotations

import copy
import json
from pathlib import Path

BASE_DIR = Path(__file__).resolve().parent
CHAR_PROFILES_DIR = BASE_DIR / "profiles"
PET_PROFILES_DIR = BASE_DIR / "pet_profiles"

# Perfected 10-Part Quadruped Chibi Beast 30fps Rig Template (zero double-ears, zero visible hip sockets, seal clear of snout!)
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
        {"id": "tail", "bone": "Bone_Tail", "order": 10, "pivot": [0.82, 0.34], "targetHeight": 275, "restAngle": 0.0, "offset": [0.0, 0.0]},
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
        "head_normal": {
            "category": "Face",
            "entries": {
                "Normal": "head_normal",
                "Hit": "head_hit",
            },
        }
    },
}

QUADRUPED_CLIPS = {
    "idle": {
        "fps": 30,
        "durationSec": 1.20,
        "loop": True,
        "eventName": "",
        "eventTimeSec": -1.0,
        "expression": "Normal",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, 0], "rot": {"Bone_Body": 0, "Bone_Head": 0, "Bone_Collar": 0, "Bone_Tail": 0, "Bone_CastSeal": 0, "Bone_LegFN": 0, "Bone_LegFF": 0, "Bone_LegBN": 0, "Bone_LegBF": 0}},
            {"t": 0.30, "pelvisPos": [0, 7], "rot": {"Bone_Body": 1.8, "Bone_Head": -2.5, "Bone_Collar": -2.0, "Bone_Tail": 11.0, "Bone_CastSeal": 8.0, "Bone_LegFN": -2.0, "Bone_LegFF": 2.0, "Bone_LegBN": 2.0, "Bone_LegBF": -2.0}},
            {"t": 0.60, "pelvisPos": [0, 11], "rot": {"Bone_Body": 2.6, "Bone_Head": -4.0, "Bone_Collar": -3.5, "Bone_Tail": -10.0, "Bone_CastSeal": 16.0, "Bone_LegFN": -3.0, "Bone_LegFF": 3.0, "Bone_LegBN": 3.0, "Bone_LegBF": -3.0}},
            {"t": 0.90, "pelvisPos": [0, 5], "rot": {"Bone_Body": 1.0, "Bone_Head": -1.5, "Bone_Collar": -1.0, "Bone_Tail": 7.0, "Bone_CastSeal": 6.0, "Bone_LegFN": -1.0, "Bone_LegFF": 1.0, "Bone_LegBN": 1.0, "Bone_LegBF": -1.0}},
            {"t": 1.20, "pelvisPos": [0, 0], "rot": {"Bone_Body": 0, "Bone_Head": 0, "Bone_Collar": 0, "Bone_Tail": 0, "Bone_CastSeal": 0, "Bone_LegFN": 0, "Bone_LegFF": 0, "Bone_LegBN": 0, "Bone_LegBF": 0}},
        ],
    },
    "run": {
        "fps": 30,
        "durationSec": 0.60,
        "loop": True,
        "eventName": "",
        "eventTimeSec": -1.0,
        "expression": "Normal",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, -8], "rot": {"Bone_Body": 10, "Bone_Head": -8, "Bone_Collar": -8, "Bone_Tail": -22, "Bone_CastSeal": 12, "Bone_LegFN": 34, "Bone_LegFF": 26, "Bone_LegBN": -32, "Bone_LegBF": -26}},
            {"t": 0.15, "pelvisPos": [0, 18], "rot": {"Bone_Body": 4, "Bone_Head": -3, "Bone_Collar": -12, "Bone_Tail": -14, "Bone_CastSeal": 24, "Bone_LegFN": 8, "Bone_LegFF": -6, "Bone_LegBN": -6, "Bone_LegBF": 8}},
            {"t": 0.30, "pelvisPos": [0, -8], "rot": {"Bone_Body": -10, "Bone_Head": 9, "Bone_Collar": -6, "Bone_Tail": 14, "Bone_CastSeal": 18, "Bone_LegFN": -30, "Bone_LegFF": -24, "Bone_LegBN": 32, "Bone_LegBF": 24}},
            {"t": 0.45, "pelvisPos": [0, 16], "rot": {"Bone_Body": -3, "Bone_Head": 3, "Bone_Collar": -10, "Bone_Tail": -8, "Bone_CastSeal": 10, "Bone_LegFN": -6, "Bone_LegFF": 8, "Bone_LegBN": 6, "Bone_LegBF": -8}},
            {"t": 0.60, "pelvisPos": [0, -8], "rot": {"Bone_Body": 10, "Bone_Head": -8, "Bone_Collar": -8, "Bone_Tail": -22, "Bone_CastSeal": 12, "Bone_LegFN": 34, "Bone_LegFF": 26, "Bone_LegBN": -32, "Bone_LegBF": -26}},
        ],
    },
    "attack": {
        "fps": 30,
        "durationSec": 0.50,
        "loop": False,
        "eventName": "OnAttackImpact",
        "eventTimeSec": 0.233,
        "expression": "Normal",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, 0], "rot": {"Bone_Body": 0, "Bone_Head": 0, "Bone_Collar": 0, "Bone_Tail": 0, "Bone_CastSeal": 0, "Bone_LegFN": 0, "Bone_LegFF": 0, "Bone_LegBN": 0, "Bone_LegBF": 0}},
            {"t": 0.133, "pelvisPos": [-20, -14], "rot": {"Bone_Body": 14, "Bone_Head": 10, "Bone_Collar": 8, "Bone_Tail": 24, "Bone_CastSeal": -16, "Bone_LegFN": -20, "Bone_LegFF": -16, "Bone_LegBN": 22, "Bone_LegBF": 18}},
            {"t": 0.233, "pelvisPos": [34, 16], "rot": {"Bone_Body": -18, "Bone_Head": -16, "Bone_Collar": -18, "Bone_Tail": -30, "Bone_CastSeal": 32, "Bone_LegFN": 44, "Bone_LegFF": 38, "Bone_LegBN": -40, "Bone_LegBF": -34}},
            {"t": 0.367, "pelvisPos": [14, -4], "rot": {"Bone_Body": -8, "Bone_Head": -6, "Bone_Collar": -8, "Bone_Tail": -12, "Bone_CastSeal": 12, "Bone_LegFN": 16, "Bone_LegFF": 12, "Bone_LegBN": -14, "Bone_LegBF": -12}},
            {"t": 0.50, "pelvisPos": [0, 0], "rot": {"Bone_Body": 0, "Bone_Head": 0, "Bone_Collar": 0, "Bone_Tail": 0, "Bone_CastSeal": 0, "Bone_LegFN": 0, "Bone_LegFF": 0, "Bone_LegBN": 0, "Bone_LegBF": 0}},
        ],
    },
    "cast": {
        "fps": 30,
        "durationSec": 0.733,
        "loop": False,
        "eventName": "OnCastRelease",
        "eventTimeSec": 0.40,
        "expression": "Normal",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, 0], "rot": {"Bone_Body": 0, "Bone_Head": 0, "Bone_Collar": 0, "Bone_Tail": 0, "Bone_CastSeal": 0, "Bone_LegFN": 0, "Bone_LegFF": 0, "Bone_LegBN": 0, "Bone_LegBF": 0}},
            {"t": 0.20, "pelvisPos": [-8, 16], "rot": {"Bone_Body": 22, "Bone_Head": -10, "Bone_Collar": -10, "Bone_Tail": -20, "Bone_CastSeal": 42, "Bone_LegFN": 38, "Bone_LegFF": 32, "Bone_LegBN": -16, "Bone_LegBF": -12}},
            {"t": 0.40, "pelvisPos": [8, 28], "rot": {"Bone_Body": 28, "Bone_Head": 12, "Bone_Collar": -16, "Bone_Tail": -32, "Bone_CastSeal": 85, "Bone_LegFN": 50, "Bone_LegFF": 44, "Bone_LegBN": -22, "Bone_LegBF": -18}},
            {"t": 0.567, "pelvisPos": [4, 10], "rot": {"Bone_Body": 10, "Bone_Head": 4, "Bone_Collar": -6, "Bone_Tail": -12, "Bone_CastSeal": 30, "Bone_LegFN": 18, "Bone_LegFF": 14, "Bone_LegBN": -8, "Bone_LegBF": -6}},
            {"t": 0.733, "pelvisPos": [0, 0], "rot": {"Bone_Body": 0, "Bone_Head": 0, "Bone_Collar": 0, "Bone_Tail": 0, "Bone_CastSeal": 0, "Bone_LegFN": 0, "Bone_LegFF": 0, "Bone_LegBN": 0, "Bone_LegBF": 0}},
        ],
    },
    "hit": {
        "fps": 30,
        "durationSec": 0.30,
        "loop": False,
        "eventName": "",
        "eventTimeSec": -1.0,
        "expression": "Hit",
        "keyframes": [
            {"t": 0.00, "pelvisPos": [0, 0], "rot": {"Bone_Body": 0, "Bone_Head": 0, "Bone_Collar": 0, "Bone_Tail": 0, "Bone_CastSeal": 0, "Bone_LegFN": 0, "Bone_LegFF": 0, "Bone_LegBN": 0, "Bone_LegBF": 0}},
            {"t": 0.10, "pelvisPos": [-26, 8], "rot": {"Bone_Body": 18, "Bone_Head": 20, "Bone_Collar": 16, "Bone_Tail": 28, "Bone_CastSeal": -24, "Bone_LegFN": 24, "Bone_LegFF": 20, "Bone_LegBN": -18, "Bone_LegBF": -14}},
            {"t": 0.20, "pelvisPos": [-10, 2], "rot": {"Bone_Body": 8, "Bone_Head": 9, "Bone_Collar": 8, "Bone_Tail": 12, "Bone_CastSeal": -10, "Bone_LegFN": 10, "Bone_LegFF": 8, "Bone_LegBN": -8, "Bone_LegBF": -6}},
            {"t": 0.30, "pelvisPos": [0, 0], "rot": {"Bone_Body": 0, "Bone_Head": 0, "Bone_Collar": 0, "Bone_Tail": 0, "Bone_CastSeal": 0, "Bone_LegFN": 0, "Bone_LegFF": 0, "Bone_LegBN": 0, "Bone_LegBF": 0}},
        ],
    },
}

QUADRUPED_PETS = [
    ("21-chitu-horse", 275),
    ("21-chitu-horse-spring", 275),
    ("22-dilu-horse", 275),
    ("22-dilu-horse-spring", 275),
    ("23-jingyang-tiger", 250),
    ("23-jingyang-tiger-spring", 250),
    ("24-white-dragon-horse", 280),
    ("24-white-dragon-horse-spring", 280),
    ("25-xiaotian-dog", 240),
    ("25-xiaotian-dog-spring", 240),
    ("26-nine-tailed-fox", 420),
    ("26-nine-tailed-fox-spring", 420),
    ("27-jade-qilin", 275),
    ("27-jade-qilin-spring", 275),
    ("28-sibuxiang", 275),
    ("28-sibuxiang-spring", 275),
]

BIPEDAL_PETS = [
    ("29-zhubajie", "01_sun_wukong.json", "weapon_nine_rake", "prop_fortune_ingot", 415, -60.0),
    ("29-zhubajie-spring", "01_sun_wukong.json", "weapon_nine_rake", "prop_fortune_ingot", 415, -60.0),
    ("30-yutujing", "06_diao_chan.json", "weapon_moon_pestle", "prop_moon_seal", 370, -44.0),
    ("30-yutujing-spring", "06_diao_chan.json", "weapon_moon_pestle", "prop_moon_seal", 370, -44.0),
]


def main() -> None:
    PET_PROFILES_DIR.mkdir(parents=True, exist_ok=True)

    for slug, tail_h in QUADRUPED_PETS:
        layout = copy.deepcopy(QUADRUPED_LAYOUT)
        for p in layout["parts"]:
            if p["id"] == "tail":
                p["targetHeight"] = tail_h
                if slug.startswith("26-nine-tailed-fox"):
                    p["pivot"] = [0.68, 0.28]
                    p["offset"] = [-18.0, 22.0]
        prof = {
            "characterId": slug,
            "psbFilename": f"{slug}_rig.psb",
            "sheetAGrid": [
                ["head_normal", 0, 0],
                ["head_hit", 1, 0],
                ["tail", 2, 0],
                ["torso_body", 0, 1],
                ["collar_ornament", 1, 1],
                ["prop_cast_seal", 2, 1],
            ],
            "sheetBGrid": [
                ["leg_front_near", 0, 0],
                ["leg_front_far", 1, 0],
                ["head_crest", 2, 0],
                ["leg_back_near", 0, 1],
                ["leg_back_far", 1, 1],
                ["saddle_charm", 2, 1],
            ],
            "layout": layout,
            "clips": copy.deepcopy(QUADRUPED_CLIPS),
        }
        out = PET_PROFILES_DIR / f"{slug}.json"
        out.write_text(json.dumps(prof, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        print(f"WROTE pet_profiles/{out.name} (quadruped-v2)")

    for slug, base_tpl, weapon_id, prop_id, weapon_h, weapon_angle in BIPEDAL_PETS:
        prof = json.loads((CHAR_PROFILES_DIR / base_tpl).read_text(encoding="utf-8"))
        prof["characterId"] = slug
        prof["psbFilename"] = f"{slug}_rig.psb"
        prof["layout"]["pixelsPerUnit"] = 118.0
        old_w, old_p = prof["weaponsCellNames"]
        prof["weaponsCellNames"] = [weapon_id, prop_id]
        if slug.startswith("29-zhubajie"):
            prof["layout"]["parts"] = [p for p in prof["layout"]["parts"] if p["id"] != "crown_feathers"]
        if slug.startswith("30-yutujing"):
            for b in prof["layout"]["bones"]:
                if b["name"] == "Bone_Feathers":
                    b["pos"] = [486.0, 262.0]
                elif b["name"] == "Bone_CloudSeal":
                    b["pos"] = [805.0, 415.0]
        for p in prof["layout"]["parts"]:
            if p["id"] == old_w:
                p["id"] = weapon_id
                p["targetHeight"] = weapon_h
                p["restAngle"] = weapon_angle
            elif p["id"] == old_p:
                p["id"] = prop_id
            elif slug.startswith("30-yutujing") and p["id"] == "hair_ribbons":
                p["order"] = 65
                p["pivot"] = [0.50, 0.10]
                p["targetHeight"] = 240
                p["offset"] = [0.0, 0.0]
        out = PET_PROFILES_DIR / f"{slug}.json"
        out.write_text(json.dumps(prof, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        print(f"WROTE pet_profiles/{out.name} (bipedal)")


if __name__ == "__main__":
    main()
