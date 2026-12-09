#!/usr/bin/env python3
"""Resumable Legacy Original Characters (10) & Humanoid Pets (7) 2D Rig art pipeline.

Preserves each character/pet's EXACT original approved art style and costume 1:1
(using each actor's existing 1024x1024 full-body PNG as Reference Image 2 alongside
the proven 01_ice_sword_girl 3x2 part sheet layout templates).

Stages:
  --stage profiles : Generate 17 profile JSON files under tools/unity_2d_rig/profiles/
  --stage sheets   : Generate 34 transparent 3x2 Sheet A & Sheet B PNGs via gpt-image-2.6-sunburst (max)
  --stage pack     : Slice parts, pack PSB/blueprint/30fps clips, sync into Unity Assets/Art/{Characters,Pets}/2DRig
"""
from __future__ import annotations

import argparse
from concurrent.futures import ThreadPoolExecutor, as_completed
import copy
import json
from pathlib import Path
import shutil
import sys

SCRIPT_DIR = Path(__file__).resolve().parent
PROFILES_DIR = SCRIPT_DIR / "profiles"
sys.path.insert(0, str(SCRIPT_DIR))
import build_2d_rig_assets as rig_builder  # noqa: E402
import run_wave3_art_pipeline as w3  # noqa: E402

CLIENT_ROOT = w3.CLIENT_ROOT
DEFAULT_IMAGE_REPO = w3.DEFAULT_IMAGE_REPO
OUT_DIR_NAME = "legacy-original-2d-rig"
QA_DIR_NAME = "legacy-original-2d-rig-qa"

# 10 remaining old characters (01_ice_sword_girl already has a complete 2DRig)
LEGACY_CHAR_SPECS: dict[str, dict] = {
    "00_reference_topright_boy": {
        "zh": "发带小道童",
        "kind": "character",
        "template_profile": "wxq_02_zhao_yun.json",
        "master_rel": "Assets/Resources/World/Characters/QdaoOriginalRosterV13/00_reference_topright_boy/portrait.png",
        "portrait_rel": "Assets/Resources/World/Characters/QdaoOriginalRosterV13/00_reference_topright_boy/portrait.png",
        "weapons": ["weapon_spirit_gourd", "prop_taiji_charm"],
        "head_lock": "MATCH MASTER EXACTLY: energetic chibi Daoist boy with spiky dark-brown hair and knotted golden-yellow cloth headband (NO girl hair, NO earrings)",
        "cell_0_2": "short spiky dark-brown back hair with fluttering yellow cloth headband ribbon tails",
        "cell_1_0": "teal-jade and antique-gold embroidered Daoist collar sash with red silk gourd tassel",
        "torso": "SLEEVELESS cream-white and teal-jade Daoist short robe bodice with small taiji waist buckle (NO sleeves)",
        "skirt_front": "layered cream-white and teal-jade Daoist front robe hem with antique-gold cloud border",
        "skirt_back": "flowing teal-jade and cream back Daoist robe coat tail",
        "arm_front": "front right cream-white and teal-jade cuffed Daoist sleeve with empty gripping hand",
        "arm_back": "back left cream-white and teal-jade cuffed Daoist sleeve with open hand",
        "leg_front": "front right loose cream-white trouser leg with teal-jade and gold cloth boot",
        "leg_back": "back left loose cream-white trouser leg with teal-jade and gold cloth boot",
        "weapon": "golden-amber Daoist spirit gourd with small taiji seal and crimson silk tassel (upright)",
        "prop": "floating golden-jade Daoist taiji charm medallion emblem",
    },
    "02_fire_talisman_boy": {
        "zh": "火符少年",
        "kind": "character",
        "template_profile": "wxq_02_zhao_yun.json",
        "master_rel": "Assets/Resources/World/Characters/QdaoOriginalRosterV13/02_fire_talisman_boy/portrait.png",
        "portrait_rel": "Assets/Resources/World/Characters/QdaoOriginalRosterV13/02_fire_talisman_boy/portrait.png",
        "weapons": ["weapon_daoist_bell", "prop_fire_talismans"],
        "head_lock": "MATCH MASTER EXACTLY: lively chibi Daoist boy with fluffy chestnut-brown hair and crimson-gold ribbon topknot (NO girl hair)",
        "cell_0_2": "fluffy chestnut-brown back hair locks with crimson-gold topknot ribbons",
        "cell_1_0": "fiery crimson-red and bright-gold flame-embroidered Daoist shoulder collar mantle",
        "torso": "SLEEVELESS crimson-red, charcoal-black and bright-gold Daoist robe bodice with taiji belt buckle (NO sleeves)",
        "skirt_front": "layered crimson-red and charcoal-black flame-embroidered front robe hem with gold trim",
        "skirt_back": "wide flowing crimson-red and black-gold back Daoist coat hem",
        "arm_front": "front right crimson-red and gold cuffed Daoist sleeve with empty gripping hand",
        "arm_back": "back left crimson-red and gold cuffed Daoist sleeve with open hand",
        "leg_front": "front right dark-charcoal trouser leg with crimson-gold embroidered boot",
        "leg_back": "back left dark-charcoal trouser leg with crimson-gold embroidered boot",
        "weapon": "ornate antique-bronze Daoist spirit bell wand with red tassel (upright)",
        "prop": "floating fanned crimson-and-gold fire talisman cards emblem",
    },
    "03_lotus_healer_girl": {
        "zh": "莲花医女",
        "kind": "character",
        "template_profile": "wxq_06_diao_chan.json",
        "master_rel": "Assets/Resources/World/Characters/QdaoOriginalRosterV13/03_lotus_healer_girl/portrait.png",
        "portrait_rel": "Assets/Resources/World/Characters/QdaoOriginalRosterV13/03_lotus_healer_girl/portrait.png",
        "weapons": ["weapon_lotus_lantern", "prop_jade_vial"],
        "head_lock": "MATCH MASTER EXACTLY: gentle chibi fairy healer girl with warm chestnut-brown wavy hair, blush-pink blooming lotus crown and pearl hairpins",
        "cell_0_2": "long flowing chestnut-brown wavy back hair with soft pink silk ribbons",
        "cell_1_0": "translucent blush-pink and pearl-gold floating fairy silk ribbon sash",
        "torso": "SLEEVELESS ivory-white and blush-pink lotus-petal fairy healer bodice with gold trim (NO sleeves)",
        "skirt_front": "layered blush-pink, ivory and antique-gold lotus-petal front fairy dress skirt",
        "skirt_back": "flowing blush-pink and pearl-white back fairy dress tail",
        "arm_front": "front right flowing blush-pink and ivory fairy sleeve with empty gripping hand",
        "arm_back": "back left flowing blush-pink and ivory fairy sleeve with graceful open hand",
        "leg_front": "front right cream silk legging with blush-pink lotus-embroidered slipper boot",
        "leg_back": "back left cream silk legging with blush-pink lotus-embroidered slipper boot",
        "weapon": "ornate glowing blush-pink hanging lotus lantern on a golden curved hook staff (upright)",
        "prop": "luminous celadon-jade healing elixir gourd vial with pink lotus stopper",
    },
    "05_celestial_musician_girl": {
        "zh": "天乐仙子",
        "kind": "character",
        "template_profile": "wxq_06_diao_chan.json",
        "master_rel": "Assets/Resources/World/Characters/QdaoOriginalRosterV14/05_celestial_musician_girl/portrait.png",
        "portrait_rel": "Assets/Resources/World/Characters/QdaoOriginalRosterV14/05_celestial_musician_girl/portrait.png",
        "weapons": ["weapon_celestial_guqin", "prop_music_seal"],
        "head_lock": "MATCH MASTER EXACTLY: serene chibi celestial musician girl with long violet-black hair, lavender blossom hairpin and delicate purple forehead mark",
        "cell_0_2": "long sleek flowing violet-black back hair with pale-lavender silk ribbons",
        "cell_1_0": "billowing sheer lilac-purple and silver-gold celestial ribbon shawl",
        "torso": "SLEEVELESS ivory-white and lilac-purple gold-trimmed fairy bodice with amethyst sash (NO sleeves)",
        "skirt_front": "layered lilac-purple, ivory and gold cloud-embroidered front fairy dress skirt",
        "skirt_back": "flowing translucent lavender-purple back fairy skirt drape",
        "arm_front": "front right wide flowing lilac-purple and ivory fairy sleeve with empty gripping hand",
        "arm_back": "back left wide flowing lilac-purple and ivory fairy sleeve with graceful open hand",
        "leg_front": "front right pale-lavender silk trouser leg with lilac-gold fairy shoe",
        "leg_back": "back left pale-lavender silk trouser leg with lilac-gold fairy shoe",
        "weapon": "ornate purple-and-gold celestial Chinese guqin zither instrument (upright)",
        "prop": "floating luminous lavender-gold musical lotus note medallion emblem",
    },
    "07_moon_shadow_assassin_girl": {
        "zh": "月影刺客",
        "kind": "character",
        "template_profile": "wxq_02_zhao_yun.json",
        "master_rel": "Assets/Resources/World/Characters/QdaoOriginalRosterV14/07_moon_shadow_assassin_girl/portrait.png",
        "portrait_rel": "Assets/Resources/World/Characters/QdaoOriginalRosterV14/07_moon_shadow_assassin_girl/portrait.png",
        "weapons": ["weapon_moon_dagger", "prop_crescent_seal"],
        "head_lock": "MATCH MASTER EXACTLY: cool cute chibi assassin girl with short fluffy silver-white hair, purple eyes and navy-blue gold-trimmed bow hairpin",
        "cell_0_2": "short fluffy silver-white back hair with navy-blue gold-trimmed bow ribbons",
        "cell_1_0": "fluttering midnight-navy and gold crescent-embroidered scarf collar",
        "torso": "SLEEVELESS midnight-navy, ivory and antique-gold agile martial tunic vest with crescent moon belt (NO sleeves)",
        "skirt_front": "agile midnight-navy and gold trimmed split front waist sash",
        "skirt_back": "fluttering midnight-navy and silver-blue back scarf tail",
        "arm_front": "front right navy-blue and gold fitted bracer sleeve with empty gripping hand",
        "arm_back": "back left navy-blue and gold fitted bracer sleeve with open hand",
        "leg_front": "front right midnight-navy agile trouser leg with gold-trimmed dark-navy boot",
        "leg_back": "back left midnight-navy agile trouser leg with gold-trimmed dark-navy boot",
        "weapon": "ornate curved silver-and-gold crescent moon ceremonial blade prop (upright)",
        "prop": "floating luminous silver-gold crescent moon shadow crest medallion",
    },
    "09_bamboo_archer_girl": {
        "zh": "青竹射手",
        "kind": "character",
        "template_profile": "wxq_06_diao_chan.json",
        "master_rel": "Assets/Resources/World/Characters/QdaoOriginalRosterV14/09_bamboo_archer_girl/portrait.png",
        "portrait_rel": "Assets/Resources/World/Characters/QdaoOriginalRosterV14/09_bamboo_archer_girl/portrait.png",
        "weapons": ["weapon_bamboo_bow", "prop_bamboo_crest"],
        "head_lock": "MATCH MASTER EXACTLY: spirited chibi archer girl with dark-brown hair in high ponytail, emerald-jade bamboo-leaf hairpin and green eyes",
        "cell_0_2": "high flowing dark-brown back ponytail with emerald-green silk ribbons",
        "cell_1_0": "bamboo-green and gold agile shoulder archer collar sash with bamboo-leaf brooch",
        "torso": "SLEEVELESS ivory-white and emerald-green gold-trimmed agile archer tunic with taiji belt buckle (NO sleeves)",
        "skirt_front": "layered bamboo-green and ivory-gold split front archer waist skirt",
        "skirt_back": "flowing bamboo-green and cream back archer sash tail",
        "arm_front": "front right bamboo-green and ivory archer bracer sleeve with empty gripping hand",
        "arm_back": "back left bamboo-green and ivory archer bracer sleeve with open hand",
        "leg_front": "front right ivory agile archer legging with emerald-green gold-trimmed boot",
        "leg_back": "back left ivory agile archer legging with emerald-green gold-trimmed boot",
        "weapon": "ornate carved emerald-bamboo and gold recurve ceremonial bow (upright)",
        "prop": "floating emerald-bamboo leaf and golden arrow crest medallion",
    },
    "10_crimson_spear_girl": {
        "zh": "红缨枪女",
        "kind": "character",
        "template_profile": "wxq_06_diao_chan.json",
        "master_rel": "Assets/Resources/World/Characters/QdaoOriginalRosterV14/10_crimson_spear_girl/portrait.png",
        "portrait_rel": "Assets/Resources/World/Characters/QdaoOriginalRosterV14/10_crimson_spear_girl/portrait.png",
        "weapons": ["weapon_crimson_spear", "prop_phoenix_seal"],
        "head_lock": "MATCH MASTER EXACTLY: lively chibi martial heroine girl with twin dark-brown buns, crimson silk ribbons, gold phoenix hairpins and red forehead mark",
        "cell_0_2": "flowing dark-brown back hair strands with long crimson silk ribbon tails",
        "cell_1_0": "fluttering vibrant crimson-red and bright-gold martial shoulder ribbon shawl",
        "torso": "SLEEVELESS vibrant crimson-red, ivory and bright-gold martial heroine bodice (NO sleeves)",
        "skirt_front": "layered crimson-red and gold flame-bordered martial front skirt",
        "skirt_back": "billowing crimson-and-gold back martial skirt ribbon drape",
        "arm_front": "front right crimson-and-gold martial bracer sleeve with empty gripping hand",
        "arm_back": "back left crimson-and-gold martial bracer sleeve with open hand",
        "leg_front": "front right ivory martial legging with vibrant crimson-and-gold armored boot",
        "leg_back": "back left ivory martial legging with vibrant crimson-and-gold armored boot",
        "weapon": "ornate gold-and-crimson red-tasseled ceremonial long spear prop (upright)",
        "prop": "floating fiery crimson-gold phoenix crest medallion emblem",
    },
    "14_short_hair_snow_summoner_girl": {
        "zh": "雪灵召唤师",
        "kind": "character",
        "template_profile": "wxq_06_diao_chan.json",
        "master_rel": "Assets/Resources/World/Characters/QdaoOriginalRosterV14/14_short_hair_snow_summoner_girl/portrait.png",
        "portrait_rel": "Assets/Resources/World/Characters/QdaoOriginalRosterV14/14_short_hair_snow_summoner_girl/portrait.png",
        "weapons": ["weapon_snowflake_wand", "prop_snow_fox_charm"],
        "head_lock": "MATCH MASTER EXACTLY: adorable chibi snow summoner girl with fluffy snow-white bob hair, tall white-and-lavender fluffy fox ears and ice-crystal blossom hairclip (MUST keep fox ears on BOTH heads!)",
        "cell_0_2": "fluffy snow-white short back hair with pale-lavender silk ribbon ties",
        "cell_1_0": "plush snow-white fur-trimmed frost-lavender winter shoulder mantle",
        "torso": "SLEEVELESS frost-lavender, snow-white and silver-crystal winter summoner bodice (NO sleeves)",
        "skirt_front": "layered frost-lavender and snow-white fur-trimmed front winter robe skirt",
        "skirt_back": "flowing pale-lavender and snow-white fur-trimmed back winter cloak hem",
        "arm_front": "front right frost-lavender and snow-white fur-cuffed sleeve with empty gripping hand",
        "arm_back": "back left frost-lavender and snow-white fur-cuffed sleeve with graceful open hand",
        "leg_front": "front right pale-lavender winter legging with snow-white fur-trimmed boot",
        "leg_back": "back left pale-lavender winter legging with snow-white fur-trimmed boot",
        "weapon": "ornate shimmering ice-blue crystal snowflake wand scepter (upright)",
        "prop": "cute floating frost-crystal snow-fox spirit charm medallion",
    },
    "15_water_dragon_scholar_boy": {
        "zh": "水龙书生",
        "kind": "character",
        "template_profile": "wxq_02_zhao_yun.json",
        "master_rel": "Assets/Resources/World/Characters/QdaoOriginalRosterV14/15_water_dragon_scholar_boy/portrait.png",
        "portrait_rel": "Assets/Resources/World/Characters/QdaoOriginalRosterV14/15_water_dragon_scholar_boy/portrait.png",
        "weapons": ["weapon_wave_fan", "prop_water_jade_seal"],
        "head_lock": "MATCH MASTER EXACTLY: handsome cheerful chibi scholar boy with neat dark-navy blue-black hair, silver-blue topknot hair crown and azure ribbons (NO girl hair)",
        "cell_0_2": "neat dark-navy blue-black back hair with azure silk hairband ribbon tails",
        "cell_1_0": "sapphire-blue and antique-gold wave-embroidered scholar shoulder stole",
        "torso": "SLEEVELESS sapphire-blue, ivory and gold wave-embroidered scholar robe bodice with jade belt pendant (NO sleeves)",
        "skirt_front": "layered sapphire-blue and ivory gold-bordered front scholar robe hem",
        "skirt_back": "flowing sapphire-blue and ivory back scholar robe tail",
        "arm_front": "front right wide sapphire-blue and ivory gold-trimmed scholar sleeve with empty gripping hand",
        "arm_back": "back left wide sapphire-blue and ivory gold-trimmed scholar sleeve with graceful open hand",
        "leg_front": "front right ivory scholar trouser leg with sapphire-blue gold-trimmed boot",
        "leg_back": "back left ivory scholar trouser leg with sapphire-blue gold-trimmed boot",
        "weapon": "ornate painted sapphire-blue and gold ocean-wave folding fan (upright)",
        "prop": "floating celadon-jade water-dragon wave medallion emblem",
    },
    "20_star_formation_master_girl": {
        "zh": "星阵宗师",
        "kind": "character",
        "template_profile": "wxq_06_diao_chan.json",
        "master_rel": "Assets/Resources/World/Characters/QdaoOriginalRosterV14/20_star_formation_master_girl/portrait.png",
        "portrait_rel": "Assets/Resources/World/Characters/QdaoOriginalRosterV14/20_star_formation_master_girl/portrait.png",
        "weapons": ["weapon_star_luopan", "prop_star_cards"],
        "head_lock": "MATCH MASTER EXACTLY: poised regal chibi formation master girl with long dark-chestnut hair in high bun, golden star-sunburst crown, crimson-gold beads and red forehead mark",
        "cell_0_2": "long flowing dark-chestnut back hair with crimson-and-gold hairpin ribbons",
        "cell_1_0": "obsidian-black, crimson and bright-gold star-embroidered grand shoulder mantle",
        "torso": "SLEEVELESS obsidian-black, crimson and bright-gold astrolabe-embroidered robe bodice (NO sleeves)",
        "skirt_front": "layered obsidian-black, crimson and gold celestial-pattern front grand robe skirt",
        "skirt_back": "wide flowing obsidian-black and crimson-gold back grand cloak hem",
        "arm_front": "front right wide obsidian-black and crimson gold-embroidered sleeve with empty gripping hand",
        "arm_back": "back left wide obsidian-black and crimson gold-embroidered sleeve with graceful open hand",
        "leg_front": "front right dark-charcoal legging with obsidian-black and gold-trimmed boot",
        "leg_back": "back left dark-charcoal legging with obsidian-black and gold-trimmed boot",
        "weapon": "ornate antique-gold celestial star-compass luopan disk on short staff (upright)",
        "prop": "floating obsidian-black and gold celestial formation card emblem",
    },
}

# 7 old humanoid pets from QdaoPets20261005 (07-cangzhanglin is non-humanoid beast -> retired)
LEGACY_PET_SPECS: dict[str, dict] = {
    "02-jiangling": {
        "zh": "绛铃",
        "kind": "pet",
        "template_profile": "wxq_06_diao_chan.json",
        "master_rel": "Assets/Resources/World/Pets/QdaoPets20261005/02-jiangling/idle/E/01.png",
        "portrait_rel": "Assets/Resources/World/Pets/QdaoPets20261005/02-jiangling/portrait.png",
        "weapons": ["weapon_crimson_bell_fan", "prop_jade_bell_charm"],
        "head_lock": "MATCH MASTER EXACTLY: adorable soft painterly storybook chibi girl with dark-brown bob hair, white floral gold-leaf hairpins and red-tassel jade ornaments",
        "cell_0_2": "soft fluffy dark-brown bob back hair with crimson-and-jade tassel ribbons",
        "cell_1_0": "billowing sheer ivory-cream and pale-celadon floating silk fairy ribbon sash",
        "torso": "SLEEVELESS ivory-white, crimson-red and antique-gold brocade fairy bodice with emerald-jade brooch (NO sleeves)",
        "skirt_front": "layered ivory-white, crimson-red and gold lotus-petal front fairy dress skirt",
        "skirt_back": "flowing sheer cream and crimson-trimmed back fairy ribbon skirt tail",
        "arm_front": "front right wide sheer ivory-and-gold embroidered fairy sleeve with empty gripping hand",
        "arm_back": "back left wide sheer ivory-and-gold embroidered fairy sleeve with graceful open hand",
        "leg_front": "front right slender chibi leg with crimson-red embroidered gold-trimmed fairy slipper",
        "leg_back": "back left slender chibi leg with crimson-red embroidered gold-trimmed fairy slipper",
        "weapon": "ornate crimson-and-ivory folding fan with dangling emerald-jade bells and red tassel (upright)",
        "prop": "floating antique-gold and emerald-jade spirit bell charm medallion",
    },
    "04-guideng": {
        "zh": "桂灯童",
        "kind": "pet",
        "template_profile": "wxq_02_zhao_yun.json",
        "master_rel": "Assets/Resources/World/Pets/QdaoPets20261005/04-guideng/idle/E/01.png",
        "portrait_rel": "Assets/Resources/World/Pets/QdaoPets20261005/04-guideng/portrait.png",
        "weapons": ["weapon_osmanthus_lantern", "prop_osmanthus_branch"],
        "head_lock": "MATCH MASTER EXACTLY: adorable soft painterly storybook chibi boy wearing curled sage-green lotus-leaf hat decorated with white osmanthus blossoms and jade drop tassel, fluffy warm-brown hair (MUST keep leaf hat on BOTH heads!)",
        "cell_0_2": "fluffy warm-brown short back hair with sage-green leaf cap tail and jade tassel",
        "cell_1_0": "warm-apricot petal-shaped collar capelet with translucent peach-gold floating silk ribbon",
        "torso": "SLEEVELESS cream-white, warm-apricot and sage-green embroidered tunic bodice with jade knot (NO sleeves)",
        "skirt_front": "layered sage-green and cream-gold leaf-embroidered front tunic waist flap",
        "skirt_back": "flowing sheer peach-gold and sage-green back ribbon sash tail",
        "arm_front": "front right warm-apricot and cream embroidered sleeve with empty gripping hand",
        "arm_back": "back left warm-apricot and cream embroidered sleeve with open hand",
        "leg_front": "front right puffy cream silk trouser leg with sage-green and gold ankle boot",
        "leg_back": "back left puffy cream silk trouser leg with sage-green and gold ankle boot",
        "weapon": "ornate glowing golden-amber hanging osmanthus lantern with jade pendant tassel (upright)",
        "prop": "delicate blooming white-and-gold osmanthus flower twig charm",
    },
    "12-yuexianshi": {
        "zh": "月弦师",
        "kind": "pet",
        "template_profile": "wxq_06_diao_chan.json",
        "master_rel": "Assets/Resources/World/Pets/QdaoPets20261005/12-yuexianshi/idle/E/01.png",
        "portrait_rel": "Assets/Resources/World/Pets/QdaoPets20261005/12-yuexianshi/portrait.png",
        "weapons": ["weapon_crescent_harp", "prop_moon_note_seal"],
        "head_lock": "MATCH MASTER EXACTLY: gentle soft painterly storybook chibi girl with long flowing chestnut-brown braided hair, jade crescent-moon white-blossom hairpin and warm amber eyes",
        "cell_0_2": "long flowing wavy chestnut-brown braided back hair with cream pearl ribbons",
        "cell_1_0": "billowing translucent sky-blue and pearl-white floating celestial silk ribbon shawl",
        "torso": "SLEEVELESS ivory-white and deep-indigo-blue gold-embroidered celestial bodice (NO sleeves)",
        "skirt_front": "layered ivory-white and deep-indigo moon-embroidered front fairy dress skirt",
        "skirt_back": "flowing sheer sky-blue and deep-indigo back fairy ribbon skirt drape",
        "arm_front": "front right flowing sheer sky-blue and ivory fairy sleeve with empty gripping hand",
        "arm_back": "back left flowing sheer sky-blue and ivory fairy sleeve with graceful open hand",
        "leg_front": "front right slender chibi leg with deep-indigo gold-trimmed crescent fairy slipper",
        "leg_back": "back left slender chibi leg with deep-indigo gold-trimmed crescent fairy slipper",
        "weapon": "ornate pearl-white and antique-gold crescent moon mini-harp with jade jewel (upright)",
        "prop": "floating luminous jade crescent-moon and starry musical note medallion",
    },
    "13-yalingtong": {
        "zh": "芽铃童",
        "kind": "pet",
        "template_profile": "wxq_02_zhao_yun.json",
        "master_rel": "Assets/Resources/World/Pets/QdaoPets20261005/13-yalingtong/idle/E/01.png",
        "portrait_rel": "Assets/Resources/World/Pets/QdaoPets20261005/13-yalingtong/portrait.png",
        "weapons": ["weapon_acorn_bell", "prop_sprout_bell_charm"],
        "head_lock": "MATCH MASTER EXACTLY: cheerful soft painterly storybook chibi woodland boy with fluffy chestnut-brown hair wearing a big textured brown acorn-cap hat topped with a cute green sprout leaf (MUST keep acorn hat with green leaf on BOTH heads!)",
        "cell_0_2": "fluffy short chestnut-brown back hair beneath brown acorn-cap back brim",
        "cell_1_0": "moss-green cloth woodland shoulder collar scarf with braided rope knot",
        "torso": "SLEEVELESS moss-green and olive-brown rustic woodland tunic vest with rope waist belt and tiny pouch (NO sleeves)",
        "skirt_front": "short moss-green and olive-brown rustic front tunic hem with small drawstring pouch",
        "skirt_back": "short olive-brown rustic woodland back tunic hem",
        "arm_front": "front right moss-green cuffed rustic tunic sleeve with empty gripping hand",
        "arm_back": "back left moss-green cuffed rustic tunic sleeve with open hand",
        "leg_front": "front right olive-brown rolled short trouser leg with brown laced woodland boot",
        "leg_back": "back left olive-brown rolled short trouser leg with brown laced woodland boot",
        "weapon": "carved wooden acorn-shaped forest bell dangling from a short twine cord (upright)",
        "prop": "floating carved wooden acorn bell charm with fresh tiny green leaf sprout",
    },
    "14-feierling": {
        "zh": "绯耳灵",
        "kind": "pet",
        "template_profile": "wxq_02_zhao_yun.json",
        "master_rel": "Assets/Resources/World/Pets/QdaoPets20261005/14-feierling/idle/E/01.png",
        "portrait_rel": "Assets/Resources/World/Pets/QdaoPets20261005/14-feierling/portrait.png",
        "weapons": ["weapon_fox_mask", "prop_fox_jade_tassel"],
        "head_lock": "MATCH MASTER EXACTLY: charming soft painterly storybook chibi fox-spirit boy with vibrant fiery-red fluffy hair, tall red-and-cream furry fox ears and white-blossom jade hairpin (MUST keep tall red fox ears on BOTH heads!)",
        "cell_0_2": "fluffy vibrant fiery-red back hair with pale-jade silk ribbon ties",
        "cell_1_0": "billowing sheer pale-celadon and gold floating fox-spirit silk ribbon scarf",
        "torso": "SLEEVELESS emerald-teal, cream-white and antique-gold embroidered Hanfu coat bodice with jade-and-red belt tassel (NO sleeves)",
        "skirt_front": "layered emerald-teal and gold cloud-embroidered front Hanfu coat flap",
        "skirt_back": "large lush fluffy fiery-red and dark-brown-tipped fox tail (compact upright curve inside Top-Right cell)",
        "arm_front": "front right emerald-teal and gold embroidered wide Hanfu sleeve with empty gripping hand",
        "arm_back": "back left emerald-teal and gold embroidered wide Hanfu sleeve with graceful open hand",
        "leg_front": "front right cream-white silk trouser leg with emerald-teal gold-trimmed boot",
        "leg_back": "back left cream-white silk trouser leg with emerald-teal gold-trimmed boot",
        "weapon": "painted ivory-and-crimson festive fox spirit mask with green jade bead tassel (upright)",
        "prop": "floating antique-gold and emerald-jade fox-spirit fire charm medallion",
    },
    "15-landuoxian": {
        "zh": "岚铎仙",
        "kind": "pet",
        "template_profile": "wxq_06_diao_chan.json",
        "master_rel": "Assets/Resources/World/Pets/QdaoPets20261005/15-landuoxian/idle/E/01.png",
        "portrait_rel": "Assets/Resources/World/Pets/QdaoPets20261005/15-landuoxian/portrait.png",
        "weapons": ["weapon_jade_chime_ring", "prop_chime_striker"],
        "head_lock": "MATCH MASTER EXACTLY: graceful soft painterly storybook chibi spirit maiden with long flowing indigo-violet hair in high topknot, gold-blossom jade-tassel hairpins and celadon forehead ornament",
        "cell_0_2": "long flowing indigo-violet braided back hair with pale-celadon silk ribbons",
        "cell_1_0": "translucent pale-celadon and gold floating fairy ribbon shawl",
        "torso": "SLEEVELESS ivory-white, pale-celadon and antique-gold brocade spirit coat bodice with crimson-jade knot (NO sleeves)",
        "skirt_front": "layered pale-celadon and ivory antique-gold embroidered front fairy coat hem",
        "skirt_back": "flowing pale-celadon and ivory-gold back fairy coat tail",
        "arm_front": "front right wide pale-celadon and gold brocade sleeve with empty gripping hand",
        "arm_back": "back left wide pale-celadon and gold brocade sleeve with graceful open hand",
        "leg_front": "front right deep-indigo trouser leg with ivory-white gold-trimmed fairy boot",
        "leg_back": "back left deep-indigo trouser leg with ivory-white gold-trimmed fairy boot",
        "weapon": "ornate antique-gold circular ring-chime hoop with hanging pale-jade pendants and chimes (upright)",
        "prop": "slender antique-gold and celadon-jade chime striker wand with jade bead tip",
    },
    "16-luhualing": {
        "zh": "露华灵",
        "kind": "pet",
        "template_profile": "wxq_06_diao_chan.json",
        "master_rel": "Assets/Resources/World/Pets/QdaoPets20261005/16-luhualing/idle/E/01.png",
        "portrait_rel": "Assets/Resources/World/Pets/QdaoPets20261005/16-luhualing/portrait.png",
        "weapons": ["weapon_dew_vase", "prop_willow_dew_twig"],
        "head_lock": "MATCH MASTER EXACTLY: serene soft painterly storybook chibi dew-spirit girl with wavy deep-pine-green short braided bob hair and white-blossom celadon-jade drop hairpins",
        "cell_0_2": "wavy deep-pine-green short bob back hair with tiny jade blossom ornament",
        "cell_1_0": "translucent pale-celadon and cream-gold floating dew-spirit silk ribbon sash",
        "torso": "SLEEVELESS cream-white and sage-celadon floral-embroidered fairy bodice with jade waist beads (NO sleeves)",
        "skirt_front": "layered sage-celadon and cream floral-embroidered front fairy dress skirt with gold trim",
        "skirt_back": "flowing sheer pale-celadon and ivory back fairy ribbon skirt drape",
        "arm_front": "front right flowing sheer cream-and-celadon silk fairy sleeve with empty gripping hand",
        "arm_back": "back left flowing sheer cream-and-celadon silk fairy sleeve with graceful open hand",
        "leg_front": "front right slender chibi leg with pale-celadon floral-embroidered fairy slipper",
        "leg_back": "back left slender chibi leg with pale-celadon floral-embroidered fairy slipper",
        "weapon": "delicate lavender-porcelain curved dew ewer vase with antique-gold floral rim (upright)",
        "prop": "slender fresh willow twig with sparkling white dew-blossom buds",
    },
}

ALL_SPECS: dict[str, dict] = {**LEGACY_CHAR_SPECS, **LEGACY_PET_SPECS}


WEAPON_TUNING: dict[str, tuple[float, float]] = {
    # weapon_id: (targetHeight, restAngle)
    "weapon_spirit_gourd": (235.0, -14.0),
    "weapon_daoist_bell": (230.0, -18.0),
    "weapon_lotus_lantern": (265.0, -12.0),
    "weapon_celestial_guqin": (320.0, -32.0),
    "weapon_moon_dagger": (265.0, -36.0),
    "weapon_bamboo_bow": (360.0, -24.0),
    "weapon_crimson_spear": (410.0, -42.0),
    "weapon_snowflake_wand": (285.0, -28.0),
    "weapon_wave_fan": (245.0, -22.0),
    "weapon_star_luopan": (255.0, -16.0),
    "weapon_crimson_bell_fan": (245.0, -26.0),
    "weapon_osmanthus_lantern": (255.0, -10.0),
    "weapon_crescent_harp": (260.0, -18.0),
    "weapon_acorn_bell": (215.0, -10.0),
    "weapon_fox_mask": (215.0, -16.0),
    "weapon_jade_chime_ring": (255.0, -16.0),
    "weapon_dew_vase": (225.0, -12.0),
}


def _build_profile(rig_id: str, spec: dict) -> dict:
    src = PROFILES_DIR / spec["template_profile"]
    prof = copy.deepcopy(json.loads(src.read_text(encoding="utf-8")))
    prof["characterId"] = rig_id
    prof["psbFilename"] = f"{rig_id}_rig.psb"
    old_weapon, old_prop = prof["weaponsCellNames"]
    new_weapon, new_prop = spec["weapons"]
    prof["weaponsCellNames"] = [new_weapon, new_prop]
    for p in prof["layout"]["parts"]:
        if p["id"] == old_weapon:
            p["id"] = new_weapon
            if new_weapon in WEAPON_TUNING:
                p["targetHeight"], p["restAngle"] = WEAPON_TUNING[new_weapon]
        elif p["id"] == old_prop:
            p["id"] = new_prop
        elif rig_id == "14-feierling" and p["id"] == "skirt_back":
            # Fluffy fox tail mounted behind pelvis
            p["pivot"] = [0.22, 0.72]
            p["targetHeight"] = 290.0
            p["offset"] = [-48.0, -18.0]
    # Pets stand slightly more compact (~116 PPU, matching existing 2DRig pets)
    if spec["kind"] == "pet":
        prof["layout"]["pixelsPerUnit"] = 116.0
    else:
        prof["layout"]["pixelsPerUnit"] = 104.0
    return prof


def run_stage_profiles(only: set[str] | None) -> None:
    count = 0
    for rig_id, spec in ALL_SPECS.items():
        if only and rig_id not in only and spec["kind"] not in only:
            continue
        prof = _build_profile(rig_id, spec)
        out = PROFILES_DIR / f"{rig_id}.json"
        out.write_text(json.dumps(prof, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        count += 1
    w3.log(f"Generated {count} legacy 2DRig profile(s) in {PROFILES_DIR}")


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
        "Every single one of the 6 cells MUST contain ONLY its single isolated detached part facing 3/4 right: "
        f"Top-Left (col 1, row 1): ONLY detached chibi head with normal expression ({grid[0]}, {spec['head_lock']}, NO neck, NO body, NO emblem); "
        f"Top-Center (col 2, row 1): ONLY identical detached chibi head with cute squeezed-shut wincing hit expression ({grid[1]}, {spec['head_lock']}, NO body, NO emblem); "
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
        "(template sheet). CRITICAL IDENTITY & ART STYLE LOCK: Preserve 100% faithfully the EXACT original art style, "
        "lineart/brushwork, cloth materials, shading, and colors of Reference Image 2 (character master) and Reference Image 3 (Sheet A). "
        "Every cell MUST contain ONLY its isolated detached part facing right: "
        f"Top-Left (col 1, row 1): ONLY detached {spec['arm_front']} (holding nothing); "
        f"Top-Center (col 2, row 1): ONLY detached {spec['arm_back']} (holding nothing); "
        f"Top-Right (col 3, row 1): ONLY detached {spec['skirt_back']} (keep compact inside Top-Right cell, do NOT overlap Top-Center); "
        f"Bottom-Left (col 1, row 2): ONLY detached {spec['leg_front']}; "
        f"Bottom-Center (col 2, row 2): ONLY detached {spec['leg_back']}; "
        f"Bottom-Right (col 3, row 2): TWO well-separated upright items side-by-side — LEFT item: {spec['weapon']} "
        f"(upright vertical); RIGHT item: {spec['prop']} (generous transparent gap from left item)."
    )


def _prepare_masters(image_repo: Path, only: set[str] | None) -> list[dict]:
    tpl_a = image_repo / "qdao_original_roster_v14_hd/action-remake-20261001/characters/01_ice_sword_girl/unity_2d_rig/sheets/sheet_a_core_parts.png"
    tpl_b = image_repo / "qdao_original_roster_v14_hd/action-remake-20261001/characters/01_ice_sword_girl/unity_2d_rig/sheets/sheet_b_limbs_weapons.png"
    if not (tpl_a.is_file() and tpl_b.is_file()):
        raise FileNotFoundError(f"Missing 01_ice_sword_girl templates: {tpl_a} / {tpl_b}")

    base_dir = image_repo / "designs" / OUT_DIR_NAME
    rigs = []
    for rig_id, spec in ALL_SPECS.items():
        if only and rig_id not in only and spec["kind"] not in only:
            continue
        prof_path = PROFILES_DIR / f"{rig_id}.json"
        if not prof_path.is_file():
            raise FileNotFoundError(f"Missing profile {prof_path} (run --stage profiles first)")
        prof = json.loads(prof_path.read_text(encoding="utf-8"))
        rig_dir = base_dir / rig_id
        rig_dir.mkdir(parents=True, exist_ok=True)
        master_dst = rig_dir / "master.png"
        portrait_dst = rig_dir / "portrait_1024.png"
        src_master = CLIENT_ROOT / spec["master_rel"]
        src_portrait = CLIENT_ROOT / spec["portrait_rel"]
        if not master_dst.is_file():
            if not src_master.is_file():
                raise FileNotFoundError(f"Missing source master for {rig_id}: {src_master}")
            shutil.copy2(src_master, master_dst)
        if not portrait_dst.is_file():
            if not src_portrait.is_file():
                raise FileNotFoundError(f"Missing source portrait for {rig_id}: {src_portrait}")
            shutil.copy2(src_portrait, portrait_dst)
        rigs.append({
            "id": rig_id,
            "spec": spec,
            "dir": rig_dir,
            "profile": prof_path,
            "tpl_a": tpl_a,
            "tpl_b": tpl_b,
            "prompt_a": _prompt_sheet_a(spec, prof),
            "prompt_b": _prompt_sheet_b(spec),
        })
    return rigs


def run_stage_sheets(image_repo: Path, workers: int, only: set[str] | None) -> None:
    rigs = _prepare_masters(image_repo, only)
    w3.log(f"=== Legacy Original 2DRig Stage 2 (Sheet A + B): {len(rigs)} rigs ({len(rigs)*2} sheets), workers={workers} ===")

    def _work(rig: dict) -> str:
        master = rig["dir"] / "master.png"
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

    qa_dir = image_repo / "designs" / QA_DIR_NAME
    qa_dir.mkdir(parents=True, exist_ok=True)
    sa_items = [(f"{r['id']} A", r["dir"] / "sheets" / "sheet_a_core_parts.png") for r in rigs]
    sb_items = [(f"{r['id']} B", r["dir"] / "sheets" / "sheet_b_limbs_weapons.png") for r in rigs]
    w3.build_contact_sheet(sa_items, qa_dir / "stage2_sheets_a.png", cols=4)
    w3.build_contact_sheet(sb_items, qa_dir / "stage2_sheets_b.png", cols=4)
    w3.log(f"Stage 2 complete (errors={len(errors)}), QA sheets in {qa_dir}")
    if errors:
        raise RuntimeError(f"Stage 2 had {len(errors)} error(s): {errors[:3]}")


def run_stage_pack(image_repo: Path, only: set[str] | None) -> None:
    rigs = _prepare_masters(image_repo, only)
    w3.log(f"=== Legacy Original 2DRig Stage 3 (Pack + Unity Sync): {len(rigs)} rigs ===")
    char_res_dir = CLIENT_ROOT / "Assets/Resources/World/Characters/2DRig"
    pet_res_dir = CLIENT_ROOT / "Assets/Resources/World/Pets/2DRig"
    char_res_dir.mkdir(parents=True, exist_ok=True)
    pet_res_dir.mkdir(parents=True, exist_ok=True)

    # Ensure already-rigged 01_ice_sword_girl also has her 1024x1024 2DRig portrait before old roster removal
    ice_dst = char_res_dir / "01_ice_sword_girl_portrait.png"
    ice_src = CLIENT_ROOT / "Assets/Resources/World/Characters/QdaoOriginalRosterV13/01_ice_sword_girl/portrait.png"
    if not ice_dst.is_file() and ice_src.is_file():
        shutil.copy2(ice_src, ice_dst)
        rig_builder.write_unity_meta(ice_dst, CLIENT_ROOT, is_sprite=True)
        w3.log("  [PORTRAIT] Synced 01_ice_sword_girl_portrait.png -> Characters/2DRig")

    for rig in rigs:
        sa = rig["dir"] / "sheets" / "sheet_a_core_parts.png"
        sb = rig["dir"] / "sheets" / "sheet_b_limbs_weapons.png"
        is_pet = rig["spec"]["kind"] == "pet"
        subdir = "Pets/2DRig" if is_pet else "Characters/2DRig"
        summary = rig_builder.build_rig_package(
            source_root=None,
            sheet_a=sa,
            sheet_b=sb,
            output_dir=rig["dir"] / "package",
            unity_project_root=CLIENT_ROOT,
            profile_path=rig["profile"],
            unity_art_subdir=subdir,
        )
        src_p = rig["dir"] / "portrait_1024.png"
        res_dir = pet_res_dir if is_pet else char_res_dir
        dst_p = res_dir / f"{rig['id']}_portrait.png"
        shutil.copy2(src_p, dst_p)
        rig_builder.write_unity_meta(dst_p, CLIENT_ROOT, is_sprite=True)
        w3.log(f"  [PACKED] {rig['id']} ({subdir}) -> parts={summary['partCount']} clips={summary['clips30fps']}")

    qa_dir = image_repo / "designs" / QA_DIR_NAME
    char_items = [
        (f"{r['id']} ({r['spec']['zh']})", r["dir"] / "package/previews/assembled_neutral.png")
        for r in rigs if r["spec"]["kind"] == "character"
    ]
    pet_items = [
        (f"{r['id']} ({r['spec']['zh']})", r["dir"] / "package/previews/assembled_neutral.png")
        for r in rigs if r["spec"]["kind"] == "pet"
    ]
    if char_items:
        w3.build_contact_sheet(char_items, qa_dir / "stage3_assembled_chars.png", cols=4)
    if pet_items:
        w3.build_contact_sheet(pet_items, qa_dir / "stage3_assembled_pets.png", cols=4)
    w3.log(f"Stage 3 complete: packed={len(rigs)}, QA sheets in {qa_dir}")


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--stage", required=True, choices=["profiles", "sheets", "pack"])
    ap.add_argument("--workers", type=int, default=3)
    ap.add_argument("--only", type=str, default="")
    ap.add_argument("--image-repo", type=Path, default=DEFAULT_IMAGE_REPO)
    args = ap.parse_args()
    only = {s.strip() for s in args.only.split(",") if s.strip()} or None
    if args.stage == "profiles":
        run_stage_profiles(only)
    elif args.stage == "sheets":
        run_stage_sheets(args.image_repo, args.workers, only)
    elif args.stage == "pack":
        run_stage_pack(args.image_repo, only)


if __name__ == "__main__":
    main()
