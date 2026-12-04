#!/usr/bin/env python3
"""Generate Stage 2 Unity 2D Skeletal Rig profiles (8 remaining Base Classics + 16 Spring Festival skins) with tuned crown/plume & weapon grips."""
from __future__ import annotations

import copy
import json
from pathlib import Path

PROFILES_DIR = Path(__file__).resolve().parent / "profiles"

# (role_id, weapon_id, prop_id, weapon_h, weapon_angle, weapon_pivot, weapon_offset, feathers_bone_pos, feathers_pivot, feathers_h)
STAGE2A_ROLES = [
    ("09_lv_bu", "weapon_halberd", "prop_war_crest", 520, -34.0, [0.50, 0.28], [16.0, 12.0], [504.0, 294.0], [0.50, 0.10], 225),
    ("10_guan_yu", "weapon_guandao", "prop_jade_dragon", 500, -34.0, [0.50, 0.28], [18.0, 14.0], [472.0, 344.0], [0.82, 0.18], 205),
    ("11_zhuge_liang", "weapon_feather_fan", "prop_bagua_orb", 300, -36.0, [0.50, 0.18], [10.0, 10.0], [462.0, 342.0], [0.85, 0.20], 205),
    ("12_lin_chong", "weapon_serpent_spear", "prop_snow_emblem", 515, -34.0, [0.50, 0.28], [16.0, 12.0], [476.0, 336.0], [0.80, 0.18], 205),
    ("13_lu_zhishen", "weapon_zen_staff", "prop_beads_seal", 500, -34.0, [0.50, 0.28], [18.0, 14.0], [468.0, 352.0], [0.84, 0.18], 195),
    ("14_li_kui", "weapon_twin_axe_main", "prop_twin_axe_off", 340, -32.0, [0.50, 0.22], [16.0, 14.0], [466.0, 358.0], [0.84, 0.20], 195),
    ("15_erlangshen", "weapon_trident", "prop_heaven_eye", 520, -34.0, [0.50, 0.28], [16.0, 12.0], [502.0, 294.0], [0.50, 0.10], 220),
    ("16_sha_wujing", "weapon_crescent_spade", "prop_river_pearl", 500, -34.0, [0.50, 0.28], [18.0, 14.0], [470.0, 346.0], [0.80, 0.18], 205),
]

ALL_16_BASE_IDS = [
    "01_sun_wukong",
    "02_zhao_yun",
    "03_wu_song",
    "04_nezha",
    "05_tieshan_gongzhu",
    "06_diao_chan",
    "07_hu_sanniang",
    "08_daji",
    "09_lv_bu",
    "10_guan_yu",
    "11_zhuge_liang",
    "12_lin_chong",
    "13_lu_zhishen",
    "14_li_kui",
    "15_erlangshen",
    "16_sha_wujing",
]


def main() -> None:
    template = json.loads((PROFILES_DIR / "02_zhao_yun.json").read_text(encoding="utf-8"))

    for (
        role_id, weapon_id, prop_id, weapon_h, weapon_angle,
        weapon_pivot, weapon_offset, feathers_pos, feathers_pivot, feathers_h
    ) in STAGE2A_ROLES:
        prof = copy.deepcopy(template)
        prof["characterId"] = role_id
        prof["psbFilename"] = f"{role_id}_rig.psb"
        prof["weaponsCellNames"] = [weapon_id, prop_id]
        for b in prof["layout"]["bones"]:
            if b["name"] == "Bone_Feathers":
                b["pos"] = feathers_pos
        for p in prof["layout"]["parts"]:
            if p["id"] == "helmet_plume":
                p["pivot"] = feathers_pivot
                p["targetHeight"] = feathers_h
            elif p["id"] == "weapon_silver_spear":
                p["id"] = weapon_id
                p["targetHeight"] = weapon_h
                p["restAngle"] = weapon_angle
                p["pivot"] = weapon_pivot
                p["offset"] = weapon_offset
            elif p["id"] == "prop_dragon_seal":
                p["id"] = prop_id
                if role_id == "14_li_kui":
                    p["targetHeight"] = 210
                    p["pivot"] = [0.50, 0.22]
        out = PROFILES_DIR / f"{role_id}.json"
        out.write_text(json.dumps(prof, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        print(f"WROTE {out.name}")

    # Re-generate all 16 Spring profiles inheriting exact tuned base geometry 1:1
    for base_id in ALL_16_BASE_IDS:
        base_prof = json.loads((PROFILES_DIR / f"{base_id}.json").read_text(encoding="utf-8"))
        spring_id = f"{base_id}_spring"
        sp = copy.deepcopy(base_prof)
        sp["characterId"] = spring_id
        sp["psbFilename"] = f"{spring_id}_rig.psb"
        out = PROFILES_DIR / f"{spring_id}.json"
        out.write_text(json.dumps(sp, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        print(f"WROTE {out.name}")


if __name__ == "__main__":
    main()
