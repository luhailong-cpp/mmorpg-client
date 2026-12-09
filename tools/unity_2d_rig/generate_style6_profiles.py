#!/usr/bin/env python3
"""Generate Style 6 (Painterly Storybook Guofeng, prefix pb_) Unity 2D Skeletal Rig profiles for all 32 heroes."""
from __future__ import annotations

import copy
import json
from pathlib import Path

from generate_style5_profiles import ALL_32_BASE_HERO_IDS, PROFILES_DIR


def main() -> None:
    count = 0
    for base_id in ALL_32_BASE_HERO_IDS:
        src = PROFILES_DIR / f"wxq_{base_id}.json"
        if not src.is_file():
            raise FileNotFoundError(f"Missing base profile: {src}")
        prof = copy.deepcopy(json.loads(src.read_text(encoding="utf-8")))
        pb_id = f"pb_{base_id}"
        prof["characterId"] = pb_id
        prof["psbFilename"] = f"{pb_id}_rig.psb"
        (PROFILES_DIR / f"{pb_id}.json").write_text(json.dumps(prof, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        count += 1
    print(f"Generated {count} Style 6 (pb_) hero profiles (all 32 heroes with 30fps run + 4 battle clips).")


if __name__ == "__main__":
    main()
