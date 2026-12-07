#!/usr/bin/env python3
"""Generate Wave 4 (Three Kingdoms & Water Margin) Unity 2D Skeletal Rig profiles:
- 8 Playable Heroes x 4 Styles = 32 hero profiles (5 clips @ 30fps, WITH `run`)
- 8 Battle-Only Pets = 8 pet profiles (4 clips @ 30fps: idle/attack/cast/hit, NO `run`)
- 8 Battle-Only Monsters/Bosses = 8 monster profiles (4 clips @ 30fps: idle/attack/cast/hit, NO `run`)
"""
from __future__ import annotations

import copy
import json
from pathlib import Path

from generate_wave3_profiles import (
    MONSTER_PROFILES_DIR,
    PET_PROFILES_DIR,
    PROFILES_DIR,
    STYLE_TEMPLATES,
    _apply_weapon_and_prop,
)

# (base_slug, weapon_id, prop_id, weapon_h, weapon_angle, weapon_pivot)
WAVE4_HEROES = [
    ("25_zhou_yu", "weapon_chibi_sword", "prop_chibi_phoenix_seal", 365, -62.0, [0.50, 0.24]),
    ("26_ma_chao", "weapon_silver_lion_lance", "prop_xiliang_lion_seal", 495, -68.0, [0.50, 0.40]),
    ("27_huang_zhong", "weapon_golden_longbow", "prop_golden_arrow_seal", 355, -56.0, [0.50, 0.45]),
    ("28_sima_yi", "weapon_obsidian_fan", "prop_wolf_star_seal", 300, -64.0, [0.50, 0.22]),
    ("29_hua_rong", "weapon_silver_bow", "prop_golden_plume_seal", 350, -56.0, [0.50, 0.45]),
    ("30_shi_jin", "weapon_dragon_staff", "prop_nine_dragon_seal", 485, -68.0, [0.50, 0.40]),
    ("31_qin_ming", "weapon_flame_mace", "prop_thunder_flame_seal", 455, -66.0, [0.50, 0.36]),
    ("32_ruan_xiaoqi", "weapon_wave_trident", "prop_aqua_dragon_seal", 485, -68.0, [0.50, 0.40]),
]

# (pet_slug, template_file)
WAVE4_PETS = [
    ("51-fire-phoenix-chick", "40-zodiac-rooster.json"),
    ("52-xiliang-lion", "21-chitu-horse.json"),
    ("53-jiangdong-crane", "40-zodiac-rooster.json"),
    ("54-wei-wolf-pup", "21-chitu-horse.json"),
    ("55-liangshan-carp", "36-zodiac-snake.json"),
    ("56-qingzhou-bear", "21-chitu-horse.json"),
    ("57-jiazhou-hound", "21-chitu-horse.json"),
    ("58-taohua-deer", "21-chitu-horse.json"),
]

# (monster_slug, weapon_id, prop_id, weapon_h, weapon_angle, weapon_pivot)
WAVE4_MONSTERS = [
    ("m09_yuan_shao", "weapon_royal_sword", "prop_hebei_seal", 380, -62.0, [0.50, 0.24]),
    ("m10_yan_liang", "weapon_crescent_blade", "prop_baima_axe_seal", 435, -64.0, [0.50, 0.32]),
    ("m11_meng_huo", "weapon_nanman_spear", "prop_nanman_elephant_seal", 445, -66.0, [0.50, 0.36]),
    ("m12_zhu_rong", "weapon_flame_hoop", "prop_fire_phoenix_seal", 325, -58.0, [0.50, 0.40]),
    ("m13_gao_qiu", "weapon_cuju_scepter", "prop_golden_cuju_seal", 395, -62.0, [0.50, 0.28]),
    ("m14_xi_menqing", "weapon_peony_fan", "prop_gold_ingot_seal", 300, -64.0, [0.50, 0.22]),
    ("m15_zhu_biao", "weapon_zhu_spear", "prop_zhu_banner_seal", 475, -68.0, [0.50, 0.40]),
    ("m16_shi_wengong", "weapon_frost_lance", "prop_frost_arrow_seal", 490, -68.0, [0.50, 0.40]),
]


def main() -> None:
    PROFILES_DIR.mkdir(parents=True, exist_ok=True)
    PET_PROFILES_DIR.mkdir(parents=True, exist_ok=True)
    MONSTER_PROFILES_DIR.mkdir(parents=True, exist_ok=True)

    written = 0
    for prefix, tpl_name in STYLE_TEMPLATES:
        tpl = json.loads((PROFILES_DIR / tpl_name).read_text(encoding="utf-8"))
        for base_slug, w_id, p_id, w_h, w_ang, w_piv in WAVE4_HEROES:
            rig_id = f"{prefix}{base_slug}"
            prof = _apply_weapon_and_prop(tpl, rig_id, w_id, p_id, w_h, w_ang, w_piv, battle_only=False)
            assert "run" in prof["clips"], f"Hero {rig_id} must keep run clip"
            (PROFILES_DIR / f"{rig_id}.json").write_text(json.dumps(prof, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
            written += 1

    for pet_slug, tpl_name in WAVE4_PETS:
        tpl = json.loads((PET_PROFILES_DIR / tpl_name).read_text(encoding="utf-8"))
        prof = copy.deepcopy(tpl)
        prof["characterId"] = pet_slug
        prof["psbFilename"] = f"{pet_slug}_rig.psb"
        prof["clips"].pop("run", None)
        assert set(prof["clips"].keys()) == {"idle", "attack", "cast", "hit"}, f"Pet {pet_slug} clips mismatch"
        (PET_PROFILES_DIR / f"{pet_slug}.json").write_text(json.dumps(prof, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        written += 1

    mon_tpl = json.loads((PROFILES_DIR / "jq_02_zhao_yun.json").read_text(encoding="utf-8"))
    for mon_slug, w_id, p_id, w_h, w_ang, w_piv in WAVE4_MONSTERS:
        prof = _apply_weapon_and_prop(mon_tpl, mon_slug, w_id, p_id, w_h, w_ang, w_piv, battle_only=True)
        assert set(prof["clips"].keys()) == {"idle", "attack", "cast", "hit"}, f"Monster {mon_slug} clips mismatch"
        (MONSTER_PROFILES_DIR / f"{mon_slug}.json").write_text(json.dumps(prof, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        written += 1

    print(f"Generated {written} Wave 4 profiles (32 heroes with run + 8 battle pets + 8 battle monsters).")


if __name__ == "__main__":
    main()
