#!/usr/bin/env python3
"""Resumable Wave 3 (Three Kingdoms & Water Margin) gpt-image-2.6-sunburst art & 2D Rig orchestrator.

Stages:
  --stage masters : Generate 24 pair masters -> split into 48 individual master.png + 1024x1024 portraits + QA grids
  --stage sheets  : Generate 96 Sheet A & Sheet B split sheets with composite anchors (resumable, retry-safe)
  --stage pack    : Slice parts, build .psb & 30fps GIFs via build_2d_rig_assets.py, sync Unity art & portraits, build QA grids & provenance JSON
"""
from __future__ import annotations

import argparse
from concurrent.futures import ThreadPoolExecutor, as_completed
import hashlib
import json
import os
from pathlib import Path
import random
import shutil
import subprocess
import sys
import tempfile
import threading
import time

import numpy as np
from PIL import Image, ImageDraw

SCRIPT_DIR = Path(__file__).resolve().parent
CLIENT_ROOT = SCRIPT_DIR.parent.parent
DEFAULT_IMAGE_REPO = CLIENT_ROOT.parent.parent / "image"
INVOKE_SCRIPT = Path(os.environ.get("LOCALAPPDATA", "")) / "DaoGameImageApi" / "Invoke-ImageApi.ps1"
CODEX_FORGE_WRAPPER = Path.home() / ".codex" / "runtimes" / "agent-sprite-forge" / "run-forge.ps1"

sys.path.insert(0, str(SCRIPT_DIR))
import build_2d_rig_assets as rig_builder  # noqa: E402

ABORT_EVENT = threading.Event()
ABORT_REASON = ""
PRINT_LOCK = threading.Lock()


def log(msg: str) -> None:
    with PRINT_LOCK:
        print(msg, flush=True)


# ── Roster specifications (zero Taoist elements, zero violent wording, 100% compliant) ──────────────

HERO_SPECS = {
    "17_liu_bei": {
        "zh": "刘备", "book": "三国",
        "desc": (
            "benevolent young Shu ruler Liu Bei, warm gentle smiling expression, dark brown hair tied in an "
            "ornamental gold-and-jade royal flat crown with crimson jade tassels, snow-white imperial gold and "
            "jade-green cloud-embroidered short ceremonial robe with flowing cape, holding twin ornate jade-gold "
            "ceremonial swords prop, floating golden benevolent dragon cloud emblem"
        ),
        "hair_back": "flowing dark brown back hair with crimson jade crown ribbons",
        "cape_scarf": "imperial gold-and-white silk shoulder cape scarf with cloud border",
        "torso": "SLEEVELESS snow-white and imperial-gold cloud-embroidered royal tunic bodice with jade waist belt (NO sleeves)",
        "skirt_front": "layered white and jade-green royal front robe hem with gold trim",
        "skirt_back": "wide flowing imperial-gold and white back cloak hem",
        "arm_front": "front right sleeve in white-and-gold silk holding empty clenched grip hand",
        "arm_back": "back left sleeve in white-and-gold silk with graceful open hand",
        "leg_front": "front right leg with white silk trouser and jade-gold embroidered cloud boot",
        "leg_back": "back left leg with white silk trouser and jade-gold embroidered cloud boot",
        "weapon": "ornamental twin jade-gold ceremonial sword prop",
        "prop": "floating golden dragon-cloud medallion emblem",
    },
    "18_zhang_fei": {
        "zh": "张飞", "book": "三国",
        "desc": (
            "lively energetic bold Q-chibi Shu general Zhang Fei, cheerful confident grin, fluffy dark curled hair "
            "with crimson-and-gold leopard-motif headband and twin short red tassels, cute neat chibi chin tuft, "
            "snow-white obsidian-black and vermilion gold-trimmed faux-fur-collar warrior tunic, holding an "
            "ornamental black-and-gold curved serpent ceremonial lance prop, floating thunder-cloud medallion emblem"
        ),
        "hair_back": "fluffy short dark back hair with red headband ribbons",
        "cape_scarf": "vermilion and gold short warrior shoulder cape with fluffy white fur trim",
        "torso": "SLEEVELESS black-gold and vermilion fur-collar short warrior vest with gold belt (NO sleeves)",
        "skirt_front": "layered dark-charcoal and crimson warrior front waist tasset with gold studs",
        "skirt_back": "flowing crimson and black back warrior sash cloak hem",
        "arm_front": "front right warrior bracer arm in crimson-gold trim with empty gripping hand",
        "arm_back": "back left warrior bracer arm in crimson-gold trim with open fist",
        "leg_front": "front right leg with charcoal warrior greave and crimson-gold boot",
        "leg_back": "back left leg with charcoal warrior greave and crimson-gold boot",
        "weapon": "ornamental black-and-gold curved serpent ceremonial lance prop",
        "prop": "floating crackling golden-indigo thunder roar medallion emblem",
    },
    "19_cao_cao": {
        "zh": "曹操", "book": "三国",
        "desc": (
            "charismatic clever young Wei lord Cao Cao, poised confident slight smile, sleek black hair under a "
            "royal amethyst-purple and bright-gold jade-inlaid crown with dark purple ribbons, crisp ivory-white "
            "imperial-purple and bright-gold cloud-brocade royal robe and short shoulder mantle, holding an "
            "ornamental purple-and-gold ceremonial bronze sword prop, floating royal star-scroll medallion emblem"
        ),
        "hair_back": "sleek long dark back hair with royal purple crown ribbons",
        "cape_scarf": "amethyst-purple and bright-gold short royal shoulder mantle",
        "torso": "SLEEVELESS ivory-white and royal-purple gold-embroidered lord tunic bodice (NO sleeves)",
        "skirt_front": "layered royal-purple and ivory front robe panels with bright gold trim",
        "skirt_back": "wide amethyst-purple and gold back cape tail",
        "arm_front": "front right broad royal purple-gold sleeve with empty gripping hand",
        "arm_back": "back left broad royal purple-gold sleeve with graceful open hand",
        "leg_front": "front right leg in dark-purple trouser and gold-trimmed royal boot",
        "leg_back": "back left leg in dark-purple trouser and gold-trimmed royal boot",
        "weapon": "ornamental purple-and-gold Yitian ceremonial sword prop",
        "prop": "floating amethyst-gold royal star-decree medallion emblem",
    },
    "20_sun_shangxiang": {
        "zh": "孙尚香", "book": "三国",
        "desc": (
            "spirited adorable Wu princess Sun Shangxiang, bright playful smile, bouncy twin dark-brown pigtails "
            "tied with vermilion silk bows and jade-gold phoenix hairpins, snow-white bright-crimson and emerald-jade "
            "ruffled princess martial dress with floating red-gold ribbons, holding an ornamental crimson-and-gold "
            "carved ceremonial bow prop, floating golden phoenix-feather medallion emblem"
        ),
        "hair_back": "bouncy twin dark-brown back pigtail hair locks with red ribbon tails",
        "cape_scarf": "flowing crimson-and-gold silk princess shoulder ribbon sash",
        "torso": "SLEEVELESS snow-white and bright-crimson princess martial bodice with jade-gold sash (NO sleeves)",
        "skirt_front": "layered crimson-white-emerald ruffled princess front skirt with gold trim",
        "skirt_back": "wide fluttering crimson and gold back ribbon skirt tail",
        "arm_front": "front right puffed white-and-crimson martial sleeve with empty gripping hand",
        "arm_back": "back left puffed white-and-crimson martial sleeve with open graceful hand",
        "leg_front": "front right leg in white silk stocking and crimson-gold embroidered short boot",
        "leg_back": "back left leg in white silk stocking and crimson-gold embroidered short boot",
        "weapon": "ornamental crimson-and-gold carved phoenix ceremonial bow prop",
        "prop": "floating glowing crimson-gold phoenix feather ring emblem",
    },
    "21_song_jiang": {
        "zh": "宋江", "book": "水浒",
        "desc": (
            "kind dignified Liangshan leader Song Jiang, warm approachable smile, neat dark hair under a classic "
            "black-and-gold winged scholar-leader official cap with crimson knots, crisp snow-white indigo-blue and "
            "warm-gold cloud-patterned scholar-hero robe with vermilion waist sash, holding an ornamental azure-and-gold "
            "ceremonial sword prop, floating azure-gold rain-star medallion emblem"
        ),
        "hair_back": "neat dark back hair with black-gold official cap rear ribbons",
        "cape_scarf": "indigo-blue and warm-gold scholar-leader shoulder shawl",
        "torso": "SLEEVELESS snow-white and indigo-blue cloud-embroidered scholar tunic with red waist sash (NO sleeves)",
        "skirt_front": "neat indigo-blue and white front scholar robe hem with gold cloud border",
        "skirt_back": "flowing indigo-blue back robe hem",
        "arm_front": "front right indigo-and-white wide scholar sleeve with empty gripping hand",
        "arm_back": "back left indigo-and-white wide scholar sleeve with open hand",
        "leg_front": "front right leg in white trouser and indigo-gold cloud boot",
        "leg_back": "back left leg in white trouser and indigo-gold cloud boot",
        "weapon": "ornamental azure-and-gold ceremonial scholar sword prop",
        "prop": "floating azure-gold starry rain-cloud medallion emblem",
    },
    "22_wu_yong": {
        "zh": "吴用", "book": "水浒",
        "desc": (
            "clever serene Liangshan strategist Wu Yong, gentle wise smile, dark hair styled in a scholarly sky-blue "
            "cloth cap with jade hairpin and ivory ribbons (strictly Confucian scholar attire, NO Taoist robe, NO "
            "yin-yang taiji, NO paper talisman), snow-white sky-azure and antique-gold bamboo-leaf embroidered "
            "scholar robe, holding an ornamental azure bamboo-feather silk hand fan prop, floating starry compass emblem"
        ),
        "hair_back": "flowing dark back hair with pale ivory scholar cap ribbons",
        "cape_scarf": "sky-azure and antique-gold bamboo-motif silk shoulder stole",
        "torso": "SLEEVELESS snow-white and sky-azure bamboo-embroidered scholar bodice (NO sleeves, NO taiji)",
        "skirt_front": "layered ivory-white and sky-azure front scholar robe hem with bamboo trim",
        "skirt_back": "flowing sky-azure and ivory back scholar robe tail",
        "arm_front": "front right graceful white-and-azure scholar sleeve with empty holding hand",
        "arm_back": "back left graceful white-and-azure scholar sleeve with open hand",
        "leg_front": "front right leg in ivory trouser and azure embroidered scholar boot",
        "leg_back": "back left leg in ivory trouser and azure embroidered scholar boot",
        "weapon": "ornamental azure-and-gold bamboo feather silk hand fan prop",
        "prop": "floating antique-gold starry astrolabe medallion emblem (geometric stars only, no yin-yang)",
    },
    "23_lu_junyi": {
        "zh": "卢俊义", "book": "水浒",
        "desc": (
            "noble handsome heroic Lu Junyi the Jade Qilin, confident warm smile, dark-brown hair tied high with a "
            "white-jade qilin gold circlet and ice-blue ribbons, snow-white ivory-gold and sky-blue qilin-scale "
            "embroidered light hero tunic and shoulder cape, holding an ornamental silver-and-gold qilin ceremonial "
            "long staff prop, floating luminous white-jade qilin crest emblem"
        ),
        "hair_back": "high dark-brown back ponytail with ice-blue flowing silk ribbons",
        "cape_scarf": "ivory-gold and ice-blue qilin-embroidered short hero cape",
        "torso": "SLEEVELESS snow-white ivory-gold and sky-blue qilin light-armor tunic bodice (NO sleeves)",
        "skirt_front": "layered ivory-white and sky-blue qilin-scale front waist skirt",
        "skirt_back": "flowing ice-blue and ivory back hero cloak hem",
        "arm_front": "front right white-and-gold armored bracer sleeve with empty gripping hand",
        "arm_back": "back left white-and-gold armored bracer sleeve with open hand",
        "leg_front": "front right leg with ivory-blue light greave and silver-gold hero boot",
        "leg_back": "back left leg with ivory-blue light greave and silver-gold hero boot",
        "weapon": "ornamental silver-and-gold qilin-finial ceremonial long staff prop",
        "prop": "floating luminous white-jade and sky-blue qilin crest medallion emblem",
    },
    "24_yan_qing": {
        "zh": "燕青", "book": "水浒",
        "desc": (
            "nimble charming young ranger Yan Qing the Prodigy, cheerful playful wink-like smile, sleek dark short "
            "side-ponytail decorated with a small jade blossom hairpin and turquoise cloth headband, snow-white "
            "turquoise-teal and warm-apricot-gold agile ranger short jacket with embroidered belt, holding an "
            "ornamental carved-jade ceremonial mini-crossbow prop, floating jade flute-and-lotus medallion emblem"
        ),
        "hair_back": "sleek short dark back ponytail with turquoise headband tails",
        "cape_scarf": "turquoise-teal and apricot-gold fluttering ranger neckerchief scarf",
        "torso": "SLEEVELESS snow-white turquoise-teal and gold agile ranger short vest (NO sleeves)",
        "skirt_front": "agile turquoise-and-gold split ranger front waist sash",
        "skirt_back": "fluttering turquoise and apricot-gold back sash tail",
        "arm_front": "front right agile turquoise-gold wrapped wrist sleeve with empty gripping hand",
        "arm_back": "back left agile turquoise-gold wrapped wrist sleeve with open hand",
        "leg_front": "front right agile ranger trouser leg with turquoise-brown laced boot",
        "leg_back": "back left agile ranger trouser leg with turquoise-brown laced boot",
        "weapon": "ornamental carved-jade and gold ceremonial mini-crossbow prop",
        "prop": "floating emerald-jade flute and lotus petal medallion emblem",
    },
}

HERO_PAIRS = [
    ("pair1_liubei_zhangfei", "17_liu_bei", "18_zhang_fei"),
    ("pair2_caocao_sunshangxiang", "19_cao_cao", "20_sun_shangxiang"),
    ("pair3_songjiang_wuyong", "21_song_jiang", "22_wu_yong"),
    ("pair4_lujunyi_yanqing", "23_lu_junyi", "24_yan_qing"),
]

STYLE_CONFIGS = [
    {
        "key": "s1_d3",
        "prefix": "",
        "dir_name": "four-classics-d3-crisp-2d-rig",
        "anchor_rel": "designs/four-classics-chibi-style-audition/style_D_kawaii/style_D3_crisp_hd.png",
        "style_prompt": (
            "MATCH THE EXACT ART STYLE of the reference image (D3-CRISP HD): ultra-cute 2.1-head-tall luxury "
            "chibi doll proportions, round soft mochi cheeks with subtle blush, sparkling jewel starry big round "
            "eyes with crisp dark-brown upper lashes and bright white star highlights, sweet cheerful gentle smile "
            "(never wide open mouth), razor-sharp crisp dark warm-brown thin ink lineart, clean high-contrast "
            "cel-shading (pure snow white, jewel crimson, bright gold, clear jade/azure/pink), ZERO creamy blur, "
            "ZERO foggy glow, ZERO Taoist motifs, facing 3/4 front-right SE (~22 deg top-down)."
        ),
    },
    {
        "key": "s2_jq",
        "prefix": "jq_",
        "dir_name": "four-classics-jade-q-2d-rig",
        "anchor_rel": "designs/four-classics-jade-q-2d-rig/_style_anchor/jade_q_style_anchor.png",
        "style_prompt": (
            "MATCH THE EXACT ART STYLE of the reference image (Jade-Q 清雅翠玉): fresh lively 2.2-head-tall "
            "refined Chinese guofeng chibi proportions, soft round cheeks with warm blush, clear luminous amber "
            "round eyes, sweet gentle smile, delicate crisp dark warm-brown hand-drawn thin lineart, translucent "
            "watercolor cel-shading anchored in rice-paper ivory, celadon jade-green, antique warm gold cloud "
            "embroidery and subtle cinnabar accents, ZERO blur, ZERO thick black cartoon outlines, ZERO Taoist "
            "motifs, facing 3/4 front-right SE (~22 deg top-down)."
        ),
    },
    {
        "key": "s3_cg",
        "prefix": "cg_",
        "dir_name": "four-classics-classic-guofeng-2d-rig",
        "anchor_rel": "designs/four-classics-classic-guofeng-2d-rig/_style_anchor/classic_guofeng_style_anchor.png",
        "style_prompt": (
            "MATCH THE EXACT ART STYLE of the reference image (Classic Guofeng 古韵墨青): poised elegant "
            "2.5-head-tall classical Chinese hand-painted chibi proportions, refined serene facial features with "
            "natural-sized deep amber-brown eyes and dignified gentle smile (NO oversized candy doll eyes), "
            "ultra-fine warm charcoal-ink lineart, sophisticated low-saturation mineral guofeng palette of "
            "indigo-ink teal, slate blue, antique jade, rice-paper ivory, matte antique bronze-gold cloud embroidery "
            "and muted cinnabar accents, ZERO blur, ZERO Taoist motifs, facing 3/4 front-right SE (~22 deg top-down)."
        ),
    },
    {
        "key": "s4_wxq",
        "prefix": "wxq_",
        "dir_name": "four-classics-wuxia-jade-2d-rig",
        "anchor_rel": "designs/four-classics-wuxia-jade-2d-rig/_style_anchor/wuxia_jade_style_anchor.png",
        "style_prompt": (
            "MATCH THE EXACT ART STYLE of the reference image (Wuxia Jade 武侠青玉): crisp breezy heroic "
            "2.5-head-tall wuxia hand-painted chibi proportions, clean natural bright eyes with warm brown irises "
            "and confident sunny smile (NO oversized candy doll eyes, NO gloomy ink heaviness), neat crisp thin "
            "warm-brown hand-drawn ink lineart, airy light-wash Chinese watercolor cel-shading anchored in peacock "
            "jade-teal, warm rice-paper ivory, delicate golden cloud trim and vermilion knot tassels, ZERO blur, "
            "ZERO Taoist motifs, facing 3/4 front-right SE (~22 deg top-down)."
        ),
    },
]

PET_SPECS = {
    "43-jueying-horse": {
        "zh": "绝影", "book": "三国", "anatomy": "quadruped",
        "desc": (
            "adorable pure-Q 2-head-tall mythical dark-shadow steed Jueying (Cao Cao's shadow-swift warhorse), "
            "glossy obsidian-indigo and midnight-violet coat, glowing amethyst-gold lightning-streaked fluffy mane "
            "and tail, bright lavender-gold starry eyes, compact purple-and-gold imperial cloud saddle blanket and "
            "silver-crescent hooves, floating dark-violet lightning medallion emblem"
        ),
        "head_detail": "glossy midnight-indigo chibi horse head with glowing amethyst-gold fluffy mane tuft and starry eyes",
        "tail": "flowing midnight-violet and gold lightning-streaked horse tail",
        "torso_body": "plump glossy midnight-indigo chibi horse torso wearing purple-gold cloud saddle (STRICTLY NO LEGS attached)",
        "collar_ornament": "purple-and-gold imperial crescent neck collar with small gold bell",
        "prop_cast_seal": "floating amethyst-gold shadow-lightning medallion emblem",
        "leg_desc": "chibi midnight-indigo horse leg with bright silver-gold crescent hoof",
        "head_crest": "amethyst-gold glowing forehead lightning tuft ornament",
        "saddle_charm": "mini purple-gold cloud tassel saddle pendant",
    },
    "44-zhuahuang-horse": {
        "zh": "爪黄飞电", "book": "三国", "anatomy": "quadruped",
        "desc": (
            "adorable pure-Q 2-head-tall regal snow-white mythical horse Zhuahuang Feidian (Golden-Hoof Lightning "
            "Steed), pure fluffy snow-white coat with bright golden-yellow hooves, radiant golden fluffy mane and "
            "long starlit golden tail, sparkling amber eyes, imperial crimson-and-gold cloud ceremonial saddle blanket "
            "and gold bell collar, floating golden-lightning cloud medallion emblem"
        ),
        "head_detail": "snow-white chibi regal horse head with radiant golden fluffy mane and sparkling amber eyes",
        "tail": "flowing radiant golden-yellow starlit horse tail",
        "torso_body": "plump snow-white chibi horse torso wearing crimson-and-gold imperial saddle (STRICTLY NO LEGS attached)",
        "collar_ornament": "crimson-and-gold royal neck collar with golden bell",
        "prop_cast_seal": "floating golden wind-lightning cloud medallion emblem",
        "leg_desc": "chibi snow-white horse leg with radiant golden-yellow hoof",
        "head_crest": "golden-crimson royal forehead plume ornament",
        "saddle_charm": "mini golden imperial tassel saddle charm",
    },
    "45-muniu-liuma": {
        "zh": "木牛流马", "book": "三国", "anatomy": "quadruped",
        "desc": (
            "adorable pure-Q 2-head-tall wooden clockwork ox companion Muniu Liuma (Zhuge Liang's mechanical "
            "wooden ox), cute chubby warm-mahogany polished carved-wood ox body with ornate golden-brass gear "
            "decorations and glowing emerald-jade round mechanical eyes, jade-green and gold supply saddle pack on "
            "its back, cute brass-ring wooden tail, floating golden-jade clockwork gear star emblem (NO yin-yang)"
        ),
        "head_detail": "cute round carved warm-mahogany mechanical chibi ox head with brass horns and glowing emerald eyes",
        "tail": "short carved wooden ox tail tipped with brass gear bell",
        "torso_body": "chubby polished mahogany wooden mechanical ox torso with brass gear plates and jade pack (STRICTLY NO LEGS attached)",
        "collar_ornament": "carved jade-and-brass clockwork neck collar with golden bell",
        "prop_cast_seal": "floating golden-jade clockwork gear star medallion emblem (no yin-yang)",
        "leg_desc": "sturdy articulated mahogany wooden mechanical ox leg with brass joint trim and copper hoof",
        "head_crest": "mini brass-and-jade forehead gear crest",
        "saddle_charm": "mini jade-and-gold supply scroll pouch charm",
    },
    "46-nanman-elephant": {
        "zh": "南蛮白象", "book": "三国", "anatomy": "quadruped",
        "desc": (
            "adorable pure-Q 2-head-tall chubby snow-white auspicious baby elephant companion, big soft floppy "
            "pink-lined ears, cute curled baby trunk with tiny ivory tusks ringed in gold, bright warm dark starry "
            "eyes, vibrant crimson-emerald-gold brocade elephant saddle blanket with golden tassels and bell collar, "
            "cute little snow-white tufted tail, floating golden-jade auspicious elephant cloud emblem"
        ),
        "head_detail": "chubby snow-white baby elephant head with big pink-lined ears, curled trunk, tiny gold-ringed tusks and starry eyes",
        "tail": "cute short snow-white baby elephant tail with gold tassel tuft",
        "torso_body": "plump snow-white baby elephant torso wearing crimson-emerald-gold brocade saddle (STRICTLY NO LEGS attached)",
        "collar_ornament": "crimson-and-gold brocade elephant neck garland with golden bells",
        "prop_cast_seal": "floating crimson-gold auspicious cloud lotus medallion emblem",
        "leg_desc": "chubby snow-white baby elephant leg with cute golden ankle bangle",
        "head_crest": "festive crimson-and-gold jeweled forehead diadem",
        "saddle_charm": "mini crimson-gold hanging bell tassel charm",
    },
    "47-yushizi-horse": {
        "zh": "照夜玉狮子", "book": "水浒", "anatomy": "quadruped",
        "desc": (
            "adorable pure-Q 2-head-tall luminous moon-white lion-maned mythical steed Zhaoye Yushizi (Night-Shining "
            "Jade Lion Horse), glowing pearl-white coat, extra-fluffy lion-like silver-white curly mane, sparkling "
            "ice-blue sapphire eyes, sky-azure and silver snow-lion embroidered saddle blanket with blue jade "
            "pendant collar, fluffy snow-white lion-tufted tail, floating icy-silver moon-lion medallion emblem"
        ),
        "head_detail": "pearl-white chibi horse head framed by extra-fluffy curly silver-white lion mane and sapphire eyes",
        "tail": "fluffy snow-white lion-tufted tail with ice-blue shimmer",
        "torso_body": "plump moon-white chibi horse torso wearing sky-azure and silver embroidered saddle (STRICTLY NO LEGS attached)",
        "collar_ornament": "sky-azure and silver collar with glowing ice-blue jade pendant",
        "prop_cast_seal": "floating silver-blue crescent moon lion medallion emblem",
        "leg_desc": "chibi pearl-white horse leg with silver-frost fetlock tuft and ice-blue hoof",
        "head_crest": "silver-and-sapphire crescent forehead jewel ornament",
        "saddle_charm": "mini sky-azure silver tassel saddle charm",
    },
    "48-huarong-eagle": {
        "zh": "花荣小金雕", "book": "水浒", "anatomy": "winged",
        "desc": (
            "adorable pure-Q 2-head-tall golden-brown and snow-chested chibi spirit eagle companion (Hua Rong's "
            "archer golden eagle), regal spiky golden feather crest, big bright amber eyes and cute golden beak, "
            "fluffy snow-white chest plumage with crimson-gold archer sash collar, wide spreadable golden-brown "
            "feathered wings, golden fan tail feathers and cute golden talons with red-silk anklets, floating "
            "golden-arrow feather medallion emblem"
        ),
        "head_detail": "cute round chibi golden eagle head with big bright amber eyes, small golden beak and golden head crest",
        "tail_plume": "fan-shaped golden-brown and bright-gold layered eagle tail feathers",
        "torso_body": "plump chibi snow-chest and golden-brown eagle round body (STRICTLY NO WINGS and NO LEGS attached)",
        "collar_ruff": "crimson-and-gold silk archer neck scarf with mini silver-arrow brooch",
        "prop_cast_seal": "floating golden-feather arrow ring medallion emblem",
        "wing_near": "near-side spread golden-brown and gold-tipped feathered eagle wing",
        "wing_far": "far-side spread golden-brown and gold-tipped feathered eagle wing",
        "head_comb": "regal golden-crimson feathered eagle crown crest",
        "leg_desc": "cute chibi golden eagle talon leg with red silk anklet ribbon",
        "tail_ribbon": "fluttering crimson-and-gold silk tail streamer with mini arrow feather charm",
    },
    "49-shiqian-cat": {
        "zh": "时迁锦狸猫", "book": "水浒", "anatomy": "quadruped",
        "desc": (
            "adorable pure-Q 2-head-tall clever chibi calico-tabby spirit cat companion (Shi Qian's agile night-cat), "
            "sleek ink-teal apricot-orange and snow-white fur markings, perky pointed ears with a jaunty vermilion "
            "cloth bandana headband, mischievous sparkling emerald-gold eyes, wearing a mini golden-trimmed treasure "
            "pouch saddle pack and gold bell collar, fluffy striped curled long cat tail, floating golden-bell "
            "crescent rooftop emblem"
        ),
        "head_detail": "cute chibi calico-tabby cat head with perky ears, jaunty vermilion bandana and sparkling green-gold eyes",
        "tail": "fluffy striped apricot-and-ink curled long cat tail",
        "torso_body": "plump chibi calico-tabby cat torso carrying mini crimson-gold brocade treasure pouch on back (STRICTLY NO LEGS attached)",
        "collar_ornament": "vermilion silk cat collar with shiny oversized golden bell",
        "prop_cast_seal": "floating golden bell and silver crescent medallion emblem",
        "leg_desc": "agile chibi white-pawed tabby cat leg with cute pink pad hint",
        "head_crest": "mini vermilion knotted bandana ribbon ears accent",
        "saddle_charm": "mini tied golden coin pouch charm",
    },
    "50-zhangshun-otter": {
        "zh": "浪里小水獭", "book": "水浒", "anatomy": "quadruped",
        "desc": (
            "adorable pure-Q 2-head-tall chubby cream-white and aqua-blue water spirit otter companion (Zhang Shun's "
            "wave-diver otter), soft rosy cheeks, sparkling aqua-sapphire round eyes, cute tiny round ears with a "
            "mini pearl-and-seashell wave headpiece, wearing an aqua-blue and silver wave-embroidered cape collar, "
            "cute sleek aqua-tipped otter tail, floating glistening aqua water-pearl wave emblem"
        ),
        "head_detail": "chubby cream-and-aqua chibi otter head with rosy cheeks, tiny round ears, mini pearl shell crest and sparkling blue eyes",
        "tail": "cute plump cream-and-aqua water-wave patterned otter tail",
        "torso_body": "round chubby cream-and-aqua chibi otter torso with silver-blue wave belly sash (STRICTLY NO LEGS attached)",
        "collar_ornament": "aqua-blue and silver scalloped wave cape collar with white pearl clasp",
        "prop_cast_seal": "floating glistening aqua water-wave and pearl medallion emblem",
        "leg_desc": "chubby cream-and-aqua chibi otter paw leg with tiny silver wave cuff",
        "head_crest": "mini iridescent pearl and wave-crest hair ornament",
        "saddle_charm": "mini hanging blue water-drop pearl charm",
    },
}

PET_PAIRS = [
    ("w3_pet_pair1_jueying_zhuahuang", "43-jueying-horse", "44-zhuahuang-horse"),
    ("w3_pet_pair2_muniu_elephant", "45-muniu-liuma", "46-nanman-elephant"),
    ("w3_pet_pair3_yushizi_eagle", "47-yushizi-horse", "48-huarong-eagle"),
    ("w3_pet_pair4_cat_otter", "49-shiqian-cat", "50-zhangshun-otter"),
]

MONSTER_SPECS = {
    "m01_huangjin_soldier": {
        "zh": "黄巾力士", "book": "三国小怪",
        "desc": (
            "lively playful Q-chibi RPG enemy rival Yellow Turban foot soldier (Three Kingdoms classic grunt), "
            "determined comical furrowed brows and bright eyes, fluffy brown hair wrapped in a bold bright-yellow "
            "knotted cloth headband with trailing tails, warm ochre-brown and bright-yellow cloth-bound light leather "
            "tunic and waist sash (NO Taoist talisman, NO religious symbol), holding an ornamental yellow-tassel "
            "wooden ceremonial spear prop, floating golden-yellow cloud medallion emblem"
        ),
        "hair_back": "fluffy brown back hair with bold bright-yellow headband ribbon tails",
        "cape_scarf": "bright-yellow knotted cloth shoulder scarf",
        "torso": "SLEEVELESS warm-ochre leather and yellow cloth light soldier vest with rope belt (NO sleeves)",
        "skirt_front": "layered ochre-brown and yellow cloth front waist tasset",
        "skirt_back": "ochre-and-yellow short cloth back tunic hem",
        "arm_front": "front right ochre cloth wrapped forearm sleeve with empty gripping hand",
        "arm_back": "back left ochre cloth wrapped forearm sleeve with clenched fist",
        "leg_front": "front right leg in ochre wrapped gaiter and straw-brown boot",
        "leg_back": "back left leg in ochre wrapped gaiter and straw-brown boot",
        "weapon": "ornamental yellow-tasseled wooden ceremonial spear prop",
        "prop": "floating bright-yellow swirling cloud medallion emblem",
    },
    "m02_zhang_jiao": {
        "zh": "天公将军·张角", "book": "三国Boss",
        "desc": (
            "commanding theatrical Q-chibi RPG boss Zhang Jiao the Sky General (Three Kingdoms historical rebel "
            "chief, strictly fantasy historical warlord — NO Taoist robe, NO taiji yin-yang, NO paper talisman), "
            "ornate golden lotus-crest warlord crown with long flowing bright-yellow ribbons, neat stylish short "
            "chibi beard, dramatic bright-yellow deep-indigo and bright-gold thunder-cloud embroidered general robe "
            "and cape, holding an ornamental golden thunder-cloud nine-ring ceremonial staff prop, floating golden "
            "sky-thunder cloud medallion emblem"
        ),
        "hair_back": "flowing dark back hair with dramatic bright-yellow ribbon streamers",
        "cape_scarf": "bright-yellow and deep-indigo gold-trimmed boss shoulder mantle",
        "torso": "SLEEVELESS bright-yellow indigo and gold thunder-cloud general tunic bodice (NO sleeves, NO taiji)",
        "skirt_front": "layered indigo and bright-yellow thunder-embroidered front robe panel",
        "skirt_back": "wide sweeping yellow-and-indigo back boss cloak tail",
        "arm_front": "front right broad yellow-and-indigo thunder-trim sleeve with empty gripping hand",
        "arm_back": "back left broad yellow-and-indigo thunder-trim sleeve with commanding open hand",
        "leg_front": "front right leg in dark-indigo trouser and golden-cloud warlord boot",
        "leg_back": "back left leg in dark-indigo trouser and golden-cloud warlord boot",
        "weapon": "ornamental golden thunder-cloud ringed wooden ceremonial staff prop",
        "prop": "floating bright-gold thunderbolt cloud medallion emblem",
    },
    "m03_dong_zhuo": {
        "zh": "西凉霸主·董卓", "book": "三国Boss",
        "desc": (
            "burly pompous chubby Q-chibi RPG boss Dong Zhuo the Xiliang Overlord, comical haughty smirk, neat "
            "dark short beard, heavy dark-iron and bright-gold beast-crest overlord crown, opulent deep-burgundy "
            "charcoal-black and bright-gold faux-fur-trimmed heavy overlord armor robe and thick cape, holding an "
            "ornamental heavy dark-gold ceremonial taotie mace prop, floating crimson-gold flame medallion emblem"
        ),
        "hair_back": "thick dark back hair with heavy burgundy-gold crown ribbons",
        "cape_scarf": "thick burgundy-and-black fur-trimmed overlord shoulder cape",
        "torso": "SLEEVELESS chubby deep-burgundy and dark-gold armored overlord tunic bodice (NO sleeves)",
        "skirt_front": "heavy dark-gold and burgundy plated front armor waist apron",
        "skirt_back": "wide heavy burgundy-and-black fur-edged back cape hem",
        "arm_front": "front right sturdy burgundy-gold armored sleeve with empty gripping hand",
        "arm_back": "back left sturdy burgundy-gold armored sleeve with clenched fist",
        "leg_front": "front right sturdy leg in dark-iron greave and gold-rimmed overlord boot",
        "leg_back": "back left sturdy leg in dark-iron greave and gold-rimmed overlord boot",
        "weapon": "ornamental heavy dark-iron and gold ceremonial taotie mace prop",
        "prop": "floating crimson-and-gold Xiliang flame crest medallion emblem",
    },
    "m04_hua_xiong": {
        "zh": "骁将·华雄", "book": "三国精英",
        "desc": (
            "fierce-cute proud Q-chibi RPG elite general Hua Xiong the Xiliang Vanguard, bold energetic brow, "
            "dark-iron winged helmet with tall crimson plume, charcoal-black bright-crimson and antique-gold "
            "scale-plated vanguard light armor tunic and fluttering crimson scarf cape, holding an ornamental "
            "heavy dark-steel red-tassel ceremonial broadsword prop, floating iron-crimson crest medallion emblem"
        ),
        "hair_back": "tall flowing crimson helmet plume and dark back hair",
        "cape_scarf": "fluttering bright-crimson vanguard shoulder cape",
        "torso": "SLEEVELESS charcoal-black and antique-gold scale armor tunic bodice with red sash (NO sleeves)",
        "skirt_front": "layered dark-iron and crimson scale front waist tassets",
        "skirt_back": "sweeping crimson and charcoal back cape hem",
        "arm_front": "front right dark-iron and gold plated bracer sleeve with empty gripping hand",
        "arm_back": "back left dark-iron and gold plated bracer sleeve with open hand",
        "leg_front": "front right leg in charcoal armored greave and iron-crimson boot",
        "leg_back": "back left leg in charcoal armored greave and iron-crimson boot",
        "weapon": "ornamental heavy crimson-tasseled dark-steel ceremonial broadsword prop",
        "prop": "floating dark-steel and crimson vanguard crest medallion emblem",
    },
    "m05_huangnigang_bandit": {
        "zh": "黄泥冈山贼喽啰", "book": "水浒小怪",
        "desc": (
            "cheeky comical Q-chibi RPG enemy hill bandit grunt (Water Margin Huangnigang bandit), playful cheeky "
            "grin, messy dark hair tied with a crooked vermilion cloth bandana, olive-green warm-brown and tan "
            "patched short hill-bandit tunic with hemp rope belt, holding an ornamental wooden-hilt brass-ringed "
            "ceremonial saber prop, floating brass bandit-gong medallion emblem"
        ),
        "hair_back": "messy dark back hair with crooked red cloth bandana tails",
        "cape_scarf": "tattered olive-and-tan short cloth shoulder kerchief",
        "torso": "SLEEVELESS olive-green and warm-brown short bandit vest with diagonal hemp rope (NO sleeves)",
        "skirt_front": "short tan-and-brown belted bandit front tunic hem",
        "skirt_back": "short olive-brown back tunic tail",
        "arm_front": "front right rolled-up tan cloth sleeve with empty gripping hand",
        "arm_back": "back left rolled-up tan cloth sleeve with clenched fist",
        "leg_front": "front right leg in brown wrapped cloth legging and straw bandit shoe",
        "leg_back": "back left leg in brown wrapped cloth legging and straw bandit shoe",
        "weapon": "ornamental brass-ringed wooden-hilt ceremonial saber prop",
        "prop": "floating golden-brass mountain gong medallion emblem",
    },
    "m06_zheng_tu": {
        "zh": "镇关西·郑屠", "book": "水浒精英",
        "desc": (
            "plump blustering comical Q-chibi RPG elite rival Butcher Zheng Tu (Water Margin), round rosy chubby "
            "cheeks and funny puffed-up brows, shiny round chibi head with knotted red coarse-cloth sweatband, "
            "ivory-white and deep-maroon waist-apron stout short-sleeved shopkeeper-brawler tunic with jingling "
            "brass coin pouch belt, holding an ornamental bright-silver ceremonial kitchen cleaver prop, floating "
            "golden-brass market scale medallion emblem"
        ),
        "hair_back": "knotted red cloth sweatband ribbon tails behind head",
        "cape_scarf": "white-and-maroon folded cloth towel draped over shoulder",
        "torso": "SLEEVELESS plump ivory shirt under deep-maroon stout butcher apron bodice with coin belt (NO sleeves)",
        "skirt_front": "deep-maroon stout cloth front butcher apron hem with brass coin pouch",
        "skirt_back": "ivory and maroon back tunic hem",
        "arm_front": "front right stout bare-forearm and rolled ivory cuff with empty gripping hand",
        "arm_back": "back left stout bare-forearm and rolled ivory cuff with clenched fist",
        "leg_front": "front right sturdy leg in dark-brown cloth trouser and stout cloth boot",
        "leg_back": "back left sturdy leg in dark-brown cloth trouser and stout cloth boot",
        "weapon": "ornamental bright-silver ringed ceremonial kitchen cleaver prop",
        "prop": "floating golden-brass steelyard market balance medallion emblem",
    },
    "m07_lianhuan_cavalry": {
        "zh": "铁甲连环兵", "book": "水浒重甲兵",
        "desc": (
            "cool crisp Q-chibi RPG elite heavy iron-chain soldier (Water Margin Chain-Linked Armored Trooper), "
            "gleaming cool-silver and steel-blue full visored helmet showing bright determined eyes through the "
            "eye slot and a blue helmet plume, interlocking silver-iron and royal-navy gold-edged heavy lamellar "
            "armor tunic and navy cape, holding an ornamental silver-chained ceremonial meteor mace prop, floating "
            "interlocked silver-blue iron chain medallion emblem"
        ),
        "hair_back": "fluttering royal-blue helmet plume behind silver helmet",
        "cape_scarf": "royal-navy and silver-trimmed armored shoulder cape",
        "torso": "SLEEVELESS interlocking cool-silver and royal-navy heavy iron plate tunic bodice (NO sleeves)",
        "skirt_front": "layered silver-iron and navy gold-edged lamellar front armor skirt",
        "skirt_back": "heavy royal-navy and silver-trimmed back cape tail",
        "arm_front": "front right silver-iron armored gauntlet sleeve with empty gripping hand",
        "arm_back": "back left silver-iron armored gauntlet sleeve with clenched gauntlet fist",
        "leg_front": "front right leg in gleaming silver-iron greave and steel-blue armored boot",
        "leg_back": "back left leg in gleaming silver-iron greave and steel-blue armored boot",
        "weapon": "ornamental silver-chained ceremonial meteor mace prop",
        "prop": "floating interlocked silver-and-azure iron chain ring medallion emblem",
    },
    "m08_fang_la": {
        "zh": "江南霸主·方腊", "book": "水浒Boss",
        "desc": (
            "regal dramatic Q-chibi RPG final boss Fang La the Jiangnan Sovereign (Water Margin), confident fiery "
            "smile, flowing dark-crimson-tinted hair topped with a dazzling scarlet-and-gold phoenix sovereign "
            "crown, luxurious deep-crimson obsidian-black and radiant-gold cloud-dragon imperial warlord robe and "
            "flaming gold-trimmed cape, holding an ornamental scarlet-and-gold phoenix ceremonial sword prop, "
            "floating glowing scarlet-gold Jiangnan flame medallion emblem"
        ),
        "hair_back": "long dramatic flowing black back hair with scarlet-gold crown ribbons",
        "cape_scarf": "dazzling scarlet-black and bright-gold sovereign flame shoulder cape",
        "torso": "SLEEVELESS deep-crimson obsidian-black and radiant-gold cloud-dragon sovereign tunic (NO sleeves)",
        "skirt_front": "ornate scarlet-and-gold dragon-cloud embroidered front sovereign robe panel",
        "skirt_back": "wide sweeping crimson-black and bright-gold back sovereign cape tail",
        "arm_front": "front right regal crimson-black gold-embroidered sleeve with empty gripping hand",
        "arm_back": "back left regal crimson-black gold-embroidered sleeve with commanding open hand",
        "leg_front": "front right leg in obsidian-gold greave and crimson sovereign boot",
        "leg_back": "back left leg in obsidian-gold greave and crimson sovereign boot",
        "weapon": "ornamental scarlet-and-gold phoenix ceremonial sword prop",
        "prop": "floating radiant scarlet-gold lotus flame medallion emblem",
    },
}

MONSTER_PAIRS = [
    ("w3_mon_pair1_huangjin_zhangjiao", "m01_huangjin_soldier", "m02_zhang_jiao"),
    ("w3_mon_pair2_dongzhuo_huaxiong", "m03_dong_zhuo", "m04_hua_xiong"),
    ("w3_mon_pair3_bandit_zhengtu", "m05_huangnigang_bandit", "m06_zheng_tu"),
    ("w3_mon_pair4_lianhuan_fangla", "m07_lianhuan_cavalry", "m08_fang_la"),
]

# 12 Three Kingdoms & Water Margin City NPCs (standing 2.5D ~24 deg top-down oblique perspective, NO run/battle rig)
NPC_SPECS = {
    "21-tk-huatuo": {
        "zh": "神医·华佗", "role": "医馆/回春",
        "desc": (
            "kind gentle Q-chibi Three Kingdoms master physician Hua Tuo, neat snow-white beard and warm smiling "
            "eyes, white hair tied in a jade-green cloth cap, ivory and celadon-green herbalist robe with gold "
            "cloud border, carrying a woven bamboo herb basket and emerald medicine gourd (NO Taoist talisman)"
        ),
    },
    "22-tk-caiwenji": {
        "zh": "才女·蔡文姬", "role": "乐坊/礼乐",
        "desc": (
            "graceful poetic Q-chibi Three Kingdoms musician Cai Wenji, soft gentle smile, elegant dark updo with "
            "pearl-and-jade hairpin, moon-white pale-sakura and celadon flowing silk scholar gown, cradling a carved "
            "wooden seven-string guqin zither across her arms"
        ),
    },
    "23-tk-daqiao": {
        "zh": "江东·大乔", "role": "外观衣柜",
        "desc": (
            "serene elegant Q-chibi Three Kingdoms beauty Da Qiao, gentle warm smile, dark flowing hair with "
            "emerald lotus gold hairpin, jade-green ivory and soft-gold layered silk Jiangdong court dress, holding "
            "a round painted jade-silk hand fan"
        ),
    },
    "24-tk-xiaoqiao": {
        "zh": "江东·小乔", "role": "花灯活动大使",
        "desc": (
            "lively adorable Q-chibi Three Kingdoms beauty Xiao Qiao, cheerful bright smile, twin looped hair buns "
            "with cherry-blossom gold pins and pink ribbons, sakura-pink ivory and gold fluttering dress, holding a "
            "warm glowing mini red-gold lotus palace lantern"
        ),
    },
    "25-tk-simahui": {
        "zh": "水镜先生·司马徽", "role": "新手/试炼导师",
        "desc": (
            "wise approachable Q-chibi Three Kingdoms mentor Sima Hui (Water Mirror Master), warm knowing smile, "
            "neat silver-grey beard and scholar cloth cap with jade pin (strictly Confucian scholar, NO Taoist robe, "
            "NO taiji, NO talisman), pine-teal ivory and antique-gold crane-embroidered scholar robe holding a "
            "folded parchment scroll and bamboo fan"
        ),
    },
    "26-tk-huangyueying": {
        "zh": "巧匠·黄月英", "role": "机关/装备工坊",
        "desc": (
            "clever cheerful Q-chibi Three Kingdoms inventor Huang Yueying, bright curious eyes, practical high bun "
            "with brass gear hairpin and azure ribbons, azure-blue ivory and bronze-gold artisan short workshop coat "
            "with tool sash, holding a cute miniature carved wooden clockwork bird model"
        ),
    },
    "27-wm-chaijin": {
        "zh": "小旋风·柴进", "role": "商会/聚宝斋掌柜",
        "desc": (
            "generous aristocratic Q-chibi Water Margin merchant noble Chai Jin, friendly warm smile, black-and-gold "
            "noble gentleman cap with ruby jewel, luxurious imperial-gold deep-burgundy and snow-white brocade coat "
            "with jade belt, holding an ornate golden abacus and silk fan"
        ),
    },
    "28-wm-sunerniang": {
        "zh": "母夜叉·孙二娘", "role": "客栈/酒肆掌柜",
        "desc": (
            "feisty cheerful Q-chibi Water Margin innkeeper Sun Erniang, lively confident smile, neat hair bun tied "
            "with red cloth flower kerchief, crisp crimson-and-ivory short innkeeper blouse and embroidered apron, "
            "holding a wooden serving tray with steamed buns and a celadon wine pitcher"
        ),
    },
    "29-wm-andaoquan": {
        "zh": "神医·安道全", "role": "梁山药铺",
        "desc": (
            "calm trustworthy Q-chibi Water Margin physician An Daoquan, gentle smile, neat dark hair with sky-blue "
            "cloth scholar headband, clean celadon-blue and ivory physician coat with herbal sachet pouch, holding a "
            "polished rosewood medicine box with jade clasp"
        ),
    },
    "30-wm-daizong": {
        "zh": "神行太保·戴宗", "role": "驿站/跨城传送",
        "desc": (
            "swift energetic Q-chibi Water Margin courier Dai Zong, upbeat grin, dark hair bound in a teal courier "
            "headband, agile indigo-teal and warm-gold traveler short tunic with wind-cloud leg wraps (NO paper "
            "talisman on legs — use embroidered golden cloud ankle cuffs instead), holding a mini crimson courier "
            "dispatch flag with no text"
        ),
    },
    "31-wm-peixuan": {
        "zh": "铁面孔目·裴宣", "role": "论剑/排行主簿",
        "desc": (
            "upright dignified Q-chibi Water Margin magistrate clerk Pei Xuan, poised calm expression, classic black "
            "justice-clerk official hat with silver trim, slate-indigo ivory and bronze-gold tidy magistrate robe, "
            "holding an open bamboo-slip ledger scroll and vermilion brush"
        ),
    },
    "32-wm-tanglong": {
        "zh": "金钱豹子·汤隆", "role": "铁匠/装备精炼",
        "desc": (
            "hearty friendly Q-chibi Water Margin master blacksmith Tang Long, cheerful broad grin, short tousled "
            "dark hair with knotted warm-brown headband, sturdy warm-brown charcoal and bronze-trimmed leather "
            "smithing apron over rolled ivory sleeves, resting a polished bronze-gold forging hammer on his shoulder"
        ),
    },
}

NPC_PAIRS = [
    ("w3_npc_pair1_huatuo_caiwenji", "21-tk-huatuo", "22-tk-caiwenji"),
    ("w3_npc_pair2_daqiao_xiaoqiao", "23-tk-daqiao", "24-tk-xiaoqiao"),
    ("w3_npc_pair3_simahui_yueying", "25-tk-simahui", "26-tk-huangyueying"),
    ("w3_npc_pair4_chaijin_sunerniang", "27-wm-chaijin", "28-wm-sunerniang"),
    ("w3_npc_pair5_andaoquan_daizong", "29-wm-andaoquan", "30-wm-daizong"),
    ("w3_npc_pair6_peixuan_tanglong", "31-wm-peixuan", "32-wm-tanglong"),
]


# ── Helpers ────────────────────────────────────────────────────────────────────────────────────────

def write_probe(target_dir: Path) -> None:
    global ABORT_REASON
    try:
        target_dir.mkdir(parents=True, exist_ok=True)
        probe = target_dir / f".write_probe_{os.getpid()}_{threading.get_ident()}.tmp"
        probe.write_text("ok", encoding="utf-8")
        probe.unlink(missing_ok=True)
    except OSError as exc:
        ABORT_REASON = f"Disk I/O guardrail tripped on {target_dir}: {exc}"
        ABORT_EVENT.set()
        raise RuntimeError(ABORT_REASON) from exc


def is_valid_done(out_png: Path) -> bool:
    gen_json = Path(str(out_png) + ".generation.json")
    if not (out_png.is_file() and out_png.stat().st_size > 10_000 and gen_json.is_file()):
        return False
    try:
        arr = np.array(Image.open(out_png).convert("RGBA"), dtype=np.uint8)
        opaque_ratio = float((arr[:, :, 3] > 32).mean())
        return opaque_ratio >= 0.02
    except Exception:
        return False


def _call_codex_cli_image(prompt: str, references: list[Path], out_png: Path,
                          size: str = "1536x1024", max_retries: int = 5) -> dict:
    """Generate/edit an image via the user's signed-in local Codex CLI (native image_gen, ChatGPT subscription)."""
    global ABORT_REASON
    if ABORT_EVENT.is_set():
        raise RuntimeError(f"Aborted: {ABORT_REASON}")
    if is_valid_done(out_png):
        return {"status": "cached", "output": str(out_png)}
    if not CODEX_FORGE_WRAPPER.is_file():
        raise RuntimeError(f"Missing Codex forge wrapper: {CODEX_FORGE_WRAPPER}")

    write_probe(out_png.parent)
    orient = "landscape" if int(size.split("x")[0]) > int(size.split("x")[1]) else (
        "portrait" if int(size.split("x")[0]) < int(size.split("x")[1]) else "square"
    )
    full_prompt = (
        f'Generate a {size} {orient} PNG image with a 100% pure transparent RGBA background '
        f'(background="transparent", output_format="png", quality="high", size="{size}"). '
        + prompt
    )

    def _ps_quote(s: str) -> str:
        return "'" + s.replace("'", "''") + "'"

    for attempt in range(1, max_retries + 1):
        if ABORT_EVENT.is_set():
            raise RuntimeError(f"Aborted: {ABORT_REASON}")
        write_probe(out_png.parent)
        with tempfile.TemporaryDirectory(prefix="codex_img_") as tmp_s:
            tmp_dir = Path(tmp_s)
            pfile = tmp_dir / "prompt.txt"
            pfile.write_text(full_prompt, encoding="utf-8")
            out_dir = tmp_dir / "out"
            tool_args = [
                "image", "--route", "codex-cli",
                "--prompt-file", str(pfile),
                "--output-dir", str(out_dir),
                "--project-dir", str(tmp_dir),
                "--allow-duplicate",
                "--purpose", f"2DRig {out_png.parent.parent.name}/{out_png.name}"[:180],
                "--execute",
            ]
            for ref in references:
                tool_args += ["--reference", str(ref)]
            args_expr = "@(" + ",".join(_ps_quote(a) for a in tool_args) + ")"
            ps_cmd = (
                f"& {_ps_quote(str(CODEX_FORGE_WRAPPER))} "
                f"-Skill 'generate2dmedia' -Tool 'cli_media.py' -ToolArgs {args_expr}; exit $LASTEXITCODE"
            )
            cmd = ["pwsh", "-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", ps_cmd]
            try:
                res = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=360)
            except subprocess.TimeoutExpired:
                log(f"  [CODEX RETRY {attempt}/{max_retries}] {out_png.name} timeout after 360s")
                time.sleep(random.uniform(6.0, 14.0))
                continue

            combined = (res.stdout or "") + "\n" + (res.stderr or "")
            art_png = out_dir / "generated.png"
            job_json = out_dir / "job.json"
            if res.returncode == 0 and art_png.is_file() and art_png.stat().st_size > 10_000:
                img = Image.open(art_png).convert("RGBA")
                arr = np.array(img, dtype=np.uint8)
                opaque_ratio = float((arr[:, :, 3] > 32).mean())
                if opaque_ratio < 0.02:
                    log(f"  [CODEX RETRY {attempt}/{max_retries}] {out_png.name} nearly empty image (opaque={opaque_ratio:.4f})")
                    time.sleep(random.uniform(5.0, 10.0))
                    continue
                out_png.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(art_png, out_png)
                sha = hashlib.sha256(out_png.read_bytes()).hexdigest()
                job_data = json.loads(job_json.read_text(encoding="utf-8")) if job_json.is_file() else {}
                receipt = {
                    "ok": True,
                    "used_openai_api_key": False,
                    "route": "local:codex-cli",
                    "endpoint": "codex-cli/tools.image_gen__imagegen",
                    "model_requested": "codex-image_gen",
                    "quality_requested": "high/max",
                    "size_requested": size,
                    "size_actual": f"{img.width}x{img.height}",
                    "background_requested": "transparent",
                    "key_source": "chatgpt_subscription_codex_cli",
                    "key_slot": 0,
                    "key_label": "codex-cli-chatgpt",
                    "key_masked": "ChatGPT-SignIn",
                    "references": [str(Path(r).resolve()) for r in references],
                    "output_path": str(out_png.resolve()),
                    "sha256": sha,
                    "bytes": out_png.stat().st_size,
                    "created_utc": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
                    "codex_cli_version": job_data.get("cliRun", {}).get("version", ""),
                    "codex_thread_id": job_data.get("cliRun", {}).get("threadId", ""),
                }
                Path(str(out_png) + ".generation.json").write_text(
                    json.dumps(receipt, ensure_ascii=False, indent=2) + "\n", encoding="utf-8"
                )
                log(f"  [OK codex-cli] {out_png.parent.parent.name}/{out_png.name} ({img.width}x{img.height}, attempt {attempt})")
                return {"status": "generated", "route": "local:codex-cli", "output": str(out_png)}

            lower = combined.lower()
            if any(tok in lower for tok in ("auth_required", "not_installed", "tool_unavailable")):
                ABORT_REASON = f"Codex CLI unavailable on {out_png.name}: {combined[-400:]}"
                ABORT_EVENT.set()
                raise RuntimeError(ABORT_REASON)
            wait_s = random.uniform(6.0, 15.0) + attempt * 2.0
            log(f"  [CODEX RETRY {attempt}/{max_retries}] {out_png.name} rc={res.returncode} wait={wait_s:.1f}s | {combined.strip()[-220:]}")
            time.sleep(wait_s)

    raise RuntimeError(f"Codex CLI failed after {max_retries} retries: {out_png}")


API_EXHAUSTED_EVENT = threading.Event()


def _all_api_attempts_permanently_failed(combined_output: str) -> bool:
    """True only when Invoke-ImageApi.ps1 exhausted every configured key with non-transient errors."""
    perm_tokens = (
        "invalid_api_key",
        "insufficient_quota",
        "credit_balance_exhausted",
        "billing_hard_limit",
        "account_deactivated",
        "no_api_keys_configured",
    )
    # Parse trailing JSON emitted by Invoke-ImageApi.ps1 when possible
    start = combined_output.find("{")
    if start >= 0:
        try:
            payload = json.loads(combined_output[start:])
            if payload.get("reason") == "no_api_keys_configured":
                return True
            attempts = payload.get("attempts") or []
            if attempts:
                for att in attempts:
                    snippet = str(att.get("error_snippet", "")).lower()
                    status = int(att.get("http_status", 0) or 0)
                    is_perm = any(tok in snippet for tok in perm_tokens) or status in (401, 403)
                    if not is_perm:
                        return False
                return True
        except Exception:
            pass
    lower = combined_output.lower()
    return any(tok in lower for tok in perm_tokens) and "rate_limit_exceeded" not in lower


def call_openai_image(prompt: str, references: list[Path], out_png: Path,
                      size: str = "1536x1024", max_retries: int = 8) -> dict:
    global ABORT_REASON
    if ABORT_EVENT.is_set():
        raise RuntimeError(f"Aborted: {ABORT_REASON}")
    if is_valid_done(out_png):
        return {"status": "cached", "output": str(out_png)}

    route_env = os.environ.get("IMAGE_GEN_ROUTE", "").strip().lower()
    allow_codex_fallback = os.environ.get("IMAGE_GEN_ALLOW_CODEX_FALLBACK", "1").strip().lower() not in ("0", "false", "no")
    if route_env == "codex-cli":
        return _call_codex_cli_image(prompt, references, out_png, size=size)
    if API_EXHAUSTED_EVENT.is_set() and allow_codex_fallback:
        return _call_codex_cli_image(prompt, references, out_png, size=size)

    write_probe(out_png.parent)

    with tempfile.NamedTemporaryFile("w", suffix=".txt", delete=False, encoding="utf-8") as tf:
        tf.write(prompt)
        prompt_file = Path(tf.name)

    def _ps_quote(s: str) -> str:
        return "'" + s.replace("'", "''") + "'"

    try:
        ref_expr = "@(" + ",".join(_ps_quote(str(r)) for r in references) + ")" if references else "@()"
        ps_cmd = (
            f"& {_ps_quote(str(INVOKE_SCRIPT))} "
            f"-PromptFile {_ps_quote(str(prompt_file))} "
            f"-Output {_ps_quote(str(out_png))} "
            f"-Size {_ps_quote(size)} "
            f"-Quality 'max' -Background 'transparent' -Model 'gpt-image-2.6-sunburst' "
            f"-Reference {ref_expr}; exit $LASTEXITCODE"
        )
        cmd = ["pwsh", "-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", ps_cmd]

        for attempt in range(1, max_retries + 1):
            if ABORT_EVENT.is_set():
                raise RuntimeError(f"Aborted: {ABORT_REASON}")
            if API_EXHAUSTED_EVENT.is_set() and allow_codex_fallback:
                return _call_codex_cli_image(prompt, references, out_png, size=size)
            write_probe(out_png.parent)
            try:
                res = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=300)
            except subprocess.TimeoutExpired:
                wait_s = random.uniform(6.0, 14.0) + attempt * 2.0
                log(f"  [API TIMEOUT {attempt}/{max_retries}] {out_png.name} timed out after 300s, wait={wait_s:.1f}s")
                time.sleep(wait_s)
                continue
            combined = (res.stdout or "") + "\n" + (res.stderr or "")
            if res.returncode == 0 and is_valid_done(out_png):
                log(f"  [OK api] {out_png.parent.parent.name}/{out_png.name} (attempt {attempt})")
                return {"status": "generated", "route": "openai_images_api", "output": str(out_png)}

            # All configured API keys permanently failed -> fall back to local codex-cli (or abort if disabled)
            if res.returncode == 2 and _all_api_attempts_permanently_failed(combined):
                if allow_codex_fallback:
                    if not API_EXHAUSTED_EVENT.is_set():
                        log("  [API -> CODEX FALLBACK] All configured OpenAI API keys exhausted/invalid; switching to local codex-cli.")
                        API_EXHAUSTED_EVENT.set()
                    return _call_codex_cli_image(prompt, references, out_png, size=size)
                ABORT_REASON = f"OpenAI API Key exhausted/invalid (rc={res.returncode}, fallback=CODEX) on {out_png.name}: {combined[-400:]}"
                ABORT_EVENT.set()
                raise RuntimeError(ABORT_REASON)

            # Transient rate-limit / network / content hiccup -> jitter retry
            wait_s = random.uniform(8.0, 20.0) + attempt * 2.5
            log(f"  [RETRY {attempt}/{max_retries}] {out_png.name} rc={res.returncode} wait={wait_s:.1f}s | {combined.strip()[-220:]}")
            time.sleep(wait_s)

        if allow_codex_fallback:
            log(f"  [API -> CODEX FALLBACK] {out_png.name} exhausted {max_retries} API retries; falling back to local codex-cli.")
            return _call_codex_cli_image(prompt, references, out_png, size=size)
        raise RuntimeError(f"Failed after {max_retries} retries: {out_png}")
    finally:
        prompt_file.unlink(missing_ok=True)


def split_pair_master(pair_png: Path, left_out: Path, right_out: Path) -> None:
    """Split a 2-character horizontal transparent pair cleanly using border-haze removal + connected components."""
    import cv2
    img = rig_builder.clean_alpha_and_defringe(Image.open(pair_png))
    rgba = np.array(img, dtype=np.uint8)
    h, w = rgba.shape[:2]

    # Strip faint semi-transparent haze connected to canvas border (e.g. alpha <= 38)
    border_haze = (rgba[:, :, 3] <= 38).astype(np.uint8)
    _, h_lbls = cv2.connectedComponents(border_haze, connectivity=4)
    border_ids = set(np.unique(np.concatenate([h_lbls[0, :], h_lbls[-1, :], h_lbls[:, 0], h_lbls[:, -1]]))) - {0}
    if border_ids:
        rgba[np.isin(h_lbls, list(border_ids))] = 0

    alpha = rgba[:, :, 3]
    col_mass = (alpha > 20).sum(axis=0).astype(np.int64)
    total_mass = int(col_mass.sum())
    cum = np.cumsum(col_mass)
    lo, hi = int(w * 0.25), int(w * 0.75)
    # Only consider split columns that leave at least 15% of foreground pixels on BOTH sides
    valid_xs = [x for x in range(lo, hi) if total_mass == 0 or (cum[x] >= total_mass * 0.15 and (total_mass - cum[x]) >= total_mass * 0.15)]
    if valid_xs:
        min_m = min(col_mass[x] for x in valid_xs)
        zero_xs = [x for x in valid_xs if col_mass[x] == min_m]
        split_x = int(zero_xs[len(zero_xs) // 2])
    else:
        split_x = w // 2

    # Assign every connected component to left or right by its centroid X (cut seam first so faint haze can never bridge both sides)
    mask = (alpha > 16).astype(np.uint8)
    mask[:, max(0, split_x - 1):min(w, split_x + 2)] = 0
    num, labels, stats, centroids = cv2.connectedComponentsWithStats(mask, connectivity=8)
    left_rgba = np.zeros_like(rgba)
    right_rgba = np.zeros_like(rgba)
    for lbl in range(1, num):
        if int(stats[lbl, cv2.CC_STAT_AREA]) < 16:
            continue
        cx = float(centroids[lbl][0])
        comp = labels == lbl
        if cx < split_x:
            left_rgba[comp] = rgba[comp]
        else:
            right_rgba[comp] = rgba[comp]

    for out_path, arr in ((left_out, left_rgba), (right_out, right_rgba)):
        cropped = rig_builder.crop_tight_rgba(Image.fromarray(arr, mode="RGBA"), pad=16)
        out_path.parent.mkdir(parents=True, exist_ok=True)
        cropped.save(out_path, format="PNG", optimize=True)


def make_square_portrait(master_png: Path, out_portrait: Path, size: int = 1024) -> None:
    """Render a crisp 1024x1024 transparent portrait centered with feet cleanly framed."""
    im = rig_builder.clean_alpha_and_defringe(Image.open(master_png))
    w, h = im.size
    max_dim = int(size * 0.88)
    scale = min(max_dim / max(1, w), max_dim / max(1, h))
    nw, nh = max(1, int(round(w * scale))), max(1, int(round(h * scale)))
    resized = im.resize((nw, nh), Image.Resampling.LANCZOS)
    canvas = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    ox = (size - nw) // 2
    oy = int(size * 0.94) - nh
    oy = max(int(size * 0.04), min(size - nh, oy))
    canvas.alpha_composite(resized, dest=(ox, oy))
    out_portrait.parent.mkdir(parents=True, exist_ok=True)
    canvas.save(out_portrait, format="PNG", optimize=True)


def compose_sheet_a_ref(master_png: Path, tpl_sheet_a: Path, out_ref: Path) -> Path:
    canvas = Image.new("RGBA", (1280, 640), (0, 0, 0, 0))
    for idx, src in enumerate((master_png, tpl_sheet_a)):
        im = Image.open(src).convert("RGBA")
        im.thumbnail((620, 620), Image.Resampling.LANCZOS)
        ox = idx * 640 + (640 - im.width) // 2
        oy = (640 - im.height) // 2
        canvas.alpha_composite(im, dest=(ox, oy))
    out_ref.parent.mkdir(parents=True, exist_ok=True)
    canvas.save(out_ref, format="PNG")
    return out_ref


def compose_sheet_b_ref(master_png: Path, sheet_a_png: Path, tpl_sheet_b: Path, out_ref: Path) -> Path:
    canvas = Image.new("RGBA", (1536, 512), (0, 0, 0, 0))
    for idx, src in enumerate((master_png, sheet_a_png, tpl_sheet_b)):
        im = Image.open(src).convert("RGBA")
        im.thumbnail((496, 496), Image.Resampling.LANCZOS)
        ox = idx * 512 + (512 - im.width) // 2
        oy = (512 - im.height) // 2
        canvas.alpha_composite(im, dest=(ox, oy))
    out_ref.parent.mkdir(parents=True, exist_ok=True)
    canvas.save(out_ref, format="PNG")
    return out_ref


def build_contact_sheet(items: list[tuple[str, Path]], out_png: Path, cols: int = 4, tile: int = 384) -> None:
    if not items:
        return
    rows = (len(items) + cols - 1) // cols
    canvas = Image.new("RGBA", (cols * tile, rows * tile), (236, 230, 218, 255))
    draw = ImageDraw.Draw(canvas)
    for i, (label, path) in enumerate(items):
        r, c = divmod(i, cols)
        ox, oy = c * tile, r * tile
        draw.rectangle([ox + 2, oy + 2, ox + tile - 3, oy + tile - 3], outline=(190, 178, 160, 255), width=2)
        if path.is_file():
            im = Image.open(path).convert("RGBA")
            im.thumbnail((tile - 24, tile - 44), Image.Resampling.LANCZOS)
            canvas.alpha_composite(im, dest=(ox + (tile - im.width) // 2, oy + 32 + (tile - 40 - im.height) // 2))
        draw.rectangle([ox + 4, oy + 4, ox + tile - 5, oy + 28], fill=(34, 28, 24, 210))
        draw.text((ox + 10, oy + 9), label[:42], fill=(252, 244, 228, 255))
    out_png.parent.mkdir(parents=True, exist_ok=True)
    canvas.save(out_png, format="PNG", optimize=True)


# ── Prompt builders ────────────────────────────────────────────────────────────────────────────────

def prompt_hero_pair(style_cfg: dict, left_id: str, right_id: str) -> str:
    l = HERO_SPECS[left_id]
    r = HERO_SPECS[right_id]
    return (
        f"2D game character concept sheet with TWO distinct full-body characters standing side-by-side on a "
        f"100% pure transparent background (wide empty transparent gap in the center between them, NO ground, "
        f"NO cast shadow, NO text, NO border, NO frames). {style_cfg['style_prompt']} "
        f"LEFT character: {l['desc']}. "
        f"RIGHT character: {r['desc']}. "
        f"Both characters stand in balanced 3/4 front-right SE heroic idle poses with clear silhouettes, both feet "
        f"planted cleanly, bright soft upper-left daylight cel-shading, ZERO blur, ZERO text or labels."
    )


def prompt_pet_pair(left_id: str, right_id: str) -> str:
    l = PET_SPECS[left_id]
    r = PET_SPECS[right_id]
    return (
        "2D game mythical pet companion concept sheet with TWO distinct full-body adorable pure-Q 2-head-tall "
        "mythical beast companions standing side-by-side on a 100% pure transparent background (wide empty "
        "transparent gap in the center between them, NO ground, NO shadow, NO text, NO frames). "
        "MATCH THE EXACT PURE-Q MYTHICAL BEAST ART STYLE of the reference images: cute chunky 2-head-tall chibi "
        "animal proportions, crisp clean dark warm-brown hand-drawn ink lineart, luminous soft cel-shading + warm "
        "daylight highlights, sparkling jewel round eyes, cheerful friendly expressions, ZERO glow smog, ZERO text, "
        "facing 3/4 front-right SE (~22 deg top-down). "
        f"LEFT pet: {l['desc']}. "
        f"RIGHT pet: {r['desc']}. "
        "Pure transparent RGBA background, zero overlapping parts between left and right pets."
    )


def prompt_monster_pair(left_id: str, right_id: str) -> str:
    l = MONSTER_SPECS[left_id]
    r = MONSTER_SPECS[right_id]
    return (
        "2D game RPG battle rival/boss character concept sheet with TWO distinct full-body chibi characters "
        "standing side-by-side on a 100% pure transparent background (wide empty transparent gap in the center "
        "between them, NO ground, NO shadow, NO text, NO frames). "
        "MATCH THE EXACT CRISP HIGH-DEF Q-CHIBI ART STYLE of the reference image (D3-CRISP HD): cute expressive "
        "2.1-head-tall chibi proportions with theatrical comedic RPG villain/rival charm (family-friendly, ZERO "
        "gore, ZERO horror, ZERO Taoist symbols), razor-sharp crisp dark warm-brown thin ink lineart, clean "
        "high-contrast cel-shading, bright daylight lighting, facing 3/4 front-right SE (~22 deg top-down). "
        f"LEFT character: {l['desc']}. "
        f"RIGHT character: {r['desc']}. "
        "Both stand in clear full-body 3/4 front-right SE poses with ceremonial props clearly separated from faces."
    )


def prompt_humanoid_sheet_a(spec: dict, style_desc: str) -> str:
    return (
        "Unity 2D skeletal rig SEAMLESS modular character part sheet A on a 100% pure transparent RGBA background. "
        "Reference image 1 shows the EXACT full-canvas 3-column by 2-row (3x2) modular part layout to match; "
        "Reference image 2 shows the EXACT character design, face, colors, and art style to preserve 1:1. "
        f"{style_desc} "
        "CRITICAL FULL-CANVAS RULES: DO NOT draw a full-body assembled character anywhere on the canvas! "
        "The ENTIRE 1536x1024 canvas must contain ONLY the 6 separated floating parts arranged evenly across "
        "3 columns x 2 rows with WIDE empty transparent margins between all 6 parts (NO grid lines, NO borders, "
        "NO text, NO numbers, NO shadows). "
        "CRITICAL ANTI-PUPPET-JOINT RULES: use soft natural skin neck stub and soft cloth/fabric overlaps ONLY — "
        "STRICTLY FORBIDDEN to draw metal joint rings, brass balls, or cylinder sockets! "
        "CRITICAL NO-EMBLEM-ON-HEAD RULE: DO NOT draw any floating medallion, dragon, thundercloud, star, or magic emblem next to head_normal or head_hit (floating emblems belong ONLY on Sheet B!). "
        "Row 1 Col 1 (top-left): head_normal — ONLY the character's head & headwear facing 3/4 front-right SE with cheerful/normal expression (NO floating emblem, NO torso). "
        "Row 1 Col 2 (top-center): head_hit — ONLY the exact same head & headwear facing 3/4 front-right SE with cute squeezed-shut '> <' hit/flinch expression (NO floating emblem). "
        f"Row 1 Col 3 (top-right): hair_back — {spec['hair_back']} (back hair/ribbons only, NO face). "
        f"Row 2 Col 1 (bottom-left): cape_scarf — {spec['cape_scarf']}. "
        f"Row 2 Col 2 (bottom-center): torso — {spec['torso']} (MUST BE STRICTLY SLEEVELESS, clean smooth shoulder openings!). "
        f"Row 2 Col 3 (bottom-right): skirt_front — {spec['skirt_front']}."
    )


def prompt_humanoid_sheet_b(spec: dict, style_desc: str) -> str:
    return (
        "Unity 2D skeletal rig SEAMLESS modular character part sheet B on a 100% pure transparent RGBA background. "
        "Reference image 1 shows the EXACT full-canvas 3-column by 2-row (3x2) layout for Sheet B; "
        "Reference image 2 shows the character master; Reference image 3 shows Sheet A already generated (match its exact colors and lineart 1:1). "
        f"{style_desc} "
        "CRITICAL FULL-CANVAS RULES: DO NOT draw a full-body assembled character anywhere on the canvas! "
        "Fill the ENTIRE 1536x1024 canvas with ONLY the 6 grid slots in 3 columns x 2 rows with WIDE empty "
        "transparent space between every item (NO grid lines, NO borders, NO text, NO shadows, NO metal joint rings). "
        f"Row 1 Col 1 (top-left): arm_front — {spec['arm_front']} (empty hand, holding NOTHING). "
        f"Row 1 Col 2 (top-center): arm_back — {spec['arm_back']} (empty hand, holding NOTHING). "
        f"Row 1 Col 3 (top-right): skirt_back — {spec['skirt_back']}. "
        f"Row 2 Col 1 (bottom-left): leg_front — {spec['leg_front']}. "
        f"Row 2 Col 2 (bottom-center): leg_back — {spec['leg_back']}. "
        f"Row 2 Col 3 (bottom-right): TWO clearly separated side-by-side props with transparent gap between them — "
        f"LEFT item = vertical {spec['weapon']}; RIGHT item = floating {spec['prop']}."
    )


def prompt_quadruped_sheet_a(spec: dict) -> str:
    return (
        "Unity 2D skeletal rig modular QUADRUPED PET part sheet A on a 100% pure transparent RGBA background. "
        "Reference image 1 shows the EXACT full-canvas 3-column by 2-row (3x2) quadruped part sheet A layout; "
        "Reference image 2 shows the exact adorable pure-Q mythical pet master to preserve 1:1. "
        "Preserve exact pure-Q 2-head-tall hand-drawn warm-brown lineart and luminous cel-shading. "
        "CRITICAL FULL-CANVAS RULES: DO NOT draw a full-body assembled pet anywhere on the canvas! "
        "Fill the ENTIRE 1536x1024 canvas with ONLY 6 completely separated floating parts in 3 columns x 2 rows "
        "with WIDE transparent gaps (NO grid lines, NO borders, NO text, NO metal joint rings). "
        f"Row 1 Col 1 (top-left): head_normal — ONLY the pet head ({spec['head_detail']}), facing 3/4 front-right SE, happy normal expression (NO floating emblem next to head). "
        f"Row 1 Col 2 (top-center): head_hit — ONLY the exact same pet head facing 3/4 front-right SE with cute squeezed '> <' hit expression (NO floating emblem). "
        f"Row 1 Col 3 (top-right): tail — {spec['tail']}. "
        f"Row 2 Col 1 (bottom-left): torso_body — {spec['torso_body']} (CRITICAL: ABSOLUTELY ZERO LEGS drawn on the body!). "
        f"Row 2 Col 2 (bottom-center): collar_ornament — {spec['collar_ornament']}. "
        f"Row 2 Col 3 (bottom-right): prop_cast_seal — {spec['prop_cast_seal']}."
    )


def prompt_quadruped_sheet_b(spec: dict) -> str:
    return (
        "Unity 2D skeletal rig modular QUADRUPED PET part sheet B on a 100% pure transparent RGBA background. "
        "Reference image 1 = exact full-canvas 3-column by 2-row (3x2) quadruped Sheet B layout; "
        "Reference image 2 = pet master; Reference image 3 = Sheet A already generated (match colors & lineart 1:1). "
        "CRITICAL FULL-CANVAS RULES: DO NOT draw a full-body assembled pet anywhere on the canvas! "
        "Fill the ENTIRE 1536x1024 canvas with ONLY 6 completely separated floating parts in 3 columns x 2 rows "
        "with WIDE transparent gaps (NO grid lines, NO borders, NO text, NO metal joint rings). "
        f"Row 1 Col 1 (top-left): leg_front_near — near-side front {spec['leg_desc']}. "
        f"Row 1 Col 2 (top-center): leg_front_far — far-side front {spec['leg_desc']}. "
        f"Row 1 Col 3 (top-right): head_crest — {spec['head_crest']}. "
        f"Row 2 Col 1 (bottom-left): leg_back_near — near-side hind {spec['leg_desc']}. "
        f"Row 2 Col 2 (bottom-center): leg_back_far — far-side hind {spec['leg_desc']}. "
        f"Row 2 Col 3 (bottom-right): saddle_charm — {spec['saddle_charm']}."
    )


def prompt_winged_sheet_a(spec: dict) -> str:
    return (
        "Unity 2D skeletal rig modular WINGED BIRD PET part sheet A on a 100% pure transparent RGBA background. "
        "Reference image 1 = exact full-canvas 3-column by 2-row (3x2) winged bird Sheet A layout; "
        "Reference image 2 = exact adorable pure-Q golden eagle pet master to preserve 1:1. "
        "CRITICAL FULL-CANVAS RULES: DO NOT draw a full-body assembled bird anywhere on the canvas! "
        "Fill the ENTIRE 1536x1024 canvas with ONLY 6 completely separated floating parts in 3 columns x 2 rows "
        "with WIDE transparent gaps (NO grid lines, NO borders, NO text, NO metal joint rings). "
        f"Row 1 Col 1 (top-left): head_normal — ONLY the eagle head ({spec['head_detail']}), facing 3/4 front-right SE, cheerful expression (NO floating emblem). "
        f"Row 1 Col 2 (top-center): head_hit — ONLY the exact same eagle head facing 3/4 front-right SE with cute squeezed '> <' hit expression (NO floating emblem). "
        f"Row 1 Col 3 (top-right): tail_plume — {spec['tail_plume']}. "
        f"Row 2 Col 1 (bottom-left): torso_body — {spec['torso_body']} (CRITICAL: ZERO wings and ZERO legs on body!). "
        f"Row 2 Col 2 (bottom-center): collar_ruff — {spec['collar_ruff']}. "
        f"Row 2 Col 3 (bottom-right): prop_cast_seal — {spec['prop_cast_seal']}."
    )


def prompt_winged_sheet_b(spec: dict) -> str:
    return (
        "Unity 2D skeletal rig modular WINGED BIRD PET part sheet B on a 100% pure transparent RGBA background. "
        "Reference image 1 = exact full-canvas 3-column by 2-row (3x2) winged bird Sheet B layout; "
        "Reference image 2 = eagle pet master; Reference image 3 = Sheet A already generated (match colors & lineart 1:1). "
        "CRITICAL FULL-CANVAS RULES: DO NOT draw a full-body assembled bird anywhere on the canvas! "
        "Fill the ENTIRE 1536x1024 canvas with ONLY 6 completely separated floating parts in 3 columns x 2 rows "
        "with WIDE transparent gaps (NO grid lines, NO borders, NO text, NO metal joint rings). "
        f"Row 1 Col 1 (top-left): wing_near — {spec['wing_near']}. "
        f"Row 1 Col 2 (top-center): wing_far — {spec['wing_far']}. "
        f"Row 1 Col 3 (top-right): head_comb — {spec['head_comb']}. "
        f"Row 2 Col 1 (bottom-left): leg_near — near {spec['leg_desc']}. "
        f"Row 2 Col 2 (bottom-center): leg_far — far {spec['leg_desc']}. "
        f"Row 2 Col 3 (bottom-right): tail_ribbon — {spec['tail_ribbon']}."
    )


# ── Stage runners ──────────────────────────────────────────────────────────────────────────────────

def run_stage_masters(image_repo: Path, workers: int, only: set[str] | None) -> None:
    tasks = []
    # 16 hero pairs (4 styles x 4 pairs)
    for scfg in STYLE_CONFIGS:
        anchor = image_repo / scfg["anchor_rel"]
        base_dir = image_repo / "designs" / scfg["dir_name"]
        for pair_slug, l_base, r_base in HERO_PAIRS:
            l_id = f"{scfg['prefix']}{l_base}"
            r_id = f"{scfg['prefix']}{r_base}"
            if only and l_id not in only and r_id not in only and scfg["key"] not in only:
                continue
            pair_out = base_dir / "_masters" / f"w3_{scfg['key']}_{pair_slug}.png"
            tasks.append((
                f"hero:{scfg['key']}:{pair_slug}",
                prompt_hero_pair(scfg, l_base, r_base),
                [anchor],
                pair_out,
                base_dir / l_id / "master.png",
                base_dir / r_id / "master.png",
            ))

    # 4 pet pairs
    pet_anchor_1 = image_repo / "designs/classics-beast-pets-pure-q-20261202/01-chitu-horse/base_E.png"
    pet_anchor_2 = image_repo / "designs/classics-beast-pets-pure-q-20261202/07-jade-qilin/base_E.png"
    pet_dir = image_repo / "designs/three-kingdoms-water-margin-pets-20261206"
    for pair_slug, l_id, r_id in PET_PAIRS:
        if only and l_id not in only and r_id not in only and "pets" not in only:
            continue
        pair_out = pet_dir / "_masters" / f"{pair_slug}.png"
        tasks.append((
            f"pet:{pair_slug}",
            prompt_pet_pair(l_id, r_id),
            [pet_anchor_1, pet_anchor_2],
            pair_out,
            pet_dir / l_id / "master.png",
            pet_dir / r_id / "master.png",
        ))

    # 4 monster pairs
    d3_anchor = image_repo / STYLE_CONFIGS[0]["anchor_rel"]
    mon_dir = image_repo / "designs/three-kingdoms-water-margin-monsters-20261206"
    for pair_slug, l_id, r_id in MONSTER_PAIRS:
        if only and l_id not in only and r_id not in only and "monsters" not in only:
            continue
        pair_out = mon_dir / "_masters" / f"{pair_slug}.png"
        tasks.append((
            f"monster:{pair_slug}",
            prompt_monster_pair(l_id, r_id),
            [d3_anchor],
            pair_out,
            mon_dir / l_id / "master.png",
            mon_dir / r_id / "master.png",
        ))

    log(f"=== Stage 1 (Masters): {len(tasks)} pair tasks, workers={workers} ===")

    def _work(item):
        tag, prompt, refs, pair_out, left_out, right_out = item
        call_openai_image(prompt, refs, pair_out, size="1536x1024")
        split_pair_master(pair_out, left_out, right_out)
        make_square_portrait(left_out, left_out.parent / "portrait_1024.png")
        make_square_portrait(right_out, right_out.parent / "portrait_1024.png")
        return tag

    errors = []
    with ThreadPoolExecutor(max_workers=workers) as ex:
        futs = {ex.submit(_work, t): t[0] for t in tasks}
        for f in as_completed(futs):
            try:
                f.result()
            except Exception as e:
                errors.append((futs[f], str(e)))
                log(f"  [ERROR] {futs[f]}: {e}")

    # Build QA contact sheets for visual inspection
    qa_dir = image_repo / "designs/three-kingdoms-water-margin-wave3-qa-20261206"
    for scfg in STYLE_CONFIGS:
        base_dir = image_repo / "designs" / scfg["dir_name"]
        items = [(f"{scfg['prefix']}{hid} ({HERO_SPECS[hid]['zh']})", base_dir / f"{scfg['prefix']}{hid}" / "master.png")
                 for hid in HERO_SPECS]
        build_contact_sheet(items, qa_dir / f"stage1_masters_{scfg['key']}.png", cols=4)

    build_contact_sheet([(f"{pid} ({PET_SPECS[pid]['zh']})", pet_dir / pid / "master.png") for pid in PET_SPECS],
                        qa_dir / "stage1_masters_pets.png", cols=4)
    build_contact_sheet([(f"{mid} ({MONSTER_SPECS[mid]['zh']})", mon_dir / mid / "master.png") for mid in MONSTER_SPECS],
                        qa_dir / "stage1_masters_monsters.png", cols=4)
    log(f"Stage 1 QA sheets written to {qa_dir} (errors={len(errors)})")
    if errors:
        raise RuntimeError(f"Stage 1 had {len(errors)} error(s): {errors[:3]}")


def _enumerate_all_rigs(image_repo: Path) -> list[dict]:
    tpl_human_a = image_repo / "qdao_original_roster_v14_hd/action-remake-20261001/characters/01_ice_sword_girl/unity_2d_rig/sheets/sheet_a_core_parts.png"
    tpl_human_b = image_repo / "qdao_original_roster_v14_hd/action-remake-20261001/characters/01_ice_sword_girl/unity_2d_rig/sheets/sheet_b_limbs_weapons.png"
    tpl_quad_a = image_repo / "designs/classics-pets-pure-q-2d-rig-20261204/21-chitu-horse/sheets/sheet_a_core_parts.png"
    tpl_quad_b = image_repo / "designs/classics-pets-pure-q-2d-rig-20261204/21-chitu-horse/sheets/sheet_b_limbs_weapons.png"
    tpl_wing_a = image_repo / "designs/zodiac-12-pets-pure-q-20261206/rigs/40-zodiac-rooster/sheets/sheet_a_core_parts.png"
    tpl_wing_b = image_repo / "designs/zodiac-12-pets-pure-q-20261206/rigs/40-zodiac-rooster/sheets/sheet_b_limbs_weapons.png"

    rigs = []
    for scfg in STYLE_CONFIGS:
        base_dir = image_repo / "designs" / scfg["dir_name"]
        for base_slug, spec in HERO_SPECS.items():
            rig_id = f"{scfg['prefix']}{base_slug}"
            rigs.append({
                "kind": "hero", "group": scfg["key"], "id": rig_id, "zh": spec["zh"],
                "dir": base_dir / rig_id,
                "profile": SCRIPT_DIR / "profiles" / f"{rig_id}.json",
                "unity_subdir": "Characters/2DRig",
                "portrait_dst": CLIENT_ROOT / "Assets/Resources/World/Characters/2DRig" / f"{rig_id}_portrait.png",
                "tpl_a": tpl_human_a, "tpl_b": tpl_human_b,
                "prompt_a": prompt_humanoid_sheet_a(spec, scfg["style_prompt"]),
                "prompt_b": prompt_humanoid_sheet_b(spec, scfg["style_prompt"]),
            })

    pet_dir = image_repo / "designs/three-kingdoms-water-margin-pets-20261206"
    for pid, spec in PET_SPECS.items():
        is_wing = spec["anatomy"] == "winged"
        rigs.append({
            "kind": "pet", "group": "pets", "id": pid, "zh": spec["zh"],
            "dir": pet_dir / pid,
            "profile": SCRIPT_DIR / "pet_profiles" / f"{pid}.json",
            "unity_subdir": "Pets/2DRig",
            "portrait_dst": CLIENT_ROOT / "Assets/Resources/World/Pets/2DRig" / f"{pid}_portrait.png",
            "tpl_a": tpl_wing_a if is_wing else tpl_quad_a,
            "tpl_b": tpl_wing_b if is_wing else tpl_quad_b,
            "prompt_a": prompt_winged_sheet_a(spec) if is_wing else prompt_quadruped_sheet_a(spec),
            "prompt_b": prompt_winged_sheet_b(spec) if is_wing else prompt_quadruped_sheet_b(spec),
        })

    mon_dir = image_repo / "designs/three-kingdoms-water-margin-monsters-20261206"
    d3_style = STYLE_CONFIGS[0]["style_prompt"]
    for mid, spec in MONSTER_SPECS.items():
        rigs.append({
            "kind": "monster", "group": "monsters", "id": mid, "zh": spec["zh"],
            "dir": mon_dir / mid,
            "profile": SCRIPT_DIR / "monster_profiles" / f"{mid}.json",
            "unity_subdir": "Monsters/2DRig",
            "portrait_dst": CLIENT_ROOT / "Assets/Resources/World/Monsters/2DRig" / f"{mid}_portrait.png",
            "tpl_a": tpl_human_a, "tpl_b": tpl_human_b,
            "prompt_a": prompt_humanoid_sheet_a(spec, d3_style),
            "prompt_b": prompt_humanoid_sheet_b(spec, d3_style),
        })
    return rigs


def run_stage_sheets(image_repo: Path, workers: int, only: set[str] | None) -> None:
    rigs = [r for r in _enumerate_all_rigs(image_repo)
            if not only or r["id"] in only or r["group"] in only or r["kind"] in only]
    log(f"=== Stage 2 (Sheet A + B): {len(rigs)} rigs ({len(rigs)*2} sheets), workers={workers} ===")

    def _work(r):
        master = r["dir"] / "master.png"
        if not master.is_file():
            raise FileNotFoundError(f"Missing master.png for {r['id']}: {master}")
        sheets_dir = r["dir"] / "sheets"
        sheet_a = sheets_dir / "sheet_a_core_parts.png"
        sheet_b = sheets_dir / "sheet_b_limbs_weapons.png"

        if not is_valid_done(sheet_a):
            call_openai_image(r["prompt_a"], [r["tpl_a"], master], sheet_a, size="1536x1024")

        if not is_valid_done(sheet_b):
            call_openai_image(r["prompt_b"], [r["tpl_b"], master, sheet_a], sheet_b, size="1536x1024")
        return r["id"]

    errors = []
    with ThreadPoolExecutor(max_workers=workers) as ex:
        futs = {ex.submit(_work, r): r["id"] for r in rigs}
        for f in as_completed(futs):
            try:
                f.result()
            except Exception as e:
                errors.append((futs[f], str(e)))
                log(f"  [ERROR] {futs[f]}: {e}")
    log(f"Stage 2 complete (errors={len(errors)})")
    if errors:
        raise RuntimeError(f"Stage 2 had {len(errors)} error(s): {errors[:5]}")


def run_stage_pack(image_repo: Path, only: set[str] | None) -> None:
    rigs = [r for r in _enumerate_all_rigs(image_repo)
            if not only or r["id"] in only or r["group"] in only or r["kind"] in only]
    tianyong_bg = CLIENT_ROOT / "Docs/VerificationEvidence/world-hud-20261022/00-closed_1920x1080.png"
    battle_bg = CLIENT_ROOT.parent / "docs/assets/battle-formation-preview.jpg"
    if not tianyong_bg.is_file():
        tianyong_bg = None
    if not battle_bg.is_file():
        battle_bg = None

    log(f"=== Stage 3 (Pack + Unity Sync): {len(rigs)} rigs ===")
    summaries = []
    for r in rigs:
        sheet_a = r["dir"] / "sheets/sheet_a_core_parts.png"
        sheet_b = r["dir"] / "sheets/sheet_b_limbs_weapons.png"
        if not sheet_a.is_file() or not sheet_b.is_file():
            log(f"  [SKIP] missing sheets for {r['id']}")
            continue
        summary = rig_builder.build_rig_package(
            source_root=None,
            sheet_a=sheet_a,
            sheet_b=sheet_b,
            output_dir=r["dir"],
            unity_project_root=CLIENT_ROOT,
            profile_path=r["profile"],
            tianyong_bg=tianyong_bg if r["kind"] == "hero" else None,
            battle_bg=battle_bg,
            unity_art_subdir=r["unity_subdir"],
        )
        # Sync 1024x1024 portrait + .meta to Resources/World/{Characters,Pets,Monsters}/2DRig/
        src_port = r["dir"] / "portrait_1024.png"
        if src_port.is_file():
            dst_port = r["portrait_dst"]
            dst_port.parent.mkdir(parents=True, exist_ok=True)
            rig_builder.write_unity_meta(dst_port.parent, CLIENT_ROOT, is_sprite=False)
            shutil.copy2(src_port, dst_port)
            rig_builder.write_unity_meta(dst_port, CLIENT_ROOT, is_sprite=True, pivot=(0.5, 0.5), ppu=100.0)
        summaries.append({**summary, "kind": r["kind"], "group": r["group"], "zh": r["zh"]})
        log(f"  [PACKED] {r['id']} -> parts={summary['partCount']} clips={summary['clips30fps']} psb={summary['psbBytes']}B")

    # Build QA assembled contact sheets per group
    qa_dir = image_repo / "designs/three-kingdoms-water-margin-wave3-qa-20261206"
    by_group: dict[str, list[tuple[str, Path]]] = {}
    for r in _enumerate_all_rigs(image_repo):
        by_group.setdefault(r["group"], []).append((f"{r['id']} ({r['zh']})", r["dir"] / "previews/assembled_neutral.png"))
    for grp, items in by_group.items():
        build_contact_sheet(items, qa_dir / f"stage3_assembled_{grp}.png", cols=4)

    # Collect full provenance ledger from all .generation.json files
    provenance = []
    scan_dirs = [image_repo / "designs" / sc["dir_name"] for sc in STYLE_CONFIGS] + [
        image_repo / "designs/three-kingdoms-water-margin-pets-20261206",
        image_repo / "designs/three-kingdoms-water-margin-monsters-20261206",
        image_repo / "designs/three-kingdoms-water-margin-npcs-20261206",
    ]
    wave3_prefixes = tuple(
        [f"w3_", "17_", "18_", "19_", "20_", "21_", "22_", "23_", "24_",
         "jq_17_", "jq_18_", "jq_19_", "jq_20_", "jq_21_", "jq_22_", "jq_23_", "jq_24_",
         "cg_17_", "cg_18_", "cg_19_", "cg_20_", "cg_21_", "cg_22_", "cg_23_", "cg_24_",
         "wxq_17_", "wxq_18_", "wxq_19_", "wxq_20_", "wxq_21_", "wxq_22_", "wxq_23_", "wxq_24_",
         "43-", "44-", "45-", "46-", "47-", "48-", "49-", "50-", "m0"]
    )
    seen = set()
    for sd in scan_dirs:
        if not sd.is_dir():
            continue
        for gj in sorted(sd.rglob("*.generation.json")):
            rel = gj.relative_to(image_repo).as_posix()
            parts = gj.relative_to(sd).parts
            if not any(part.startswith(wave3_prefixes) for part in parts):
                continue
            if rel in seen:
                continue
            seen.add(rel)
            try:
                data = json.loads(gj.read_text(encoding="utf-8-sig"))
            except Exception:
                data = {}
            png_path = Path(str(gj).removesuffix(".generation.json"))
            sha16 = hashlib.sha256(png_path.read_bytes()).hexdigest()[:16] if png_path.is_file() else ""
            provenance.append({
                "png": png_path.relative_to(image_repo).as_posix() if png_path.is_file() else "",
                "receipt": rel,
                "sha256_16": sha16,
                "model": data.get("model", "gpt-image-2.6-sunburst"),
                "quality": data.get("quality", "max"),
                "key_slot": data.get("key_slot", 1),
                "key_masked": data.get("key_masked", ""),
                "references": data.get("references", []),
            })

    qa_dir.mkdir(parents=True, exist_ok=True)
    (qa_dir / "wave3_pack_summary.json").write_text(
        json.dumps({"packedCount": len(summaries), "items": summaries, "provenanceCount": len(provenance), "provenance": provenance},
                   ensure_ascii=False, indent=2) + "\n", encoding="utf-8"
    )
    log(f"Stage 3 complete: packed={len(summaries)}, provenance_receipts={len(provenance)}, QA sheets in {qa_dir}")


def prompt_npc_pair(left_id: str, right_id: str) -> str:
    l = NPC_SPECS[left_id]
    r = NPC_SPECS[right_id]
    return (
        "2D isometric RPG town NPC sprite sheet with TWO distinct full-body standing chibi town NPCs side-by-side "
        "on a 100% pure transparent RGBA background (wide empty transparent gap in the center between them, "
        "NO ground, NO cast shadow, NO text, NO Chinese characters, NO letters, NO borders, NO frames). "
        "CRITICAL CAMERA PERSPECTIVE LOCK (MATCH REFERENCE IMAGE 1 EXACTLY): 2.5D isometric oblique top-down "
        "angle (~24 degrees downward camera tilt) looking slightly down at the top of the head/hair bun, the top "
        "plane of the shoulders, and the upper surfaces of BOTH boots, with feet planted naturally in a staggered "
        "3/4 front-right SE ground stance (STRICTLY FORBIDDEN: flat 0-degree eye-level side-scroller view!). "
        "ART STYLE (MATCH REFERENCE IMAGE 2): crisp high-definition 2.2-head-tall Chinese guofeng Q-chibi, razor-sharp "
        "dark warm-brown thin ink lineart, clean bright upper-left daylight cel-shading, ZERO creamy blur, ZERO "
        "Taoist motifs, ZERO text on flags/scrolls/props. "
        f"LEFT NPC: {l['desc']}. "
        f"RIGHT NPC: {r['desc']}. "
        "Both stand comfortably in grounded town idle poses matching the exact 24-degree downward oblique camera perspective."
    )


def run_stage_npcs(image_repo: Path, workers: int, only: set[str] | None) -> None:
    persp_ref = CLIENT_ROOT / "Assets/Resources/World/Tianyong/Npcs/Sprites/01-yang-biaotou.png"
    style_ref = image_repo / STYLE_CONFIGS[0]["anchor_rel"]
    npc_dir = image_repo / "designs/three-kingdoms-water-margin-npcs-20261206"
    unity_npc_sprites = CLIENT_ROOT / "Assets/Resources/World/Tianyong/Npcs/Sprites"

    tasks = []
    for pair_slug, l_id, r_id in NPC_PAIRS:
        if only and l_id not in only and r_id not in only and "npcs" not in only:
            continue
        pair_out = npc_dir / "_masters" / f"{pair_slug}.png"
        tasks.append((pair_slug, prompt_npc_pair(l_id, r_id), [persp_ref, style_ref], pair_out, l_id, r_id))

    log(f"=== Stage NPCs: {len(tasks)} pair tasks (12 city NPCs), workers={workers} ===")

    def _work(item):
        pair_slug, prompt, refs, pair_out, l_id, r_id = item
        call_openai_image(prompt, refs, pair_out, size="1536x1024")
        l_out = npc_dir / f"{l_id}.png"
        r_out = npc_dir / f"{r_id}.png"
        split_pair_master(pair_out, l_out, r_out)
        # Sync directly into Unity Tianyong/Npcs/Sprites with .meta
        unity_npc_sprites.mkdir(parents=True, exist_ok=True)
        for nid, src in ((l_id, l_out), (r_id, r_out)):
            dst = unity_npc_sprites / f"{nid}.png"
            shutil.copy2(src, dst)
            rig_builder.write_unity_meta(dst, CLIENT_ROOT, is_sprite=False)
        return pair_slug

    errors = []
    with ThreadPoolExecutor(max_workers=workers) as ex:
        futs = {ex.submit(_work, t): t[0] for t in tasks}
        for f in as_completed(futs):
            try:
                f.result()
            except Exception as e:
                errors.append((futs[f], str(e)))
                log(f"  [ERROR] {futs[f]}: {e}")

    qa_dir = image_repo / "designs/three-kingdoms-water-margin-wave3-qa-20261206"
    items = [(f"{nid} ({NPC_SPECS[nid]['zh']})", npc_dir / f"{nid}.png") for nid in NPC_SPECS]
    build_contact_sheet(items, qa_dir / "stage_npcs_12.png", cols=4)

    # Composite NPCs directly onto Tianyong City screenshot to visually verify 2.5D ~24 deg perspective!
    tianyong_bg = CLIENT_ROOT / "Docs/VerificationEvidence/world-hud-20261022/00-closed_1920x1080.png"
    if tianyong_bg.is_file():
        bg = Image.open(tianyong_bg).convert("RGBA")
        # Place 6 NPCs along two perspective rows in the plaza with warm contact shadows
        placements = [
            ("21-tk-huatuo", 430, 620), ("22-tk-caiwenji", 610, 610), ("23-tk-daqiao", 790, 625),
            ("24-tk-xiaoqiao", 970, 620), ("25-tk-simahui", 1150, 615), ("26-tk-huangyueying", 1330, 625),
            ("27-wm-chaijin", 490, 810), ("28-wm-sunerniang", 670, 815), ("29-wm-andaoquan", 850, 820),
            ("30-wm-daizong", 1030, 815), ("31-wm-peixuan", 1210, 810), ("32-wm-tanglong", 1390, 820),
        ]
        for nid, cx, foot_y in placements:
            p = npc_dir / f"{nid}.png"
            if not p.is_file():
                continue
            im = Image.open(p).convert("RGBA")
            scale = 175.0 / max(1, im.height)
            nw, nh = max(1, int(round(im.width * scale))), max(1, int(round(im.height * scale)))
            im = im.resize((nw, nh), Image.Resampling.LANCZOS)
            sh = Image.new("RGBA", (110, 38), (0, 0, 0, 0))
            ImageDraw.Draw(sh).ellipse([4, 4, 106, 34], fill=(42, 30, 20, 120))
            bg.alpha_composite(sh, dest=(cx - 55, foot_y - 18))
            bg.alpha_composite(im, dest=(cx - nw // 2, foot_y - nh + 8))
        bg.save(qa_dir / "stage_npcs_tianyong_perspective_check.png", format="PNG", optimize=True)

    log(f"Stage NPCs complete: {len(NPC_SPECS)} NPCs synced to Tianyong/Npcs/Sprites (errors={len(errors)})")
    if errors:
        raise RuntimeError(f"Stage NPCs had {len(errors)} error(s): {errors[:3]}")


def main() -> None:
    parser = argparse.ArgumentParser(description="Wave 3 Three Kingdoms & Water Margin art + 2DRig pipeline")
    parser.add_argument("--stage", required=True, choices=["masters", "sheets", "pack", "npcs"])
    parser.add_argument("--image-repo", default=str(DEFAULT_IMAGE_REPO))
    parser.add_argument("--workers", type=int, default=4)
    parser.add_argument("--only", default="", help="Comma-separated ids or groups (s1_d3,s2_jq,s3_cg,s4_wxq,pets,monsters,npcs)")
    args = parser.parse_args()

    image_repo = Path(args.image_repo).resolve()
    only = {x.strip() for x in args.only.split(",") if x.strip()} or None

    if args.stage == "masters":
        run_stage_masters(image_repo, args.workers, only)
    elif args.stage == "sheets":
        run_stage_sheets(image_repo, args.workers, only)
    elif args.stage == "pack":
        run_stage_pack(image_repo, only)
    elif args.stage == "npcs":
        run_stage_npcs(image_repo, args.workers, only)


if __name__ == "__main__":
    main()
