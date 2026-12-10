#!/usr/bin/env python3
"""Resumable P3 Style 6 (pb_, Painterly Storybook) & Style 5 (sp_, Soft Pastel) Ecosystem 2D Rig & NPC Pipeline.

Scope:
  - Style 6 (pb_): 8 Pets (5-action 30fps) + 8 Monsters/Bosses (5-action 30fps) + 6 Rideable Mounts (idle/run 30fps, empty saddle) + 8 Tianyong 2.5D NPCs
  - Style 5 (sp_): 8 Pets (5-action 30fps) + 8 Monsters/Bosses (5-action 30fps) + 8 Tianyong 2.5D NPCs
Total: 38 2DRigs (16 pets + 16 monsters + 6 mounts) + 16 Tianyong 2.5D NPCs = 54 new assets.

Stages:
  --stage profiles : Generate all 38 rig profile JSONs
  --stage masters  : Generate paired masters + split + 1024x1024 portraits + QA contact sheets
  --stage sheets   : Generate Sheet A + Sheet B (3x2 transparent) for all 38 rigs
  --stage pack     : Slice parts, pack PSB/blueprint/30fps GIFs, SLIVERS=0 scan, sync Unity Art & Resources portraits
  --stage npcs     : Generate 16 Tianyong 2.5D ~24 deg NPCs (8 Style 6 + 8 Style 5), sync to Tianyong/Npcs/Sprites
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
from PIL import Image, ImageDraw

SCRIPT_DIR = Path(__file__).resolve().parent
PROFILES_DIR = SCRIPT_DIR / "profiles"
PET_PROFILES_DIR = SCRIPT_DIR / "pet_profiles"
MONSTER_PROFILES_DIR = SCRIPT_DIR / "monster_profiles"
MOUNT_PROFILES_DIR = SCRIPT_DIR / "mount_profiles"

sys.path.insert(0, str(SCRIPT_DIR))
import build_2d_rig_assets as rig_builder  # noqa: E402
import generate_style5_mount_profiles as mount_prof  # noqa: E402
import run_style5_mounts_pipeline as s5m  # noqa: E402
import run_style6_art_pipeline as s6  # noqa: E402
import run_wave3_art_pipeline as w3  # noqa: E402

CLIENT_ROOT = w3.CLIENT_ROOT
DEFAULT_IMAGE_REPO = w3.DEFAULT_IMAGE_REPO

STYLE6_ECO_DIR = "style6-ecosystem-2d-rig-20261209"
STYLE5_ECO_DIR = "style5-ecosystem-2d-rig-20261209"
QA_DIR_NAME = "p3-style5-style6-ecosystem-qa-20261209"

STYLE6_DESC = (
    "exquisite richly-painted Chinese fairytale storybook thick-paint gouache Q-chibi RPG asset matching the EXACT "
    "painterly brush texture, warm sunlit highlight filaments, luminous jewel-clear illustrated eyes, plush tactile "
    "matte impasto fur/silk/gold-embroidery brushwork, and soft blended warm-umber contours of the Reference Image "
    "(STRICTLY NO harsh black comic ink lines, NO flat anime cel-shading, NO plastic sheen, NO neon bloom, NO ground, NO shadow, NO text)"
)

STYLE5_DESC = (
    "warm cozy hand-painted Chinese gouache and soft pastel storybook Q-chibi RPG asset matching the EXACT velvety "
    "matte watercolor-gouache shading, soft muted terracotta/celadon-sage/warm-parchment/antique-gold palette, warm "
    "espresso-brown hand-inked thin outlines, and luminous gentle amber-brown eyes of the Reference Image "
    "(STRICTLY NO neon saturation, NO plastic shine, NO thick black cartoon outlines, NO ground, NO shadow, NO text)"
)

# ── Style 6 Pets (8) ──────────────────────────────────────────────────────────────────────────────

S6_PETS = {
    "pb_pet_01_jade_fox": {
        "zh": "绘本·青玉小灵狐", "anatomy": "quadruped", "tail_h": 285,
        "desc": "adorable plump painterly storybook snowy-cream and pale-celadon baby spirit fox with big fluffy celadon-tipped tail, warm olive-amber jewel eyes, antique-gold jade blossom collar with crimson tassel, floating celadon cloud-fox medallion",
        "head_detail": "snow-cream chibi fox head with plush celadon-tipped ears, warm olive-amber eyes, tiny antique-gold leaf forehead mark",
        "tail": "huge plush fluffy snow-cream and pale-celadon wavy storybook fox tail",
        "torso_body": "plump snow-cream painterly chibi fox torso wearing celadon-jade gold-embroidered silk saddle cloth (STRICTLY NO LEGS)",
        "collar_ornament": "celadon-sage and antique-gold silk collar with round jade bead and crimson tassel",
        "prop_cast_seal": "painterly antique-gold and pale-celadon cloud-fox spirit medallion",
        "leg_desc": "plush snow-cream painterly chibi fox paw leg with soft celadon-grey ankle tuft",
        "head_crest": "delicate antique-gold cloud and jade-pearl ear blossom ornament",
        "saddle_charm": "mini embroidered celadon silk pouch charm with crimson tassel",
    },
    "pb_pet_02_ink_panda": {
        "zh": "绘本·墨竹小熊猫", "anatomy": "quadruped", "tail_h": 195,
        "desc": "adorable chubby painterly storybook cream-white and warm charcoal-ink baby bamboo panda with fluffy round ears, sparkling warm chestnut eyes, sage-green bamboo-embroidered silk bib collar with wooden scroll charm, cute round puffy panda tail, floating bamboo-leaf jade medallion",
        "head_detail": "chubby cream-and-charcoal painterly chibi baby panda head with fluffy dark ears, warm chestnut jewel eyes and tiny bamboo leaf behind ear",
        "tail": "cute round fluffy cream-white painterly baby panda puff tail",
        "torso_body": "plump round painterly baby panda torso wearing sage-green and antique-gold bamboo silk waistcoat (STRICTLY NO LEGS)",
        "collar_ornament": "sage-green silk collar scarf with antique-gold cloud clasp and mini jade bamboo bead",
        "prop_cast_seal": "painterly antique-gold and emerald-bamboo leaf ring medallion",
        "leg_desc": "chubby warm-charcoal painterly chibi panda paw leg with cream pad accent",
        "head_crest": "fresh painted emerald bamboo sprig with tiny gold bell",
        "saddle_charm": "mini rolled parchment scroll charm tied with crimson cord",
    },
    "pb_pet_03_cloud_deer": {
        "zh": "绘本·青云小瑞鹿", "anatomy": "quadruped", "tail_h": 220,
        "desc": "adorable graceful painterly storybook warm-fawn and ivory dappled baby auspicious cloud deer with budding gilded wooden antlers adorned with tiny white blossoms, big warm hazel eyes, celadon-and-gold brocade saddle blanket, fluffy cream fawn tail, floating gilded auspicious antler cloud medallion",
        "head_detail": "gentle warm-fawn painterly chibi baby deer head with tiny gilded antlers, white blossom buds and luminous hazel eyes",
        "tail": "cute fluffy warm-fawn and snow-cream upturned chibi deer tail",
        "torso_body": "plump dappled warm-fawn chibi deer torso wearing celadon-and-gold cloud brocade back blanket (STRICTLY NO LEGS)",
        "collar_ornament": "celadon silk collar garland with antique-gold bell and cream blossom tassel",
        "prop_cast_seal": "painterly antique-gold and celadon cloud-deer medallion",
        "leg_desc": "slender dappled warm-fawn chibi deer leg with dark chestnut hoof",
        "head_crest": "delicate budding gilded fawn antlers with tiny white peach blossoms",
        "saddle_charm": "mini celadon-and-gold cloud tassel pendant",
    },
    "pb_pet_04_plum_crane": {
        "zh": "绘本·红梅小仙鹤", "anatomy": "winged",
        "desc": "adorable plump painterly storybook warm-ivory chibi baby auspicious crane with soft cinnabar-red crown tuft and ink-slate primary wingtip feathers, warm amber eyes, wearing a crimson plum-blossom embroidered silk neck bow, spreadable ivory-and-slate feathered wings, layered fan tail, floating plum-blossom gold medallion",
        "head_detail": "plump warm-ivory painterly chibi baby crane head with soft cinnabar crown spot, gentle amber eyes and ochre beak",
        "tail_plume": "layered painterly warm-ivory and ink-slate scalloped baby crane tail feathers",
        "torso_body": "plump round warm-ivory painterly baby crane torso with subtle gold belly sash (STRICTLY NO WINGS, NO LEGS)",
        "collar_ruff": "soft cinnabar-crimson and antique-gold silk plum-blossom neck bow with jade bead",
        "prop_cast_seal": "painterly cinnabar plum-blossom and antique-gold cloud medallion",
        "wing_near": "near-side plush warm-ivory spread crane wing tipped with ink-slate feathers",
        "wing_far": "far-side plush warm-ivory spread crane wing tipped with ink-slate feathers",
        "head_comb": "delicate cinnabar plum-blossom and gold feather crest ornament",
        "leg_desc": "slender cute warm-ochre painterly chibi crane talon leg with red cord anklet",
        "tail_ribbon": "fluttering cinnabar and ivory silk plum-blossom tail streamer",
    },
    "pb_pet_05_lotus_carp": {
        "zh": "绘本·荷露金锦鲤", "anatomy": "serpent",
        "desc": "adorable plump painterly storybook vermilion-coral, ivory and matte antique-gold baby auspicious lotus koi floating above soft celadon ink-wash water waves, sparkling olive-gold eyes, cute tiny gold whiskers, blooming blush lotus crown, lacy coral-gold fan tail, floating gilded lotus water-drop medallion",
        "head_detail": "chubby vermilion-coral and ivory painterly chibi koi head with sparkling warm eyes, smiling mouth and antique-gold whiskers",
        "tail_tip": "wide lacy translucent coral-red and antique-gold fan-shaped koi tail fin",
        "coil_upper": "plump vermilion-and-ivory gilded-scale koi front torso curving gracefully (NO head)",
        "coil_lower": "curving vermilion-and-cream scaled koi lower body tapering toward tail",
        "prop_cast_seal": "painterly gilded lotus petal and celadon water-drop medallion",
        "cloud_base": "soft painterly celadon-blue and cream swirling ink-wash water wave cushion",
        "collar_ribbon": "celadon-sage and antique-gold silk lotus collar ribbon with tiny jade pearl",
        "lotus_crown": "blooming blush-pink and antique-gold miniature lotus flower crown",
        "spirit_ribbon_left": "flowing translucent coral-gold silk-like koi pectoral fin curving left",
        "spirit_ribbon_right": "flowing translucent coral-gold silk-like koi pectoral fin curving right",
        "back_aura": "soft painterly celadon water-ripple and gold lotus halo ring",
    },
    "pb_pet_06_cinnabar_lion": {
        "zh": "绘本·朱砂瑞狮幼崽", "anatomy": "quadruped", "tail_h": 245,
        "desc": "adorable chubby painterly storybook warm-ochre ivory and cinnabar-crimson curly-maned Chinese guardian lion cub, swirling cloud-curled cinnabar mane, sparkling amber eyes, wearing a celadon-and-gold festive collar with oversized matte brass bell, curly cinnabar cloud tail, floating gilded auspicious lion-ball medallion",
        "head_detail": "chubby warm-ivory chibi guardian lion cub head framed by lush curly cinnabar-crimson cloud mane and bright amber eyes",
        "tail": "plump swirling curly cinnabar-crimson and antique-gold cloud-tufted lion tail",
        "torso_body": "plump warm-ochre ivory lion cub torso with cinnabar-and-gold embroidered brocade saddle pad (STRICTLY NO LEGS)",
        "collar_ornament": "celadon-teal silk collar with big gleaming matte antique-gold temple bell and crimson knot",
        "prop_cast_seal": "painterly antique-gold and cinnabar embroidered silk auspicious ball medallion",
        "leg_desc": "chubby warm-ochre ivory chibi lion cub paw leg with curly cinnabar ankle tuft",
        "head_crest": "mini antique-gold auspicious cloud forehead ornament with jade bead",
        "saddle_charm": "mini cinnabar silk ribbon bow with tiny golden coin bell",
    },
    "pb_pet_07_moon_rabbit": {
        "zh": "绘本·桂月玉兔灵", "anatomy": "quadruped", "tail_h": 195,
        "desc": "adorable fluffy painterly storybook snow-cream white baby moon rabbit with tall blush-lined ears decorated with golden osmanthus blossoms, warm amber-rose eyes, wearing a soft sage-celadon and gold moon-embroidered silk capelet with jade bead bow, round cotton-puff tail, floating gilded crescent osmanthus medallion",
        "head_detail": "fluffy snow-cream painterly chibi bunny head with tall blush-lined ears, golden osmanthus blossom clip and sparkling amber-rose eyes",
        "tail": "fluffy round snow-cream cotton-puff painterly rabbit tail",
        "torso_body": "plump snowy-cream chibi bunny torso wearing soft sage-celadon and antique-gold moon-cloud silk capelet (STRICTLY NO LEGS)",
        "collar_ornament": "soft apricot-gold silk bow collar with round celadon jade moon pendant",
        "prop_cast_seal": "painterly antique-gold crescent moon and white osmanthus blossom medallion",
        "leg_desc": "fluffy snow-cream painterly chibi bunny paw leg with tiny gold-trimmed silk anklet",
        "head_crest": "sprig of golden-white blooming osmanthus blossoms with tiny jade bead",
        "saddle_charm": "mini embroidered golden moon-cake charm pouch with crimson tassel",
    },
    "pb_pet_08_pine_owl": {
        "zh": "绘本·松风书灵鸮", "anatomy": "winged",
        "desc": "adorable round painterly storybook warm-chestnut cream and pine-slate baby scholar spirit owl with cute feathery ear tufts, big luminous amber-gold eyes, wearing a tiny celadon-and-gold scholar collar with miniature scroll tassel, plush spread chestnut-spotted wings, fan tail, floating pine-and-inkstone medallion",
        "head_detail": "round warm-chestnut and cream painterly chibi owl head with fluffy ear tufts, big warm amber-gold eyes and cute beak",
        "tail_plume": "layered warm-chestnut and cream-spotted painterly owl fan tail feathers",
        "torso_body": "round chubby cream-chested warm-chestnut owl torso with celadon brocade scholar sash (STRICTLY NO WINGS, NO LEGS)",
        "collar_ruff": "pine-celadon and antique-gold scholar ribbon collar with tiny jade clasp",
        "prop_cast_seal": "painterly antique-gold pine-needle and ink-scroll medallion",
        "wing_near": "near-side plush warm-chestnut and cream-dappled spread owl wing",
        "wing_far": "far-side plush warm-chestnut and cream-dappled spread owl wing",
        "head_comb": "tiny scholar cap ornament with celadon jade pin and pine sprig",
        "leg_desc": "cute small warm-ochre feathered chibi owl talon leg",
        "tail_ribbon": "delicate celadon and cream silk scholar bookmark tassel ribbon",
    },
}

# ── Style 6 Monsters / Bosses (8) ─────────────────────────────────────────────────────────────────

S6_MONSTERS = {
    "pb_m01_ink_sprite": {
        "zh": "绘本·墨潭小妖", "anatomy": "biped",
        "weapons": ["weapon_ink_brush_club", "prop_ink_drop_seal"], "weapon_tuning": (360, -56.0, [0.50, 0.28]),
        "desc": "mischievous adorable painterly storybook charcoal-ink and celadon-mist water-ink sprite rival with wispy ink-cloud hair, glowing amber-jade eyes, patchy parchment-and-indigo ragged tunic, wielding an oversized dripping calligraphic brush staff, floating ink-splash jade medallion",
        "hair_back": "wispy swirling charcoal-ink and pale-celadon mist back hair locks",
        "cape_scarf": "tattered indigo-ink and parchment paper-scroll shoulder wrap",
        "torso": "SLEEVELESS indigo-ink and warm-parchment ragged sprite tunic bodice with braided cord belt (NO sleeves)",
        "skirt_front": "layered torn indigo-ink and parchment painted-wave front skirt flaps",
        "skirt_back": "swirling charcoal-ink wash mist back tail cloak",
        "arm_front": "front right charcoal-tinted sleeve with ink-stained cream cuff and empty gripping hand",
        "arm_back": "back left charcoal-tinted sleeve with ink-stained cream cuff and mischievous open hand",
        "leg_front": "front right indigo cloth-wrapped leg with rustic cloth shoe",
        "leg_back": "back left indigo cloth-wrapped leg with rustic cloth shoe",
        "weapon": "oversized gnarled wooden ink-stained calligraphy brush staff with bamboo collar (upright)",
        "prop": "floating swirling charcoal-ink and celadon jade splash medallion",
    },
    "pb_m02_moss_golem": {
        "zh": "绘本·青苔古石灵", "anatomy": "biped",
        "weapons": ["weapon_moss_stone_hammer", "prop_moss_jade_seal"], "weapon_tuning": (340, -50.0, [0.50, 0.28]),
        "desc": "chunky charming painterly storybook carved warm-grey garden-stone spirit golem covered in velvety moss, tiny white wildflowers and antique-gold temple carvings, glowing warm-jade eyes, sturdy mossy stone limbs, wielding a carved mossy lantern-stone hammer, floating antique-gold mossy stone rune medallion",
        "hair_back": "weathered warm-grey carved rear stone ridge with plush emerald moss and white buds",
        "cape_scarf": "carved mossy temple-stone shoulder slabs bound with braided hemp vine",
        "torso": "SLEEVELESS chunky warm-grey carved stone torso inlaid with glowing pale-jade cloud seal and velvety moss (NO arms)",
        "skirt_front": "carved hanging temple-stone waist plates draped in moss and vines",
        "skirt_back": "heavy mossy warm-grey rear waist stone slab",
        "arm_front": "front right chunky faceted warm-grey mossy stone arm with antique-gold wrist band and empty stone fist",
        "arm_back": "back left chunky faceted warm-grey mossy stone arm with antique-gold wrist band and empty stone fist",
        "leg_front": "front right stout mossy carved stone leg and heavy stone foot",
        "leg_back": "back left stout mossy carved stone leg and heavy stone foot",
        "weapon": "carved mossy stone temple-lantern hammer bound with bronze bands (upright)",
        "prop": "floating mossy carved temple-stone medallion inlaid with glowing pale-jade swirl",
    },
    "pb_m03_bamboo_bandit": {
        "zh": "绘本·竹林山贼头目", "anatomy": "biped",
        "weapons": ["weapon_bamboo_ring_saber", "prop_bamboo_bandit_badge"], "weapon_tuning": (380, -58.0, [0.50, 0.26]),
        "desc": "theatrical playful painterly storybook bamboo-forest bandit chief with wide woven conical bamboo hat pushed slightly back over messy chestnut hair, bold brows and cheeky grin, olive-green and russet-brown patched leather-cloth martial jacket, wielding a broad iron ring-backed saber, floating bronze-and-bamboo bandit token",
        "hair_back": "messy chestnut back hair beneath rim of woven bamboo hat with russet chin cord",
        "cape_scarf": "weathered russet-brown straw-and-cloth bandit rain-cloak shoulder capelet",
        "torso": "SLEEVELESS olive-green and warm-chestnut leather patched bandit vest with thick braided rope sash (NO sleeves)",
        "skirt_front": "layered olive-green and brown leather front waist flaps with bronze rings",
        "skirt_back": "weathered russet-brown cloth back bandit coat tail",
        "arm_front": "front right rolled parchment-and-olive sleeve with leather bracer and empty gripping hand",
        "arm_back": "back left rolled parchment-and-olive sleeve with leather bracer and clenched fist",
        "leg_front": "front right dark-umber trouser leg with wrapped straw gaiter and sturdy boot",
        "leg_back": "back left dark-umber trouser leg with wrapped straw gaiter and sturdy boot",
        "weapon": "broad curved iron ring-backed bamboo-forest bandit saber with wrapped leather grip (upright)",
        "prop": "floating carved bamboo-and-bronze mountain bandit crest token with red tassel",
    },
    "pb_m04_lantern_wisp": {
        "zh": "绘本·古道提灯怪", "anatomy": "biped",
        "weapons": ["weapon_ancient_paper_lantern", "prop_ember_wisp_seal"], "weapon_tuning": (350, -34.0, [0.50, 0.28]),
        "desc": "whimsical painterly storybook old-road paper-lantern spirit trickster wearing a tilted vintage vermilion-and-bamboo lantern cap with warm amber glowing eyes peeking under brim, plum-indigo and ochre patchwork cloak, carrying a hooked bamboo pole hanging an ornate warm-glowing paper lantern, floating amber firefly-lantern medallion",
        "hair_back": "wispy dark-indigo back hair with dangling vermilion paper lantern tassels",
        "cape_scarf": "plum-indigo and antique-gold stitched traveler lantern-keeper shoulder mantle",
        "torso": "SLEEVELESS plum-indigo and warm-ochre patchwork robe bodice with golden bell sash (NO sleeves)",
        "skirt_front": "layered plum-indigo and muted-vermilion scalloped paper-cut front robe skirt",
        "skirt_back": "billowing dark-indigo and warm-ochre starry back robe cloak hem",
        "arm_front": "front right wide plum-indigo and gold-trimmed sleeve with empty gripping hand",
        "arm_back": "back left wide plum-indigo and gold-trimmed sleeve with mischievous open hand",
        "leg_front": "front right warm-cream trouser leg with dark-plum embroidered cloth boot",
        "leg_back": "back left warm-cream trouser leg with dark-plum embroidered cloth boot",
        "weapon": "curved bamboo pole hanging a warm glowing vermilion-and-gold vintage paper lantern (upright)",
        "prop": "floating warm amber firefly-and-lantern antique-gold filigree medallion",
    },
    "pb_m05_iron_boar": {
        "zh": "绘本·铁鬃野山猪", "anatomy": "quadruped", "tail_h": 210,
        "desc": "sturdy comedic painterly storybook dark-umber bristled iron-mane wild mountain boar with cute curved ivory tusks, fierce-cute amber eyes, bronze-studded leather war-harness saddle cloth across its plump back, curly dark tufted tail, floating bronze boar-tusk medallion",
        "head_detail": "chunky dark-umber painterly chibi wild boar head with spiky iron-grey mane crest, curved ivory tusks and fiery amber eyes",
        "tail": "short curled dark-umber boar tail tipped with iron-grey hair tuft",
        "torso_body": "plump barrel-chested dark-umber bristled wild boar torso wearing bronze-studded leather harness pad (STRICTLY NO LEGS)",
        "collar_ornament": "thick studded leather boar neck collar with antique-bronze ring bell",
        "prop_cast_seal": "painterly antique-bronze and cinnabar wild boar tusk crest medallion",
        "leg_desc": "stout dark-umber chibi wild boar leg with polished dark-slate cloven hoof",
        "head_crest": "bristled iron-grey dorsal forehead tuft with bronze ring",
        "saddle_charm": "mini studded leather saddle pouch with iron buckle",
    },
    "pb_m06_jade_serpent": {
        "zh": "绘本·翠鳞盘山蛇", "anatomy": "serpent",
        "desc": "majestic whimsical painterly storybook deep-malachite green and antique-gold scaled mountain spirit serpent coiled in three painterly tiers, warm amber eyes, carved bronze-jade crown crest, hovering above warm mossy mountain cloud mist, floating malachite serpent-scale medallion",
        "head_detail": "expressive painterly malachite-green chibi serpent head with gleaming warm-amber eyes, ornate gold-bordered cheek scales and tiny tongue",
        "tail_tip": "curling malachite-green and antique-gold scaled serpent tail tip",
        "coil_upper": "upright S-curved malachite-green scaled serpent upper torso with parchment-gold belly plates (NO head)",
        "coil_lower": "three-tier coiled malachite-green scaled serpent lower body with parchment-gold belly plates",
        "prop_cast_seal": "painterly antique-gold and malachite serpent scale orb medallion",
        "cloud_base": "swirling painterly sage-mist and mossy river-stone base swirl",
        "collar_ribbon": "flared malachite-green and antique-gold embroidered scale neck frill",
        "lotus_crown": "carved antique-gold and malachite mountain-scale crown ornament",
        "spirit_ribbon_left": "swirling painterly sage-celadon mountain mist ribbon curving left",
        "spirit_ribbon_right": "swirling painterly sage-celadon mountain mist ribbon curving right",
        "back_aura": "painterly circular swirling celadon-and-gold mountain mist ring",
    },
    "pb_m07_black_bear_boss": {
        "zh": "绘本·黑风山熊王", "anatomy": "biped",
        "weapons": ["weapon_blackwind_halberd", "prop_bear_king_seal"], "weapon_tuning": (460, -64.0, [0.50, 0.36]),
        "desc": "imposing jolly-fierce painterly storybook Black Wind Mountain Bear King Boss (黑风山熊王), round fluffy charcoal-brown bear head with rounded bear ears, golden mountain-king coronet, expressive fierce amber eyes, ornate bronze-gold and cinnabar scale general armor over plush fur chest, wielding a black-iron gilded heavy spear halberd, floating golden bear-paw war-king medallion",
        "hair_back": "thick fluffy charcoal-brown bear mane fur and crimson helmet ribbon tails",
        "cape_scarf": "ornate antique-bronze and cinnabar-red mountain-king fur-trimmed heavy shoulder pauldrons",
        "torso": "SLEEVELESS bronze-gold scale war-armor chestplate over dark bear chest fur with carved bear-head belt buckle (NO sleeves)",
        "skirt_front": "layered cinnabar-red and antique-bronze heavy scale general front waist tassets",
        "skirt_back": "billowing dark-cinnabar and gold-bordered general back war-cape",
        "arm_front": "front right burly charcoal-brown bear forearm with antique-bronze armored bracer and empty gripping paw",
        "arm_back": "back left burly charcoal-brown bear forearm with antique-bronze armored bracer and clenched paw",
        "leg_front": "front right sturdy dark-brown armored trouser leg with bronze-plated war boot",
        "leg_back": "back left sturdy dark-brown armored trouser leg with bronze-plated war boot",
        "weapon": "heavy black-iron and antique-gold mountain-king ceremonial halberd spear with crimson tassel (upright)",
        "prop": "floating carved antique-gold and cinnabar Bear King roar crest medallion",
    },
    "pb_m08_painted_scroll_boss": {
        "zh": "绘本·丹青画灵尊", "anatomy": "biped",
        "weapons": ["weapon_scroll_scepter", "prop_landscape_scroll_seal"], "weapon_tuning": (420, -56.0, [0.50, 0.34]),
        "desc": "regal enchanting painterly storybook Master of the Painted Scroll Boss (丹青画灵尊), elegant chibi sage with flowing silver-ink hair crowned by a golden cloud-scroll diadem, serene luminous jade-gold eyes, lavish mineral-malachite vermilion and parchment-gold landscape-painted ceremonial grand robe with floating painted silk ribbons, wielding a gilded jade-tipped giant scroll-roller scepter, floating miniature circular landscape painting medallion",
        "hair_back": "long flowing silver-ink painted back hair with mineral-teal and gold silk ribbons",
        "cape_scarf": "floating translucent parchment-and-malachite painted landscape silk shawl scarf",
        "torso": "SLEEVELESS mineral-malachite, warm-parchment and antique-gold mountain-painted grand ceremonial robe bodice (NO sleeves)",
        "skirt_front": "layered parchment-gold and mineral-vermilion painted landscape front grand robe panels",
        "skirt_back": "wide sweeping painted-scroll silk back cape hem with gold rollers",
        "arm_front": "front right wide parchment-and-malachite gold-trimmed ceremonial sleeve with empty graceful hand",
        "arm_back": "back left wide parchment-and-malachite gold-trimmed ceremonial sleeve with open casting hand",
        "leg_front": "front right deep-indigo silk trouser leg with antique-gold cloud-embroidered ceremonial boot",
        "leg_back": "back left deep-indigo silk trouser leg with antique-gold cloud-embroidered ceremonial boot",
        "weapon": "ornate gilded jade-roller ceremonial painting scroll scepter staff with crimson tassel (upright)",
        "prop": "floating circular gilded frame holding miniature mineral-green mountain landscape painting",
    },
}

# ── Style 6 Mounts (6, EMPTY saddles, NO rider!) ──────────────────────────────────────────────────

S6_MOUNTS = {
    "pb_mt01_cloud_pony": {
        "zh": "绘本·绘卷云白驹", "anatomy": "quadruped",
        "desc": "plump adorable painterly storybook snow-cream white chibi riding pony (EMPTY SADDLE, ZERO RIDER!) matching the pony brushwork in ref_style6_storybook_girl_full, lush fluffy warm-caramel curly mane and big tail, celadon-sage antique-gold cloud saddle blanket, sage bridle with gold quatrefoil clasp and cream tassel, golden stirrup",
        "head_detail": "adorable snow-cream painterly storybook pony head with fluffy cream curly forelock, sage bridle with gold clasp and warm amber eyes",
        "tail": "huge voluminous fluffy warm-caramel painterly storybook wavy pony tail",
        "torso_body": "plump snow-cream painterly pony torso wearing celadon-sage antique-gold cloud embroidered saddle blanket (STRICTLY NO legs, NO head, NO rider)",
        "collar_ornament": "celadon-sage and antique-gold chest collar strap with quatrefoil gold buckle and cream tassel",
        "saddle_blanket": "ornate celadon-sage and antique-gold cloud embroidered riding saddle cushion",
        "leg_desc": "plump snow-cream painterly pony leg with warm espresso-brown rounded hoof",
        "head_crest": "delicate antique-gold quatrefoil and celadon-jade bridle ornament",
        "stirrup_near": "ornate antique-gold riding stirrup hanging from celadon-sage embroidered saddle flap with tassel",
    },
    "pb_mt02_celadon_deer": {
        "zh": "绘本·青瓷九色鹿", "anatomy": "quadruped",
        "desc": "graceful plush painterly storybook snow-ivory and pale-celadon auspicious Nine-Color riding deer mount (EMPTY SADDLE, ZERO RIDER!), delicate gilded antlers with tiny coral blossoms, subtle pastel celadon-and-apricot cloud spots on flanks, terracotta-and-gold cloud riding saddle blanket, golden stirrup",
        "head_detail": "graceful snow-ivory painterly chibi auspicious deer head with gilded blossom antlers, celadon bridle and warm jewel hazel eyes",
        "tail": "fluffy snow-ivory and pale-celadon painterly tufted deer tail",
        "torso_body": "plump snow-ivory and celadon-dappled auspicious deer torso with terracotta-and-gold cloud saddle blanket (STRICTLY NO legs, NO head, NO rider)",
        "collar_ornament": "terracotta-coral and antique-gold chest collar with jade medallion and cream tassel",
        "saddle_blanket": "ornate muted-terracotta celadon and gold cloud riding saddle cushion",
        "leg_desc": "slender snow-ivory painterly deer leg with pale-celadon tuft and antique-gold hoof",
        "head_crest": "delicate gilded branch antlers decorated with tiny apricot blossoms",
        "stirrup_near": "ornate antique-gold riding stirrup hanging from terracotta-and-gold cloud flap with silk tassel",
    },
    "pb_mt03_amber_tiger": {
        "zh": "绘本·琥珀斑斓虎", "anatomy": "quadruped",
        "desc": "plump cuddly-regal painterly storybook warm honey-amber and cream striped auspicious riding tiger cub mount (EMPTY SADDLE, ZERO RIDER!), soft velvety espresso-brown tiger stripes, fluffy cream cheeks and forehead 'king' cloud mark, deep-celadon and antique-gold brocade riding saddle blanket, crimson tassel collar, golden stirrup",
        "head_detail": "plump warm honey-amber painterly chibi auspicious tiger head with velvety stripes, fluffy cream cheeks and sparkling amber eyes",
        "tail": "thick plush striped honey-amber and espresso curled painterly tiger tail",
        "torso_body": "plump honey-amber striped tiger torso wearing deep-celadon and antique-gold brocade saddle blanket (STRICTLY NO legs, NO head, NO rider)",
        "collar_ornament": "deep-celadon and crimson silk chest collar with antique-gold bell medallion",
        "saddle_blanket": "ornate deep-celadon crimson and antique-gold cloud riding saddle cushion",
        "leg_desc": "sturdy plush honey-amber striped chibi tiger paw leg with cream toes",
        "head_crest": "antique-gold auspicious cloud forehead ornament with crimson bead",
        "stirrup_near": "ornate antique-gold riding stirrup hanging from deep-celadon brocade flap with crimson tassel",
    },
    "pb_mt04_jade_qilin_mount": {
        "zh": "绘本·青玉踏云麟", "anatomy": "quadruped",
        "desc": "noble plump painterly storybook misty-celadon and snow-cream auspicious riding Qilin mount (EMPTY SADDLE, ZERO RIDER!), carved ivory antlers with gold rings, flowing blue-celadon cloud mane and billowing cloud tail, pale-jade overlapping scale flanks, antique-gold and ivory cloud riding saddle blanket, golden stirrup",
        "head_detail": "noble misty-celadon and snow-cream painterly Qilin head with ivory antlers, swirling blue-grey mane and luminous teal eyes",
        "tail": "billowing misty blue-grey and cloud-white swirling painterly Qilin cloud tail",
        "torso_body": "plump misty-celadon scale-flanked Qilin torso wearing antique-gold and ivory cloud saddle blanket (STRICTLY NO legs, NO head, NO rider)",
        "collar_ornament": "antique-gold and celadon jade chest collar with crimson Chinese knot and ivory tassel",
        "saddle_blanket": "ornate celadon-jade and antique-gold cloud embroidered riding saddle cushion",
        "leg_desc": "plush misty-celadon Qilin leg with jade-scale shin guard and cream-gold cloven hoof",
        "head_crest": "carved ivory Qilin antlers bound with antique-gold cloud rings",
        "stirrup_near": "ornate antique-gold riding stirrup hanging from pale-jade scale saddle flap with ivory tassel",
    },
    "pb_mt05_ink_crane_mount": {
        "zh": "绘本·松墨乘风鹤", "anatomy": "winged",
        "desc": "graceful plush painterly storybook warm-parchment white and pine-ink riding spirit crane mount (EMPTY SADDLE, ZERO RIDER!), velvety brushwork plumage with pine-ink primary wingtips, cinnabar crown spot, warm amber eyes, celadon-and-gold cloud riding saddle cushion tucked cleanly on its back, cinnabar silk chest bow tassel",
        "head_detail": "graceful warm-parchment painterly chibi riding crane head with cinnabar crown spot, gentle amber eyes and warm-ochre beak",
        "tail_plume": "graceful layered warm-parchment and pine-ink crane fan tail feathers",
        "torso_body": "plump warm-parchment painterly crane torso wearing celadon-and-gold cloud riding saddle cushion (STRICTLY NO wings, NO legs, NO rider)",
        "collar_ruff": "cinnabar-red and celadon silk chest bow collar with jade bead and cream tassel",
        "saddle_blanket": "ornate celadon-sage and antique-gold cloud embroidered riding saddle cushion",
        "wing_near": "near-side wide spread warm-parchment painterly crane wing tipped in pine-ink feathers",
        "wing_far": "far-side wide spread warm-parchment painterly crane wing tipped in pine-ink feathers",
        "head_comb": "delicate antique-gold and cinnabar mini cloud lotus crest",
        "leg_desc": "slender warm-ochre painterly crane leg with celadon ribbon anklet",
        "tail_ribbon": "flowing celadon-sage and cinnabar silk cloud tail streamer",
    },
    "pb_mt06_gilded_koi_mount": {
        "zh": "绘本·描金游画鲤", "anatomy": "floating_koi",
        "desc": "plump lush painterly storybook vermilion-coral, cream-ivory and rich antique-gold riding auspicious koi mount floating above celadon ink-wash waves (EMPTY SADDLE, ZERO RIDER!), sparkling olive-gold eyes, gilded whiskers, celadon-and-gold lotus riding saddle pad on its back, lacy coral-gold fins and wide fan tail",
        "head_detail": "chubby vermilion-coral cream and antique-gold painterly koi head with sparkling warm eyes and gilded whiskers",
        "tail_tip": "wide lacy translucent coral-red and antique-gold fan-shaped koi tail fin",
        "coil_upper": "plump front vermilion-coral and gold scaled painterly koi upper body (NO fins, NO rider)",
        "coil_lower": "curving vermilion-and-ivory scaled painterly koi lower body tapering to tail",
        "saddle_blanket": "ornate celadon-sage and antique-gold lotus cloud riding saddle pad",
        "cloud_base": "painterly celadon-turquoise and cream ink-wash swirling wave cloud cushion",
        "collar_ribbon": "vermilion-coral and antique-gold silk lotus collar ribbon with jade bead",
        "lotus_crown": "blooming blush-peach and antique-gold miniature lotus flower crown",
        "fin_left": "near-side flowing translucent antique-gold and coral silk-like koi pectoral fin",
        "fin_right": "far-side flowing translucent antique-gold and coral silk-like koi pectoral fin",
        "back_aura": "painterly celadon-blue and antique-gold water-ribbon swirl",
    },
}

# ── Style 5 Pets (8) ──────────────────────────────────────────────────────────────────────────────

S5_PETS = {
    "sp_pet_01_apricot_fox": {
        "zh": "古彩·杏花小赤狐", "anatomy": "quadruped", "tail_h": 280,
        "desc": "adorable warm gouache soft pastel apricot-terracotta and snow-cream baby fox companion with fluffy apricot-cream tail, big warm amber eyes, celadon silk bow collar with small antique-gold bell, tiny apricot blossom behind ear, floating apricot-blossom gold medallion",
        "head_detail": "apricot-terracotta and snow-cream soft pastel chibi fox head with warm amber eyes and tiny apricot blossom behind ear",
        "tail": "fluffy soft pastel apricot-terracotta and snow-cream wavy fox tail",
        "torso_body": "plump apricot-and-cream chibi fox torso wearing muted celadon-and-gold cloud saddle cloth (STRICTLY NO LEGS)",
        "collar_ornament": "muted celadon silk bow collar with matte antique-gold bell",
        "prop_cast_seal": "soft pastel antique-gold and apricot blossom medallion",
        "leg_desc": "dainty apricot-terracotta soft pastel chibi fox paw leg with cream paw",
        "head_crest": "tiny blooming pale-apricot flower and gold leaf ornament",
        "saddle_charm": "mini celadon-and-gold silk tassel charm",
    },
    "sp_pet_02_jade_hound": {
        "zh": "古彩·青玉小灵犬", "anatomy": "quadruped", "tail_h": 235,
        "desc": "adorable warm gouache soft pastel cream-ivory and warm-caramel spotted puppy spirit hound with floppy velvet ears, cheerful warm chestnut eyes, sage-celadon and gold cloud collar with jade ring pendant, wagging curly cream tail, floating jade-cloud paw medallion",
        "head_detail": "cheerful cream-ivory and caramel soft pastel chibi puppy head with floppy ears and bright chestnut eyes",
        "tail": "fluffy upturned cream-ivory and caramel chibi puppy tail",
        "torso_body": "plump cream-and-caramel chibi hound torso wearing sage-celadon and gold cloud back wrap (STRICTLY NO LEGS)",
        "collar_ornament": "sage-celadon silk collar with round jade ring and terracotta tassel",
        "prop_cast_seal": "soft pastel antique-gold and celadon cloud paw medallion",
        "leg_desc": "plump cream-and-caramel soft pastel chibi puppy paw leg",
        "head_crest": "mini terracotta silk forehead knot bow with tiny gold bead",
        "saddle_charm": "mini embroidered celadon fortune satchel charm",
    },
    "sp_pet_03_peach_rabbit": {
        "zh": "古彩·桃夭垂耳兔", "anatomy": "quadruped", "tail_h": 195,
        "desc": "adorable warm gouache soft pastel blush-peach and cream lop-eared baby rabbit with long velvety drooping ears tied with celadon silk ribbons, sweet warm hazel eyes, wearing a peach-blossom embroidered cream capelet, round puff tail, floating peach-blossom jade medallion",
        "head_detail": "sweet cream-and-blush soft pastel chibi lop-eared rabbit head with celadon ribbon bows and warm hazel eyes",
        "tail": "fluffy round warm-cream cotton-puff rabbit tail",
        "torso_body": "plump cream chibi rabbit torso wearing blush-peach and antique-gold blossom silk capelet (STRICTLY NO LEGS)",
        "collar_ornament": "blush-peach and celadon silk ribbon bow collar with pearl drop",
        "prop_cast_seal": "soft pastel antique-gold and blush peach-blossom medallion",
        "leg_desc": "plush warm-cream soft pastel chibi bunny paw leg",
        "head_crest": "delicate blush peach-blossom and celadon leaf hair bow",
        "saddle_charm": "mini blush silk sachet charm with gold bead",
    },
    "sp_pet_04_gilded_sparrow": {
        "zh": "古彩·金羽报喜雀", "anatomy": "winged",
        "desc": "adorable chubby warm gouache soft pastel warm-ochre, porcelain-cream and muted slate-blue auspicious magpie-sparrow baby bird with cute rosy cheeks, bright amber eyes, terracotta-gold festive ribbon collar, spread warm-ochre and slate wings, fan tail, floating gilded auspicious feather medallion",
        "head_detail": "round porcelain-cream and slate-blue soft pastel chibi auspicious bird head with rosy cheeks and warm amber eyes",
        "tail_plume": "layered slate-blue and warm-gold scalloped chibi magpie tail feathers",
        "torso_body": "plump porcelain-cream and warm-ochre chibi bird round body (STRICTLY NO WINGS, NO LEGS)",
        "collar_ruff": "muted-terracotta and antique-gold festive silk neck bow with tiny jade bell",
        "prop_cast_seal": "soft pastel antique-gold auspicious magpie-feather cloud medallion",
        "wing_near": "near-side spread soft pastel slate-blue and warm-gold tipped bird wing",
        "wing_far": "far-side spread soft pastel slate-blue and warm-gold tipped bird wing",
        "head_comb": "delicate warm-gold and coral mini blossom crest ornament",
        "leg_desc": "cute tiny warm-ochre chibi bird talon leg",
        "tail_ribbon": "fluttering terracotta and antique-gold silk streamer ribbon",
    },
    "sp_pet_05_celadon_turtle": {
        "zh": "古彩·碧波玄玉龟", "anatomy": "quadruped", "tail_h": 190,
        "desc": "adorable chubby warm gouache soft pastel celadon-jade and parchment-ivory baby spirit turtle with ornate dome shell painted in celadon-jade and matte antique-gold cloud wave patterns, sparkling jade-amber eyes, tiny golden headband ornament, cute stumpy celadon tail, floating jade wave-shell medallion",
        "head_detail": "chubby parchment-cream and celadon soft pastel chibi baby turtle head with sparkling jade-amber eyes and gold cloud mark",
        "tail": "cute short celadon-green chibi turtle tail with tiny gold wave swirl",
        "torso_body": "plump domed celadon-jade and matte antique-gold cloud-carved turtle shell torso with cream belly (STRICTLY NO LEGS)",
        "collar_ornament": "muted-coral silk cord neck collar with antique-gold cloud bead",
        "prop_cast_seal": "soft pastel celadon-jade and antique-gold water-wave medallion",
        "leg_desc": "chubby soft pastel celadon-and-cream chibi turtle flipper-foot leg with tiny gold band",
        "head_crest": "delicate antique-gold cloud forehead charm with celadon gem",
        "saddle_charm": "mini red silk fortune knot tassel attached to shell rim",
    },
    "sp_pet_06_persimmon_cat": {
        "zh": "古彩·柿橘招财猫", "anatomy": "quadruped", "tail_h": 245,
        "desc": "adorable chubby warm gouache soft pastel warm-persimmon orange and milk-cream lucky chibi cat with rosy cheeks, bright amber eyes, tiny persimmon leaf ornament on ear, crimson-and-gold brocade collar with round matte gold coin bell, fluffy striped curled tail, floating gilded persimmon-fortune medallion",
        "head_detail": "chubby persimmon-orange and milk-cream soft pastel chibi cat head with rosy cheeks, persimmon leaf clip and bright amber eyes",
        "tail": "fluffy persimmon-and-cream striped curled soft pastel cat tail",
        "torso_body": "plump persimmon-and-cream chibi cat torso wearing crimson-and-gold lucky brocade capelet (STRICTLY NO LEGS)",
        "collar_ornament": "crimson silk collar with oversized matte antique-gold fortune bell and tassel",
        "prop_cast_seal": "soft pastel antique-gold and persimmon auspicious fortune medallion",
        "leg_desc": "chubby persimmon-and-cream soft pastel chibi cat paw leg with cream sock",
        "head_crest": "cute mini orange persimmon fruit and green leaf ear charm",
        "saddle_charm": "mini crimson brocade lucky coin pouch charm",
    },
    "sp_pet_07_cloud_carp": {
        "zh": "古彩·烟波素锦鲤", "anatomy": "serpent",
        "desc": "adorable plump warm gouache soft pastel misty-celadon, warm-ivory and muted coral-gold baby cloud koi floating over pastel cream-blue mist waves, big gentle amber eyes, cute gold whiskers, celadon lotus crown, silky ivory-and-coral fan tail, floating pastel wave-jade medallion",
        "head_detail": "chubby porcelain-ivory and muted-coral soft pastel chibi koi head with gentle amber eyes and gold whiskers",
        "tail_tip": "wide silky translucent ivory-and-coral pastel fan-shaped koi tail fin",
        "coil_upper": "plump porcelain-ivory and pastel-coral scaled koi front torso (NO head)",
        "coil_lower": "curving misty-celadon and ivory scaled koi lower body tapering to tail",
        "prop_cast_seal": "soft pastel celadon-jade and antique-gold cloud-wave medallion",
        "cloud_base": "soft hand-painted pastel celadon-blue and cream mist wave cushion",
        "collar_ribbon": "muted-coral and antique-gold silk bow collar with jade drop",
        "lotus_crown": "delicate pastel-peach and gold blooming lotus crown",
        "spirit_ribbon_left": "flowing translucent pastel-ivory and gold silk koi pectoral fin curving left",
        "spirit_ribbon_right": "flowing translucent pastel-ivory and gold silk koi pectoral fin curving right",
        "back_aura": "soft pastel celadon and antique-gold circular cloud-water ribbon",
    },
    "sp_pet_08_bamboo_panda": {
        "zh": "古彩·春竹滚滚熊", "anatomy": "quadruped", "tail_h": 195,
        "desc": "adorable roly-poly warm gouache soft pastel warm-ivory and soft cocoa-charcoal baby panda with rosy cheeks, bright warm brown eyes, wearing a spring-celadon embroidered silk waistcoat with terracotta tassel, cute round puff tail, floating spring-bamboo jade medallion",
        "head_detail": "roly-poly warm-ivory and soft-cocoa pastel chibi baby panda head with rosy cheeks and bright brown eyes",
        "tail": "cute round fluffy warm-ivory baby panda puff tail",
        "torso_body": "plump roly-poly pastel baby panda torso wearing spring-celadon and antique-gold silk waistcoat (STRICTLY NO LEGS)",
        "collar_ornament": "muted-terracotta silk collar with antique-gold cloud bell",
        "prop_cast_seal": "soft pastel spring-bamboo and antique-gold cloud medallion",
        "leg_desc": "chubby soft cocoa-charcoal pastel baby panda paw leg",
        "head_crest": "tiny spring bamboo sprout and pastel blossom behind ear",
        "saddle_charm": "mini woven bamboo basket pouch charm with terracotta tassel",
    },
}

# ── Style 5 Monsters / Bosses (8) ─────────────────────────────────────────────────────────────────

S5_MONSTERS = {
    "sp_m01_clay_soldier": {
        "zh": "古彩·陶俑哨兵", "anatomy": "biped",
        "weapons": ["weapon_clay_halberd", "prop_terracotta_seal"], "weapon_tuning": (430, -62.0, [0.50, 0.34]),
        "desc": "charming comedic warm gouache soft pastel terracotta-clay chibi sentry warrior (陶俑哨兵), warm baked-terracotta skin tone with quaint painted eyebrows and earnest amber eyes, celadon-and-ochre ancient clay armor plates with antique-gold cord knots, wielding a weathered bronze-jade ceremonial spear, floating terracotta cloud medallion",
        "hair_back": "sculpted clay topknot back hair with muted-terracotta cloth ribbon",
        "cape_scarf": "muted-celadon and terracotta clay-plate ancient shoulder guards",
        "torso": "SLEEVELESS baked-terracotta and celadon-painted ancient clay armor chestplate with cord ties (NO sleeves)",
        "skirt_front": "layered celadon and warm-ochre terracotta clay front armor tassets",
        "skirt_back": "terracotta-brown and celadon painted clay back armor skirt",
        "arm_front": "front right celadon-and-terracotta clay armored sleeve with empty gripping hand",
        "arm_back": "back left celadon-and-terracotta clay armored sleeve with clenched fist",
        "leg_front": "front right warm-ochre trouser leg with clay-brown laced ancient boot",
        "leg_back": "back left warm-ochre trouser leg with clay-brown laced ancient boot",
        "weapon": "weathered bronze-and-jade ceremonial sentry spear polearm with muted red tassel (upright)",
        "prop": "floating carved terracotta-and-gold ancient sentry cloud medallion",
    },
    "sp_m02_vine_imp": {
        "zh": "古彩·藤萝小精怪", "anatomy": "biped",
        "weapons": ["weapon_vine_rattle_staff", "prop_vine_blossom_seal"], "weapon_tuning": (360, -52.0, [0.50, 0.28]),
        "desc": "playful cute warm gouache soft pastel sage-celadon forest vine sprite imp with curly leafy hair, tiny wooden twig horns, bright amber eyes, woven leaf-and-linen mountain tunic with berry beads, wielding a twisted vine rattle staff with tiny bell, floating leafy blossom medallion",
        "hair_back": "curly sage-green leafy back hair with small trailing vine curls",
        "cape_scarf": "layered pastel sage-green autumn-edged woven leaf collar capelet",
        "torso": "SLEEVELESS warm-linen and sage-green leafy tunic bodice with braided vine belt (NO sleeves)",
        "skirt_front": "layered scalloped sage-leaf and warm-linen front forest tunic skirt",
        "skirt_back": "flowing sage-leaf and curled vine back tunic tail",
        "arm_front": "front right pale-sage sprite arm with linen wrist wrap and empty gripping hand",
        "arm_back": "back left pale-sage sprite arm with linen wrist wrap and open hand",
        "leg_front": "front right linen-wrapped rustic sprite leg with mossy cloth slipper",
        "leg_back": "back left linen-wrapped rustic sprite leg with mossy cloth slipper",
        "weapon": "twisted wooden vine rattle staff decorated with tiny terracotta berries and brass bell (upright)",
        "prop": "floating soft pastel sage-leaf and pale-apricot blossom ring medallion",
    },
    "sp_m03_mountain_wolf": {
        "zh": "古彩·霜毛山狼", "anatomy": "quadruped", "tail_h": 255,
        "desc": "spirited warm gouache soft pastel silver-slate and warm-ivory frost-furred mountain wolf rival with fluffy cream neck ruff, fierce-cute warm amber eyes, muted-terracotta studded leather collar, bushy silver-and-cream wolf tail, floating silver-and-amber frost-wolf crest medallion",
        "head_detail": "spirited silver-slate and warm-ivory soft pastel chibi wolf head with pointed ears and bright warm amber eyes",
        "tail": "bushy soft pastel silver-slate and cream-tipped chibi wolf tail",
        "torso_body": "sturdy silver-slate and cream soft pastel chibi wolf torso with leather strap pad (STRICTLY NO LEGS)",
        "collar_ornament": "muted-terracotta leather collar with antique-brass ring and tiny bone charm",
        "prop_cast_seal": "soft pastel antique-gold and slate-blue mountain wolf claw medallion",
        "leg_desc": "sturdy silver-slate soft pastel chibi wolf paw leg with cream ankle fluff",
        "head_crest": "fluffy silver-slate forehead fur tuft with tiny leather bead",
        "saddle_charm": "mini weathered leather saddle buckle charm",
    },
    "sp_m04_amber_toad": {
        "zh": "古彩·金蟾山怪", "anatomy": "quadruped", "tail_h": 180,
        "desc": "comedic roly-poly warm gouache soft pastel warm-ochre amber and celadon spotted fortune mountain toad monster with puffy rosy cheeks, big mischievous golden eyes, wearing a red silk cord collar with antique copper coin, cute plump crouching hind cushion, floating antique-gold copper-coin medallion",
        "head_detail": "roly-poly warm-ochre amber and celadon soft pastel chibi fortune toad head with puffy cheeks and big golden eyes",
        "tail": "small decorative crimson-and-gold silk coin knot ribbon at rear back",
        "torso_body": "plump round warm-ochre and celadon-spotted chibi toad torso with cream belly and gold cloud mark (STRICTLY NO LEGS)",
        "collar_ornament": "crimson silk cord collar holding large gleaming antique-gold square-hole copper coin",
        "prop_cast_seal": "soft pastel antique-gold lucky copper-coin and cloud medallion",
        "leg_desc": "chubby warm-ochre and celadon soft pastel chibi toad webbed paw leg",
        "head_crest": "mini gleaming antique-gold jewel forehead ornament",
        "saddle_charm": "mini red silk money-bag pouch charm",
    },
    "sp_m05_silk_bandit": {
        "zh": "古彩·草莽红巾贼", "anatomy": "biped",
        "weapons": ["weapon_curved_bandit_dao", "prop_red_scarf_token"], "weapon_tuning": (375, -58.0, [0.50, 0.24]),
        "desc": "lively playful warm gouache soft pastel red-bandana grass-woods rogue bandit with tousled warm-brown hair, muted-cinnabar knotted headband with flowing tails, determined cheerful grin, warm-umber and parchment short martial jacket with hemp sash, wielding a broad curved iron dao saber, floating bronze bandit token",
        "hair_back": "tousled warm-brown back hair with flowing muted-cinnabar cloth headband tails",
        "cape_scarf": "muted-cinnabar knotted neckerchief scarf with leather shoulder guard",
        "torso": "SLEEVELESS warm-umber and parchment-ivory coarse martial vest with hemp rope waist sash (NO sleeves)",
        "skirt_front": "layered warm-umber cloth split front waist flap with crimson knot",
        "skirt_back": "warm-umber and cinnabar short cloth rogue back coat tail",
        "arm_front": "front right rolled parchment-and-umber sleeve with leather bracer and empty gripping hand",
        "arm_back": "back left rolled parchment-and-umber sleeve with leather bracer and clenched fist",
        "leg_front": "front right dark-umber martial trouser leg with cloth wraps and sturdy boot",
        "leg_back": "back left dark-umber martial trouser leg with cloth wraps and sturdy boot",
        "weapon": "broad curved iron rogue dao saber with antique-bronze guard and cinnabar tassel (upright)",
        "prop": "floating antique-bronze mountain-rogue medallion tied with cinnabar silk cord",
    },
    "sp_m06_river_serpent": {
        "zh": "古彩·碧水大青蛇", "anatomy": "serpent",
        "desc": "graceful lively warm gouache soft pastel celadon-teal and ivory-gold coiled river serpent monster coiled in three smooth pastel tiers, sparkling warm amber eyes, subtle coral cheek markings, hovering above soft river-mist ripples, floating celadon river-pearl medallion",
        "head_detail": "lively celadon-teal soft pastel chibi river serpent head with sparkling amber eyes, flared pastel scale cheeks and tiny tongue",
        "tail_tip": "curling tapered celadon-teal and ivory-gold scaled serpent tail tip",
        "coil_upper": "upright S-curved celadon-teal scaled serpent upper torso with cream belly plates (NO head)",
        "coil_lower": "three-tier coiled celadon-teal scaled serpent lower body with cream belly plates",
        "prop_cast_seal": "soft pastel antique-gold and celadon river-pearl wave medallion",
        "cloud_base": "soft hand-painted pastel celadon-blue river mist and smooth river pebble swirl",
        "collar_ribbon": "flared celadon-teal and antique-gold embroidered river-scale neck collar",
        "lotus_crown": "delicate antique-gold and coral river-shell forehead crest",
        "spirit_ribbon_left": "swirling translucent pastel aqua-celadon water mist wisp curving left",
        "spirit_ribbon_right": "swirling translucent pastel aqua-celadon water mist wisp curving right",
        "back_aura": "soft pastel celadon-and-gold circular river-wave ring",
    },
    "sp_m07_bronze_golem_boss": {
        "zh": "古彩·青铜镇殿傀儡", "anatomy": "biped",
        "weapons": ["weapon_bronze_temple_mace", "prop_bronze_taotie_seal"], "weapon_tuning": (395, -56.0, [0.50, 0.30]),
        "desc": "grand quaint warm gouache soft pastel oxidized patina-celadon and antique-bronze ancient temple guardian golem Boss (青铜镇殿傀儡), carved bronze taotie-mask helmet head with glowing warm-amber eyes, heavy patina-bronze armored chest inlaid with antique-gold cloud patterns, wielding a heavy bronze ceremonial flanged mace, floating antique-bronze taotie medallion",
        "hair_back": "ornate oxidized patina-bronze rear helmet crest with muted-cinnabar tassel ribbons",
        "cape_scarf": "carved patina-bronze and antique-gold ancient temple armored shoulder pauldrons",
        "torso": "SLEEVELESS heavy oxidized patina-celadon bronze chestplate engraved with antique-gold cloud motif (NO arms)",
        "skirt_front": "layered patina-bronze and antique-gold temple guardian front armor tassets",
        "skirt_back": "heavy oxidized bronze and muted-cinnabar back temple capelet",
        "arm_front": "front right chunky oxidized patina-bronze articulated golem arm with gold cuff and empty gripping fist",
        "arm_back": "back left chunky oxidized patina-bronze articulated golem arm with gold cuff and empty gripping fist",
        "leg_front": "front right sturdy patina-bronze armored leg and heavy bronze foot",
        "leg_back": "back left sturdy patina-bronze armored leg and heavy bronze foot",
        "weapon": "heavy antique-bronze and patina-jade ceremonial temple flanged mace (upright)",
        "prop": "floating circular antique-bronze engraved cloud-and-taotie guardian medallion",
    },
    "sp_m08_crimson_general_boss": {
        "zh": "古彩·赤甲山寨大王", "anatomy": "biped",
        "weapons": ["weapon_mountain_king_axe", "prop_crimson_war_seal"], "weapon_tuning": (435, -62.0, [0.50, 0.34]),
        "desc": "charismatic bold warm gouache soft pastel Crimson-Armor Mountain Fortress Boss (赤甲山寨大王), hearty bearded chibi warlord with neat dark-brown beard, fur-trimmed antique-gold war helmet with twin crimson plumes, terracotta-crimson and parchment-gold cloud scale armor, wielding a broad bronze-gold ceremonial battle axe, floating crimson-and-gold mountain war-banner medallion",
        "hair_back": "fluffy dark-brown back hair beneath helmet with fluttering muted-crimson silk plumes",
        "cape_scarf": "plush cream-fur-collared muted-crimson and antique-gold warlord shoulder cape",
        "torso": "SLEEVELESS terracotta-crimson and antique-gold scale warlord armor chestplate with carved brass belt buckle (NO sleeves)",
        "skirt_front": "layered terracotta-crimson and parchment-gold embroidered front warlord armor tassets",
        "skirt_back": "wide billowing muted-crimson and antique-gold cloud-bordered warlord back cape",
        "arm_front": "front right terracotta-and-gold armored bracer sleeve with empty gripping hand",
        "arm_back": "back left terracotta-and-gold armored bracer sleeve with clenched fist",
        "leg_front": "front right sturdy charcoal-brown trouser leg with bronze-gold armored war boot",
        "leg_back": "back left sturdy charcoal-brown trouser leg with bronze-gold armored war boot",
        "weapon": "broad ornate bronze-and-gold double-cloud ceremonial mountain-king battle axe with red tassel (upright)",
        "prop": "floating muted-crimson and antique-gold mountain-king war crest medallion",
    },
}

# ── Style 6 & Style 5 Tianyong 2.5D NPCs (8 + 8 = 16) ────────────────────────────────────────────

S6_NPCS = {
    "pb_npc_01_calligrapher": {"zh": "绘本·书画先生", "desc": "gentle scholarly painterly storybook chibi calligrapher gentleman wearing parchment-ivory and celadon-slate cloud robe, neat topknot with jade pin, holding an unrolled blank ivory scroll and ink brush (zero text on scroll)"},
    "pb_npc_02_tea_maiden": {"zh": "绘本·茶楼茗娘", "desc": "warm smiling painterly storybook chibi teahouse hostess maiden with twin braided buns and jade blossom hairpins, sage-celadon and cream floral apron dress, holding a wooden lacquer tray with celadon teapot and two cups"},
    "pb_npc_03_lantern_artisan": {"zh": "绘本·花灯巧匠", "desc": "cheerful painterly storybook chibi lantern craftsman boy with messy brown hair and red cloth headband, warm-ochre and indigo artisan coat with tool belt, holding a delicate glowing cinnabar-and-gold paper lantern"},
    "pb_npc_04_herb_elder": {"zh": "绘本·百草药翁", "desc": "kind white-bearded painterly storybook chibi elderly apothecary sage wearing a sage-green cloth cap and warm-parchment herbalist robe with dried-herb pouches, holding a carved wooden medicine basket"},
    "pb_npc_05_silk_merchant": {"zh": "绘本·锦绣绸商", "desc": "jolly prosperous painterly storybook chibi silk merchant noble with neat mustache, burgundy-and-gold silk cap, rich terracotta-gold cloud brocade coat, holding an antique wooden abacus and rolled celadon silk bolt"},
    "pb_npc_06_storyteller": {"zh": "绘本·茶馆说书人", "desc": "expressive friendly painterly storybook chibi teahouse storyteller scholar with warm grin, slate-blue scholar cap and muted-teal long gown, holding a bamboo folding fan (no text) and wooden clapper"},
    "pb_npc_07_bridge_guard": {"zh": "绘本·石桥守卫", "desc": "steadfast friendly painterly storybook chibi town bridge guard warrior in iron-slate and antique-gold light lamellar armor with crimson neck scarf, resting a wooden-shafted ceremonial halberd upright beside him"},
    "pb_npc_08_porcelain_girl": {"zh": "绘本·青瓷画坊少女", "desc": "adorable bright painterly storybook chibi porcelain studio apprentice girl with fluffy chestnut twin buns and celadon pearl ribbons, cream-and-porcelain-blue smock dress, holding a finely painted celadon-blue porcelain vase"},
}

S5_NPCS = {
    "sp_npc_01_innkeeper": {"zh": "古彩·春风客栈掌柜", "desc": "hearty smiling soft pastel gouache chibi innkeeper boss wearing a warm terracotta-brown silk cap, parchment-and-amber quilted brocade vest with money pouch, holding a celadon wine flagon"},
    "sp_npc_02_flower_girl": {"zh": "古彩·卖花阿囡", "desc": "sweet bright soft pastel gouache chibi flower-seller little girl with twin hair loops and peach blossoms, blush-peach and celadon embroidered spring dress, carrying a woven wicker basket overflowing with pastel peach and apricot flowers"},
    "sp_npc_03_blacksmith": {"zh": "古彩·古炉铁匠", "desc": "sturdy cheerful soft pastel gouache chibi master blacksmith with short tousled hair and muted-terracotta headband, rolled cream sleeves under heavy leather-and-bronze forging apron, resting a matte bronze forging hammer on shoulder"},
    "sp_npc_04_fortune_teller": {"zh": "古彩·竹林算卦翁", "desc": "serene whimsical soft pastel gouache chibi bearded scholar-storyteller elder in pale-celadon and ivory cloud robe with scholar cap, holding a bamboo strip cup and wooden folding fan (NO Taoist yin-yang, NO text)"},
    "sp_npc_05_pastry_chef": {"zh": "古彩·桂花糕点师", "desc": "plump rosy-cheeked soft pastel gouache chibi pastry chef auntie wearing a neat sage-cloth headscarf and warm-apricot floral apron over cream blouse, holding a round bamboo steamer tray of golden osmanthus rice cakes"},
    "sp_npc_06_ferryman": {"zh": "古彩·渡口老船夫", "desc": "friendly weathered soft pastel gouache chibi river ferryman wearing a woven bamboo rain-hat on his back, muted-indigo and warm-beige short traveler tunic with rope sash, holding a wooden river oar"},
    "sp_npc_07_guild_steward": {"zh": "古彩·商行管事", "desc": "poised friendly soft pastel gouache chibi merchant guild steward in neat dark-slate official cap, sage-blue and antique-gold cloud-trimmed jacket with jade belt, holding a rolled ledger scroll and gold abacus"},
    "sp_npc_08_music_lady": {"zh": "古彩·琵琶乐坊娘子", "desc": "graceful gentle soft pastel gouache chibi music-pavilion maiden with floral hairpin bun and coral silk ribbons, pastel apricot-pink and ivory embroidered fairy gown, cradling a painted wooden Chinese pipa lute"},
}


# ── Profile builders ──────────────────────────────────────────────────────────────────────────────

def _pair_list(keys: list[str], prefix: str) -> list[tuple[str, str, str]]:
    out = []
    for i in range(0, len(keys), 2):
        out.append((f"{prefix}_pair{i // 2 + 1}_{keys[i]}_{keys[i + 1]}"[:64], keys[i], keys[i + 1]))
    return out


def _build_creature_profile(rig_id: str, spec: dict, ppu: float = 114.0) -> dict:
    anat = spec["anatomy"]
    if anat == "quadruped":
        tpl = json.loads((PET_PROFILES_DIR / "27-jade-qilin.json").read_text(encoding="utf-8"))
        prof = copy.deepcopy(tpl)
        prof["characterId"] = rig_id
        prof["psbFilename"] = f"{rig_id}_rig.psb"
        prof["layout"]["pixelsPerUnit"] = ppu
        if "tail_h" in spec:
            for p in prof["layout"]["parts"]:
                if p["id"] == "tail":
                    p["targetHeight"] = spec["tail_h"]
        prof["clips"]["run"] = rig_builder.build_quadruped_run_clip([b["name"] for b in prof["layout"]["bones"]], prof["layout"])
    elif anat == "winged":
        tpl = json.loads((PET_PROFILES_DIR / "40-zodiac-rooster.json").read_text(encoding="utf-8"))
        prof = copy.deepcopy(tpl)
        prof["characterId"] = rig_id
        prof["psbFilename"] = f"{rig_id}_rig.psb"
        prof["layout"]["pixelsPerUnit"] = ppu
        prof["clips"]["run"] = rig_builder.build_bird_run_clip([b["name"] for b in prof["layout"]["bones"]], prof["layout"])
    elif anat == "serpent":
        tpl = json.loads((PET_PROFILES_DIR / "36-zodiac-snake.json").read_text(encoding="utf-8"))
        prof = copy.deepcopy(tpl)
        prof["characterId"] = rig_id
        prof["psbFilename"] = f"{rig_id}_rig.psb"
        prof["layout"]["pixelsPerUnit"] = ppu
        prof["clips"]["run"] = rig_builder.build_serpent_run_clip([b["name"] for b in prof["layout"]["bones"]], prof["layout"])
    else:  # biped
        tpl = json.loads((PROFILES_DIR / "jq_02_zhao_yun.json").read_text(encoding="utf-8"))
        prof = copy.deepcopy(tpl)
        prof["characterId"] = rig_id
        prof["psbFilename"] = f"{rig_id}_rig.psb"
        prof["layout"]["pixelsPerUnit"] = 104.0
        w_id, p_id = spec["weapons"]
        w_h, w_ang, w_piv = spec["weapon_tuning"]
        prof["weaponsCellNames"] = [w_id, p_id]
        shoulder_pauldron_rigs = {"sp_m01_clay_soldier": 158, "sp_m07_bronze_golem_boss": 175}
        for part in prof["layout"]["parts"]:
            if part["id"].startswith("weapon_"):
                part["id"] = w_id
                part["targetHeight"] = w_h
                part["restAngle"] = w_ang
                part["pivot"] = w_piv
            elif part["id"].startswith("prop_"):
                part["id"] = p_id
            elif part["id"] in ("cape_scarf", "hair_tassel") and rig_id in shoulder_pauldron_rigs:
                part["bone"] = "Bone_Spine"
                part["order"] = 55
                part["pivot"] = [0.50, 0.55]
                part["targetHeight"] = shoulder_pauldron_rigs[rig_id]
                part["offset"] = [-4.0, -90.0]
        prof["clips"]["run"] = rig_builder.build_biped_run_clip([b["name"] for b in prof["layout"]["bones"]], prof["layout"])
    assert set(prof["clips"].keys()) == {"idle", "run", "attack", "cast", "hit"}
    return prof


def _build_mount_profile(mount_id: str, spec: dict) -> dict:
    anat = spec["anatomy"]
    if anat == "quadruped":
        tpl_name, seat_parent, seat_pos, r_scale, fg_part = "21-chitu-horse.json", "Bone_Body", [468.0, 770.0], 0.84, "saddle_charm"
    elif anat == "winged":
        tpl_name, seat_parent, seat_pos, r_scale, fg_part = "40-zodiac-rooster.json", "Bone_Body", [478.0, 758.0], 0.82, "wing_near"
    else:
        tpl_name, seat_parent, seat_pos, r_scale, fg_part = "36-zodiac-snake.json", "Bone_CoilUpper", [476.0, 746.0], 0.82, "spirit_ribbon_left"
    tpl = json.loads((PET_PROFILES_DIR / tpl_name).read_text(encoding="utf-8"))
    return mount_prof._tune_mount_profile(tpl, mount_id, anat, seat_parent, seat_pos, r_scale, [0.0, 0.0], fg_part)


def run_stage_profiles(groups: set[str] | None) -> None:
    PET_PROFILES_DIR.mkdir(parents=True, exist_ok=True)
    MONSTER_PROFILES_DIR.mkdir(parents=True, exist_ok=True)
    MOUNT_PROFILES_DIR.mkdir(parents=True, exist_ok=True)
    n = 0
    if not groups or "s6_pets" in groups:
        for pid, spec in S6_PETS.items():
            (PET_PROFILES_DIR / f"{pid}.json").write_text(json.dumps(_build_creature_profile(pid, spec, 114.0), ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
            n += 1
    if not groups or "s6_monsters" in groups:
        for mid, spec in S6_MONSTERS.items():
            (MONSTER_PROFILES_DIR / f"{mid}.json").write_text(json.dumps(_build_creature_profile(mid, spec, 110.0), ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
            n += 1
    if not groups or "s6_mounts" in groups:
        for mtid, spec in S6_MOUNTS.items():
            (MOUNT_PROFILES_DIR / f"{mtid}.json").write_text(json.dumps(_build_mount_profile(mtid, spec), ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
            n += 1
    if not groups or "s5_pets" in groups:
        for pid, spec in S5_PETS.items():
            (PET_PROFILES_DIR / f"{pid}.json").write_text(json.dumps(_build_creature_profile(pid, spec, 114.0), ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
            n += 1
    if not groups or "s5_monsters" in groups:
        for mid, spec in S5_MONSTERS.items():
            (MONSTER_PROFILES_DIR / f"{mid}.json").write_text(json.dumps(_build_creature_profile(mid, spec, 110.0), ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
            n += 1
    w3.log(f"Generated {n} P3 profile JSON(s).")


# ── Prompt builders ───────────────────────────────────────────────────────────────────────────────

def _prompt_pair(kind_label: str, style_desc: str, l_desc: str, r_desc: str, no_rider: bool = False) -> str:
    extra = (
        " CRITICAL: DO NOT DRAW ANY HUMAN OR RIDER ON EITHER MOUNT! Both mounts MUST have clean EMPTY ornate saddles."
        if no_rider else ""
    )
    return (
        f"2D RPG {kind_label} concept sheet containing TWO distinct full-body subjects standing side-by-side on a "
        "100% pure transparent RGBA background (wide empty transparent gap in the center between them, NO ground, "
        "NO cast shadow, NO text, NO Chinese characters, NO border, NO frames). "
        f"ART STYLE (LOCK 100% TO REFERENCE IMAGE): {style_desc}.{extra} "
        "PERSPECTIVE LOCK: 2.5D ~24 degrees slight oblique downward camera tilt, facing 3/4 front-right SE, full body "
        "with generous empty transparent margin. "
        f"LEFT subject: {l_desc}. RIGHT subject: {r_desc}."
    )


def _prompt_creature_sheet_a(spec: dict, style_desc: str, is_mount: bool = False) -> str:
    if is_mount:
        return s5m._prompt_sheet_a(spec).replace(s5m.MOUNT_STYLE_DESC, style_desc)
    an = spec["anatomy"]
    base = (
        "2D skeletal animation modular parts sprite sheet in an EXACT 3-column x 2-row grid on a 100% pure "
        "transparent RGBA background (wide empty transparent margins between all 6 cells, NO grid lines, NO borders, "
        "NO text, NO full-body assembled figure, NO metal puppet joint rings). "
        "CRITICAL LAYOUT LOCK: Match ONLY the 3x2 grid placement, orientation, scale, and separation of Reference Image 1. "
        f"CRITICAL IDENTITY & STYLE LOCK: Preserve 100% faithfully Reference Image 2 (master). STYLE: {style_desc}. "
        "Every cell MUST contain ONLY its single isolated detached part facing 3/4 right: "
    )
    if an == "quadruped":
        return base + (
            f"Top-Left (1,1): ONLY detached {spec['head_detail']} with normal expression (NO neck/body/emblem); "
            f"Top-Center (2,1): ONLY identical detached head with cute squeezed '> <' hit expression (NO body/emblem); "
            f"Top-Right (3,1): ONLY detached {spec['tail']}; "
            f"Bottom-Left (1,2): ONLY detached {spec['torso_body']}; "
            f"Bottom-Center (2,2): ONLY detached {spec['collar_ornament']}; "
            f"Bottom-Right (3,2): ONLY detached {spec['prop_cast_seal']}."
        )
    if an == "winged":
        return base + (
            f"Top-Left (1,1): ONLY detached {spec['head_detail']} with normal expression (NO body/emblem); "
            f"Top-Center (2,1): ONLY identical detached head with cute squeezed '> <' hit expression (NO body/emblem); "
            f"Top-Right (3,1): ONLY detached {spec['tail_plume']}; "
            f"Bottom-Left (1,2): ONLY detached {spec['torso_body']}; "
            f"Bottom-Center (2,2): ONLY detached {spec['collar_ruff']}; "
            f"Bottom-Right (3,2): ONLY detached {spec['prop_cast_seal']}."
        )
    if an == "serpent":
        return base + (
            f"Top-Left (1,1): ONLY detached {spec['head_detail']} with normal expression (NO body/emblem); "
            f"Top-Center (2,1): ONLY identical detached head with squeezed '> <' hit expression (NO body/emblem); "
            f"Top-Right (3,1): ONLY detached {spec['tail_tip']}; "
            f"Bottom-Left (1,2): ONLY detached {spec['coil_upper']}; "
            f"Bottom-Center (2,2): ONLY detached {spec['coil_lower']}; "
            f"Bottom-Right (3,2): ONLY detached {spec['prop_cast_seal']}."
        )
    return base + (
        "Top-Left (1,1): ONLY detached head & headwear matching Reference Image 2 with normal expression (NO body/emblem); "
        "Top-Center (2,1): ONLY identical detached head & headwear with cute squeezed '> <' hit expression (NO body/emblem); "
        f"Top-Right (3,1): ONLY detached {spec['hair_back']} (NO face); "
        f"Bottom-Left (1,2): ONLY detached {spec['cape_scarf']}; "
        f"Bottom-Center (2,2): ONLY detached {spec['torso']} (STRICTLY SLEEVELESS, NO arms/head/legs); "
        f"Bottom-Right (3,2): ONLY detached {spec['skirt_front']} (NO legs)."
    )


def _prompt_creature_sheet_b(spec: dict, style_desc: str, is_mount: bool = False) -> str:
    if is_mount:
        return s5m._prompt_sheet_b(spec).replace(s5m.MOUNT_STYLE_DESC, style_desc)
    an = spec["anatomy"]
    base = (
        "2D skeletal animation limbs & accessories parts sprite sheet in an EXACT 3-column x 2-row grid on a 100% pure "
        "transparent RGBA background (wide empty transparent margins between all 6 cells, NO grid lines, NO borders, "
        "NO text, NO full-body figure, NO metal puppet joint rings). "
        "CRITICAL LAYOUT LOCK: Match ONLY the 3x2 grid placement, orientation, scale, and spacing of Reference Image 1. "
        f"CRITICAL IDENTITY & STYLE LOCK: Match Reference Image 2 (master) and Reference Image 3 (Sheet A) 1:1. STYLE: {style_desc}. "
        "Every cell MUST contain ONLY its single isolated detached part facing right: "
    )
    if an == "quadruped":
        return base + (
            f"Top-Left (1,1): ONLY detached near-side front {spec['leg_desc']}; "
            f"Top-Center (2,1): ONLY detached far-side front {spec['leg_desc']}; "
            f"Top-Right (3,1): ONLY detached {spec['head_crest']}; "
            f"Bottom-Left (1,2): ONLY detached near-side hind {spec['leg_desc']}; "
            f"Bottom-Center (2,2): ONLY detached far-side hind {spec['leg_desc']}; "
            f"Bottom-Right (3,2): ONLY detached {spec['saddle_charm']}."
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
    if an == "serpent":
        return base + (
            f"Top-Left (1,1): ONLY detached {spec['cloud_base']}; "
            f"Top-Center (2,1): ONLY detached {spec['collar_ribbon']}; "
            f"Top-Right (3,1): ONLY detached {spec['lotus_crown']}; "
            f"Bottom-Left (1,2): ONLY detached {spec['spirit_ribbon_left']}; "
            f"Bottom-Center (2,2): ONLY detached {spec['spirit_ribbon_right']}; "
            f"Bottom-Right (3,2): ONLY detached {spec['back_aura']}."
        )
    return base + (
        f"Top-Left (1,1): ONLY detached {spec['arm_front']} (holding nothing); "
        f"Top-Center (2,1): ONLY detached {spec['arm_back']} (holding nothing); "
        f"Top-Right (3,1): ONLY detached {spec['skirt_back']} (keep compact inside Top-Right cell); "
        f"Bottom-Left (1,2): ONLY detached {spec['leg_front']}; "
        f"Bottom-Center (2,2): ONLY detached {spec['leg_back']}; "
        f"Bottom-Right (3,2): TWO well-separated upright items side-by-side — LEFT item: {spec['weapon']}; "
        f"RIGHT item: {spec['prop']} (generous transparent gap between them)."
    )


def _prompt_npc_pair(style_desc: str, l_desc: str, r_desc: str) -> str:
    return (
        "2D isometric RPG town NPC sprite sheet with TWO distinct full-body standing chibi town NPCs side-by-side "
        "on a 100% pure transparent RGBA background (wide empty transparent gap in the center between them, NO ground, "
        "NO cast shadow, NO text, NO Chinese characters, NO letters, NO borders, NO frames). "
        "CRITICAL CAMERA PERSPECTIVE LOCK (MATCH REFERENCE IMAGE 1 EXACTLY): 2.5D isometric oblique top-down angle "
        "(~24 degrees downward camera tilt) looking slightly down at the top of the head/hat, shoulder plane, and "
        "upper surfaces of both shoes, planted in a 3/4 front-right SE ground stance. "
        f"ART STYLE (MATCH REFERENCE IMAGE 2 EXACTLY): {style_desc}. "
        f"LEFT NPC: {l_desc}. RIGHT NPC: {r_desc}."
    )


# ── Enumeration & Stage runners ───────────────────────────────────────────────────────────────────

def _enumerate_rigs(image_repo: Path) -> list[dict]:
    tpl_human_a = image_repo / "qdao_original_roster_v14_hd/action-remake-20261001/characters/01_ice_sword_girl/unity_2d_rig/sheets/sheet_a_core_parts.png"
    tpl_human_b = image_repo / "qdao_original_roster_v14_hd/action-remake-20261001/characters/01_ice_sword_girl/unity_2d_rig/sheets/sheet_b_limbs_weapons.png"
    tpl_quad_a = image_repo / "designs/classics-pets-pure-q-2d-rig-20261204/21-chitu-horse/sheets/sheet_a_core_parts.png"
    tpl_quad_b = image_repo / "designs/classics-pets-pure-q-2d-rig-20261204/21-chitu-horse/sheets/sheet_b_limbs_weapons.png"
    tpl_wing_a = image_repo / "designs/zodiac-12-pets-pure-q-20261206/rigs/40-zodiac-rooster/sheets/sheet_a_core_parts.png"
    tpl_wing_b = image_repo / "designs/zodiac-12-pets-pure-q-20261206/rigs/40-zodiac-rooster/sheets/sheet_b_limbs_weapons.png"
    tpl_snake_a = image_repo / "designs/zodiac-12-pets-pure-q-20261206/rigs/36-zodiac-snake/sheets/sheet_a_core_parts.png"
    tpl_snake_b = image_repo / "designs/zodiac-12-pets-pure-q-20261206/rigs/36-zodiac-snake/sheets/sheet_b_limbs_weapons.png"

    def _tpls(an: str):
        if an == "quadruped":
            return tpl_quad_a, tpl_quad_b
        if an == "winged":
            return tpl_wing_a, tpl_wing_b
        if an in ("serpent", "floating_koi"):
            return tpl_snake_a, tpl_snake_b
        return tpl_human_a, tpl_human_b

    s6_dir = image_repo / "designs" / STYLE6_ECO_DIR
    s5_dir = image_repo / "designs" / STYLE5_ECO_DIR
    rigs = []

    groups_meta = [
        ("s6_pets", "pet", S6_PETS, s6_dir / "pets", PET_PROFILES_DIR, "Pets/2DRig", CLIENT_ROOT / "Assets/Resources/World/Pets/2DRig", STYLE6_DESC, False),
        ("s6_monsters", "monster", S6_MONSTERS, s6_dir / "monsters", MONSTER_PROFILES_DIR, "Monsters/2DRig", CLIENT_ROOT / "Assets/Resources/World/Monsters/2DRig", STYLE6_DESC, False),
        ("s6_mounts", "mount", S6_MOUNTS, s6_dir / "mounts", MOUNT_PROFILES_DIR, "Mounts/2DRig", CLIENT_ROOT / "Assets/Resources/World/Mounts/2DRig", STYLE6_DESC, True),
        ("s5_pets", "pet", S5_PETS, s5_dir / "pets", PET_PROFILES_DIR, "Pets/2DRig", CLIENT_ROOT / "Assets/Resources/World/Pets/2DRig", STYLE5_DESC, False),
        ("s5_monsters", "monster", S5_MONSTERS, s5_dir / "monsters", MONSTER_PROFILES_DIR, "Monsters/2DRig", CLIENT_ROOT / "Assets/Resources/World/Monsters/2DRig", STYLE5_DESC, False),
    ]
    for grp, kind, specs, root_dir, prof_dir, unity_sub, port_dir, sdesc, is_mount in groups_meta:
        for rid, spec in specs.items():
            ta, tb = _tpls(spec["anatomy"])
            rigs.append({
                "group": grp, "kind": kind, "id": rid, "zh": spec["zh"], "spec": spec,
                "dir": root_dir / rid, "profile": prof_dir / f"{rid}.json",
                "unity_subdir": unity_sub, "portrait_dst": port_dir / f"{rid}_portrait.png",
                "tpl_a": ta, "tpl_b": tb,
                "prompt_a": _prompt_creature_sheet_a(spec, sdesc, is_mount=is_mount),
                "prompt_b": _prompt_creature_sheet_b(spec, sdesc, is_mount=is_mount),
            })
    return rigs


def run_stage_masters(image_repo: Path, workers: int, groups: set[str] | None) -> None:
    s6_girl = image_repo / "designs/four-classics-painterly-storybook-2d-rig/_style_anchor/pb_style_anchor_girl.png"
    s6_full = image_repo / "designs/four-classics-painterly-storybook-2d-rig/_style_anchor/ref_style6_storybook_girl_full.jpg"
    s5_female = image_repo / "designs/four-classics-soft-pastel-2d-rig/_style_anchor/sp_anchor_female.png"
    s5_male = image_repo / "designs/four-classics-soft-pastel-2d-rig/_style_anchor/sp_anchor_male_hero.png"
    s5_mount = image_repo / "designs/style5-mounts-2d-rig-20261208/_style_anchor/sp_mount_style_anchor.png"

    s6_dir = image_repo / "designs" / STYLE6_ECO_DIR
    s5_dir = image_repo / "designs" / STYLE5_ECO_DIR
    tasks = []

    pair_groups = [
        ("s6_pets", "mythical pet companion", S6_PETS, s6_dir / "pets", [s6_full], STYLE6_DESC, False),
        ("s6_monsters", "RPG battle rival/monster", S6_MONSTERS, s6_dir / "monsters", [s6_girl], STYLE6_DESC, False),
        ("s6_mounts", "rideable mount (EMPTY SADDLE, NO RIDER)", S6_MOUNTS, s6_dir / "mounts", [s6_full], STYLE6_DESC, True),
        ("s5_pets", "mythical pet companion", S5_PETS, s5_dir / "pets", [s5_mount], STYLE5_DESC, False),
        ("s5_monsters", "RPG battle rival/monster", S5_MONSTERS, s5_dir / "monsters", [s5_male, s5_female], STYLE5_DESC, False),
    ]
    for grp, klabel, specs, out_root, refs, sdesc, no_rider in pair_groups:
        if groups and grp not in groups:
            continue
        for slug, lid, rid in _pair_list(list(specs.keys()), grp):
            tasks.append((
                f"{grp}:{slug}",
                _prompt_pair(klabel, sdesc, specs[lid]["desc"], specs[rid]["desc"], no_rider=no_rider),
                refs,
                out_root / "_masters" / f"{slug}.png",
                out_root / lid / "master.png",
                out_root / rid / "master.png",
            ))

    w3.log(f"=== P3 Stage Masters: {len(tasks)} pair tasks, workers={workers} ===")

    def _work(t):
        tag, prompt, refs, pair_out, l_out, r_out = t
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

    qa_dir = image_repo / "designs" / QA_DIR_NAME
    for grp, _, specs, out_root, _, _, _ in pair_groups:
        if groups and grp not in groups:
            continue
        items = [(f"{k} ({specs[k]['zh']})", out_root / k / "master.png") for k in specs]
        w3.build_contact_sheet(items, qa_dir / f"stage1_masters_{grp}.png", cols=4)
    w3.log(f"P3 Stage Masters complete (errors={len(errors)}), QA -> {qa_dir}")
    if errors:
        raise RuntimeError(f"P3 Stage Masters had {len(errors)} error(s): {errors[:3]}")


def run_stage_sheets(image_repo: Path, workers: int, groups: set[str] | None) -> None:
    rigs = [r for r in _enumerate_rigs(image_repo) if not groups or r["group"] in groups or r["id"] in groups]
    w3.log(f"=== P3 Stage Sheets: {len(rigs)} rigs ({len(rigs)*2} sheets), workers={workers} ===")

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

    w3.log(f"P3 Stage Sheets complete (errors={len(errors)})")
    if errors:
        raise RuntimeError(f"P3 Stage Sheets had {len(errors)} error(s): {errors[:3]}")


def run_stage_pack(image_repo: Path, groups: set[str] | None) -> None:
    import cv2
    rigs = [r for r in _enumerate_rigs(image_repo) if not groups or r["group"] in groups or r["id"] in groups]
    w3.log(f"=== P3 Stage Pack + Unity Sync: {len(rigs)} rigs ===")
    summaries = []
    total_parts, total_slivers = 0, 0

    for r in rigs:
        sa = r["dir"] / "sheets/sheet_a_core_parts.png"
        sb = r["dir"] / "sheets/sheet_b_limbs_weapons.png"
        if not (sa.is_file() and sb.is_file()):
            w3.log(f"  [SKIP] missing sheets for {r['id']}")
            continue
        if not r["profile"].is_file():
            run_stage_profiles({r["group"]})
        summary = rig_builder.build_rig_package(
            source_root=None, sheet_a=sa, sheet_b=sb,
            output_dir=r["dir"] / "package",
            unity_project_root=CLIENT_ROOT,
            profile_path=r["profile"],
            unity_art_subdir=r["unity_subdir"],
        )
        dst_p = r["portrait_dst"]
        dst_p.parent.mkdir(parents=True, exist_ok=True)
        rig_builder.write_unity_meta(dst_p.parent, CLIENT_ROOT, is_sprite=False)
        shutil.copy2(r["dir"] / "portrait_1024.png", dst_p)
        rig_builder.write_unity_meta(dst_p, CLIENT_ROOT, is_sprite=True, pivot=(0.5, 0.5), ppu=100.0)

        uparts = CLIENT_ROOT / "Assets/Art" / r["unity_subdir"] / r["id"] / "parts"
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
        summaries.append({**summary, "group": r["group"], "kind": r["kind"], "zh": r["zh"], "slivers": slivers})
        w3.log(f"  [PACKED] {r['id']} ({r['zh']}) -> parts={summary['partCount']} clips={summary['clips30fps']} slivers={len(slivers)}")

    qa_dir = image_repo / "designs" / QA_DIR_NAME
    by_grp: dict[str, list[tuple[str, Path]]] = {}
    for r in rigs:
        by_grp.setdefault(r["group"], []).append((f"{r['id']} ({r['zh']})", r["dir"] / "package/previews/assembled_neutral.png"))
    for grp, items in by_grp.items():
        w3.build_contact_sheet(items, qa_dir / f"stage3_assembled_{grp}.png", cols=4)

    provenance = []
    for root in (image_repo / "designs" / STYLE6_ECO_DIR, image_repo / "designs" / STYLE5_ECO_DIR):
        if not root.is_dir():
            continue
        for gj in sorted(root.rglob("*.generation.json")):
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
    (qa_dir / "p3_pack_summary.json").write_text(
        json.dumps({"packedCount": len(summaries), "totalParts": total_parts, "totalSlivers": total_slivers,
                    "items": summaries, "provenanceCount": len(provenance), "provenance": provenance},
                   ensure_ascii=False, indent=2) + "\n", encoding="utf-8"
    )
    w3.log(f"P3 Stage Pack complete: packed={len(summaries)}, parts={total_parts}, SLIVERS={total_slivers}, receipts={len(provenance)}")


def run_stage_npcs(image_repo: Path, workers: int, groups: set[str] | None) -> None:
    persp_ref = CLIENT_ROOT / "Assets/Resources/World/Tianyong/Npcs/Sprites/01-yang-biaotou.png"
    s6_ref = image_repo / "designs/four-classics-painterly-storybook-2d-rig/_style_anchor/pb_style_anchor_girl.png"
    s5_ref = image_repo / "designs/four-classics-soft-pastel-2d-rig/_style_anchor/sp_anchor_female.png"
    unity_npc_dir = CLIENT_ROOT / "Assets/Resources/World/Tianyong/Npcs/Sprites"

    npc_groups = [
        ("s6_npcs", S6_NPCS, image_repo / "designs" / STYLE6_ECO_DIR / "npcs", [persp_ref, s6_ref], STYLE6_DESC),
        ("s5_npcs", S5_NPCS, image_repo / "designs" / STYLE5_ECO_DIR / "npcs", [persp_ref, s5_ref], STYLE5_DESC),
    ]
    tasks = []
    for grp, specs, out_dir, refs, sdesc in npc_groups:
        if groups and grp not in groups:
            continue
        for slug, lid, rid in _pair_list(list(specs.keys()), grp):
            tasks.append((
                grp, slug, _prompt_npc_pair(sdesc, specs[lid]["desc"], specs[rid]["desc"]),
                refs, out_dir / "_masters" / f"{slug}.png", out_dir / f"{lid}.png", out_dir / f"{rid}.png", lid, rid,
            ))

    w3.log(f"=== P3 Stage NPCs: {len(tasks)} pair tasks ({len(tasks)*2} Tianyong 2.5D NPCs), workers={workers} ===")

    def _work(t):
        grp, slug, prompt, refs, pair_out, l_out, r_out, lid, rid = t
        w3.call_openai_image(prompt, refs, pair_out, size="1536x1024")
        w3.split_pair_master(pair_out, l_out, r_out)
        unity_npc_dir.mkdir(parents=True, exist_ok=True)
        for nid, src in ((lid, l_out), (rid, r_out)):
            dst = unity_npc_dir / f"{nid}.png"
            shutil.copy2(src, dst)
            rig_builder.write_unity_meta(dst, CLIENT_ROOT, is_sprite=False)
        return slug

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
    for grp, specs, out_dir, _, _ in npc_groups:
        if groups and grp not in groups:
            continue
        items = [(f"{k} ({specs[k]['zh']})", out_dir / f"{k}.png") for k in specs]
        w3.build_contact_sheet(items, qa_dir / f"stage_npcs_{grp}.png", cols=4)
    w3.log(f"P3 Stage NPCs complete (errors={len(errors)}), QA -> {qa_dir}")
    if errors:
        raise RuntimeError(f"P3 Stage NPCs had {len(errors)} error(s): {errors[:3]}")


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--stage", required=True, choices=["profiles", "masters", "sheets", "pack", "npcs", "all"])
    ap.add_argument("--image-repo", default=str(DEFAULT_IMAGE_REPO))
    ap.add_argument("--workers", type=int, default=3)
    ap.add_argument("--groups", default="", help="Comma-separated: s6_pets,s6_monsters,s6_mounts,s6_npcs,s5_pets,s5_monsters,s5_npcs")
    args = ap.parse_args()
    image_repo = Path(args.image_repo).resolve()
    groups = {x.strip() for x in args.groups.split(",") if x.strip()} or None

    stages = ["profiles", "masters", "sheets", "pack", "npcs"] if args.stage == "all" else [args.stage]
    for st in stages:
        if st == "profiles":
            run_stage_profiles(groups)
        elif st == "masters":
            run_stage_masters(image_repo, args.workers, groups)
        elif st == "sheets":
            run_stage_sheets(image_repo, args.workers, groups)
        elif st == "pack":
            run_stage_pack(image_repo, groups)
        elif st == "npcs":
            run_stage_npcs(image_repo, args.workers, groups)


if __name__ == "__main__":
    main()
