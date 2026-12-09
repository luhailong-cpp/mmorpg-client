#!/usr/bin/env python3
"""Generate Style 5 (Soft Pastel / Warm Gouache Guofeng, prefix sp_) Unity 2D Skeletal Rig profiles for all 32 heroes."""
from __future__ import annotations

import copy
import json
from pathlib import Path

PROFILES_DIR = Path(__file__).resolve().parent / "profiles"

ALL_32_BASE_HERO_IDS = [
    "01_sun_wukong", "02_zhao_yun", "03_wu_song", "04_nezha",
    "05_tieshan_gongzhu", "06_diao_chan", "07_hu_sanniang", "08_daji",
    "09_lv_bu", "10_guan_yu", "11_zhuge_liang", "12_lin_chong",
    "13_lu_zhishen", "14_li_kui", "15_erlangshen", "16_sha_wujing",
    "17_liu_bei", "18_zhang_fei", "19_cao_cao", "20_sun_shangxiang",
    "21_song_jiang", "22_wu_yong", "23_lu_junyi", "24_yan_qing",
    "25_zhou_yu", "26_ma_chao", "27_huang_zhong", "28_sima_yi",
    "29_hua_rong", "30_shi_jin", "31_qin_ming", "32_ruan_xiaoqi",
]


def main() -> None:
    count = 0
    for base_id in ALL_32_BASE_HERO_IDS:
        src = PROFILES_DIR / f"wxq_{base_id}.json"
        if not src.is_file():
            raise FileNotFoundError(f"Missing base profile: {src}")
        prof = copy.deepcopy(json.loads(src.read_text(encoding="utf-8")))
        sp_id = f"sp_{base_id}"
        prof["characterId"] = sp_id
        prof["psbFilename"] = f"{sp_id}_rig.psb"
        out = PROFILES_DIR / f"{sp_id}.json"
        out.write_text(json.dumps(prof, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        count += 1
    print(f"Generated {count} Style 5 (sp_) hero profiles (all 32 heroes with 30fps run + 4 battle clips).")


if __name__ == "__main__":
    main()
