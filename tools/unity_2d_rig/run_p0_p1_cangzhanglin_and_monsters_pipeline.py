#!/usr/bin/env python3
"""Resumable P0 (07-cangzhanglin) & P1 (8 Legacy Battle Monsters bm01..bm110) 2D Rig Art Pipeline.

Uses %LOCALAPPDATA%\\DaoGameImageApi\\Invoke-ImageApi.ps1 strictly locked to:
  model=gpt-image-2.6-sunburst, quality=max, background=transparent, --workers 3.

Stages:
  --stage profiles : Generate 9 profile JSONs (1 pet + 8 monsters, all 5 clips @ 30fps incl. run)
  --stage masters  : Generate high-def masters for bm01..bm110 & stage 07-cangzhanglin master + 1024 portraits
  --stage sheets   : Generate 18 transparent 3x2 Sheet A & Sheet B PNGs (9 rigs x 2)
  --stage pack     : Slice parts, pack PSB/blueprint/30fps GIFs, sync Unity Art & Resources portraits, QA grids + provenance JSON
"""
from __future__ import annotations

import argparse
from concurrent.futures import ThreadPoolExecutor, as_completed
import copy
import hashlib
import json
from pathlib import Path
import shutil
import sys

import numpy as np
from PIL import Image

SCRIPT_DIR = Path(__file__).resolve().parent
PROFILES_DIR = SCRIPT_DIR / "profiles"
PET_PROFILES_DIR = SCRIPT_DIR / "pet_profiles"
MONSTER_PROFILES_DIR = SCRIPT_DIR / "monster_profiles"

sys.path.insert(0, str(SCRIPT_DIR))
import build_2d_rig_assets as rig_builder  # noqa: E402
import run_wave3_art_pipeline as w3  # noqa: E402

CLIENT_ROOT = w3.CLIENT_ROOT
DEFAULT_IMAGE_REPO = w3.DEFAULT_IMAGE_REPO

PET_OUT_DIR_NAME = "legacy-original-2d-rig"
MONSTER_OUT_DIR_NAME = "battle-legacy-monsters-2d-rig-20261209"
QA_DIR_NAME = "p0-p1-cangzhanglin-monsters-qa-20261209"

# ── P0: 07-cangzhanglin (苍嶂麟, quadruped) ───────────────────────────────────────────────────────

CANGZHANGLIN_SPEC = {
    "id": "07-cangzhanglin",
    "zh": "苍嶂麟",
    "kind": "pet",
    "anatomy": "quadruped",
    "master_rel": "Assets/Resources/World/Pets/QdaoPets20261005/07-cangzhanglin/idle/E/01.png",
    "tail_height": 290,
    "head_detail": (
        "EXACTLY MATCH Reference Image 2 (07-cangzhanglin): adorable soft painterly storybook baby Qilin head with "
        "curved ivory-white antlers with antique-gold floral rings at base, flowing misty blue-grey and pale-celadon "
        "wavy mane hair, soft pink-lined fluffy ears with gold ear ornaments, sparkling pale-teal big eyes, small "
        "antique-gold diamond forehead mark, creamy white muzzle & cheek fluff"
    ),
    "tail": (
        "EXACTLY MATCH Reference Image 2: lush flowing misty blue-grey and cloud-white swirling Qilin cloud-tufted "
        "tail topped with an ornate antique-gold curling tail-base clasp"
    ),
    "torso_body": (
        "EXACTLY MATCH Reference Image 2: plump soft painterly baby Qilin body with snowy white chest fluff and "
        "layered celadon-jade overlapping scale armor plates trimmed in antique gold across shoulders and hips with "
        "small white tassels (CRITICAL: STRICTLY ZERO LEGS, ZERO HEAD, ZERO TAIL attached to torso)"
    ),
    "collar_ornament": (
        "EXACTLY MATCH Reference Image 2: antique-gold Qilin neck collar necklace holding a round pale-celadon jade "
        "cabochon medallion topped with a tiny blush blossom, crimson Chinese knot and ivory silk tassel, plus "
        "trailing pale-ivory silk ribbons"
    ),
    "prop_cast_seal": (
        "soft painterly floating pale-celadon jade and antique-gold auspicious mountain-cloud Qilin crest medallion "
        "matching Reference Image 2's muted celadon-jade, misty blue-grey and antique-gold palette"
    ),
    "leg_desc": (
        "soft painterly baby Qilin leg with misty blue-grey fluffy fur, pale-celadon jade scale shin guard trimmed "
        "in antique gold floral bands and creamy-white cloven hoof with gold trim (ZERO mechanical brass rings at top)"
    ),
    "head_crest": (
        "pair of carved ivory-white Qilin antlers bound with antique-gold cloud-scroll base rings and a wisp of "
        "misty blue-grey mane tuft"
    ),
    "saddle_charm": (
        "ornate pale-celadon jade scale hip-guard ornament with antique-gold floral trim and dangling ivory-and-celadon silk tassels"
    ),
}

# ── P1: 8 Legacy Battle Monsters (bm01..bm110) ────────────────────────────────────────────────────

MONSTER_SPECS: dict[str, dict] = {
    "bm01_wild_wolf": {
        "zh": "野狼",
        "table_id": 1,
        "anatomy": "quadruped",
        "tail_height": 250,
        "desc": (
            "fierce-cute Q-chibi 2-head-tall mountain Wild Wolf RPG battle monster (野狼), sleek steel-grey and "
            "slate-silver fur (#7E8A9E) with pale-ash belly fur, sharp spiky dark-slate dorsal mane ridge along back "
            "and neck, tall pointed wolf ears, bright crimson-red determined eyes (#FF5C48), cute small white fangs "
            "peeking from snout, rugged dark-leather collar with tiny bone fang charm, bushy dark-tipped grey wolf tail, "
            "floating crimson-and-silver wolf claw crest medallion"
        ),
        "head_detail": "fierce-cute steel-grey chibi wolf head with tall pointed ears, bright crimson-red eyes, spiky grey cheek fur and tiny fangs",
        "tail": "bushy steel-grey and dark-slate tipped chibi wolf tail",
        "torso_body": "sturdy steel-grey chibi wolf torso with pale-ash belly and spiky dark-slate dorsal fur ridge (STRICTLY NO LEGS attached)",
        "collar_ornament": "rugged dark-brown leather wolf collar studded with tiny bone fang charm and iron ring",
        "prop_cast_seal": "floating crimson-red and silver-grey wild wolf fang-claw crest medallion",
        "leg_desc": "sturdy steel-grey chibi wolf paw leg with dark slate fur tuft and sharp pale claws",
        "head_crest": "spiky dark-slate wolf forehead fur tuft and tiny bone talisman bead",
        "saddle_charm": "small rugged leather shoulder strap with iron buckle",
    },
    "bm02_mountain_imp": {
        "zh": "山鬼",
        "table_id": 2,
        "anatomy": "biped",
        "weapons": ["weapon_bone_club", "prop_imp_mist_seal"],
        "weapon_tuning": (360, -56.0, [0.50, 0.24]),
        "desc": (
            "mischievous playful Q-chibi 2.1-head-tall Mountain Imp RPG monster (山鬼), lively forest-jade green skin "
            "(#62AA70), big glowing golden-yellow mischievous eyes (#FFD640), pointed goblin ears, twin curved ivory "
            "horns on wild dark-moss messy hair, tattered earthy-brown and forest-leaf primitive mountain vest with "
            "rope sash and small bone beads, wielding a chunky carved pale-ivory ancient bone club, floating misty "
            "jade-and-gold forest imp spirit medallion"
        ),
        "hair_back": "wild messy dark-moss green back hair locks with tiny forest leaves",
        "cape_scarf": "ragged forest-leaf and mossy cloth mountain shoulder mantle with rope tie",
        "torso": "SLEEVELESS earthy-brown tattered cloth and green-leaf primitive mountain imp vest with rope belt and bone beads (NO sleeves)",
        "skirt_front": "layered ragged dark-brown cloth and green forest-leaf front loincloth skirt",
        "skirt_back": "tattered earthy-brown cloth and hanging vine back skirt flap",
        "arm_front": "front right forest-jade green imp arm with rope wrist wrap and empty gripping hand",
        "arm_back": "back left forest-jade green imp arm with rope wrist wrap and mischievous open claw hand",
        "leg_front": "front right forest-jade green imp leg with earthy cloth ankle wrap and rustic foot",
        "leg_back": "back left forest-jade green imp leg with earthy cloth ankle wrap and rustic foot",
        "weapon": "chunky carved pale-ivory ancient bone club wrapped with brown leather grip (upright)",
        "prop": "floating glowing golden-yellow and jade-green mountain spirit mist medallion emblem",
    },
    "bm03_fox_demon": {
        "zh": "狐妖",
        "table_id": 3,
        "anatomy": "quadruped",
        "tail_height": 300,
        "desc": (
            "enchanting mischievous Q-chibi 2-head-tall Three-Tailed Crimson Spirit Fox RPG monster (狐妖), vibrant "
            "vermilion-orange fiery fur (#EA6C40) with creamy-white chest fluff and paws, tall pointed fox ears with "
            "dark-brown tips and small antique-gold ear rings, luminous eerie cyan-turquoise eyes (#7EF0FF) with red "
            "eyeliner accents, crimson-and-gold spirit ribbon collar with jade bead, THREE lush fluffy fanning "
            "vermilion-orange fox tails with cream-white tips, floating glowing cyan-blue fox-fire orb medallion"
        ),
        "head_detail": "sly cute vermilion-orange chibi fox head with tall dark-tipped ears, luminous eerie cyan-turquoise eyes, red corner markings and cream cheeks",
        "tail": "THREE lush fluffy fanning vermilion-orange fox tails with bright cream-white tips joined at one tail root",
        "torso_body": "sleek plump vermilion-orange chibi fox torso with creamy-white belly fluff and small gold-trimmed crimson back sash (STRICTLY NO LEGS attached)",
        "collar_ornament": "crimson silk fox-spirit neck scarf collar with antique-gold filigree clasp and glowing cyan bead",
        "prop_cast_seal": "floating eerie luminous cyan-turquoise and gold fox-fire spirit flame medallion",
        "leg_desc": "slender agile vermilion-orange chibi fox leg with dark-russet sock and dainty cream paw",
        "head_crest": "small antique-gold crescent fox-spirit forehead ornament with cyan gem",
        "saddle_charm": "crimson silk ribbon bow with antique-gold spirit bell charm",
    },
    "bm04_stone_golem": {
        "zh": "石灵",
        "table_id": 4,
        "anatomy": "biped",
        "weapons": ["weapon_moss_boulder", "prop_stone_rune_seal"],
        "weapon_tuning": (320, -48.0, [0.50, 0.28]),
        "desc": (
            "chunky rugged adorable Q-chibi 2.1-head-tall Ancient Mountain Stone Golem RPG monster (石灵), carved "
            "angular slate-grey granite rock blocks (#82868E) covered with vibrant emerald-green moss patches and "
            "crisp glowing ice-blue carved rune lines, square blocky carved stone head with glowing ice-blue eye slits "
            "(#8CE6FF) and lush green moss cap on top, sturdy mossy granite torso with glowing blue core rune, thick "
            "rocky stone arms and stout stone feet, wielding a chunky moss-and-rune carved granite boulder club, "
            "floating glowing ice-blue carved stone rune medallion"
        ),
        "hair_back": "jagged dark-slate granite rear head stone ridge with lush emerald moss tuft",
        "cape_scarf": "carved mossy slate-grey stone shoulder collar slabs with ancient rope vine",
        "torso": "SLEEVELESS chunky stacked slate-grey granite stone block torso with emerald moss patches and glowing ice-blue chest rune (NO arms, NO sleeves)",
        "skirt_front": "carved slate-grey hanging stone waist plates with emerald moss and vine trim",
        "skirt_back": "sturdy dark-slate granite rear waist stone slab with moss patches",
        "arm_front": "front right chunky faceted slate-grey granite stone arm with moss patch and empty stone fist",
        "arm_back": "back left chunky faceted slate-grey granite stone arm with moss patch and empty stone fist",
        "leg_front": "front right stout blocky slate-grey granite stone leg and heavy stone foot with moss",
        "leg_back": "back left stout blocky slate-grey granite stone leg and heavy stone foot with moss",
        "weapon": "chunky mossy slate-grey granite boulder club inscribed with glowing ice-blue runes (upright)",
        "prop": "floating carved slate-stone medallion glowing with bright ice-blue ancient earth rune",
    },
    "bm05_serpent_demon": {
        "zh": "蛇妖",
        "table_id": 5,
        "anatomy": "serpent",
        "desc": (
            "vibrant mischievous Q-chibi 2-head-tall Coiled Emerald Spirit Serpent RPG monster (蛇妖), glossy emerald-jade "
            "scaled serpent body (#4AB870) coiled in three neat stacked tiers with pale chartreuse-gold ribbed belly "
            "plates, raised cobra-like emerald-and-gold patterned neck hood, gleaming golden-amber fierce-cute reptilian "
            "eyes (#FFC83C), tiny white fangs and darting crimson forked tongue, hovering above dark-emerald mountain "
            "mist, floating golden-and-emerald jade venom-orb medallion"
        ),
        "head_detail": "fierce-cute glossy emerald-green chibi serpent head with gleaming golden-amber eyes, raised patterned emerald hood cheeks, tiny fangs and crimson forked tongue",
        "tail_tip": "curling tapered glossy emerald-green scaled serpent tail tip with pale-gold belly plates",
        "coil_upper": "upright S-curved glossy emerald-green scaled serpent upper neck-torso with pale-gold ribbed belly scales (NO head)",
        "coil_lower": "three-tier coiled glossy emerald-green scaled serpent lower body base with pale-gold belly plates",
        "prop_cast_seal": "floating luminous golden-amber and emerald-jade serpent venom-orb medallion",
        "cloud_base": "swirling dark-emerald forest mist and mossy pebble ground swirl base",
        "collar_ribbon": "flared emerald-green and antique-gold cobra-hood neck frill scale collar",
        "lotus_crown": "ornate golden-and-emerald serpent forehead scale crest with amber jewel",
        "spirit_ribbon_left": "swirling translucent emerald-green and gold spirit-mist wisp curving left",
        "spirit_ribbon_right": "swirling translucent emerald-green and gold spirit-mist wisp curving right",
        "back_aura": "circular swirling emerald-jade and golden mist spirit aura ring",
    },
    "bm06_mountain_bandit": {
        "zh": "山贼",
        "table_id": 6,
        "anatomy": "biped",
        "weapons": ["weapon_bandit_saber", "prop_bandit_token"],
        "weapon_tuning": (365, -58.0, [0.50, 0.24]),
        "desc": (
            "lively comedic Q-chibi 2.1-head-tall Mountain Bandit RPG enemy (山贼), cheeky determined grin, warm "
            "amber-orange fiery eyes (#FF7A52), messy dark-brown hair tied with a crisp off-white knotted cloth headband "
            "with fluttering twin tails, rugged earthy-brown cloth martial vest (#98724E) over pale-beige undershirt "
            "with thick hemp rope sash and leather shoulder pad, wielding a broad curved steel single-edge mountain "
            "bandit saber, floating antique-bronze mountain bandit token medallion"
        ),
        "hair_back": "messy dark-brown back hair with long fluttering off-white cloth headband tails",
        "cape_scarf": "rugged earthy-brown cloth neckerchief scarf with small leather shoulder pad",
        "torso": "SLEEVELESS earthy-brown coarse-cloth mountain bandit vest over cream undershirt with thick rope waist belt (NO sleeves)",
        "skirt_front": "rugged earthy-brown cloth split front waist flap with hemp rope knot",
        "skirt_back": "earthy-brown short cloth bandit back coat tail",
        "arm_front": "front right rolled beige-and-brown bandit sleeve with leather wrist guard and empty gripping hand",
        "arm_back": "back left rolled beige-and-brown bandit sleeve with leather wrist guard and clenched fist",
        "leg_front": "front right dark-brown bandit trouser leg with cloth shin wraps and sturdy straw-leather boot",
        "leg_back": "back left dark-brown bandit trouser leg with cloth shin wraps and sturdy straw-leather boot",
        "weapon": "broad curved steel single-edge mountain bandit saber blade with brown wrapped hilt (upright)",
        "prop": "floating weathered antique-bronze mountain bandit badge medallion with red cord",
    },
    "bm109_vanguard_pojun": {
        "zh": "策应卫·破军",
        "table_id": 109,
        "anatomy": "biped",
        "source_portrait_rel": "Assets/Resources/Battle/Monsters/109/portrait.png",
        "weapons": ["weapon_pojun_guandao", "prop_pojun_crest"],
        "weapon_tuning": (460, -64.0, [0.50, 0.36]),
        "head_lock": (
            "EXACTLY MATCH Reference Image (109 portrait): determined heroic chibi vanguard soldier boy with dark-brown "
            "hair tied in a neat high topknot secured by an antique-gold hair crown with green jade cabochon and flowing "
            "crimson-red ribbons, bold dark eyebrows and fierce amber-brown eyes"
        ),
        "desc": (
            "EXACTLY MATCH Reference Image 1 (109 portrait) upgraded to crisp 1024px full-body HD: determined chibi "
            "vanguard halberd soldier (策应卫·破军), dark-brown topknot hair with gold-and-jade hair crown and crimson "
            "ribbons, bold brows and amber-brown eyes, slate-charcoal iron scale armor with gold trim, gold-bordered "
            "layered pauldrons, crimson-red gold-embroidered waist tasset and billowing crimson back sash, dark leather "
            "boots, holding his long dark-wood golden-dragon-collar guandao glaive polearm with red tassel, facing 3/4 "
            "front-right SE (~24 deg top-down)"
        ),
        "hair_back": "neat dark-brown back hair locks with flowing crimson-red topknot ribbon tails",
        "cape_scarf": "slate-charcoal and antique-gold bordered iron vanguard shoulder pauldrons and collar mantle",
        "torso": "SLEEVELESS slate-charcoal iron scale armor chestplate with cream-gold crossed collar and ornate golden waist belt buckle (NO sleeves)",
        "skirt_front": "layered slate-charcoal iron scale hip armor with central crimson-red gold-embroidered front panel",
        "skirt_back": "billowing crimson-red silk back vanguard waist cape sash with gold cloud trim",
        "arm_front": "front right slate-armor and cream-cloth vanguard sleeve with gold cuff and empty gripping hand",
        "arm_back": "back left slate-armor and cream-cloth vanguard sleeve with gold cuff and empty gripping hand",
        "leg_front": "front right cream-beige trouser leg with dark-brown armored leather boot",
        "leg_back": "back left cream-beige trouser leg with dark-brown armored leather boot",
        "weapon": "ornate dark-wood guandao glaive polearm with carved golden dragon-collar blade and crimson tassel (upright)",
        "prop": "floating crimson-and-gold iron vanguard war-crest medallion emblem",
    },
    "bm110_drummer_guzao": {
        "zh": "策应卫·鼓噪",
        "table_id": 110,
        "anatomy": "biped",
        "source_portrait_rel": "Assets/Resources/Battle/Monsters/110/portrait.png",
        "weapons": ["weapon_war_drumstick", "prop_war_drum_crest"],
        "weapon_tuning": (300, -44.0, [0.50, 0.24]),
        "head_lock": (
            "EXACTLY MATCH Reference Image (110 portrait): cheerful hearty chibi war-drummer warrior with curly "
            "dark-brown hair tied in a crimson-red cloth topknot with antique-gold crown band, thick expressive dark "
            "eyebrows, warm amber eyes, cute curled black mustache and big joyful open smile"
        ),
        "desc": (
            "EXACTLY MATCH Reference Image 1 (110 portrait) upgraded to crisp 1024px full-body HD: cheerful hearty "
            "chibi military war-drummer (策应卫·鼓噪), curly dark-brown hair with crimson topknot and gold band, cute "
            "curled black mustache and joyful smile, forest-emerald green battle coat with ornate embossed golden "
            "pauldrons and cream cuffs, olive-green cloud-patterned triangular war-banner flag with red tassel strapped "
            "behind his back, crimson-and-gold embossed waist war-drum strapped at front waist, holding round crimson-headed "
            "wooden drumsticks, dark boots with gold toe caps, facing 3/4 front-right SE (~24 deg top-down)"
        ),
        "hair_back": "curly dark-brown back hair with trailing crimson topknot cloth ribbon",
        "cape_scarf": "ornate embossed antique-gold military shoulder pauldrons with forest-emerald collar trim",
        "torso": "SLEEVELESS forest-emerald green and ivory crossed-collar battle coat bodice with leather drum-harness belt (NO sleeves)",
        "skirt_front": "crimson-and-gold embossed round military waist war-drum mounted over forest-emerald gold-trimmed front coat hem",
        "skirt_back": "olive-green golden-cloud triangular military war-banner flag on wooden pole with crimson tassel (compact inside Top-Right cell)",
        "arm_front": "front right forest-emerald green battle sleeve with rolled cream cuff and empty gripping hand",
        "arm_back": "back left forest-emerald green battle sleeve with rolled cream cuff and empty gripping hand",
        "leg_front": "front right cream-beige trouser leg with dark-brown gold-toed military boot",
        "leg_back": "back left cream-beige trouser leg with dark-brown gold-toed military boot",
        "weapon": "wooden military war drumstick mallet with round crimson-red cloth head (upright)",
        "prop": "floating crimson-and-gold echoing war-drumbeat soundwave crest medallion",
    },
}

MONSTER_PAIRS = [
    ("bm_pair1_wolf_fox", "bm01_wild_wolf", "bm03_fox_demon"),
    ("bm_pair2_imp_bandit", "bm02_mountain_imp", "bm06_mountain_bandit"),
    ("bm_pair3_golem_serpent", "bm04_stone_golem", "bm05_serpent_demon"),
]
SOLO_REMASTER_MONSTERS = ["bm109_vanguard_pojun", "bm110_drummer_guzao"]

D3_STYLE_PROMPT = w3.STYLE_CONFIGS[0]["style_prompt"]


# ── Profile builder ───────────────────────────────────────────────────────────────────────────────

def _build_quadruped_profile(rig_id: str, tail_h: int = 265, ppu: float = 116.0) -> dict:
    tpl = json.loads((PET_PROFILES_DIR / "27-jade-qilin.json").read_text(encoding="utf-8"))
    prof = copy.deepcopy(tpl)
    prof["characterId"] = rig_id
    prof["psbFilename"] = f"{rig_id}_rig.psb"
    prof["layout"]["pixelsPerUnit"] = ppu
    for p in prof["layout"]["parts"]:
        if p["id"] == "tail":
            p["targetHeight"] = tail_h
    prof["clips"]["run"] = rig_builder.build_quadruped_run_clip(
        [b["name"] for b in prof["layout"]["bones"]], prof["layout"]
    )
    assert set(prof["clips"].keys()) == {"idle", "run", "attack", "cast", "hit"}
    return prof


def _build_serpent_profile(rig_id: str, ppu: float = 112.0) -> dict:
    tpl = json.loads((PET_PROFILES_DIR / "36-zodiac-snake.json").read_text(encoding="utf-8"))
    prof = copy.deepcopy(tpl)
    prof["characterId"] = rig_id
    prof["psbFilename"] = f"{rig_id}_rig.psb"
    prof["layout"]["pixelsPerUnit"] = ppu
    prof["clips"]["run"] = rig_builder.build_serpent_run_clip(
        [b["name"] for b in prof["layout"]["bones"]], prof["layout"]
    )
    assert set(prof["clips"].keys()) == {"idle", "run", "attack", "cast", "hit"}
    return prof


def _build_biped_monster_profile(rig_id: str, spec: dict) -> dict:
    tpl = json.loads((PROFILES_DIR / "jq_02_zhao_yun.json").read_text(encoding="utf-8"))
    prof = copy.deepcopy(tpl)
    prof["characterId"] = rig_id
    prof["psbFilename"] = f"{rig_id}_rig.psb"
    w_id, p_id = spec["weapons"]
    w_h, w_ang, w_piv = spec["weapon_tuning"]
    prof["weaponsCellNames"] = [w_id, p_id]
    for part in prof["layout"]["parts"]:
        if part["id"].startswith("weapon_"):
            part["id"] = w_id
            part["targetHeight"] = w_h
            part["restAngle"] = w_ang
            part["pivot"] = w_piv
        elif part["id"].startswith("prop_"):
            part["id"] = p_id
        elif rig_id == "bm04_stone_golem":
            if part["id"] == "torso":
                part["targetHeight"] = 255
            elif part["id"] in ("arm_front", "arm_back"):
                part["targetHeight"] = 245
            elif part["id"] == "cape_scarf":
                part["bone"] = "Bone_Spine"
                part["order"] = 55
                part["pivot"] = [0.50, 0.55]
                part["targetHeight"] = 180
                part["offset"] = [-6.0, -96.0]
        elif rig_id == "bm109_vanguard_pojun" and part["id"] == "cape_scarf":
            part["bone"] = "Bone_Spine"
            part["order"] = 55
            part["pivot"] = [0.50, 0.55]
            part["targetHeight"] = 155
            part["offset"] = [-4.0, -92.0]
        elif rig_id == "bm110_drummer_guzao":
            if part["id"] == "cape_scarf":
                part["bone"] = "Bone_Spine"
                part["order"] = 55
                part["pivot"] = [0.50, 0.55]
                part["targetHeight"] = 155
                part["offset"] = [-4.0, -92.0]
            elif part["id"] == "skirt_back":
                # Back cloud war banner rises proudly above rear shoulder
                part["bone"] = "Bone_Spine"
                part["order"] = 12
                part["pivot"] = [0.76, 0.14]
                part["targetHeight"] = 370
                part["offset"] = [-42.0, -86.0]
    prof["clips"]["run"] = rig_builder.build_biped_run_clip(
        [b["name"] for b in prof["layout"]["bones"]], prof["layout"]
    )
    assert set(prof["clips"].keys()) == {"idle", "run", "attack", "cast", "hit"}
    return prof


def run_stage_profiles(only: set[str] | None) -> None:
    PET_PROFILES_DIR.mkdir(parents=True, exist_ok=True)
    MONSTER_PROFILES_DIR.mkdir(parents=True, exist_ok=True)
    written = 0

    if not only or "07-cangzhanglin" in only or "p0" in only or "pet" in only:
        prof = _build_quadruped_profile("07-cangzhanglin", tail_h=CANGZHANGLIN_SPEC["tail_height"], ppu=114.0)
        out = PET_PROFILES_DIR / "07-cangzhanglin.json"
        out.write_text(json.dumps(prof, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        written += 1

    for mid, spec in MONSTER_SPECS.items():
        if only and mid not in only and "p1" not in only and "monsters" not in only:
            continue
        anat = spec["anatomy"]
        if anat == "quadruped":
            prof = _build_quadruped_profile(mid, tail_h=spec.get("tail_height", 265), ppu=112.0)
        elif anat == "serpent":
            prof = _build_serpent_profile(mid, ppu=112.0)
        else:
            prof = _build_biped_monster_profile(mid, spec)
        out = MONSTER_PROFILES_DIR / f"{mid}.json"
        out.write_text(json.dumps(prof, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        written += 1

    w3.log(f"Generated {written} P0/P1 profile JSON(s).")


# ── Prompt builders ───────────────────────────────────────────────────────────────────────────────

def _prompt_monster_pair(left_id: str, right_id: str) -> str:
    l = MONSTER_SPECS[left_id]
    r = MONSTER_SPECS[right_id]
    return (
        "2D RPG battle monster concept sheet with TWO distinct full-body Q-chibi fantasy monsters standing side-by-side "
        "on a 100% pure transparent RGBA background (wide empty transparent gap in the center between them, NO ground, "
        "NO cast shadow, NO text, NO letters, NO border, NO frames). "
        "STYLE LOCK: Match the exact crisp high-definition Chinese fantasy Q-chibi hand-painted art style of the reference "
        "images — razor-sharp dark warm-brown ink lineart, clean vibrant daylight cel-shading, expressive theatrical "
        "family-friendly RPG enemy charm (ZERO gore, ZERO horror, ZERO foggy blur, ZERO Taoist yin-yang symbols). "
        "PERSPECTIVE LOCK: 2.5D ~24 degrees oblique downward camera tilt, facing 3/4 front-right SE. "
        f"LEFT monster: {l['desc']}. "
        f"RIGHT monster: {r['desc']}. "
        "Pure transparent RGBA background, zero overlapping parts between left and right monsters."
    )


def _prompt_solo_remaster(spec: dict) -> str:
    return (
        "2D RPG battle warrior full-body character master illustration on a 100% pure transparent RGBA background "
        "(generous transparent margins around the character, NO ground, NO shadow, NO text, NO border). "
        "CRITICAL 1:1 REMASTER LOCK: Faithfully preserve 100% of Reference Image 1's exact character identity, face, "
        "expression, hairstyle, headgear, armor colors, patterns, weapons, and warm hand-painted Q-chibi illustration "
        "style, upgrading it cleanly to razor-sharp ultra-detailed 1024px commercial game quality. "
        "PERSPECTIVE LOCK: 2.5D ~24 degrees oblique downward camera tilt, facing 3/4 front-right SE, clear idle battle stance. "
        f"CHARACTER: {spec['desc']}."
    )


def _prompt_cangzhanglin_sheet_a(spec: dict) -> str:
    return (
        "Unity 2D skeletal rig modular QUADRUPED PET part sheet A on a 100% pure transparent RGBA background. "
        "Reference Image 1 shows ONLY the 3-column by 2-row (3x2) modular quadruped layout grid placement and separation; "
        "Reference Image 2 (07-cangzhanglin) is the EXACT art style, soft painterly storybook brushwork, muted celadon-jade "
        "scale armor, misty blue-grey fur, ivory antlers, and identity to preserve 100% faithfully 1:1! "
        "CRITICAL FULL-CANVAS RULES: DO NOT draw a full-body assembled pet anywhere on the canvas! "
        "Fill the ENTIRE 1536x1024 canvas with ONLY 6 completely separated floating parts in 3 columns x 2 rows "
        "with WIDE empty transparent gaps (NO grid lines, NO borders, NO text, NO shadows). "
        "CRITICAL ANTI-PUPPET-JOINT RULE: STRICTLY DO NOT copy the brass/metal joint rings from Reference Image 1 — "
        "use ONLY soft natural fur and organic jade-scale edges with ZERO metal neck rings! "
        f"Row 1 Col 1 (top-left): head_normal — ONLY the Qilin head ({spec['head_detail']}), facing 3/4 front-right SE, gentle sweet expression (NO torso, NO floating emblem). "
        f"Row 1 Col 2 (top-center): head_hit — ONLY the exact same Qilin head with ivory antlers & blue-grey mane, facing 3/4 front-right SE with cute squeezed '> <' wincing hit expression (NO emblem). "
        f"Row 1 Col 3 (top-right): tail — {spec['tail']}. "
        f"Row 2 Col 1 (bottom-left): torso_body — {spec['torso_body']}. "
        f"Row 2 Col 2 (bottom-center): collar_ornament — {spec['collar_ornament']}. "
        f"Row 2 Col 3 (bottom-right): prop_cast_seal — {spec['prop_cast_seal']}."
    )


def _prompt_cangzhanglin_sheet_b(spec: dict) -> str:
    return (
        "Unity 2D skeletal rig modular QUADRUPED PET part sheet B on a 100% pure transparent RGBA background. "
        "Reference Image 1 = ONLY the 3-column by 2-row (3x2) quadruped Sheet B layout placement; "
        "Reference Image 2 = 07-cangzhanglin original master; Reference Image 3 = Sheet A already generated "
        "(match Reference Image 2 & 3's EXACT soft painterly storybook celadon-jade & misty blue-grey style 1:1!). "
        "CRITICAL FULL-CANVAS RULES: DO NOT draw a full-body pet anywhere! Fill the ENTIRE 1536x1024 canvas with "
        "ONLY 6 completely separated floating parts in 3 columns x 2 rows with WIDE empty transparent gaps (NO grid lines, "
        "NO text, NO shadows). STRICTLY NO brass/metal cylinder joint caps on top of legs — use soft natural fur tops! "
        f"Row 1 Col 1 (top-left): leg_front_near — near-side front {spec['leg_desc']}. "
        f"Row 1 Col 2 (top-center): leg_front_far — far-side front {spec['leg_desc']}. "
        f"Row 1 Col 3 (top-right): head_crest — {spec['head_crest']}. "
        f"Row 2 Col 1 (bottom-left): leg_back_near — near-side hind {spec['leg_desc']}. "
        f"Row 2 Col 2 (bottom-center): leg_back_far — far-side hind {spec['leg_desc']}. "
        f"Row 2 Col 3 (bottom-right): saddle_charm — {spec['saddle_charm']}."
    )


def _prompt_monster_quadruped_a(spec: dict) -> str:
    return (
        "Unity 2D skeletal rig modular QUADRUPED MONSTER part sheet A on a 100% pure transparent RGBA background. "
        "Reference Image 1 shows ONLY the 3-column by 2-row (3x2) quadruped layout grid placement; "
        "Reference Image 2 shows the exact monster master to preserve 100% faithfully 1:1 (exact colors, lineart, fur, eyes). "
        "CRITICAL FULL-CANVAS RULES: DO NOT draw a full-body assembled creature anywhere! Fill the ENTIRE 1536x1024 canvas "
        "with ONLY 6 completely separated floating parts in 3 columns x 2 rows with WIDE empty transparent gaps (NO grid lines, "
        "NO borders, NO text, NO metal joint rings — use ONLY natural fur neck endings!). "
        f"Row 1 Col 1 (top-left): head_normal — ONLY the monster head ({spec['head_detail']}), facing 3/4 front-right SE, fierce-cute battle expression (NO emblem). "
        f"Row 1 Col 2 (top-center): head_hit — ONLY the exact same monster head facing 3/4 front-right SE with squeezed '> <' hit expression (NO emblem). "
        f"Row 1 Col 3 (top-right): tail — {spec['tail']}. "
        f"Row 2 Col 1 (bottom-left): torso_body — {spec['torso_body']}. "
        f"Row 2 Col 2 (bottom-center): collar_ornament — {spec['collar_ornament']}. "
        f"Row 2 Col 3 (bottom-right): prop_cast_seal — {spec['prop_cast_seal']}."
    )


def _prompt_monster_quadruped_b(spec: dict) -> str:
    return (
        "Unity 2D skeletal rig modular QUADRUPED MONSTER part sheet B on a 100% pure transparent RGBA background. "
        "Reference Image 1 = ONLY the 3-column by 2-row (3x2) quadruped Sheet B layout placement; "
        "Reference Image 2 = monster master; Reference Image 3 = Sheet A already generated (match colors & lineart 1:1). "
        "CRITICAL FULL-CANVAS RULES: DO NOT draw a full-body creature anywhere! Fill the ENTIRE 1536x1024 canvas with "
        "ONLY 6 completely separated floating parts in 3 columns x 2 rows with WIDE empty transparent gaps (NO grid lines, "
        "NO text, STRICTLY NO brass/metal cylinder caps on top of legs — natural fur tops ONLY!). "
        f"Row 1 Col 1 (top-left): leg_front_near — near-side front {spec['leg_desc']}. "
        f"Row 1 Col 2 (top-center): leg_front_far — far-side front {spec['leg_desc']}. "
        f"Row 1 Col 3 (top-right): head_crest — {spec['head_crest']}. "
        f"Row 2 Col 1 (bottom-left): leg_back_near — near-side hind {spec['leg_desc']}. "
        f"Row 2 Col 2 (bottom-center): leg_back_far — far-side hind {spec['leg_desc']}. "
        f"Row 2 Col 3 (bottom-right): saddle_charm — {spec['saddle_charm']}."
    )


def _prompt_monster_serpent_a(spec: dict) -> str:
    return (
        "Unity 2D skeletal rig modular COILED SERPENT MONSTER part sheet A on a 100% pure transparent RGBA background. "
        "Reference Image 1 shows ONLY the EXACT 3-column by 2-row (3x2) coiled serpent Sheet A layout placement; "
        "Reference Image 2 shows the exact emerald spirit serpent monster master to preserve 100% faithfully 1:1. "
        "CRITICAL FULL-CANVAS RULES: DO NOT draw a full-body assembled serpent anywhere! Fill the ENTIRE 1536x1024 canvas "
        "with ONLY 6 completely separated floating parts in 3 columns x 2 rows with WIDE transparent gaps (NO grid lines, "
        "NO borders, NO text, NO metal rings). "
        f"Row 1 Col 1 (top-left): head_normal — ONLY the serpent head ({spec['head_detail']}), facing 3/4 front-right SE (NO floating emblem). "
        f"Row 1 Col 2 (top-center): head_hit — ONLY the exact same serpent head facing 3/4 front-right SE with squeezed '> <' wincing hit expression (NO emblem). "
        f"Row 1 Col 3 (top-right): tail_tip — {spec['tail_tip']}. "
        f"Row 2 Col 1 (bottom-left): coil_upper — {spec['coil_upper']}. "
        f"Row 2 Col 2 (bottom-center): coil_lower — {spec['coil_lower']}. "
        f"Row 2 Col 3 (bottom-right): prop_cast_seal — {spec['prop_cast_seal']}."
    )


def _prompt_monster_serpent_b(spec: dict) -> str:
    return (
        "Unity 2D skeletal rig modular COILED SERPENT MONSTER part sheet B on a 100% pure transparent RGBA background. "
        "Reference Image 1 = ONLY the EXACT 3-column by 2-row (3x2) coiled serpent Sheet B layout placement; "
        "Reference Image 2 = emerald serpent master; Reference Image 3 = Sheet A already generated (match colors & scales 1:1). "
        "CRITICAL FULL-CANVAS RULES: DO NOT draw a full-body serpent anywhere! Fill the ENTIRE 1536x1024 canvas with "
        "ONLY 6 completely separated floating parts in 3 columns x 2 rows with WIDE transparent gaps (NO grid lines, NO text). "
        f"Row 1 Col 1 (top-left): cloud_base — {spec['cloud_base']}. "
        f"Row 1 Col 2 (top-center): collar_ribbon — {spec['collar_ribbon']}. "
        f"Row 1 Col 3 (top-right): lotus_crown — {spec['lotus_crown']}. "
        f"Row 2 Col 1 (bottom-left): spirit_ribbon_left — {spec['spirit_ribbon_left']}. "
        f"Row 2 Col 2 (bottom-center): spirit_ribbon_right — {spec['spirit_ribbon_right']}. "
        f"Row 2 Col 3 (bottom-right): back_aura — {spec['back_aura']}."
    )


def _prompt_monster_biped_a(spec: dict) -> str:
    head_lock = spec.get("head_lock", "")
    style_note = (
        f"CRITICAL IDENTITY & STYLE LOCK: Preserve 100% faithfully the EXACT art style, face, hair, headgear, armor, "
        f"and colors of Reference Image 2 (character master). {head_lock}"
        if head_lock else D3_STYLE_PROMPT
    )
    return (
        "Unity 2D skeletal rig SEAMLESS modular character part sheet A on a 100% pure transparent RGBA background. "
        "Reference Image 1 shows ONLY the EXACT 3-column by 2-row (3x2) modular part layout placement to match; "
        "Reference Image 2 shows the EXACT monster design, face, colors, and art style to preserve 1:1. "
        f"{style_note} "
        "CRITICAL FULL-CANVAS RULES: DO NOT draw a full-body assembled character anywhere! Fill the ENTIRE 1536x1024 canvas "
        "with ONLY 6 separated floating parts in 3 columns x 2 rows with WIDE empty transparent margins (NO grid lines, "
        "NO borders, NO text, NO shadows, NO metal joint rings, NO floating emblem beside the head). "
        f"Row 1 Col 1 (top-left): head_normal — ONLY the monster's detached head & headgear facing 3/4 front-right SE, normal/determined battle expression (NO body, NO emblem). "
        f"Row 1 Col 2 (top-center): head_hit — ONLY the exact same detached head & headgear facing 3/4 front-right SE with cute squeezed-shut '> <' hit expression (NO body, NO emblem). "
        f"Row 1 Col 3 (top-right): hair_back — {spec['hair_back']} (NO face). "
        f"Row 2 Col 1 (bottom-left): cape_scarf — {spec['cape_scarf']}. "
        f"Row 2 Col 2 (bottom-center): torso — {spec['torso']} (STRICTLY SLEEVELESS, NO arms, NO head, NO legs). "
        f"Row 2 Col 3 (bottom-right): skirt_front — {spec['skirt_front']} (NO legs)."
    )


def _prompt_monster_biped_b(spec: dict) -> str:
    head_lock = spec.get("head_lock", "")
    style_note = (
        "Preserve 100% faithfully the EXACT art style, materials, brushwork, and colors of Reference Image 2 (master) and Reference Image 3 (Sheet A)."
        if head_lock else D3_STYLE_PROMPT
    )
    return (
        "Unity 2D skeletal rig SEAMLESS modular character part sheet B on a 100% pure transparent RGBA background. "
        "Reference Image 1 shows ONLY the EXACT 3-column by 2-row (3x2) layout for Sheet B; "
        "Reference Image 2 shows the master; Reference Image 3 shows Sheet A already generated (match colors & lineart 1:1). "
        f"{style_note} "
        "CRITICAL FULL-CANVAS RULES: DO NOT draw a full-body character anywhere! Fill the ENTIRE 1536x1024 canvas with "
        "ONLY 6 grid slots in 3 columns x 2 rows with WIDE empty transparent gaps (NO grid lines, NO borders, NO text, NO metal joint rings). "
        f"Row 1 Col 1 (top-left): arm_front — {spec['arm_front']} (empty hand, holding NOTHING). "
        f"Row 1 Col 2 (top-center): arm_back — {spec['arm_back']} (empty hand, holding NOTHING). "
        f"Row 1 Col 3 (top-right): skirt_back — {spec['skirt_back']} (keep compact inside Top-Right cell, do NOT overlap Top-Center). "
        f"Row 2 Col 1 (bottom-left): leg_front — {spec['leg_front']}. "
        f"Row 2 Col 2 (bottom-center): leg_back — {spec['leg_back']}. "
        f"Row 2 Col 3 (bottom-right): TWO clearly separated upright side-by-side items with generous transparent gap — "
        f"LEFT item = vertical {spec['weapon']}; RIGHT item = floating {spec['prop']}."
    )


# ── Stage runners ─────────────────────────────────────────────────────────────────────────────────

def run_stage_masters(image_repo: Path, workers: int, only: set[str] | None) -> None:
    # P0: Stage 07-cangzhanglin master directly from original approved 1024x1024 idle/E/01.png
    if not only or "07-cangzhanglin" in only or "p0" in only or "pet" in only:
        cdir = image_repo / "designs" / PET_OUT_DIR_NAME / "07-cangzhanglin"
        cdir.mkdir(parents=True, exist_ok=True)
        src_master = CLIENT_ROOT / CANGZHANGLIN_SPEC["master_rel"]
        if not src_master.is_file():
            raise FileNotFoundError(f"Missing 07-cangzhanglin source master: {src_master}")
        shutil.copy2(src_master, cdir / "master.png")
        w3.make_square_portrait(cdir / "master.png", cdir / "portrait_1024.png", size=1024)
        w3.log(f"  [P0 MASTER] Staged 07-cangzhanglin master + 1024 portrait -> {cdir}")

    # P1: Generate masters for bm01..bm06 (3 pairs) and solo HD remasters for bm109/bm110
    d3_anchor = image_repo / w3.STYLE_CONFIGS[0]["anchor_rel"]
    pet_anchor_1 = image_repo / "designs/classics-beast-pets-pure-q-20261202/01-chitu-horse/base_E.png"
    pet_anchor_2 = image_repo / "designs/classics-beast-pets-pure-q-20261202/07-jade-qilin/base_E.png"
    snake_anchor = image_repo / "designs/zodiac-12-pets-pure-q-20261206/rigs/36-zodiac-snake/master.png"
    if not snake_anchor.is_file():
        snake_anchor = pet_anchor_2

    mon_dir = image_repo / "designs" / MONSTER_OUT_DIR_NAME
    tasks = []
    for pair_slug, l_id, r_id in MONSTER_PAIRS:
        if only and l_id not in only and r_id not in only and "p1" not in only and "monsters" not in only:
            continue
        if pair_slug == "bm_pair1_wolf_fox":
            refs = [pet_anchor_1, pet_anchor_2]
        elif pair_slug == "bm_pair2_imp_bandit":
            refs = [d3_anchor]
        else:
            refs = [d3_anchor, snake_anchor]
        tasks.append((
            "pair", pair_slug, _prompt_monster_pair(l_id, r_id), refs,
            mon_dir / "_masters" / f"{pair_slug}.png",
            mon_dir / l_id / "master.png",
            mon_dir / r_id / "master.png",
        ))

    for mid in SOLO_REMASTER_MONSTERS:
        if only and mid not in only and "p1" not in only and "monsters" not in only:
            continue
        spec = MONSTER_SPECS[mid]
        src_ref = CLIENT_ROOT / spec["source_portrait_rel"]
        if not src_ref.is_file():
            raise FileNotFoundError(f"Missing source portrait for {mid}: {src_ref}")
        tasks.append((
            "solo", mid, _prompt_solo_remaster(spec), [src_ref],
            mon_dir / mid / "master.png", None, None,
        ))

    w3.log(f"=== P0/P1 Stage Masters: {len(tasks)} API task(s), workers={workers} ===")

    def _work(item):
        mode, tag, prompt, refs, out_png, l_out, r_out = item
        if mode == "pair":
            w3.call_openai_image(prompt, refs, out_png, size="1536x1024")
            w3.split_pair_master(out_png, l_out, r_out)
            w3.make_square_portrait(l_out, l_out.parent / "portrait_1024.png", size=1024)
            w3.make_square_portrait(r_out, r_out.parent / "portrait_1024.png", size=1024)
        else:
            w3.call_openai_image(prompt, refs, out_png, size="1024x1024")
            w3.make_square_portrait(out_png, out_png.parent / "portrait_1024.png", size=1024)
        return tag

    errors = []
    with ThreadPoolExecutor(max_workers=workers) as ex:
        futs = {ex.submit(_work, t): t[1] for t in tasks}
        for f in as_completed(futs):
            try:
                f.result()
            except Exception as e:
                errors.append((futs[f], str(e)))
                w3.log(f"  [ERROR] {futs[f]}: {e}")

    qa_dir = image_repo / "designs" / QA_DIR_NAME
    items = [("07-cangzhanglin (苍嶂麟)", image_repo / "designs" / PET_OUT_DIR_NAME / "07-cangzhanglin" / "master.png")]
    items += [(f"{mid} ({MONSTER_SPECS[mid]['zh']})", mon_dir / mid / "master.png") for mid in MONSTER_SPECS]
    w3.build_contact_sheet(items, qa_dir / "stage1_masters_p0_p1.png", cols=3)
    w3.log(f"Stage Masters complete (errors={len(errors)}), QA sheet -> {qa_dir / 'stage1_masters_p0_p1.png'}")
    if errors:
        raise RuntimeError(f"Stage Masters had {len(errors)} error(s): {errors[:3]}")


def _enumerate_rigs(image_repo: Path) -> list[dict]:
    tpl_human_a = image_repo / "qdao_original_roster_v14_hd/action-remake-20261001/characters/01_ice_sword_girl/unity_2d_rig/sheets/sheet_a_core_parts.png"
    tpl_human_b = image_repo / "qdao_original_roster_v14_hd/action-remake-20261001/characters/01_ice_sword_girl/unity_2d_rig/sheets/sheet_b_limbs_weapons.png"
    tpl_quad_a = image_repo / "designs/classics-pets-pure-q-2d-rig-20261204/21-chitu-horse/sheets/sheet_a_core_parts.png"
    tpl_quad_b = image_repo / "designs/classics-pets-pure-q-2d-rig-20261204/21-chitu-horse/sheets/sheet_b_limbs_weapons.png"
    tpl_snake_a = image_repo / "designs/zodiac-12-pets-pure-q-20261206/rigs/36-zodiac-snake/sheets/sheet_a_core_parts.png"
    tpl_snake_b = image_repo / "designs/zodiac-12-pets-pure-q-20261206/rigs/36-zodiac-snake/sheets/sheet_b_limbs_weapons.png"

    rigs = [
        {
            "id": "07-cangzhanglin",
            "zh": "苍嶂麟",
            "group": "p0",
            "kind": "pet",
            "dir": image_repo / "designs" / PET_OUT_DIR_NAME / "07-cangzhanglin",
            "profile": PET_PROFILES_DIR / "07-cangzhanglin.json",
            "unity_subdir": "Pets/2DRig",
            "portrait_dst": CLIENT_ROOT / "Assets/Resources/World/Pets/2DRig/07-cangzhanglin_portrait.png",
            "tpl_a": tpl_quad_a,
            "tpl_b": tpl_quad_b,
            "prompt_a": _prompt_cangzhanglin_sheet_a(CANGZHANGLIN_SPEC),
            "prompt_b": _prompt_cangzhanglin_sheet_b(CANGZHANGLIN_SPEC),
        }
    ]

    mon_dir = image_repo / "designs" / MONSTER_OUT_DIR_NAME
    for mid, spec in MONSTER_SPECS.items():
        anat = spec["anatomy"]
        if anat == "quadruped":
            ta, tb = tpl_quad_a, tpl_quad_b
            pa, pb = _prompt_monster_quadruped_a(spec), _prompt_monster_quadruped_b(spec)
        elif anat == "serpent":
            ta, tb = tpl_snake_a, tpl_snake_b
            pa, pb = _prompt_monster_serpent_a(spec), _prompt_monster_serpent_b(spec)
        else:
            ta, tb = tpl_human_a, tpl_human_b
            pa, pb = _prompt_monster_biped_a(spec), _prompt_monster_biped_b(spec)
        rigs.append({
            "id": mid,
            "zh": spec["zh"],
            "group": "p1",
            "kind": "monster",
            "dir": mon_dir / mid,
            "profile": MONSTER_PROFILES_DIR / f"{mid}.json",
            "unity_subdir": "Monsters/2DRig",
            "portrait_dst": CLIENT_ROOT / "Assets/Resources/World/Monsters/2DRig" / f"{mid}_portrait.png",
            "tpl_a": ta,
            "tpl_b": tb,
            "prompt_a": pa,
            "prompt_b": pb,
        })
    return rigs


def run_stage_sheets(image_repo: Path, workers: int, only: set[str] | None) -> None:
    rigs = [r for r in _enumerate_rigs(image_repo)
            if not only or r["id"] in only or r["group"] in only or r["kind"] in only or (r["kind"] == "monster" and "monsters" in only)]
    w3.log(f"=== P0/P1 Stage Sheets (Sheet A + B): {len(rigs)} rigs ({len(rigs)*2} sheets), workers={workers} ===")

    def _work(r: dict) -> str:
        master = r["dir"] / "master.png"
        if not master.is_file():
            raise FileNotFoundError(f"Missing master.png for {r['id']}: {master}")
        sa = r["dir"] / "sheets/sheet_a_core_parts.png"
        sb = r["dir"] / "sheets/sheet_b_limbs_weapons.png"
        if not w3.is_valid_done(sa):
            w3.call_openai_image(r["prompt_a"], [r["tpl_a"], master], sa, size="1536x1024")
        if not w3.is_valid_done(sb):
            w3.call_openai_image(r["prompt_b"], [r["tpl_b"], master, sa], sb, size="1536x1024")
        return r["id"]

    errors = []
    with ThreadPoolExecutor(max_workers=workers) as ex:
        futs = {ex.submit(_work, r): r["id"] for r in rigs}
        for f in as_completed(futs):
            try:
                f.result()
            except Exception as e:
                errors.append((futs[f], str(e)))
                w3.log(f"  [ERROR] {futs[f]}: {e}")

    qa_dir = image_repo / "designs" / QA_DIR_NAME
    w3.build_contact_sheet([(f"{r['id']} A", r["dir"] / "sheets/sheet_a_core_parts.png") for r in rigs],
                           qa_dir / "stage2_sheets_a.png", cols=3)
    w3.build_contact_sheet([(f"{r['id']} B", r["dir"] / "sheets/sheet_b_limbs_weapons.png") for r in rigs],
                           qa_dir / "stage2_sheets_b.png", cols=3)
    w3.log(f"Stage Sheets complete (errors={len(errors)}), QA in {qa_dir}")
    if errors:
        raise RuntimeError(f"Stage Sheets had {len(errors)} error(s): {errors[:3]}")


def _scan_slivers(parts_dir: Path) -> list[tuple[str, int]]:
    """Detect stray tiny alpha slivers disconnected from main part body."""
    import cv2
    slivers = []
    for png in sorted(parts_dir.glob("*.png")):
        rgba = np.array(Image.open(png).convert("RGBA"), dtype=np.uint8)
        mask = (rgba[:, :, 3] > 20).astype(np.uint8)
        num, _, stats, _ = cv2.connectedComponentsWithStats(mask, connectivity=8)
        if num <= 2:
            continue
        areas = sorted([int(stats[i, cv2.CC_STAT_AREA]) for i in range(1, num)], reverse=True)
        main_area = areas[0]
        tiny = [a for a in areas[1:] if a < max(24, int(main_area * 0.002))]
        if tiny:
            slivers.append((png.name, len(tiny)))
    return slivers


def run_stage_pack(image_repo: Path, only: set[str] | None) -> None:
    rigs = [r for r in _enumerate_rigs(image_repo)
            if not only or r["id"] in only or r["group"] in only or r["kind"] in only or (r["kind"] == "monster" and "monsters" in only)]
    w3.log(f"=== P0/P1 Stage Pack + Unity Sync: {len(rigs)} rigs ===")
    summaries = []
    total_slivers = 0
    total_parts = 0

    for r in rigs:
        sa = r["dir"] / "sheets/sheet_a_core_parts.png"
        sb = r["dir"] / "sheets/sheet_b_limbs_weapons.png"
        if not (sa.is_file() and sb.is_file()):
            raise FileNotFoundError(f"Missing sheets for {r['id']}")
        summary = rig_builder.build_rig_package(
            source_root=None,
            sheet_a=sa,
            sheet_b=sb,
            output_dir=r["dir"] / "package",
            unity_project_root=CLIENT_ROOT,
            profile_path=r["profile"],
            unity_art_subdir=r["unity_subdir"],
        )
        src_port = r["dir"] / "portrait_1024.png"
        dst_port = r["portrait_dst"]
        dst_port.parent.mkdir(parents=True, exist_ok=True)
        rig_builder.write_unity_meta(dst_port.parent, CLIENT_ROOT, is_sprite=False)
        shutil.copy2(src_port, dst_port)
        rig_builder.write_unity_meta(dst_port, CLIENT_ROOT, is_sprite=True, pivot=(0.5, 0.5), ppu=100.0)

        unity_parts_dir = CLIENT_ROOT / "Assets/Art" / r["unity_subdir"] / r["id"] / "parts"
        part_pngs = list(unity_parts_dir.glob("*.png"))
        slivers = _scan_slivers(unity_parts_dir)
        total_parts += len(part_pngs)
        total_slivers += len(slivers)
        summaries.append({**summary, "kind": r["kind"], "zh": r["zh"], "slivers": slivers})
        w3.log(f"  [PACKED] {r['id']} ({r['zh']}) -> parts={summary['partCount']} clips={summary['clips30fps']} slivers={len(slivers)}")

    qa_dir = image_repo / "designs" / QA_DIR_NAME
    w3.build_contact_sheet(
        [(f"{r['id']} ({r['zh']})", r["dir"] / "package/previews/assembled_neutral.png") for r in rigs],
        qa_dir / "stage3_assembled_p0_p1.png", cols=3,
    )

    # Collect provenance receipts
    provenance = []
    scan_roots = [
        image_repo / "designs" / PET_OUT_DIR_NAME / "07-cangzhanglin",
        image_repo / "designs" / MONSTER_OUT_DIR_NAME,
    ]
    for sr in scan_roots:
        if not sr.is_dir():
            continue
        for gj in sorted(sr.rglob("*.generation.json")):
            try:
                data = json.loads(gj.read_text(encoding="utf-8-sig"))
            except Exception:
                data = {}
            png_path = Path(str(gj).removesuffix(".generation.json"))
            sha = hashlib.sha256(png_path.read_bytes()).hexdigest() if png_path.is_file() else ""
            provenance.append({
                "png": png_path.relative_to(image_repo).as_posix() if png_path.is_file() else "",
                "receipt": gj.relative_to(image_repo).as_posix(),
                "sha256": sha,
                "used_openai_api_key": data.get("used_openai_api_key", False),
                "model": data.get("model_requested", ""),
                "quality": data.get("quality_requested", ""),
                "key_slot": data.get("key_slot", 0),
                "key_masked": data.get("key_masked", ""),
                "references": data.get("references", []),
            })

    qa_dir.mkdir(parents=True, exist_ok=True)
    report = {
        "packedCount": len(summaries),
        "totalPartsScanned": total_parts,
        "totalSlivers": total_slivers,
        "items": summaries,
        "provenanceCount": len(provenance),
        "provenance": provenance,
    }
    (qa_dir / "p0_p1_pack_summary.json").write_text(
        json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8"
    )
    w3.log(f"Stage Pack complete: packed={len(summaries)}, parts={total_parts}, SLIVERS={total_slivers}, receipts={len(provenance)}")


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--stage", required=True, choices=["profiles", "masters", "sheets", "pack", "all"])
    ap.add_argument("--image-repo", default=str(DEFAULT_IMAGE_REPO))
    ap.add_argument("--workers", type=int, default=3)
    ap.add_argument("--only", default="")
    args = ap.parse_args()

    image_repo = Path(args.image_repo).resolve()
    only = {x.strip() for x in args.only.split(",") if x.strip()} or None

    stages = ["profiles", "masters", "sheets", "pack"] if args.stage == "all" else [args.stage]
    for st in stages:
        if st == "profiles":
            run_stage_profiles(only)
        elif st == "masters":
            run_stage_masters(image_repo, args.workers, only)
        elif st == "sheets":
            run_stage_sheets(image_repo, args.workers, only)
        elif st == "pack":
            run_stage_pack(image_repo, only)


if __name__ == "__main__":
    main()
