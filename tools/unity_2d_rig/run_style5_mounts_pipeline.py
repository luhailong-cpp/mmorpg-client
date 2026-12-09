#!/usr/bin/env python3
"""Resumable Style 5 (Warm Gouache Guofeng) 6-Mount 2D Skeletal Rig art pipeline.

Generates 6 rideable mounts with EMPTY ornate saddles (NO rider drawn on the mount!) anchored on the user's
Style 5 riding pony reference (`sp_mount_style_anchor.png`), slices 12 parts per mount, packs PSB + 30fps
`idle`/`run` clips, and syncs directly into `Assets/Art/Mounts/2DRig/<mountId>/` & `Assets/Resources/World/Mounts/2DRig/`.
"""
from __future__ import annotations

import argparse
from concurrent.futures import ThreadPoolExecutor, as_completed
from pathlib import Path
import shutil
import sys

SCRIPT_DIR = Path(__file__).resolve().parent
sys.path.insert(0, str(SCRIPT_DIR))
import build_2d_rig_assets as rig_builder  # noqa: E402
import run_wave3_art_pipeline as w3  # noqa: E402

CLIENT_ROOT = w3.CLIENT_ROOT
DEFAULT_IMAGE_REPO = w3.DEFAULT_IMAGE_REPO
MOUNTS_DIR_NAME = "style5-mounts-2d-rig-20261208"
MOUNTS_QA_DIR_NAME = "style5-mounts-qa-20261208"

MOUNT_STYLE_DESC = (
    "warm cozy hand-painted Chinese gouache & soft pastel storybook Q-chibi RPG mount matching the EXACT animal art "
    "style, plush fur rendering, warm espresso-brown hand-inked outlines (NEVER harsh black lines), velvety matte "
    "watercolor-gouache shading, luminous warm amber-brown eyes, and antique-gold cloud embroidery of the white pony "
    "in the Reference Image (STRICTLY NO rider/human sitting on the mount — draw the mount ALONE with a clean empty "
    "riding saddle ready for a separate character sprite; STRICTLY NO neon saturation, NO plastic shine, NO glowing "
    "halo, NO ground, NO shadow, NO text, NO Chinese characters)"
)

MOUNT_SPECS = {
    "mt01_jade_pony": {
        "zh": "青云奶白玉驹", "anatomy": "quadruped",
        "desc": (
            "plump adorable snow-cream white chibi riding pony (MATCH THE WHITE PONY IN THE REFERENCE IMAGE CLOSELY, "
            "EXCEPT WITH AN EMPTY SADDLE AND ZERO RIDER!), curly fluffy warm-cream mane, big voluminous fluffy warm-"
            "caramel tail, cute rounded cream hooves, wearing a celadon-sage and antique-gold cloud-embroidered saddle "
            "blanket, sage-green bridle with antique-gold cloud clasp, golden chest collar medallion with cream tassel, "
            "and gleaming antique-gold stirrup"
        ),
        "head_detail": "adorable snow-cream chibi pony head with curly warm-cream forelock, sage-green bridle with gold clasp, and warm amber-brown eyes",
        "tail": "huge voluminous fluffy warm-caramel and cream wavy horse tail",
        "torso_body": "plump snow-cream white chibi pony torso with celadon-sage and antique-gold embroidered saddle blanket on back (STRICTLY NO legs, NO head, NO rider)",
        "collar_ornament": "celadon-sage and antique-gold cloud chest collar strap with jade bead and cream silk tassel",
        "saddle_blanket": "ornate folded celadon-sage and antique-gold cloud-embroidered saddle cushion blanket",
        "leg_desc": "plump snow-cream chibi pony leg with soft warm-brown rounded hoof",
        "head_crest": "delicate antique-gold cloud and celadon-jade forehead bridle ornament",
        "stirrup_near": "ornate antique-gold riding stirrup hanging from a celadon-sage cloud-embroidered leather flap with cream tassel",
    },
    "mt02_chitu_steed": {
        "zh": "古彩赤兔宝驹", "anatomy": "quadruped",
        "desc": (
            "plump noble warm-terracotta chestnut chibi Red Hare riding steed (EMPTY SADDLE, ZERO RIDER!), velvety "
            "warm russet-crimson coat with soft cream fetlocks, flowing wavy burnt-vermilion and antique-gold curly "
            "mane and big fluffy tail, wearing a parchment-ivory muted-terracotta and antique-gold cloud war-saddle "
            "blanket, crimson-gold jade-beaded bridle, antique-gold chest medallion tassel, and golden stirrup"
        ),
        "head_detail": "noble warm-terracotta chestnut chibi warhorse head with curly vermilion mane, gold-jade bridle, and bright warm amber eyes",
        "tail": "voluminous fluffy warm terracotta-crimson and ochre wavy horse tail",
        "torso_body": "plump warm-terracotta chibi steed torso with parchment-ivory and antique-gold cloud war-saddle blanket (STRICTLY NO legs, NO head, NO rider)",
        "collar_ornament": "muted-terracotta and antique-gold cloud chest collar strap with jade bead and vermilion tassel",
        "saddle_blanket": "ornate parchment-ivory and antique-gold cloud-embroidered war-saddle cushion blanket",
        "leg_desc": "sturdy warm-terracotta chibi horse leg with cream fetlock tuft and dark-brown hoof",
        "head_crest": "matte antique-gold flame-cloud forehead bridle crest ornament",
        "stirrup_near": "ornate antique-gold riding stirrup hanging from a terracotta-and-gold cloud saddle flap with crimson tassel",
    },
    "mt03_dilu_steed": {
        "zh": "古彩的卢祥驹", "anatomy": "quadruped",
        "desc": (
            "plump graceful dove-cream and soft silver-slate dappled chibi Dilu riding steed (EMPTY SADDLE, ZERO RIDER!), "
            "distinctive auspicious snow-white diamond blaze on forehead, silky wavy silver-ivory curly mane and big "
            "fluffy silver-cream tail, wearing a soft sage-celadon warm-ivory and antique-gold cloud saddle blanket, "
            "slate-jade bridle, celadon chest tassel medallion, and antique-gold stirrup"
        ),
        "head_detail": "graceful dove-cream chibi steed head with snow-white forehead blaze, silky silver-ivory forelock, celadon bridle, and warm hazel eyes",
        "tail": "voluminous silky silver-ivory and pale-slate fluffy wavy horse tail",
        "torso_body": "plump dove-cream soft silver-dappled chibi horse torso with sage-celadon and gold cloud saddle blanket (STRICTLY NO legs, NO head, NO rider)",
        "collar_ornament": "sage-celadon and antique-gold cloud chest collar strap with pale jade ring and tassel",
        "saddle_blanket": "ornate sage-celadon and ivory cloud-embroidered auspicious saddle cushion blanket",
        "leg_desc": "plump dove-cream and soft-slate chibi horse leg with warm-umber hoof",
        "head_crest": "delicate celadon-jade and matte-gold auspicious cloud forehead ornament",
        "stirrup_near": "ornate antique-gold riding stirrup hanging from a sage-celadon cloud saddle flap with ivory tassel",
    },
    "mt04_yushizi_steed": {
        "zh": "照夜玉狮子", "anatomy": "quadruped",
        "desc": (
            "plump regal luminous snow-white chibi Jade Lion-Mane riding steed (EMPTY SADDLE, ZERO RIDER!), extra-"
            "fluffy lion-like billowing snow-white and pale-champagne curly mane and huge cloud-like snow-white tail, "
            "wearing a soft celadon-blue parchment-ivory and matte antique-silver cloud-brocade saddle blanket, silver-"
            "azure bridle with jade chest bell tassel, and antique silver-gold stirrup"
        ),
        "head_detail": "regal pure snow-white chibi steed head with extra-fluffy curly lion-like cream-white mane, silver-blue bridle, and warm sapphire-amber eyes",
        "tail": "huge extra-fluffy billowing snow-white and pale-cream cloud-like horse tail",
        "torso_body": "plump pure snow-white chibi steed torso with pale celadon-blue and antique-silver brocade saddle blanket (STRICTLY NO legs, NO head, NO rider)",
        "collar_ornament": "celadon-blue and matte antique-silver chest strap with round silver bell and sky-blue tassel",
        "saddle_blanket": "ornate pale celadon-blue and antique-silver cloud-embroidered royal saddle cushion blanket",
        "leg_desc": "fluffy snow-white chibi steed leg with feathered ankle tuft and warm pale-gold hoof",
        "head_crest": "matte antique-silver and pale-jade lion-cloud forehead ornament",
        "stirrup_near": "ornate antique silver-gold riding stirrup hanging from a pale celadon-blue cloud saddle flap with silk tassel",
    },
    "mt05_auspicious_crane": {
        "zh": "古彩祥瑞仙鹤", "anatomy": "winged",
        "desc": (
            "graceful plump warm-ivory snow-white chibi auspicious riding crane mount (EMPTY SADDLE, ZERO RIDER!), "
            "velvety gouache snow-cream plumage with muted ink-teal primary wingtip feathers, soft vermilion crane "
            "crown dot, big gentle warm amber-brown eyes and warm-ochre beak, wide spreadable white-and-teal wings "
            "framing a celadon-sage and antique-gold embroidered cloud saddle cushion on its back, coral-and-jade "
            "silk neck ribbon tassel"
        ),
        "head_detail": "adorable warm-ivory chibi auspicious crane head with soft vermilion crown dot, gentle amber-brown eyes, and warm-ochre beak",
        "tail_plume": "graceful layered warm-ivory and muted ink-teal crane tail feathers",
        "torso_body": "plump warm-ivory chibi crane torso wearing a celadon-gold cloud riding saddle cushion (STRICTLY NO wings, NO legs, NO rider)",
        "collar_ruff": "warm-coral and celadon-sage silk neck bow ribbon with jade bead and cream tassel",
        "saddle_blanket": "ornate celadon-sage and antique-gold cloud-embroidered riding saddle cushion",
        "wing_near": "near-side graceful spread warm-ivory crane wing with muted ink-teal feather tips",
        "wing_far": "far-side graceful spread warm-ivory crane wing with muted ink-teal feather tips",
        "head_comb": "delicate antique-gold and soft-coral mini lotus crown ornament",
        "leg_desc": "slender cute warm-ochre chibi crane leg with celadon ribbon anklet",
        "tail_ribbon": "graceful celadon-sage and warm-coral cloud silk tail streamer",
    },
    "mt06_golden_koi": {
        "zh": "古彩祥瑞金锦鲤", "anatomy": "floating_koi",
        "desc": (
            "plump adorable warm vermilion-coral parchment-ivory and matte antique-gold chibi auspicious riding koi "
            "carp mount floating gracefully over a soft pastel celadon-turquoise wave-cloud cushion (EMPTY SADDLE, "
            "ZERO RIDER!), big gentle warm amber-jade eyes, cute smiling koi mouth with tiny antique-gold whiskers, "
            "celadon-and-gold lotus riding saddle pad on its plump back, silky translucent warm-gold and coral "
            "pectoral fins and wide lacy koi tail"
        ),
        "head_detail": "adorable chubby warm-vermilion ivory and antique-gold chibi koi head with gentle sparkling eyes, smiling mouth, and tiny gold whiskers",
        "tail_tip": "wide lacy translucent warm-coral and antique-gold fan-shaped koi tail fin",
        "coil_upper": "plump front warm-vermilion ivory-and-gold scaled koi upper body with antique-gold collar band (NO fins, NO rider)",
        "coil_lower": "curving warm-vermilion and cream scaled koi lower body tapering cleanly toward tail",
        "saddle_blanket": "ornate celadon-sage and antique-gold lotus cloud riding cushion pad",
        "cloud_base": "soft hand-painted pastel celadon-turquoise and cream foam water-wave cloud cushion",
        "collar_ribbon": "warm-coral and antique-gold silk lotus collar ribbon with tiny jade bell",
        "lotus_crown": "delicate blush-peach and antique-gold blooming mini lotus crown crest",
        "fin_left": "near-side flowing translucent warm-gold and coral silk-like koi pectoral fin",
        "fin_right": "far-side flowing translucent warm-gold and coral silk-like koi pectoral fin",
        "back_aura": "soft pastel celadon-blue and antique-gold painted water-ribbon swirl",
    },
}

MOUNT_PAIRS = [
    ("mt_pair1_jadepony_chitu", "mt01_jade_pony", "mt02_chitu_steed"),
    ("mt_pair2_dilu_yushizi", "mt03_dilu_steed", "mt04_yushizi_steed"),
    ("mt_pair3_crane_koi", "mt05_auspicious_crane", "mt06_golden_koi"),
]


def _prompt_pair(l_desc: str, r_desc: str) -> str:
    return (
        "2D RPG rideable mount concept sheet with TWO distinct full-body cute Chinese guofeng Q-chibi rideable mounts "
        "standing side-by-side on a 100% pure transparent RGBA background (wide empty transparent gap in the center, "
        "NO ground, NO cast shadow, NO text, NO Chinese characters, NO letters, NO human rider!). "
        f"ART STYLE (LOCK 100% TO THE WHITE PONY ART STYLE IN THE REFERENCE IMAGE): {MOUNT_STYLE_DESC}. "
        "CRITICAL: DO NOT DRAW ANY HUMAN OR RIDER ON EITHER MOUNT! Both mounts MUST have clean EMPTY ornate saddles "
        "so any separate character sprite can mount them later. "
        "2.5D RPG 3/4 oblique facing-right standing pose (~24 degrees slight top-down angle, hooves/base grounded, "
        "full body with generous empty transparent margin). "
        f"LEFT MOUNT (NO RIDER): {l_desc}. RIGHT MOUNT (NO RIDER): {r_desc}."
    )


def _prompt_sheet_a(spec: dict) -> str:
    an = spec["anatomy"]
    base = (
        "2D skeletal animation rideable mount parts sprite sheet in an EXACT 3-column x 2-row grid on a 100% pure "
        "transparent RGBA background (wide empty transparent margins between all 6 cells, NO grid lines, NO borders, "
        "NO text, NO full-body animal figure, NO human rider!). "
        "CRITICAL LAYOUT LOCK: Match the EXACT 3x2 grid placement, orientation, scale, and separation of Reference Image 1 "
        "(template sheet). CRITICAL IDENTITY & ART STYLE LOCK: Match the EXACT mount species, warm gouache pastel palette, "
        "plush shading, and soft warm espresso-brown hand-inked outlines of Reference Image 2 (master). "
        f"STYLE: {MOUNT_STYLE_DESC}. Every cell MUST contain ONLY its single isolated detached part facing 3/4 right: "
    )
    if an == "quadruped":
        return base + (
            f"Top-Left (1,1): ONLY detached {spec['head_detail']} with normal happy expression (NO neck/body); "
            f"Top-Center (2,1): ONLY identical detached head with cute blinking/relaxed alternate expression (NO body); "
            f"Top-Right (3,1): ONLY detached {spec['tail']}; "
            f"Bottom-Left (1,2): ONLY detached {spec['torso_body']}; "
            f"Bottom-Center (2,2): ONLY detached {spec['collar_ornament']}; "
            f"Bottom-Right (3,2): ONLY detached {spec['saddle_blanket']}."
        )
    if an == "winged":
        return base + (
            f"Top-Left (1,1): ONLY detached {spec['head_detail']} with normal happy expression (NO body); "
            f"Top-Center (2,1): ONLY identical detached head with cute gentle closed-eye smiling expression (NO body); "
            f"Top-Right (3,1): ONLY detached {spec['tail_plume']}; "
            f"Bottom-Left (1,2): ONLY detached {spec['torso_body']}; "
            f"Bottom-Center (2,2): ONLY detached {spec['collar_ruff']}; "
            f"Bottom-Right (3,2): ONLY detached {spec['saddle_blanket']}."
        )
    return base + (
        f"Top-Left (1,1): ONLY detached {spec['head_detail']} with normal happy expression (NO body); "
        f"Top-Center (2,1): ONLY identical detached head with cute blinking smiling expression (NO body); "
        f"Top-Right (3,1): ONLY detached {spec['tail_tip']}; "
        f"Bottom-Left (1,2): ONLY detached {spec['coil_upper']}; "
        f"Bottom-Center (2,2): ONLY detached {spec['coil_lower']}; "
        f"Bottom-Right (3,2): ONLY detached {spec['saddle_blanket']}."
    )


def _prompt_sheet_b(spec: dict) -> str:
    an = spec["anatomy"]
    base = (
        "2D skeletal animation rideable mount limbs & accessories sprite sheet in an EXACT 3-column x 2-row grid on a "
        "100% pure transparent RGBA background (wide empty transparent margins between all 6 cells, NO grid lines, NO "
        "borders, NO text, NO full-body animal, NO human rider!). "
        "CRITICAL LAYOUT LOCK: Match the EXACT 3x2 grid placement, orientation, scale, and spacing of Reference Image 1 "
        "(template sheet). CRITICAL IDENTITY & STYLE LOCK: Match the EXACT mount fur/plumage/scales, muted warm gouache "
        "pastel palette, and soft espresso-brown lineart of Reference Image 2 (master) and Reference Image 3 (Sheet A). "
        f"STYLE: {MOUNT_STYLE_DESC}. Every cell MUST contain ONLY its single isolated detached part facing right: "
    )
    if an == "quadruped":
        return base + (
            f"Top-Left (1,1): ONLY detached front-near {spec['leg_desc']}; "
            f"Top-Center (2,1): ONLY detached front-far {spec['leg_desc']}; "
            f"Top-Right (3,1): ONLY detached {spec['head_crest']}; "
            f"Bottom-Left (1,2): ONLY detached back-near {spec['leg_desc']}; "
            f"Bottom-Center (2,2): ONLY detached back-far {spec['leg_desc']}; "
            f"Bottom-Right (3,2): ONLY detached {spec['stirrup_near']}."
        )
    if an == "winged":
        return base + (
            f"Top-Left (1,1): ONLY detached {spec['wing_near']}; "
            f"Top-Center (2,1): ONLY detached {spec['wing_far']}; "
            f"Top-Right (3,1): ONLY detached {spec['head_comb']}; "
            f"Bottom-Left (1,2): ONLY detached near-side {spec['leg_desc']}; "
            f"Bottom-Center (2,2): ONLY detached far-side {spec['leg_desc']}; "
            f"Bottom-Right (3,2): ONLY detached {spec['tail_ribbon']}."
        )
    return base + (
        f"Top-Left (1,1): ONLY detached {spec['cloud_base']}; "
        f"Top-Center (2,1): ONLY detached {spec['collar_ribbon']}; "
        f"Top-Right (3,1): ONLY detached {spec['lotus_crown']}; "
        f"Bottom-Left (1,2): ONLY detached {spec['fin_left']}; "
        f"Bottom-Center (2,2): ONLY detached {spec['fin_right']}; "
        f"Bottom-Right (3,2): ONLY detached {spec['back_aura']}."
    )


def run_stage_masters(image_repo: Path, workers: int, only: set[str] | None) -> None:
    base_dir = image_repo / "designs" / MOUNTS_DIR_NAME
    qa_dir = image_repo / "designs" / MOUNTS_QA_DIR_NAME
    qa_dir.mkdir(parents=True, exist_ok=True)
    anchor = base_dir / "_style_anchor" / "sp_mount_style_anchor.png"

    tasks = []
    for pair_slug, l_id, r_id in MOUNT_PAIRS:
        if only and l_id not in only and r_id not in only and pair_slug not in only:
            continue
        pair_out = base_dir / "_masters" / f"{pair_slug}.png"
        prompt = _prompt_pair(MOUNT_SPECS[l_id]["desc"], MOUNT_SPECS[r_id]["desc"])
        tasks.append((pair_slug, prompt, [anchor], pair_out, base_dir / l_id / "master.png", base_dir / r_id / "master.png"))

    w3.log(f"=== Style 5 Mounts Stage 1 (Masters): {len(tasks)} pair tasks (6 mounts), workers={workers} ===")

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

    items = [(f"{mid} ({MOUNT_SPECS[mid]['zh']})", base_dir / mid / "master.png") for mid in MOUNT_SPECS]
    w3.build_contact_sheet(items, qa_dir / "stage1_mounts_masters.png", cols=3)
    w3.log(f"Style 5 Mounts Stage 1 QA written to {qa_dir} (errors={len(errors)})")
    if errors:
        raise RuntimeError(f"Style 5 Mounts Stage 1 had {len(errors)} error(s): {errors[:3]}")


def _enumerate_mounts(image_repo: Path) -> list[dict]:
    tpl_map = {
        "quadruped": (
            image_repo / "designs/classics-pets-pure-q-2d-rig-20261204/21-chitu-horse/sheets/sheet_a_core_parts.png",
            image_repo / "designs/classics-pets-pure-q-2d-rig-20261204/21-chitu-horse/sheets/sheet_b_limbs_weapons.png",
        ),
        "winged": (
            image_repo / "designs/zodiac-12-pets-pure-q-20261206/rigs/40-zodiac-rooster/sheets/sheet_a_core_parts.png",
            image_repo / "designs/zodiac-12-pets-pure-q-20261206/rigs/40-zodiac-rooster/sheets/sheet_b_limbs_weapons.png",
        ),
        "floating_koi": (
            image_repo / "designs/zodiac-12-pets-pure-q-20261206/rigs/36-zodiac-snake/sheets/sheet_a_core_parts.png",
            image_repo / "designs/zodiac-12-pets-pure-q-20261206/rigs/36-zodiac-snake/sheets/sheet_b_limbs_weapons.png",
        ),
    }
    base_dir = image_repo / "designs" / MOUNTS_DIR_NAME
    out = []
    for mid, spec in MOUNT_SPECS.items():
        ta, tb = tpl_map[spec["anatomy"]]
        out.append({
            "id": mid,
            "zh": spec["zh"],
            "dir": base_dir / mid,
            "profile": SCRIPT_DIR / "mount_profiles" / f"{mid}.json",
            "tpl_a": ta,
            "tpl_b": tb,
            "prompt_a": _prompt_sheet_a(spec),
            "prompt_b": _prompt_sheet_b(spec),
        })
    return out


def run_stage_sheets(image_repo: Path, workers: int, only: set[str] | None) -> None:
    rigs = [r for r in _enumerate_mounts(image_repo) if not only or r["id"] in only]
    w3.log(f"=== Style 5 Mounts Stage 2 (Sheet A + B): {len(rigs)} mounts ({len(rigs)*2} sheets), workers={workers} ===")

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
    w3.log(f"Style 5 Mounts Stage 2 complete (errors={len(errors)})")
    if errors:
        raise RuntimeError(f"Style 5 Mounts Stage 2 had {len(errors)} error(s): {errors[:3]}")


def run_stage_pack(image_repo: Path, only: set[str] | None) -> None:
    rigs = [r for r in _enumerate_mounts(image_repo) if not only or r["id"] in only]
    w3.log(f"=== Style 5 Mounts Stage 3 (Pack + Unity Sync): {len(rigs)} mounts ===")
    res_dir = CLIENT_ROOT / "Assets/Resources/World/Mounts/2DRig"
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
            unity_art_subdir="Mounts/2DRig",
        )
        src_p = rig["dir"] / "portrait_1024.png"
        dst_p = res_dir / f"{rig['id']}_portrait.png"
        shutil.copy2(src_p, dst_p)
        rig_builder.write_unity_meta(dst_p, CLIENT_ROOT, is_sprite=True)
        w3.log(f"  [PACKED] {rig['id']} -> parts={summary['partCount']} clips={summary['clips30fps']} psb={Path(summary['psbPath']).stat().st_size}B")

    qa_dir = image_repo / "designs" / MOUNTS_QA_DIR_NAME
    base_dir = image_repo / "designs" / MOUNTS_DIR_NAME
    items = [(f"{mid} ({MOUNT_SPECS[mid]['zh']})", base_dir / mid / "package/previews/assembled_neutral.png")
             for mid in MOUNT_SPECS if (base_dir / mid / "package/previews/assembled_neutral.png").is_file()]
    if items:
        w3.build_contact_sheet(items, qa_dir / "stage3_mounts_assembled.png", cols=3)
    w3.log(f"Style 5 Mounts Stage 3 complete: packed={len(rigs)}, QA in {qa_dir}")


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
