#!/usr/bin/env python3
"""Generate Wave 3 (Three Kingdoms & Water Margin) Unity 2D Skeletal Rig profiles:
- 8 Playable Heroes x 4 Styles = 32 hero profiles (5 clips @ 30fps, WITH `run`)
- 8 Battle-Only Pets = 8 pet profiles (4 clips @ 30fps: idle/attack/cast/hit, NO `run`)
- 8 Battle-Only Monsters/Bosses = 8 monster profiles (4 clips @ 30fps: idle/attack/cast/hit, NO `run`)
"""
from __future__ import annotations

import copy
import json
from pathlib import Path

BASE_DIR = Path(__file__).resolve().parent
PROFILES_DIR = BASE_DIR / "profiles"
PET_PROFILES_DIR = BASE_DIR / "pet_profiles"
MONSTER_PROFILES_DIR = BASE_DIR / "monster_profiles"

# (base_slug, weapon_id, prop_id, weapon_h, weapon_angle, weapon_pivot)
WAVE3_HEROES = [
    ("17_liu_bei", "weapon_twin_swords", "prop_benevolence_seal", 355, -62.0, [0.50, 0.24]),
    ("18_zhang_fei", "weapon_serpent_lance", "prop_thunder_roar_seal", 495, -68.0, [0.50, 0.40]),
    ("19_cao_cao", "weapon_yitian_sword", "prop_wei_star_seal", 365, -62.0, [0.50, 0.24]),
    ("20_sun_shangxiang", "weapon_phoenix_bow", "prop_phoenix_arrow_seal", 340, -56.0, [0.50, 0.45]),
    ("21_song_jiang", "weapon_liangshan_sword", "prop_rain_star_seal", 355, -62.0, [0.50, 0.24]),
    ("22_wu_yong", "weapon_jade_fan", "prop_star_compass_seal", 300, -64.0, [0.50, 0.22]),
    ("23_lu_junyi", "weapon_qilin_staff", "prop_qilin_jade_seal", 485, -68.0, [0.50, 0.40]),
    ("24_yan_qing", "weapon_jade_crossbow", "prop_lotus_flute_seal", 315, -54.0, [0.46, 0.42]),
]

STYLE_TEMPLATES = [
    ("", "jq_02_zhao_yun.json"),       # Style 1 D3-CRISP HD (seamless 13-part grid + 2.1-2.2 chibi ratio)
    ("jq_", "jq_02_zhao_yun.json"),    # Style 2 Jade-Q
    ("cg_", "cg_02_zhao_yun.json"),    # Style 3 Classic Guofeng (2.5 ratio)
    ("wxq_", "wxq_02_zhao_yun.json"),  # Style 4 Wuxia Jade (2.5 ratio)
]

# (pet_slug, template_file)
WAVE3_PETS = [
    ("43-jueying-horse", "21-chitu-horse.json"),
    ("44-zhuahuang-horse", "21-chitu-horse.json"),
    ("45-muniu-liuma", "21-chitu-horse.json"),
    ("46-nanman-elephant", "21-chitu-horse.json"),
    ("47-yushizi-horse", "21-chitu-horse.json"),
    ("48-huarong-eagle", "40-zodiac-rooster.json"),
    ("49-shiqian-cat", "21-chitu-horse.json"),
    ("50-zhangshun-otter", "21-chitu-horse.json"),
]

# (monster_slug, weapon_id, prop_id, weapon_h, weapon_angle, weapon_pivot)
WAVE3_MONSTERS = [
    ("m01_huangjin_soldier", "weapon_yellow_spear", "prop_yellow_cloud_seal", 470, -68.0, [0.50, 0.40]),
    ("m02_zhang_jiao", "weapon_thunder_staff", "prop_sky_thunder_seal", 475, -66.0, [0.50, 0.36]),
    ("m03_dong_zhuo", "weapon_xiliang_mace", "prop_crimson_flame_seal", 430, -64.0, [0.50, 0.32]),
    ("m04_hua_xiong", "weapon_iron_broadsword", "prop_sishui_iron_seal", 420, -64.0, [0.50, 0.30]),
    ("m05_huangnigang_bandit", "weapon_ring_saber", "prop_bandit_gong_seal", 375, -60.0, [0.50, 0.26]),
    ("m06_zheng_tu", "weapon_iron_cleaver", "prop_butcher_scale_seal", 345, -58.0, [0.50, 0.28]),
    ("m07_lianhuan_cavalry", "weapon_chain_mace", "prop_iron_chain_seal", 390, -62.0, [0.50, 0.32]),
    ("m08_fang_la", "weapon_phoenix_blade", "prop_jiangnan_flame_seal", 390, -62.0, [0.50, 0.26]),
]


def _apply_weapon_and_prop(prof: dict, rig_id: str, weapon_id: str, prop_id: str,
                           weapon_h: int, weapon_angle: float, weapon_pivot: list[float],
                           battle_only: bool) -> dict:
    p = copy.deepcopy(prof)
    p["characterId"] = rig_id
    p["psbFilename"] = f"{rig_id}_rig.psb"
    p["weaponsCellNames"] = [weapon_id, prop_id]
    for part in p["layout"]["parts"]:
        if part["id"].startswith("weapon_"):
            part["id"] = weapon_id
            part["targetHeight"] = weapon_h
            part["restAngle"] = weapon_angle
            part["pivot"] = weapon_pivot
        elif part["id"].startswith("prop_"):
            part["id"] = prop_id
    if battle_only and "run" in p["clips"]:
        del p["clips"]["run"]
    return p


def main() -> None:
    PROFILES_DIR.mkdir(parents=True, exist_ok=True)
    PET_PROFILES_DIR.mkdir(parents=True, exist_ok=True)
    MONSTER_PROFILES_DIR.mkdir(parents=True, exist_ok=True)

    written = 0

    # 1. 32 Hero profiles (5 clips including run)
    for prefix, tpl_name in STYLE_TEMPLATES:
        tpl = json.loads((PROFILES_DIR / tpl_name).read_text(encoding="utf-8"))
        for base_slug, w_id, p_id, w_h, w_ang, w_piv in WAVE3_HEROES:
            rig_id = f"{prefix}{base_slug}"
            prof = _apply_weapon_and_prop(tpl, rig_id, w_id, p_id, w_h, w_ang, w_piv, battle_only=False)
            assert "run" in prof["clips"], f"Hero {rig_id} must keep run clip"
            out = PROFILES_DIR / f"{rig_id}.json"
            out.write_text(json.dumps(prof, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
            written += 1

    # 2. 8 Wave 3 Pet profiles (5 clips including upgraded 8-phase run)
    for pet_slug, tpl_name in WAVE3_PETS:
        tpl = json.loads((PET_PROFILES_DIR / tpl_name).read_text(encoding="utf-8"))
        prof = copy.deepcopy(tpl)
        prof["characterId"] = pet_slug
        prof["psbFilename"] = f"{pet_slug}_rig.psb"
        assert set(prof["clips"].keys()) == {"idle", "run", "attack", "cast", "hit"}, f"Pet {pet_slug} clips mismatch"
        out = PET_PROFILES_DIR / f"{pet_slug}.json"
        out.write_text(json.dumps(prof, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        written += 1

    # 3. 8 Wave 3 Monster profiles (5 clips including biped knee-bend + arm-swing run)
    mon_tpl = json.loads((PROFILES_DIR / "jq_02_zhao_yun.json").read_text(encoding="utf-8"))
    for mon_slug, w_id, p_id, w_h, w_ang, w_piv in WAVE3_MONSTERS:
        prof = _apply_weapon_and_prop(mon_tpl, mon_slug, w_id, p_id, w_h, w_ang, w_piv, battle_only=False)
        assert set(prof["clips"].keys()) == {"idle", "run", "attack", "cast", "hit"}, f"Monster {mon_slug} clips mismatch"
        out = MONSTER_PROFILES_DIR / f"{mon_slug}.json"
        out.write_text(json.dumps(prof, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        written += 1

    print(f"Generated {written} Wave 3 profiles (32 heroes with run + 8 battle pets + 8 battle monsters).")


if __name__ == "__main__":
    main()
