#!/usr/bin/env python3
"""Resumable P2 Remaining Legacy Characters (8 OriginalEntries + 5 SocialV1 Entries = 13 chars) 2D Rig Pipeline.

Preserves each character's EXACT original approved art style, face, hair, costume and weapons 1:1
using their existing 1024x1024 full-body PNGs as Reference Image 2 alongside the 01_ice_sword_girl
3x2 part sheet layout templates.

All 13 characters get full 5 clips @ 30fps (idle/run/attack/cast/hit with 8-phase knee-bend run),
PSB, rig_blueprint.json, 1024x1024 portrait, SLIVERS=0 scan, and Unity sync.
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
sys.path.insert(0, str(SCRIPT_DIR))
import build_2d_rig_assets as rig_builder  # noqa: E402
import run_wave3_art_pipeline as w3  # noqa: E402

CLIENT_ROOT = w3.CLIENT_ROOT
DEFAULT_IMAGE_REPO = w3.DEFAULT_IMAGE_REPO

OUT_DIR_NAME = "legacy-p2-remaining13-2d-rig-20261209"
QA_DIR_NAME = "legacy-p2-remaining13-qa-20261209"

P2_CHAR_SPECS: dict[str, dict] = {
    "11_jade_fist_flat_top_boy": {
        "zh": "玉拳平头少年",
        "group": "original8",
        "template_profile": "wxq_02_zhao_yun.json",
        "master_rel": "Assets/Resources/UI/qdao_v3/characters/11_jade_fist_flat_top_boy_v3.png",
        "weapons": ["weapon_jade_gauntlet", "prop_jade_taiji_pendant"],
        "weapon_tuning": (230.0, -18.0),
        "head_lock": "MATCH MASTER EXACTLY: energetic chibi martial boy with spiky brown flat-top buzz-cut hair, small green tied rear hair ribbon, thick eyebrows, warm brown eyes and big cheerful grin (NO girl hair)",
        "cell_0_2": "short spiky brown back flat-top hair with small knotted emerald-jade cloth ribbon tails",
        "cell_1_0": "celadon-jade and antique-gold embroidered martial collar trim with cream inner lapel",
        "torso": "SLEEVELESS cream-white and celadon-jade embroidered martial vest bodice with prominent black-and-white taiji gold belt buckle (NO arms, NO sleeves)",
        "skirt_front": "layered celadon-jade and cream-white gold-trimmed front martial waist sash with hanging jade pendant",
        "skirt_back": "flowing cream-white and celadon-jade gold-trimmed back martial waist coat tails",
        "arm_front": "front right bare muscular chibi arm wearing chunky ornate celadon-jade and antique-gold armored boxing gauntlet fist",
        "arm_back": "back left bare muscular chibi arm wearing chunky ornate celadon-jade and antique-gold armored boxing gauntlet fist",
        "leg_front": "front right baggy dark-teal martial trouser leg with white-and-jade gold-trimmed martial boot",
        "leg_back": "back left baggy dark-teal martial trouser leg with white-and-jade gold-trimmed martial boot",
        "weapon": "ornate carved pale-jade and antique-gold armored martial fist gauntlet emblem prop (upright)",
        "prop": "floating pale-jade circular pendant with celadon silk tassel and gold cloud ring",
    },
    "12_iron_saber_flat_top_boy": {
        "zh": "铁刀平头少年",
        "group": "original8",
        "template_profile": "wxq_02_zhao_yun.json",
        "master_rel": "Assets/Resources/UI/qdao_v3/characters/12_iron_saber_flat_top_boy_v3.png",
        "weapons": ["weapon_iron_taiji_saber", "prop_bronze_taiji_mirror"],
        "weapon_tuning": (395.0, -56.0),
        "head_lock": "MATCH MASTER EXACTLY: confident chibi martial boy with spiky dark-brown flat-top buzz-cut hair, small navy-blue tied rear hair ribbon, bold dark brows and warm amber-brown eyes (NO girl hair)",
        "cell_0_2": "short spiky dark-brown back flat-top hair with fluttering navy-blue cloth ribbon tails",
        "cell_1_0": "navy-blue neckerchief and ornate antique-bronze engraved lion-motif armored shoulder pauldrons",
        "torso": "SLEEVELESS royal-navy, ivory-white and antique-gold armored martial tunic bodice with golden lion-head waist belt buckle (NO sleeves)",
        "skirt_front": "layered dark-navy iron-scale and antique-gold embroidered front waist tasset panel",
        "skirt_back": "flowing royal-navy and antique-gold cloud-bordered back martial coat tails",
        "arm_front": "front right royal-navy and antique-gold cuffed armored sleeve with empty gripping hand",
        "arm_back": "back left royal-navy and antique-gold cuffed armored sleeve with open hand",
        "leg_front": "front right puffy cream-white trouser leg with charcoal-black and antique-gold armored boot",
        "leg_back": "back left puffy cream-white trouser leg with charcoal-black and antique-gold armored boot",
        "weapon": "broad curved ornate iron martial saber engraved with dark clouds, taiji guard and navy-jade tassel (upright)",
        "prop": "hanging antique-bronze circular taiji bagua mirror medallion with navy-blue jade bead tassel",
    },
    "13_short_hair_wind_blade_girl": {
        "zh": "短发风刃少女",
        "group": "original8",
        "template_profile": "wxq_06_diao_chan.json",
        "master_rel": "Assets/Resources/UI/qdao_v3/characters/13_short_hair_wind_blade_girl_v3.png",
        "weapons": ["weapon_jade_wind_blade", "prop_wind_feather_seal"],
        "weapon_tuning": (315.0, -48.0),
        "head_lock": "MATCH MASTER EXACTLY: bright cheerful chibi girl with fluffy mint-aqua celadon bob hair, side braid decorated with golden feather-and-emerald-gem hairpin with white tassel, sparkling emerald-teal eyes",
        "cell_0_2": "fluffy mint-aqua celadon short bob back hair with golden emerald tassel hairpin tail",
        "cell_1_0": "mint-green and antique-gold light shoulder pauldrons with cream-white flowing silk ribbon collar",
        "torso": "SLEEVELESS ivory-white and emerald-mint gold-trimmed agile martial bodice with ornate golden floral emerald waist clasp (NO sleeves)",
        "skirt_front": "layered emerald-mint, ivory and antique-gold cloud-embroidered front split martial skirt with mint tassels",
        "skirt_back": "billowing ivory-and-mint gold-bordered long flowing ribbon coat tails",
        "arm_front": "front right wide flowing ivory-and-mint gold-trimmed sleeve with emerald cuff and empty gripping hand",
        "arm_back": "back left wide flowing ivory-and-mint gold-trimmed sleeve with emerald cuff and empty gripping hand",
        "leg_front": "front right puffy ivory silk trouser leg with emerald-mint gold-trimmed ankle boot",
        "leg_back": "back left puffy ivory silk trouser leg with emerald-mint gold-trimmed ankle boot",
        "weapon": "curved translucent aqua-jade wind-cloud dagger blade with ornate golden-emerald hilt (upright)",
        "prop": "floating luminous aqua-jade wind-feather and gold lotus medallion emblem",
    },
    "16_golden_bell_dancer_girl": {
        "zh": "金铃舞姬",
        "group": "original8",
        "template_profile": "wxq_06_diao_chan.json",
        "master_rel": "Assets/Resources/UI/qdao_v3/characters/16_golden_bell_dancer_girl_v3.png",
        "weapons": ["weapon_golden_lotus_bell", "prop_peach_bell_charm"],
        "weapon_tuning": (235.0, -18.0),
        "head_lock": "MATCH MASTER EXACTLY: radiant joyful chibi dancer girl with lush golden-blonde hair in a high fluffy side-ponytail adorned with white blossom gold-bead hairpins, sparkling warm amber-gold eyes and cute open smile",
        "cell_0_2": "lush golden-blonde high flowing back ponytail with golden bead hair ornaments",
        "cell_1_0": "ivory-white and warm-gold cloud-embroidered dancer collar sash with peach-coral ribbon tie",
        "torso": "SLEEVELESS creamy-ivory, warm-gold and soft-peach dancer bodice with emerald-jade gold waist bow clasp (NO sleeves)",
        "skirt_front": "layered peach-coral, cream-white and shimmering gold cloud-embroidered flared dancer front skirt with tassels",
        "skirt_back": "flowing cream-white and golden cloud-bordered flared dancer back skirt hem",
        "arm_front": "front right wide cream-white and golden cloud-trimmed dancer sleeve with peach cuff and empty gripping hand",
        "arm_back": "back left wide cream-white and golden cloud-trimmed dancer sleeve with peach cuff and open graceful hand",
        "leg_front": "front right puffy cream silk dancer trouser leg with white-and-gold embroidered slipper shoe",
        "leg_back": "back left puffy cream silk dancer trouser leg with white-and-gold embroidered slipper shoe",
        "weapon": "ornate gleaming golden lotus-topped ceremonial hand bell with peach-coral silk tassel (upright)",
        "prop": "floating shimmering antique-gold and emerald-jade musical lotus bell crest medallion",
    },
    "18_desert_sun_monk_girl": {
        "zh": "大漠日僧少女",
        "group": "original8",
        "template_profile": "wxq_06_diao_chan.json",
        "master_rel": "Assets/Resources/UI/qdao_v3/characters/18_desert_sun_monk_girl_v3.png",
        "weapons": ["weapon_sunburst_staff", "prop_coral_prayer_beads"],
        "weapon_tuning": (445.0, -56.0),
        "head_lock": "MATCH MASTER EXACTLY: radiant warm-skinned chibi desert sun maiden with thick voluminous braided dark-chestnut hair, golden sunburst forehead diadem, turquoise-and-gold braided headband with fluttering turquoise-gold ribbons, turquoise drop earrings and warm golden-brown eyes",
        "cell_0_2": "long thick wavy dark-chestnut braided back hair with fluttering turquoise and gold ribbon tails",
        "cell_1_0": "turquoise-teal and gleaming gold embroidered desert silk shawl stole with beaded tassels",
        "torso": "SLEEVELESS warm-gold, ivory-white and turquoise-teal embroidered desert robe bodice with large golden sunburst waist buckle (NO sleeves)",
        "skirt_front": "layered golden-ochre, ivory and turquoise jeweled front desert robe panels with beaded tassels",
        "skirt_back": "wide billowing golden-ochre and ivory cloud-embroidered back desert robe hem",
        "arm_front": "front right wide golden-yellow and ivory silk desert sleeve with gold wrist bangles and empty gripping hand",
        "arm_back": "back left wide golden-yellow and ivory silk desert sleeve with gold wrist bangles and open hand",
        "leg_front": "front right puffy ivory desert silk trouser leg with ornate white-and-gold jeweled sandal",
        "leg_back": "back left puffy ivory desert silk trouser leg with ornate white-and-gold jeweled sandal",
        "weapon": "ornate tall gleaming golden sunburst-wheel ceremonial scepter staff with turquoise beads and orange tassels (upright)",
        "prop": "looped crimson-coral and turquoise beaded prayer mala ring with golden silk tassel",
    },
    "19_spirit_beast_tamer_boy": {
        "zh": "灵兽驯师少年",
        "group": "original8",
        "template_profile": "wxq_02_zhao_yun.json",
        "master_rel": "Assets/Resources/UI/qdao_v3/characters/19_spirit_beast_tamer_boy_v3.png",
        "weapons": ["weapon_beast_flute", "prop_paw_dreamcatcher"],
        "weapon_tuning": (290.0, -34.0),
        "head_lock": "MATCH MASTER EXACTLY: lively cheerful chibi beast-tamer boy with tousled warm-brown hair, topknot secured by a golden paw-print hairband with fluttering azure-blue ribbon, sparkling warm brown eyes and cheerful smile (NO girl hair)",
        "cell_0_2": "tousled warm-brown back hair with topknot and fluttering azure-blue cloth ribbon tail",
        "cell_1_0": "azure-blue wrapped neck scarf with tan-leather paw-print shoulder guards and blue tassels",
        "torso": "SLEEVELESS warm-tan leather, cream-white and azure-blue beast-tamer vest with golden paw-print belt buckle and bead cords (NO sleeves)",
        "skirt_front": "layered warm-brown leather gold-embroidered front coat panels with central azure sash and leather paw pouch",
        "skirt_back": "flowing azure-teal and ivory gold-bordered back ranger coat tails",
        "arm_front": "front right wide cream-and-gold sleeve with brown wrapped forearm cuff and empty gripping hand",
        "arm_back": "back left wide cream-and-gold sleeve with brown wrapped forearm cuff and empty gripping hand",
        "leg_front": "front right dark-brown baggy trouser leg with cream fur-trimmed paw-emblem laced leather boot",
        "leg_back": "back left dark-brown baggy trouser leg with cream fur-trimmed paw-emblem laced leather boot",
        "weapon": "carved dark-wood spirit beast-taming flute bound with turquoise and antique-gold rings (upright)",
        "prop": "hanging round carved jade paw-print dreamcatcher medallion with feathers, turquoise beads and blue tassel",
    },
    "21_lidazui_hair_cook_boy": {
        "zh": "大嘴小厨师",
        "group": "original8",
        "template_profile": "wxq_02_zhao_yun.json",
        "master_rel": "Assets/Resources/UI/qdao_v3/characters/21_lidazui_hair_cook_boy_v3.png",
        "weapons": ["weapon_taiji_ladle", "prop_bronze_wok_lid"],
        "weapon_tuning": (300.0, -32.0),
        "head_lock": "MATCH MASTER EXACTLY: hearty cheerful chibi Daoist cook boy with tousled dark-brown hair tied in a cute high topknot with a cream-beige cloth ribbon bow, bright warm amber-brown eyes and big happy smile (NO girl hair)",
        "cell_0_2": "tousled dark-brown back hair with topknot and fluttering cream-beige cloth ribbon tails",
        "cell_1_0": "antique-bronze and warm-brown cloud-embossed Daoist culinary shoulder vest collar",
        "torso": "SLEEVELESS ivory-white and warm-bronze cloud-trimmed culinary robe bodice with black-and-white taiji belt buckle, sage waist sash and mini taiji gourd (NO sleeves)",
        "skirt_front": "layered ivory-white, sage-green and antique-gold cloud-embroidered front culinary robe panels",
        "skirt_back": "billowing cream-white and antique-gold cloud-bordered back robe coat tails",
        "arm_front": "front right wide cream-white and gold-trimmed cook sleeve with empty gripping hand",
        "arm_back": "back left wide cream-white and gold-trimmed cook sleeve with empty gripping hand",
        "leg_front": "front right baggy dark-brown trouser leg with sage-green bow-tied bronze-trimmed boot",
        "leg_back": "back left baggy dark-brown trouser leg with sage-green bow-tied bronze-trimmed boot",
        "weapon": "ornate antique-bronze Daoist cooking soup ladle with taiji emblem inside bowl and red beaded tassel (upright)",
        "prop": "round gleaming antique-bronze engraved cloud-border wok lid shield with twin side handles",
    },
    "22_lidazui_hair_waiter_saber_boy": {
        "zh": "店小二刀客",
        "group": "original8",
        "template_profile": "wxq_02_zhao_yun.json",
        "master_rel": "Assets/Resources/UI/qdao_v3/characters/22_lidazui_hair_waiter_saber_boy_v3.png",
        "weapons": ["weapon_waiter_chopper", "prop_tavern_wine_tray"],
        "weapon_tuning": (360.0, -48.0),
        "head_lock": "MATCH MASTER EXACTLY: lively friendly chibi tavern waiter swordsman boy with tousled dark-brown hair tied in a topknot with a warm ochre-yellow cloth ribbon, bright brown eyes and enthusiastic open smile (NO girl hair)",
        "cell_0_2": "tousled dark-brown back hair with topknot and fluttering ochre-yellow cloth ribbon tails",
        "cell_1_0": "indigo-navy apron shoulder straps over warm ochre-yellow tavern collar",
        "torso": "SLEEVELESS warm ochre-yellow shirt under dark-indigo waiter apron bodice wrapped with thick crimson-red waist rope and hanging wooden tavern tag (NO sleeves)",
        "skirt_front": "dark-indigo tavern waiter front apron printed with wine-jar emblem and hanging wooden tag with red tassel",
        "skirt_back": "dark-indigo gold-trimmed short waiter back apron flap",
        "arm_front": "front right rolled ochre-yellow and cream waiter sleeve with indigo-red wrist wraps and empty gripping hand",
        "arm_back": "back left rolled ochre-yellow and cream waiter sleeve with indigo-red wrist wraps and open carrying hand",
        "leg_front": "front right dark-indigo baggy trouser leg with cream cuffed red-tied dark-blue boot",
        "leg_back": "back left dark-indigo baggy trouser leg with cream cuffed red-tied dark-blue boot",
        "weapon": "broad curved steel cloud-engraved kitchen chopper saber with antique-gold guard and crimson tassel (upright)",
        "prop": "round woven wooden tavern serving tray holding dark earthenware wine jug, porcelain bottle, celadon cup and dangling wooden tag",
    },
    # 5 Entries from QdaoCharacterCatalog.Entries with existing 1024x1024 SocialV1 full-body art
    "24_lu_dongbin": {
        "zh": "吕洞宾",
        "group": "socialv1_5",
        "template_profile": "wxq_02_zhao_yun.json",
        "master_rel": "Assets/Resources/UI/Ugui/SocialV1/24_lu_dongbin.png",
        "weapons": ["weapon_pure_yang_sword", "prop_immortal_gourd"],
        "weapon_tuning": (385.0, -54.0),
        "head_lock": "MATCH MASTER EXACTLY: serene handsome chibi Daoist immortal Lu Dongbin with neat black hair in a topknot pinned by a pale-jade miniature sword hairpin, framing front hair strands, warm dark-brown eyes and gentle confident smile (NO girl hair)",
        "cell_0_2": "neat glossy black back hair beneath topknot with small dark-teal hair tie",
        "cell_1_0": "deep pine-teal cloud-embroidered Daoist vest collar lapel",
        "torso": "SLEEVELESS warm rice-paper ivory robe under deep pine-teal cloud-embroidered open Daoist vest tied with pine-teal waist sash and small golden gourd (NO sleeves)",
        "skirt_front": "layered warm ivory-cream and deep pine-teal cloud-embroidered front Daoist robe hem",
        "skirt_back": "flowing deep pine-teal and cream back Daoist vest tail with red-tasseled sword scabbard hint",
        "arm_front": "front right wide flowing warm-ivory silk Daoist sleeve with dark cuff and empty gripping hand",
        "arm_back": "back left wide flowing warm-ivory silk Daoist sleeve with dark cuff and open hand",
        "leg_front": "front right puffy charcoal-black trouser leg with wrapped ankle and dark cloth Daoist shoe",
        "leg_back": "back left puffy charcoal-black trouser leg with wrapped ankle and dark cloth Daoist shoe",
        "weapon": "classic Daoist Pure-Yang immortal straight sword with celadon-jade pommel and crimson Chinese knot tassel (upright)",
        "prop": "floating polished golden double-bulb Daoist immortal spirit gourd with crimson knot tassel",
    },
    "25_lion_drum_guard": {
        "zh": "狮鼓护卫",
        "group": "socialv1_5",
        "template_profile": "wxq_02_zhao_yun.json",
        "master_rel": "Assets/Resources/UI/Ugui/SocialV1/25_lion_drum_guard.png",
        "weapons": ["weapon_lion_war_drum", "prop_lion_drum_crest"],
        "weapon_tuning": (250.0, -18.0),
        "head_lock": "MATCH MASTER EXACTLY: stout heroic determined chibi guardian boy with short spiky dark-brown buzz-cut hair, thick bold dark eyebrows, serious earnest eyes and sturdy broad jawline (NO girl hair)",
        "cell_0_2": "short spiky dark-brown buzz-cut back hair",
        "cell_1_0": "pair of ornate sculpted antique-gold roaring lion-head armored shoulder pauldrons with crimson tassels",
        "torso": "SLEEVELESS crimson-red and cream cloud-trimmed martial guardian tunic bodice with dark waist belt, pale-jade taiji buckle and red rope cord (NO sleeves)",
        "skirt_front": "layered crimson-red and cream cloud-bordered front martial tunic hem with red tassel",
        "skirt_back": "sturdy crimson-red and cream-bordered back martial tunic hem",
        "arm_front": "front right sturdy crimson short sleeve with thick cream-and-red cloth hand-wraps and empty clenched fist",
        "arm_back": "back left sturdy crimson short sleeve with thick cream-and-red cloth hand-wraps and empty clenched fist",
        "leg_front": "front right sturdy dark-brown trouser leg with red-corded brown guardian boot",
        "leg_back": "back left sturdy dark-brown trouser leg with red-corded brown guardian boot",
        "weapon": "wooden barrel waist war-drum painted with crimson roaring lion face, red cords and jade ring tassel (upright)",
        "prop": "floating sculpted antique-gold guardian lion-crest medallion with crimson silk tassel",
    },
    "27_ink_kite_ranger": {
        "zh": "墨鸢游侠",
        "group": "socialv1_5",
        "template_profile": "wxq_02_zhao_yun.json",
        "master_rel": "Assets/Resources/UI/Ugui/SocialV1/27_ink_kite_ranger.png",
        "weapons": ["weapon_ink_ranger_blade", "prop_bamboo_ink_kite"],
        "weapon_tuning": (360.0, -52.0),
        "head_lock": "MATCH MASTER EXACTLY: cool breezy handsome chibi ranger boy with glossy black hair tied in a high flowing ponytail with antique-bronze hair crown and turquoise-teal ribbon, sharp cool dark-grey eyes and slight confident smirk (NO girl hair)",
        "cell_0_2": "long high flowing glossy black back ponytail with fluttering turquoise-teal silk ribbons",
        "cell_1_0": "charcoal-ink crane-embroidered asymmetrical ranger shoulder cloak capelet with turquoise tassel brooch",
        "torso": "SLEEVELESS charcoal-black, ivory and turquoise-teal crossed-collar agile ranger tunic with diamond waist belt clasp (NO sleeves)",
        "skirt_front": "sleek charcoal-ink crane-embroidered split front ranger waist panels with turquoise sash",
        "skirt_back": "fluttering charcoal-black and pale-teal lined agile back ranger coat tail",
        "arm_front": "front right charcoal-ink and ivory fitted ranger bracer sleeve with fingerless dark glove and empty gripping hand",
        "arm_back": "back left charcoal-ink and ivory fitted ranger bracer sleeve with fingerless dark glove and open hand",
        "leg_front": "front right sleek charcoal-black trouser leg with turquoise-laced dark-ink ranger boot",
        "leg_back": "back left sleek charcoal-black trouser leg with turquoise-laced dark-ink ranger boot",
        "weapon": "sleek charcoal-and-gold short ranger dao sword with crimson beaded hilt tassel (upright)",
        "prop": "folded bamboo-frame ink-wash paper spirit kite bound with turquoise cords and tassels",
    },
    "29_he_xiangu": {
        "zh": "何仙姑",
        "group": "socialv1_5",
        "template_profile": "wxq_06_diao_chan.json",
        "master_rel": "Assets/Resources/UI/Ugui/SocialV1/29_he_xiangu.png",
        "weapons": ["weapon_immortal_lotus_bud", "prop_celadon_lotus_seal"],
        "weapon_tuning": (315.0, -32.0),
        "head_lock": "MATCH MASTER EXACTLY: sweet gentle painterly chibi immortal maiden He Xiangu with soft black hair in a neat side bun adorned with a pale-celadon lotus hairpin and jade bead tassel, big warm dark-brown eyes, rosy cheeks and sweet smile",
        "cell_0_2": "soft glossy black back hair bun with pale-celadon lotus hairpin and jade bead tassel",
        "cell_1_0": "soft sage-celadon and blush-pink lotus collar trim with antique-gold shoulder knot tassels",
        "torso": "SLEEVELESS soft sage-celadon and blush-pink lotus-embroidered fairy bodice with deep-teal waist belt and jade lotus clasp (NO sleeves)",
        "skirt_front": "layered blush-pink petal-shaped and cream gold-trimmed front fairy tunic skirt with jade tassel",
        "skirt_back": "soft blush-pink and sage-celadon petal-cut back fairy tunic hem",
        "arm_front": "front right wide soft sage-celadon lotus-embroidered sleeve with cream-gold cuff and empty graceful hand",
        "arm_back": "back left wide soft sage-celadon lotus-embroidered sleeve with cream-gold cuff and empty graceful hand",
        "leg_front": "front right puffy deep-teal silk short bloomer leg with pale-celadon lotus-embroidered ankle boot",
        "leg_back": "back left puffy deep-teal silk short bloomer leg with pale-celadon lotus-embroidered ankle boot",
        "weapon": "long-stemmed fresh blush-pink blooming immortal lotus bud wand tied with jade beads and teal tassel (upright)",
        "prop": "floating pale-celadon jade blooming lotus medallion emblem with antique-gold petals",
    },
    "30_han_xiangzi": {
        "zh": "韩湘子",
        "group": "socialv1_5",
        "template_profile": "wxq_02_zhao_yun.json",
        "master_rel": "Assets/Resources/UI/Ugui/SocialV1/30_han_xiangzi.png",
        "weapons": ["weapon_jade_immortal_flute", "prop_azure_cloud_jade"],
        "weapon_tuning": (325.0, -38.0),
        "head_lock": "MATCH MASTER EXACTLY: gentle bright painterly chibi immortal scholar boy Han Xiangzi with soft glossy black chin-length hair and high topknot tied with sky-blue flowing ribbon, warm sparkling dark-brown eyes and serene gentle smile (NO girl hair)",
        "cell_0_2": "soft black back hair with high topknot and long fluttering sky-blue silk ribbon tails",
        "cell_1_0": "sky-blue and warm-gold cloud-embroidered scholar collar trim with ivory inner lapel",
        "torso": "SLEEVELESS sky-blue golden-cloud embroidered scholar tunic bodice tied with deep-navy waist sash, yellow blossom and celadon jade pendant (NO sleeves)",
        "skirt_front": "sky-blue golden-cloud bordered front scholar tunic hem with hanging deep-navy sash and blue tassel",
        "skirt_back": "flowing sky-blue golden-cloud bordered back scholar tunic hem",
        "arm_front": "front right wide sky-blue cloud-embroidered sleeve over ivory cuff with empty graceful hand",
        "arm_back": "back left wide sky-blue cloud-embroidered sleeve over ivory cuff with empty graceful hand",
        "leg_front": "front right puffy deep-navy scholar trouser leg with ivory sock and sky-blue cloud-embroidered shoe",
        "leg_back": "back left puffy deep-navy scholar trouser leg with ivory sock and sky-blue cloud-embroidered shoe",
        "weapon": "slender carved pale-ivory and antique-gold immortal bamboo flute xiao (upright)",
        "prop": "floating round celadon-jade cloud pendant decorated with tiny golden osmanthus blossoms and blue silk tassel",
    },
}


def _build_profile(rig_id: str, spec: dict) -> dict:
    src = PROFILES_DIR / spec["template_profile"]
    prof = copy.deepcopy(json.loads(src.read_text(encoding="utf-8")))
    prof["characterId"] = rig_id
    prof["psbFilename"] = f"{rig_id}_rig.psb"
    old_weapon, old_prop = prof["weaponsCellNames"]
    new_weapon, new_prop = spec["weapons"]
    prof["weaponsCellNames"] = [new_weapon, new_prop]
    # Symmetric collar / shoulder-pauldron parts seat cleanly on Bone_Spine right on the shoulders
    shoulder_collar_heights = {
        "11_jade_fist_flat_top_boy": 130,
        "12_iron_saber_flat_top_boy": 160,
        "22_lidazui_hair_waiter_saber_boy": 140,
        "24_lu_dongbin": 135,
        "25_lion_drum_guard": 168,
        "29_he_xiangu": 145,
        "30_han_xiangzi": 145,
    }
    w_h, w_ang = spec["weapon_tuning"]
    for p in prof["layout"]["parts"]:
        if p["id"] == old_weapon:
            p["id"] = new_weapon
            p["targetHeight"] = 185.0 if rig_id == "11_jade_fist_flat_top_boy" else w_h
            p["restAngle"] = w_ang
        elif p["id"] == old_prop:
            p["id"] = new_prop
        elif p["id"] in ("cape_scarf", "hair_tassel") and rig_id in shoulder_collar_heights:
            p["bone"] = "Bone_Spine"
            p["order"] = 55
            p["pivot"] = [0.50, 0.55]
            p["targetHeight"] = shoulder_collar_heights[rig_id]
            p["offset"] = [-4.0, -90.0]
    prof["layout"]["pixelsPerUnit"] = 104.0
    prof["clips"]["run"] = rig_builder.build_biped_run_clip(
        [b["name"] for b in prof["layout"]["bones"]], prof["layout"]
    )
    assert set(prof["clips"].keys()) == {"idle", "run", "attack", "cast", "hit"}
    return prof


def run_stage_profiles(only: set[str] | None) -> None:
    PROFILES_DIR.mkdir(parents=True, exist_ok=True)
    n = 0
    for cid, spec in P2_CHAR_SPECS.items():
        if only and cid not in only and spec["group"] not in only:
            continue
        prof = _build_profile(cid, spec)
        (PROFILES_DIR / f"{cid}.json").write_text(json.dumps(prof, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        n += 1
    w3.log(f"Generated {n} P2 legacy character profile JSON(s).")


def _prompt_sheet_a(spec: dict, prof: dict) -> str:
    grid = [x[0] for x in prof["sheetAGrid"]]
    return (
        "2D skeletal animation character parts sprite sheet in an EXACT 3-column x 2-row grid on a 100% pure "
        "transparent RGBA background (wide empty transparent margins between all 6 cells, NO grid lines, NO borders, "
        "NO text, NO letters, NO full-body character figure, NO floating emblem beside the head). "
        "CRITICAL LAYOUT LOCK: Match ONLY the 3x2 grid placement, orientation, scale, and separation of Reference Image 1 "
        "(template sheet). CRITICAL IDENTITY & ART STYLE LOCK: Preserve 100% faithfully the EXACT original art style, "
        "lineart/brushwork, shading, color palette, character face, gender, hair, headgear, and costume details of "
        f"Reference Image 2 (character master). {spec['head_lock']}. "
        "PERSPECTIVE LOCK: 2.5D ~24 degrees oblique downward camera tilt, facing 3/4 front-right SE. "
        "NO metal puppet joint rings. Every cell MUST contain ONLY its single isolated detached part facing 3/4 right: "
        f"Top-Left (col 1, row 1): ONLY detached chibi head with normal expression ({grid[0]}, {spec['head_lock']}, NO neck, NO body, NO emblem); "
        f"Top-Center (col 2, row 1): ONLY identical detached chibi head with cute squeezed-shut '> <' wincing hit expression ({grid[1]}, {spec['head_lock']}, NO body, NO emblem); "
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
        "CRITICAL LAYOUT LOCK: Match ONLY the EXACT 3x2 grid placement, orientation, scale, and spacing of Reference Image 1 "
        "(template sheet). CRITICAL IDENTITY & ART STYLE LOCK: Preserve 100% faithfully the EXACT original art style, "
        "lineart/brushwork, cloth materials, shading, and colors of Reference Image 2 (character master) and Reference Image 3 (Sheet A). "
        "NO metal puppet joint rings. Every cell MUST contain ONLY its isolated detached part facing right: "
        f"Top-Left (col 1, row 1): ONLY detached {spec['arm_front']} (holding nothing); "
        f"Top-Center (col 2, row 1): ONLY detached {spec['arm_back']} (holding nothing); "
        f"Top-Right (col 3, row 1): ONLY detached {spec['skirt_back']} (keep compact inside Top-Right cell, do NOT overlap Top-Center); "
        f"Bottom-Left (col 1, row 2): ONLY detached {spec['leg_front']}; "
        f"Bottom-Center (col 2, row 2): ONLY detached {spec['leg_back']}; "
        f"Bottom-Right (col 3, row 2): TWO well-separated upright items side-by-side — LEFT item: {spec['weapon']} "
        f"(upright vertical); RIGHT item: {spec['prop']} (generous transparent gap from left item)."
    )


def _prepare_rigs(image_repo: Path, only: set[str] | None) -> list[dict]:
    tpl_a = image_repo / "qdao_original_roster_v14_hd/action-remake-20261001/characters/01_ice_sword_girl/unity_2d_rig/sheets/sheet_a_core_parts.png"
    tpl_b = image_repo / "qdao_original_roster_v14_hd/action-remake-20261001/characters/01_ice_sword_girl/unity_2d_rig/sheets/sheet_b_limbs_weapons.png"
    base_dir = image_repo / "designs" / OUT_DIR_NAME
    rigs = []
    for cid, spec in P2_CHAR_SPECS.items():
        if only and cid not in only and spec["group"] not in only:
            continue
        prof_path = PROFILES_DIR / f"{cid}.json"
        if not prof_path.is_file():
            run_stage_profiles({cid})
        prof = json.loads(prof_path.read_text(encoding="utf-8"))
        rdir = base_dir / cid
        rdir.mkdir(parents=True, exist_ok=True)
        src = CLIENT_ROOT / spec["master_rel"]
        if not src.is_file():
            raise FileNotFoundError(f"Missing P2 source master for {cid}: {src}")
        master_dst = rdir / "master.png"
        port_dst = rdir / "portrait_1024.png"
        if not master_dst.is_file():
            shutil.copy2(src, master_dst)
        if not port_dst.is_file():
            w3.make_square_portrait(master_dst, port_dst, size=1024)
        rigs.append({
            "id": cid, "spec": spec, "dir": rdir, "profile": prof_path,
            "tpl_a": tpl_a, "tpl_b": tpl_b,
            "prompt_a": _prompt_sheet_a(spec, prof),
            "prompt_b": _prompt_sheet_b(spec),
        })
    return rigs


def run_stage_sheets(image_repo: Path, workers: int, only: set[str] | None) -> None:
    rigs = _prepare_rigs(image_repo, only)
    w3.log(f"=== P2 Legacy 13 Characters Stage Sheets: {len(rigs)} rigs ({len(rigs)*2} sheets), workers={workers} ===")

    def _work(r: dict) -> str:
        master = r["dir"] / "master.png"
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
    w3.build_contact_sheet([(f"{r['id']} A", r["dir"] / "sheets/sheet_a_core_parts.png") for r in rigs], qa_dir / "stage2_sheets_a.png", cols=4)
    w3.build_contact_sheet([(f"{r['id']} B", r["dir"] / "sheets/sheet_b_limbs_weapons.png") for r in rigs], qa_dir / "stage2_sheets_b.png", cols=4)
    w3.log(f"P2 Stage Sheets complete (errors={len(errors)}), QA -> {qa_dir}")
    if errors:
        raise RuntimeError(f"P2 Stage Sheets had {len(errors)} error(s): {errors[:3]}")


def run_stage_pack(image_repo: Path, only: set[str] | None) -> None:
    import cv2
    rigs = _prepare_rigs(image_repo, only)
    w3.log(f"=== P2 Stage Pack + Unity Sync: {len(rigs)} rigs ===")
    char_res_dir = CLIENT_ROOT / "Assets/Resources/World/Characters/2DRig"
    char_res_dir.mkdir(parents=True, exist_ok=True)
    summaries = []
    total_parts, total_slivers = 0, 0

    for r in rigs:
        sa = r["dir"] / "sheets/sheet_a_core_parts.png"
        sb = r["dir"] / "sheets/sheet_b_limbs_weapons.png"
        summary = rig_builder.build_rig_package(
            source_root=None, sheet_a=sa, sheet_b=sb,
            output_dir=r["dir"] / "package",
            unity_project_root=CLIENT_ROOT,
            profile_path=r["profile"],
            unity_art_subdir="Characters/2DRig",
        )
        dst_p = char_res_dir / f"{r['id']}_portrait.png"
        shutil.copy2(r["dir"] / "portrait_1024.png", dst_p)
        rig_builder.write_unity_meta(dst_p, CLIENT_ROOT, is_sprite=True, pivot=(0.5, 0.5), ppu=100.0)

        uparts = CLIENT_ROOT / "Assets/Art/Characters/2DRig" / r["id"] / "parts"
        slivers = []
        for png in sorted(uparts.glob("*.png")):
            total_parts += 1
            rgba = np.array(Image.open(png).convert("RGBA"), dtype=np.uint8)
            mask = (rgba[:, :, 3] > 20).astype(np.uint8)
            num, _, stats, _ = cv2.connectedComponentsWithStats(mask, connectivity=8)
            if num > 2:
                areas = sorted([int(stats[i, cv2.CC_STAT_AREA]) for i in range(1, num)], reverse=True)
                tiny = [a for a in areas[1:] if a < max(24, int(areas[0] * 0.002))]
                if tiny:
                    slivers.append((png.name, len(tiny)))
        total_slivers += len(slivers)
        summaries.append({**summary, "zh": r["spec"]["zh"], "group": r["spec"]["group"], "slivers": slivers})
        w3.log(f"  [PACKED] {r['id']} ({r['spec']['zh']}) -> parts={summary['partCount']} slivers={len(slivers)}")

    qa_dir = image_repo / "designs" / QA_DIR_NAME
    w3.build_contact_sheet([(f"{r['id']} ({r['spec']['zh']})", r["dir"] / "package/previews/assembled_neutral.png") for r in rigs],
                           qa_dir / "stage3_assembled_p2.png", cols=4)

    provenance = []
    for gj in sorted((image_repo / "designs" / OUT_DIR_NAME).rglob("*.generation.json")):
        data = json.loads(gj.read_text(encoding="utf-8-sig"))
        png_path = Path(str(gj).removesuffix(".generation.json"))
        provenance.append({
            "png": png_path.relative_to(image_repo).as_posix() if png_path.is_file() else "",
            "receipt": gj.relative_to(image_repo).as_posix(),
            "sha256": hashlib.sha256(png_path.read_bytes()).hexdigest() if png_path.is_file() else "",
            "route": data.get("route", ""),
            "model": data.get("model_requested", ""),
            "used_openai_api_key": data.get("used_openai_api_key", False),
            "references": data.get("references", []),
        })
    qa_dir.mkdir(parents=True, exist_ok=True)
    (qa_dir / "p2_pack_summary.json").write_text(
        json.dumps({"packedCount": len(summaries), "totalParts": total_parts, "totalSlivers": total_slivers,
                    "items": summaries, "provenanceCount": len(provenance), "provenance": provenance},
                   ensure_ascii=False, indent=2) + "\n", encoding="utf-8"
    )
    w3.log(f"P2 Stage Pack complete: packed={len(summaries)}, parts={total_parts}, SLIVERS={total_slivers}, receipts={len(provenance)}")


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--stage", required=True, choices=["profiles", "sheets", "pack", "all"])
    ap.add_argument("--image-repo", default=str(DEFAULT_IMAGE_REPO))
    ap.add_argument("--workers", type=int, default=3)
    ap.add_argument("--only", default="")
    args = ap.parse_args()
    image_repo = Path(args.image_repo).resolve()
    only = {x.strip() for x in args.only.split(",") if x.strip()} or None
    stages = ["profiles", "sheets", "pack"] if args.stage == "all" else [args.stage]
    for st in stages:
        if st == "profiles":
            run_stage_profiles(only)
        elif st == "sheets":
            run_stage_sheets(image_repo, args.workers, only)
        elif st == "pack":
            run_stage_pack(image_repo, only)


if __name__ == "__main__":
    main()
