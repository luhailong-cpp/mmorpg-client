#!/usr/bin/env python3
"""Resumable Style 6 (Painterly Storybook Impasto Guofeng, prefix pb_) 32-hero 2D Rig art pipeline.

Reuses canonical 32-hero specs & helpers from run_style5_art_pipeline.py & run_wave3_art_pipeline.py,
locked to the user's rich thick-paint storybook gouache character anchor (`pb_style_anchor_girl.png`).
"""
from __future__ import annotations

import argparse
from concurrent.futures import ThreadPoolExecutor, as_completed
import json
from pathlib import Path
import re
import shutil
import sys

SCRIPT_DIR = Path(__file__).resolve().parent
sys.path.insert(0, str(SCRIPT_DIR))
import build_2d_rig_assets as rig_builder  # noqa: E402
import run_style5_art_pipeline as s5  # noqa: E402
import run_wave3_art_pipeline as w3  # noqa: E402

CLIENT_ROOT = w3.CLIENT_ROOT
DEFAULT_IMAGE_REPO = w3.DEFAULT_IMAGE_REPO
STYLE6_DIR_NAME = "four-classics-painterly-storybook-2d-rig"
STYLE6_QA_DIR_NAME = "four-classics-painterly-storybook-qa-20261208"

STYLE6_ART_DESC = (
    "exquisite richly-painted Chinese fairytale storybook thick-paint gouache Q-chibi RPG character matching the EXACT "
    "painterly brush texture, lighting, hair filaments, eyes, and plush doll proportions of the girl character in the "
    "Reference Image: 2.2-head-tall adorable storybook chibi doll with soft porcelain-warm peach-blushed cheeks, "
    "ultra-fluffy finely-brushed painterly hair strands with delicate warm sunlit highlight filaments, luminous "
    "jewel-clear illustrated eyes with soft amber lower catchlights and delicate warm eyelashes, rich matte impasto "
    "tactile silk/wool/brocade cloth rendering with intricate antique-gold cloud embroidery, jade beads and silk "
    "tassels, and soft blended warm-umber painterly contours (STRICTLY NO harsh comic black ink outlines, NO flat "
    "anime cel-shading, NO glossy plastic sheen, NO neon bloom, NO horse or mount, NO ground, NO shadow, NO text)"
)

# Clean hero specs inherited from Style 5 with Style-5-specific reference notes stripped
STYLE6_HERO_SPECS: dict[str, dict] = {}
for _hid, _spec in s5.ALL_32_HERO_SPECS.items():
    _d = dict(_spec)
    _d["desc"] = re.sub(r"\s*\(MATCH THE [^)]+\)", "", _d["desc"]).strip()
    STYLE6_HERO_SPECS[_hid] = _d

STYLE6_HERO_PAIRS = [
    (slug.replace("sp_", "pb_"), l_id, r_id)
    for slug, l_id, r_id, _ in s5.STYLE5_HERO_PAIRS
]


def _prompt_pair(left_desc: str, right_desc: str) -> str:
    return (
        "2D RPG character concept sheet containing TWO distinct full-body standing Chinese classic Q-chibi heroes "
        "side-by-side on a 100% pure transparent RGBA background (wide empty transparent gap in the center between "
        "them, BOTH standing on foot on empty transparent canvas — STRICTLY NO horse, NO pony, NO mount, NO ground, "
        "NO cast shadow, NO text, NO Chinese characters, NO borders). "
        f"ART STYLE (LOCK 100% TO THE PAINTERLY STORYBOOK GIRL IN THE REFERENCE IMAGE): {STYLE6_ART_DESC}. "
        "Harmonize every costume into this rich painterly storybook palette (warm parchment-cream, plush sage-celadon, "
        "velvet terracotta, antique gold, soft caramel-chestnut, muted sapphire/plum — rich tactile brushwork, NEVER "
        "flat cel-shading or harsh neon). "
        "2.5D RPG 3/4 oblique facing-right standing pose (~24 degrees slight top-down angle, both boots solidly grounded, "
        "full body from hair crown to boots with generous empty transparent margin). "
        f"LEFT STANDING HERO: {left_desc}. RIGHT STANDING HERO: {right_desc}. "
        "Zero Taoist motifs (NO Taoist robes, NO taiji yin-yang symbols). Clean pure transparent background only."
    )


HEAD_TRAIT_LOCKS = {
    "10_guan_yu": "MATCH MASTER EXACTLY: bearded male general Guan Yu wearing sage-green silk headscarf cap with iconic LONG FLOWING DARK-CHESTNUT BEARD AND MUSTACHE (MUST keep full long beard on BOTH heads!)",
    "13_lu_zhishen": "MATCH MASTER EXACTLY: BALD jolly bearded martial monk Lu Zhishen with SMOOTH SHAVED BALD MONK HEAD, antique-bronze crescent headband, and FULL DARK-BROWN BEARD (STRICTLY BALD, NO hair bun!)",
    "17_liu_bei": "MATCH MASTER EXACTLY: benevolent bearded male Shu ruler Liu Bei wearing sage-gold crown with neat dark-chestnut mustache and short chin beard (MUST keep beard on BOTH heads!)",
    "18_zhang_fei": "MATCH MASTER EXACTLY: bold male general Zhang Fei with fierce brows, leopard-motif red headband, and cute neat chin beard tuft (MUST keep facial hair on BOTH heads!)",
    "19_cao_cao": "MATCH MASTER EXACTLY: charismatic male Wei lord Cao Cao wearing purple-gold crown with neat styled mustache and goatee beard (MUST keep beard on BOTH heads!)",
    "21_song_jiang": "MATCH MASTER EXACTLY: dignified male Song official Song Jiang wearing black-gold winged official hat with neat mustache and short chin beard (MUST keep beard on BOTH heads!)",
    "22_wu_yong": "MATCH MASTER EXACTLY: wise male strategist Wu Yong wearing slate-blue scholar cap with neat light mustache and small goatee (MUST keep goatee on BOTH heads!)",
    "27_huang_zhong": "MATCH MASTER EXACTLY: heroic ELDER general Huang Zhong wearing red-plumed gold war helmet with FULL FLOWING SNOW-WHITE BEARD AND WHITE EYEBROWS (MUST keep full white beard on BOTH heads!)",
}


def _prompt_sheet_a(hid: str, spec: dict, profile: dict) -> str:
    grid = [x[0] for x in profile["sheetAGrid"]]
    head_lock = HEAD_TRAIT_LOCKS.get(hid, "MATCH MASTER FACE, GENDER, HAIR & HEADGEAR 100% EXACTLY (DO NOT copy the girl hair/face from Reference Image 1 template!)")
    return (
        "2D skeletal animation character parts sprite sheet in an EXACT 3-column x 2-row grid on a 100% pure "
        "transparent RGBA background (wide empty transparent margins between all 6 cells, NO grid lines, NO borders, "
        "NO text, NO letters, NO full-body character figure, NO floating emblem beside the head). "
        "CRITICAL LAYOUT LOCK: Match ONLY the 3x2 grid placement, orientation, scale, and separation of Reference Image 1 "
        "(template sheet). CRITICAL IDENTITY & ART STYLE LOCK: Match the EXACT character face, gender, beard/hair, "
        "headgear, finely-brushed painterly hair strands, jewel-clear eyes, rich matte impasto gouache shading, and "
        f"soft warm-umber contours of Reference Image 2 (master). {head_lock}. STYLE: {STYLE6_ART_DESC}. "
        "Every single one of the 6 cells MUST contain ONLY its single isolated detached part facing 3/4 right: "
        f"Top-Left (col 1, row 1): ONLY detached chibi head with normal expression ({grid[0]}, {head_lock}, NO neck, NO body, NO emblem); "
        f"Top-Center (col 2, row 1): ONLY identical detached chibi head with cute squeezed-shut wincing hit expression ({grid[1]}, {head_lock}, NO body, NO emblem); "
        f"Top-Right (col 3, row 1): ONLY detached {spec['cell_0_2']} ({grid[2]}); "
        f"Bottom-Left (col 1, row 2): ONLY detached {spec['cell_1_0']} ({grid[3]}); "
        f"Bottom-Center (col 2, row 2): ONLY detached {spec['torso']} (STRICTLY NO arms, NO sleeves, NO head, NO legs); "
        f"Bottom-Right (col 3, row 2): ONLY detached {spec['skirt_front']} ({grid[5]}, NO legs)."
    )


def _prompt_sheet_b(spec: dict) -> str:
    return (
        "2D skeletal animation limbs & weapons parts sprite sheet in an EXACT 3-column x 2-row grid on a 100% pure "
        "transparent RGBA background (wide empty transparent margins between all 6 cells, NO grid lines, NO borders, "
        "NO text, NO letters, NO full-body character). "
        "CRITICAL LAYOUT LOCK: Match the EXACT 3x2 grid placement, orientation, scale, and spacing of Reference Image 1 "
        "(template sheet). CRITICAL IDENTITY & STYLE LOCK: Match the EXACT rich painterly impasto cloth materials, "
        "tactile brushwork, and soft warm-umber contours of Reference Image 2 (master) and Reference Image 3 (Sheet A). "
        f"STYLE: {STYLE6_ART_DESC}. "
        "Every cell MUST contain ONLY its isolated detached part facing right: "
        f"Top-Left (col 1, row 1): ONLY detached {spec['arm_front']} (holding nothing); "
        f"Top-Center (col 2, row 1): ONLY detached {spec['arm_back']} (holding nothing); "
        f"Top-Right (col 3, row 1): ONLY detached {spec['skirt_back']} (keep compact inside Top-Right cell, do NOT overlap Top-Center); "
        f"Bottom-Left (col 1, row 2): ONLY detached {spec['leg_front']}; "
        f"Bottom-Center (col 2, row 2): ONLY detached {spec['leg_back']}; "
        f"Bottom-Right (col 3, row 2): TWO well-separated upright items side-by-side — LEFT item: {spec['weapon']} "
        f"(upright vertical); RIGHT item: {spec['prop']} (matte antique-gold painterly medallion, generous gap from weapon)."
    )


def run_stage_masters(image_repo: Path, workers: int, only: set[str] | None) -> None:
    base_dir = image_repo / "designs" / STYLE6_DIR_NAME
    qa_dir = image_repo / "designs" / STYLE6_QA_DIR_NAME
    qa_dir.mkdir(parents=True, exist_ok=True)
    anchor = base_dir / "_style_anchor" / "pb_style_anchor_girl.png"

    tasks = []
    for pair_slug, l_id, r_id in STYLE6_HERO_PAIRS:
        l_cid, r_cid = f"pb_{l_id}", f"pb_{r_id}"
        if only and l_id not in only and r_id not in only and l_cid not in only and r_cid not in only and pair_slug not in only:
            continue
        pair_out = base_dir / "_masters" / f"{pair_slug}.png"
        prompt = _prompt_pair(STYLE6_HERO_SPECS[l_id]["desc"], STYLE6_HERO_SPECS[r_id]["desc"])
        tasks.append((pair_slug, prompt, [anchor], pair_out, base_dir / l_cid / "master.png", base_dir / r_cid / "master.png"))

    w3.log(f"=== Style 6 Stage 1 (Masters): {len(tasks)} pair tasks (up to 32 heroes), workers={workers} ===")

    def _work(item):
        tag, prompt, refs, pair_out, l_out, r_out = item
        w3.call_openai_image(prompt, refs, pair_out, size="1536x1024")
        w3.split_pair_master(pair_out, l_out, r_out)
        w3.make_square_portrait(l_out, l_out.parent / "portrait_1024.png")
        w3.make_square_portrait(r_out, r_out.parent / "portrait_1024.png")
        return tag

    errors = []
    with ThreadPoolExecutor(max_workers=workers) as ex:
        futs = {ex.submit(_work, t): t[0] for t in tasks}
        for f in as_completed(futs):
            try:
                f.result()
            except Exception as e:
                errors.append((futs[f], str(e)))
                w3.log(f"  [ERROR] {futs[f]}: {e}")

    all_ids = list(STYLE6_HERO_SPECS.keys())
    for idx, chunk in enumerate((all_ids[:16], all_ids[16:]), 1):
        items = [(f"pb_{hid} ({STYLE6_HERO_SPECS[hid]['zh']})", base_dir / f"pb_{hid}" / "master.png") for hid in chunk]
        w3.build_contact_sheet(items, qa_dir / f"stage1_masters_part{idx}.png", cols=4)
    w3.log(f"Style 6 Stage 1 QA sheets written to {qa_dir} (errors={len(errors)})")
    if errors:
        raise RuntimeError(f"Style 6 Stage 1 had {len(errors)} error(s): {errors[:3]}")


def _enumerate_style6_rigs(image_repo: Path) -> list[dict]:
    tpl_a = image_repo / "qdao_original_roster_v14_hd/action-remake-20261001/characters/01_ice_sword_girl/unity_2d_rig/sheets/sheet_a_core_parts.png"
    tpl_b = image_repo / "qdao_original_roster_v14_hd/action-remake-20261001/characters/01_ice_sword_girl/unity_2d_rig/sheets/sheet_b_limbs_weapons.png"
    base_dir = image_repo / "designs" / STYLE6_DIR_NAME
    rigs = []
    for idx, (hid, spec) in enumerate(STYLE6_HERO_SPECS.items()):
        cid = f"pb_{hid}"
        prof_path = SCRIPT_DIR / "profiles" / f"{cid}.json"
        prof = json.loads(prof_path.read_text(encoding="utf-8"))
        rigs.append({
            "id": cid,
            "base_id": hid,
            "group": "part1" if idx < 16 else "part2",
            "zh": spec["zh"],
            "dir": base_dir / cid,
            "profile": prof_path,
            "tpl_a": tpl_a,
            "tpl_b": tpl_b,
            "prompt_a": _prompt_sheet_a(hid, spec, prof),
            "prompt_b": _prompt_sheet_b(spec),
        })
    return rigs


def run_stage_sheets(image_repo: Path, workers: int, only: set[str] | None) -> None:
    rigs = [r for r in _enumerate_style6_rigs(image_repo) if not only or r["id"] in only or r["base_id"] in only or r["group"] in only]
    w3.log(f"=== Style 6 Stage 2 (Sheet A + B): {len(rigs)} rigs ({len(rigs)*2} sheets), workers={workers} ===")

    def _work(rig):
        master = rig["dir"] / "master.png"
        if not master.is_file():
            raise FileNotFoundError(f"Missing master.png for {rig['id']}")
        sa = rig["dir"] / "sheets" / "sheet_a_core_parts.png"
        sb = rig["dir"] / "sheets" / "sheet_b_limbs_weapons.png"
        w3.call_openai_image(rig["prompt_a"], [rig["tpl_a"], master], sa, size="1536x1024")
        w3.call_openai_image(rig["prompt_b"], [rig["tpl_b"], master, sa], sb, size="1536x1024")
        return rig["id"]

    errors = []
    with ThreadPoolExecutor(max_workers=workers) as ex:
        futs = {ex.submit(_work, r): r["id"] for r in rigs}
        for f in as_completed(futs):
            try:
                f.result()
            except Exception as e:
                errors.append((futs[f], str(e)))
                w3.log(f"  [ERROR] {futs[f]}: {e}")
    w3.log(f"Style 6 Stage 2 complete (errors={len(errors)})")
    if errors:
        raise RuntimeError(f"Style 6 Stage 2 had {len(errors)} error(s): {errors[:3]}")


def run_stage_pack(image_repo: Path, only: set[str] | None) -> None:
    rigs = [r for r in _enumerate_style6_rigs(image_repo) if not only or r["id"] in only or r["base_id"] in only or r["group"] in only]
    w3.log(f"=== Style 6 Stage 3 (Pack + Unity Sync): {len(rigs)} rigs ===")
    res_dir = CLIENT_ROOT / "Assets/Resources/World/Characters/2DRig"
    res_dir.mkdir(parents=True, exist_ok=True)
    for rig in rigs:
        sa = rig["dir"] / "sheets" / "sheet_a_core_parts.png"
        sb = rig["dir"] / "sheets" / "sheet_b_limbs_weapons.png"
        summary = rig_builder.build_rig_package(
            source_root=None,
            sheet_a=sa,
            sheet_b=sb,
            output_dir=rig["dir"] / "package",
            unity_project_root=CLIENT_ROOT,
            profile_path=rig["profile"],
            unity_art_subdir="Characters/2DRig",
        )
        src_p = rig["dir"] / "portrait_1024.png"
        dst_p = res_dir / f"{rig['id']}_portrait.png"
        shutil.copy2(src_p, dst_p)
        rig_builder.write_unity_meta(dst_p, CLIENT_ROOT, is_sprite=True)
        w3.log(f"  [PACKED] {rig['id']} -> parts={summary['partCount']} clips={summary['clips30fps']} psb={Path(summary['psbPath']).stat().st_size}B")

    qa_dir = image_repo / "designs" / STYLE6_QA_DIR_NAME
    base_dir = image_repo / "designs" / STYLE6_DIR_NAME
    all_ids = list(STYLE6_HERO_SPECS.keys())
    for idx, chunk in enumerate((all_ids[:16], all_ids[16:]), 1):
        items = [(f"pb_{hid} ({STYLE6_HERO_SPECS[hid]['zh']})", base_dir / f"pb_{hid}" / "package/previews/assembled_neutral.png")
                 for hid in chunk if (base_dir / f"pb_{hid}" / "package/previews/assembled_neutral.png").is_file()]
        if items:
            w3.build_contact_sheet(items, qa_dir / f"stage3_assembled_part{idx}.png", cols=4)
    w3.log(f"Style 6 Stage 3 complete: packed={len(rigs)}, QA sheets in {qa_dir}")


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--stage", required=True, choices=["masters", "sheets", "pack"])
    ap.add_argument("--workers", type=int, default=3)
    ap.add_argument("--only", type=str, default="")
    ap.add_argument("--image-repo", type=Path, default=DEFAULT_IMAGE_REPO)
    args = ap.parse_args()
    only = {s.strip() for s in args.only.split(",") if s.strip()} or None
    if args.stage == "masters":
        run_stage_masters(args.image_repo, args.workers, only)
    elif args.stage == "sheets":
        run_stage_sheets(args.image_repo, args.workers, only)
    elif args.stage == "pack":
        run_stage_pack(args.image_repo, only)


if __name__ == "__main__":
    main()
