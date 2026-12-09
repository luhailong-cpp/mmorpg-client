#!/usr/bin/env python3
"""Generate Style 5 (Warm Gouache Guofeng) rideable 2D Skeletal Mount profiles (6 mounts, 30fps idle + run only).

Each mount embeds:
- `Bone_Seat` (child of `Bone_Body` / `Bone_CoilUpper`) so any of the 176 existing 2D skeletal heroes rides naturally
  with the mount's 30fps idle breathing & gallop/soar/swim rhythm;
- `layout.mountSeat` metadata (`bone`, `riderScale`, `riderSortingOrder`, `riderOffset`, seated leg angles);
- Foreground near-side overlay (`saddle_charm` stirrup / `wing_near` / `spirit_ribbon_left` near fin) sorted at
  `order = 85` (> rider nested SortingGroup `70`) for genuine 2.5D straddle occlusion!
"""
from __future__ import annotations

import copy
import json
from pathlib import Path

BASE_DIR = Path(__file__).resolve().parent
PET_PROFILES_DIR = BASE_DIR / "pet_profiles"
MOUNT_PROFILES_DIR = BASE_DIR / "mount_profiles"

# (mount_id, anatomy, template_file, seat_parent, seat_pos, rider_scale, rider_offset, fg_part_id)
# Note: Hero Root is at boot bottom (Pelvis is ~2.24 Unity units above Root); placing Bone_Seat at stirrup height
# seats the hero's hips right on the saddle cushion while tucking their boots cleanly behind the order=85 stirrup/wing/fin!
STYLE5_MOUNTS = [
    ("mt01_jade_pony", "quadruped", "21-chitu-horse.json", "Bone_Body", [468.0, 770.0], 0.84, [0.0, 0.0], "saddle_charm"),
    ("mt02_chitu_steed", "quadruped", "21-chitu-horse.json", "Bone_Body", [468.0, 770.0], 0.84, [0.0, 0.0], "saddle_charm"),
    ("mt03_dilu_steed", "quadruped", "21-chitu-horse.json", "Bone_Body", [468.0, 770.0], 0.84, [0.0, 0.0], "saddle_charm"),
    ("mt04_yushizi_steed", "quadruped", "21-chitu-horse.json", "Bone_Body", [468.0, 770.0], 0.84, [0.0, 0.0], "saddle_charm"),
    ("mt05_auspicious_crane", "winged", "40-zodiac-rooster.json", "Bone_Body", [478.0, 758.0], 0.82, [0.0, 0.0], "wing_near"),
    ("mt06_golden_koi", "floating_koi", "36-zodiac-snake.json", "Bone_CoilUpper", [476.0, 746.0], 0.82, [0.0, 0.0], "spirit_ribbon_left"),
]


def _tune_mount_profile(
    tpl: dict,
    mount_id: str,
    anatomy: str,
    seat_parent: str,
    seat_pos: list[float],
    rider_scale: float,
    rider_offset: list[float],
    fg_part_id: str,
) -> dict:
    prof = copy.deepcopy(tpl)
    prof["characterId"] = mount_id
    prof["psbFilename"] = f"{mount_id}_rig.psb"

    # Larger rideable mount world scale (heroes = 104 PPU, rideable mounts = 88 PPU -> plush equestrian ratio)
    prof["layout"]["pixelsPerUnit"] = 88.0

    # Keep ONLY 30fps locomotion clips: idle + run (main city / overworld mount locomotion)
    prof["clips"] = {k: prof["clips"][k] for k in ("idle", "run") if k in prof["clips"]}
    assert set(prof["clips"].keys()) == {"idle", "run"}, f"{mount_id} must have idle & run clips"

    # Add Bone_Seat under spine/body so the seated rider rides every bounce & lean automatically
    prof["layout"]["bones"].append({
        "name": "Bone_Seat",
        "parent": seat_parent,
        "pos": seat_pos,
        "length": 64.0,
    })

    # Re-index sorting orders: mount body/far parts <= 65, rider nested SortingGroup = 70, foreground stirrup/wing/fin = 85
    for p in prof["layout"]["parts"]:
        pid = p["id"]
        if pid == fg_part_id:
            p["order"] = 85
            if anatomy == "quadruped":
                # Position golden stirrup + saddle flap cleanly over rider's near leg/boot
                p["bone"] = "Bone_Body"
                p["pivot"] = [0.50, 0.85]
                p["targetHeight"] = 165
                p["offset"] = [-14.0, 32.0]
        elif pid == "prop_cast_seal":
            # Repurpose Sheet A cell (2,1) as saddle blanket / auspicious saddle ornament tucked on the back (NOT floating!)
            p["bone"] = seat_parent
            p["order"] = 44
            p["pivot"] = [0.50, 0.50]
            p["targetHeight"] = 175 if anatomy == "quadruped" else 140
            p["offset"] = [-14.0, -6.0] if anatomy == "quadruped" else [-8.0, -4.0]
        else:
            # Clamp all other mount parts strictly below rider SortingGroup (70)
            if p["order"] >= 68:
                p["order"] = 62 if "head" in pid or "crest" in pid or "comb" in pid or "crown" in pid else 58

    prof["layout"]["mountSeat"] = {
        "bone": "Bone_Seat",
        "riderScale": rider_scale,
        "riderSortingOrder": 70,
        "riderOffset": rider_offset,
        "riderLegFrontAngle": 34.0 if anatomy == "quadruped" else 24.0,
        "riderLegBackAngle": 26.0 if anatomy == "quadruped" else 18.0,
    }
    return prof


def main() -> None:
    MOUNT_PROFILES_DIR.mkdir(parents=True, exist_ok=True)
    for mount_id, anatomy, tpl_name, seat_parent, seat_pos, r_scale, r_off, fg_part in STYLE5_MOUNTS:
        tpl = json.loads((PET_PROFILES_DIR / tpl_name).read_text(encoding="utf-8"))
        prof = _tune_mount_profile(tpl, mount_id, anatomy, seat_parent, seat_pos, r_scale, r_off, fg_part)
        out = MOUNT_PROFILES_DIR / f"{mount_id}.json"
        out.write_text(json.dumps(prof, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        print(f"WROTE {out.name} (anatomy={anatomy}, clips={list(prof['clips'].keys())}, seat={seat_parent})")
    print(f"Generated {len(STYLE5_MOUNTS)} Style 5 mount profiles.")


if __name__ == "__main__":
    main()
