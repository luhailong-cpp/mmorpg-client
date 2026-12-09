#!/usr/bin/env python3
"""Resumable Style 5 (Soft Pastel / Warm Gouache Guofeng, prefix sp_) 32-hero 2D Rig art pipeline.

Reuses core helpers from run_wave3_art_pipeline.py & run_wave4_art_pipeline.py to deliver:
- 32 Playable Heroes (sp_01_sun_wukong .. sp_32_ruan_xiaoqi), all with 30fps run + 4 battle clips
- Locked to the user's Warm Gouache / Soft Pastel Guofeng style anchors (female / cute male / heroic male / scholar)
"""
from __future__ import annotations

import argparse
from concurrent.futures import ThreadPoolExecutor, as_completed
import json
from pathlib import Path
import shutil
import sys

SCRIPT_DIR = Path(__file__).resolve().parent
sys.path.insert(0, str(SCRIPT_DIR))
import build_2d_rig_assets as rig_builder  # noqa: E402
import run_wave3_art_pipeline as w3  # noqa: E402
import run_wave4_art_pipeline as w4  # noqa: E402

CLIENT_ROOT = w3.CLIENT_ROOT
DEFAULT_IMAGE_REPO = w3.DEFAULT_IMAGE_REPO
STYLE5_DIR_NAME = "four-classics-soft-pastel-2d-rig"
STYLE5_QA_DIR_NAME = "four-classics-soft-pastel-qa-20261207"

STYLE5_ART_DESC = (
    "warm cozy hand-painted Chinese gouache & soft pastel storybook Q-chibi RPG character matching the EXACT art "
    "style, linework, palette, and proportions of the reference character(s): 2.2-to-2.4-head-tall adorable plump-"
    "cheeked chibi doll proportions, soft warm espresso-brown hand-inked outlines (NEVER harsh pure-black lines), "
    "velvety matte watercolor-gouache silk shading with gentle warm peach-blush cheeks, luminous warm amber-chestnut "
    "eyes, harmonious muted warm-ivory cream, soft terracotta-coral, dusty peach-pink, celadon-sage jade, and matte "
    "antique-gold cloud embroidery (STRICTLY NO neon saturation, NO glossy plastic specular shine, NO glowing aura "
    "halo, NO harsh white bloom, NO text, NO Chinese characters)"
)

# Canonical 01..16 Four-Classics hero specs matching wxq_01..16 sheetAGrid & sheetBGrid exact part slots
WAVE12_HERO_SPECS = {
    "01_sun_wukong": {
        "zh": "孙悟空", "book": "西游",
        "desc": (
            "lively heroic Q-chibi Monkey King Sun Wukong, cheerful confident smile, warm golden-chestnut fluffy "
            "monkey hair with golden phoenix-feather headband crown and two soft terracotta-red pheasant plumes, "
            "warm cream-ivory muted-terracotta and antique-gold cloud-embroidered martial tunic with tiger-pattern "
            "sash and fluffy warm-brown monkey tail, holding an ornamental gilded crimson-gold Ruyi staff prop, "
            "small matte antique-gold cloud medallion emblem"
        ),
        "cell_0_2": "flowing muted terracotta-crimson and antique-gold shoulder cape scarf",
        "cell_1_0": "fluffy curving warm-chestnut monkey tail with soft golden fur tuft",
        "torso": "SLEEVELESS warm cream-ivory terracotta-red and antique-gold martial tunic bodice (NO sleeves)",
        "skirt_front": "layered tiger-motif ochre-cream and muted-terracotta front martial waist skirt",
        "skirt_back": "sweeping muted-terracotta and antique-gold back cloak skirt hem",
        "arm_front": "front right warm-ivory and antique-gold bracer sleeve with empty gripping hand",
        "arm_back": "back left warm-ivory and antique-gold bracer sleeve with lively open hand",
        "leg_front": "front right leg in cream trouser and warm-brown gold-trimmed cloud boot",
        "leg_back": "back left leg in cream trouser and warm-brown gold-trimmed cloud boot",
        "weapon": "ornamental antique-gold and muted-crimson cloud-carved Ruyi ceremonial staff prop",
        "prop": "floating matte antique-gold auspicious cloud medallion emblem",
    },
    "02_zhao_yun": {
        "zh": "赵云", "book": "三国",
        "desc": (
            "noble dashing Q-chibi general Zhao Yun, calm warm smile, dark chestnut hair tied high in a matte-silver "
            "dragon crown with soft celadon-blue silk ribbons, warm parchment-ivory soft-silver and muted-celadon-blue "
            "cloud-scale light armor robe and flowing pale-azure cape, holding an ornamental antique-silver dragon "
            "ceremonial long spear prop, small matte celadon-silver dragon medallion emblem"
        ),
        "cell_0_2": "flowing dark-chestnut back ponytail with soft celadon-blue crown ribbons",
        "cell_1_0": "muted celadon-blue and parchment-ivory cloud-trimmed shoulder cape",
        "torso": "SLEEVELESS parchment-ivory antique-silver and muted-celadon scale armor bodice (NO sleeves)",
        "skirt_front": "layered antique-silver and pale-celadon cloud-patterned front armor skirt",
        "skirt_back": "sweeping muted celadon-blue and ivory back cape hem",
        "arm_front": "front right ivory and matte-silver bracer sleeve with empty gripping hand",
        "arm_back": "back left ivory and matte-silver bracer sleeve with steady open hand",
        "leg_front": "front right leg in cream trouser and muted-slate silver-trimmed boot",
        "leg_back": "back left leg in cream trouser and muted-slate silver-trimmed boot",
        "weapon": "ornamental antique-silver and celadon-tasseled ceremonial long spear prop",
        "prop": "floating matte silver-and-celadon coiled dragon medallion emblem",
    },
    "03_wu_song": {
        "zh": "武松", "book": "水浒",
        "desc": (
            "bold warm-hearted Q-chibi hero Wu Song, cheerful fearless grin, tousled chestnut hair bound with a "
            "muted-terracotta and antique-gold martial headband, sturdy warm-ivory olive-slate and burnt-ochre "
            "martial jacket with tiger-stripe sash and tied wine gourd at back, holding an ornamental twin ceremonial "
            "martial sabre prop, small matte ochre-gold tiger medallion emblem"
        ),
        "cell_0_2": "fluttering muted-terracotta and antique-gold martial headband back tails",
        "cell_1_0": "warm amber-ochre woven martial wine gourd with terracotta sash knot",
        "torso": "SLEEVELESS warm-ivory muted-slate and burnt-ochre martial vest bodice (NO sleeves)",
        "skirt_front": "layered warm-ochre and dark-olive tiger-trim front martial waist skirt",
        "skirt_back": "sweeping muted-slate and ochre back sash tail",
        "arm_front": "front right warm-ivory and dark-brown wrapped martial sleeve with empty gripping hand",
        "arm_back": "back left warm-ivory and dark-brown wrapped martial sleeve with clenched fist",
        "leg_front": "front right leg in soft slate trouser and warm-brown wrapped martial boot",
        "leg_back": "back left leg in soft slate trouser and warm-brown wrapped martial boot",
        "weapon": "ornamental antique-steel and warm-gold curved ceremonial martial sabre prop",
        "prop": "floating matte ochre-gold tiger crest medallion emblem",
    },
    "04_nezha": {
        "zh": "哪吒", "book": "封神",
        "desc": (
            "spirited adorable Q-chibi young deity Nezha, bright playful smile, cute twin round dark-chestnut hair "
            "buns tied with warm coral-red lotus ribbons, soft cream-ivory warm-coral-red and celadon-jade lotus-petal "
            "tunic with flowing coral silk ribbon sash, holding an ornamental warm-gold crimson-tasseled lotus spear "
            "prop, floating matte antique-gold ring emblem"
        ),
        "cell_0_2": "fluttering warm coral-red and antique-gold twin hair-bun silk ribbons",
        "cell_1_0": "graceful looping warm coral-peach and pale-gold silk floating ribbon scarf (Huntian Ling)",
        "torso": "SLEEVELESS warm-ivory coral-red and celadon-jade embroidered lotus tunic bodice (NO sleeves)",
        "skirt_front": "layered dusty-coral cream and antique-gold lotus-petal front martial skirt",
        "skirt_back": "fluttering soft-coral and pale-ivory lotus-petal back skirt hem",
        "arm_front": "front right cream and coral-trimmed sleeve with antique-gold bangle and empty gripping hand",
        "arm_back": "back left cream and coral-trimmed sleeve with playful open hand",
        "leg_front": "front right leg in cream trouser and warm-coral gold-cloud soft boot",
        "leg_back": "back left leg in cream trouser and warm-coral gold-cloud soft boot",
        "weapon": "ornamental antique-gold and coral-tasseled fire-lotus ceremonial spear prop",
        "prop": "floating matte antique-gold lotus ring medallion emblem",
    },
    "05_tieshan_gongzhu": {
        "zh": "铁扇公主", "book": "西游",
        "desc": (
            "graceful poised FEMALE Q-chibi Princess Iron Fan (woman, soft rosy cheeks, gentle eyelashes), dark-"
            "chestnut hair styled in an elegant twin-loop cloud bun with pale-jade and antique-gold floral hairpins "
            "and sage-green ribbons, soft celadon-sage cream-ivory and warm-coral embroidered princess silk gown, "
            "holding an ornamental celadon-jade and antique-gold banana-leaf folding fan prop, small celadon wind emblem"
        ),
        "cell_0_2": "long flowing dark-chestnut back hair with sage-green and pale-gold silk ribbons",
        "cell_1_0": "graceful celadon-jade and antique-gold floral hair tassel ribbon",
        "torso": "SLEEVELESS soft celadon-sage cream-ivory and antique-gold embroidered princess bodice (NO sleeves)",
        "skirt_front": "layered pastel celadon-green cream and antique-gold cloud-embroidered front silk skirt",
        "skirt_back": "wide sweeping celadon-sage and ivory layered back gown hem",
        "arm_front": "front right pastel celadon and ivory wide silk sleeve with dainty holding hand",
        "arm_back": "back left pastel celadon and ivory wide silk sleeve with graceful open hand",
        "leg_front": "front right leg in soft ivory silk and celadon-gold embroidered petite shoe",
        "leg_back": "back left leg in soft ivory silk and celadon-gold embroidered petite shoe",
        "weapon": "ornamental pastel celadon-jade and antique-gold banana-leaf ceremonial fan prop",
        "prop": "floating matte celadon-and-gold swirling breeze medallion emblem",
    },
    "06_diao_chan": {
        "zh": "貂蝉", "book": "三国",
        "desc": (
            "enchanting sweet FEMALE Q-chibi beauty Diaochan (woman, soft rosy peach cheeks, big gentle warm-brown "
            "eyes), glossy dark-chestnut hair in double cloud loops adorned with blush-peach lotus hairpins and dusty-"
            "rose ribbons, soft blush-pink creamy-ivory celadon-jade and antique-gold flowing Tang-style silk dance "
            "dress, holding an ornamental ivory-and-gold embroidered peony round silk fan prop, small blossom emblem"
        ),
        "cell_0_2": "long cascading dark-chestnut back hair with dusty-rose and cream silk ribbons",
        "cell_1_0": "delicate blush-peach floral hairpin tassel and flowing rose silk ribbon",
        "torso": "SLEEVELESS soft blush-pink cream-ivory and celadon-jade embroidered silk bodice (NO sleeves)",
        "skirt_front": "layered blush-peach ivory and antique-gold cloud-embroidered ruffled front dance skirt",
        "skirt_back": "flowing blush-pink and creamy-ivory silk ribbon back skirt hem",
        "arm_front": "front right blush-pink and cream embroidered wide silk sleeve with dainty holding hand",
        "arm_back": "back left blush-pink and cream embroidered wide silk sleeve with graceful open hand",
        "leg_front": "front right plump cute leg in cream hem and rose-red gold-cloud embroidered little boot",
        "leg_back": "back left plump cute leg in cream hem and rose-red gold-cloud embroidered little boot",
        "weapon": "ornamental cream-and-gold embroidered pink peony round ceremonial silk fan prop",
        "prop": "floating matte blush-peach and antique-gold crescent blossom medallion emblem",
    },
    "07_hu_sanniang": {
        "zh": "扈三娘", "book": "水浒",
        "desc": (
            "spirited graceful FEMALE Q-chibi heroine Hu Sanniang (woman, rosy cheeks, bright determined warm-brown "
            "eyes), dark-chestnut hair in a high braided martial bun with peach-coral pheasant plumes and antique-gold "
            "jade clasp, soft dusty-rose parchment-ivory and muted-jade embroidered light female warrior tunic, holding "
            "an ornamental gilded ivory-and-coral ceremonial twin curved sword prop, small jade ribbon knot emblem"
        ),
        "cell_0_2": "flowing dark-chestnut back ponytail with dusty-coral and ivory martial hair ribbons",
        "cell_1_0": "graceful dusty-coral and pale-jade beaded hair tassel ribbon",
        "torso": "SLEEVELESS dusty-rose cream-ivory and antique-gold embroidered female light armor bodice (NO sleeves)",
        "skirt_front": "layered dusty-coral cream and soft-jade cloud-trimmed front martial skirt",
        "skirt_back": "fluttering dusty-rose and parchment-ivory back martial cloak skirt",
        "arm_front": "front right cream and dusty-coral bracer sleeve with empty gripping hand",
        "arm_back": "back left cream and dusty-coral bracer sleeve with poised open hand",
        "leg_front": "front right leg in cream trouser and warm-rose antique-gold embroidered boot",
        "leg_back": "back left leg in cream trouser and warm-rose antique-gold embroidered boot",
        "weapon": "ornamental antique-gold and dusty-coral twin-ribbon ceremonial sabre prop",
        "prop": "floating matte celadon-jade and peach silk knot medallion emblem",
    },
    "08_daji": {
        "zh": "苏妲己", "book": "封神",
        "desc": (
            "charming sweet FEMALE Q-chibi Su Daji (woman, rosy peach cheeks, gentle playful warm-amber eyes), dark-"
            "chestnut hair with soft cream-tipped cute fox-ear ornaments, dusty-lavender peach-blossom and gold pins, "
            "soft wisteria-lilac cream-ivory and dusty-peach embroidered court silk dress with big fluffy cream-and-"
            "peach fox tail, holding an ornamental lilac-gold floral folding fan prop, small pastel fox-blossom emblem"
        ),
        "cell_0_2": "long silky dark-chestnut back hair with dusty-lilac and cream silk ribbons",
        "cell_1_0": "big super-fluffy creamy-ivory and soft-peach curving chibi fox tail",
        "torso": "SLEEVELESS dusty-lilac cream-ivory and antique-gold embroidered court silk bodice (NO sleeves)",
        "skirt_front": "layered soft wisteria-lavender blush-peach and antique-gold ruffled front silk skirt",
        "skirt_back": "flowing dusty-lilac and ivory silk back gown hem",
        "arm_front": "front right pastel-lilac and ivory flowing wide silk sleeve with dainty holding hand",
        "arm_back": "back left pastel-lilac and ivory flowing wide silk sleeve with graceful open hand",
        "leg_front": "front right cute leg in soft ivory and lilac-gold embroidered petite court shoe",
        "leg_back": "back left cute leg in soft ivory and lilac-gold embroidered petite court shoe",
        "weapon": "ornamental dusty-lilac ivory and antique-gold blossom ceremonial folding fan prop",
        "prop": "floating matte peach-lavender and antique-gold fox-flower medallion emblem",
    },
    "09_lv_bu": {
        "zh": "吕布", "book": "三国",
        "desc": (
            "mighty dashing Q-chibi warrior Lu Bu, proud confident smile, dark-chestnut hair under a matte antique-gold "
            "war crown with two sweeping warm-terracotta and ochre pheasant plumes, warm-charcoal muted-terracotta "
            "cream-ivory and antique-gold cloud-scale armor robe and flowing terracotta cape, holding an ornamental "
            "antique-gold crimson-tasseled crescent halberd prop, small matte gold war-crest emblem"
        ),
        "cell_0_2": "two graceful sweeping warm-terracotta and antique-gold crown pheasant plumes",
        "cell_1_0": "wide flowing muted-terracotta and antique-gold cloud-bordered warrior shoulder cape",
        "torso": "SLEEVELESS charcoal-brown antique-gold and muted-terracotta scale armor bodice (NO sleeves)",
        "skirt_front": "layered antique-gold cream and muted-terracotta front war-armor skirt",
        "skirt_back": "wide sweeping muted-terracotta and warm-charcoal back cape hem",
        "arm_front": "front right charcoal-brown and antique-gold armored sleeve with empty gripping hand",
        "arm_back": "back left charcoal-brown and antique-gold armored sleeve with proud fist",
        "leg_front": "front right leg in cream trouser and charcoal-gold sturdy war boot",
        "leg_back": "back left leg in cream trouser and charcoal-gold sturdy war boot",
        "weapon": "ornamental antique-gold and terracotta-tasseled Fangtian crescent ceremonial halberd prop",
        "prop": "floating matte antique-gold and terracotta warrior crest medallion emblem",
    },
    "10_guan_yu": {
        "zh": "关羽", "book": "三国",
        "desc": (
            "dignified warm Q-chibi general Guan Yu, serene righteous smile and neat flowing dark-chestnut beard, "
            "classic sage-green silk headscarf cap with antique-gold cloud clasp, sage-celadon parchment-ivory and "
            "antique-gold dragon-cloud armor robe and soft sage cape, holding an ornamental sage-and-gold crescent "
            "polearm prop, small matte celadon-jade dragon medallion emblem"
        ),
        "cell_0_2": "flowing dark-chestnut back hair with sage-green headscarf silk ribbons",
        "cell_1_0": "soft sage-green and antique-gold cloud-trimmed general shoulder cape",
        "torso": "SLEEVELESS sage-green parchment-ivory and antique-gold dragon-cloud armor bodice (NO sleeves)",
        "skirt_front": "layered sage-celadon cream and antique-gold front general armor skirt",
        "skirt_back": "sweeping sage-green and warm-ivory back robe cloak hem",
        "arm_front": "front right sage-green and antique-gold bracer sleeve with empty gripping hand",
        "arm_back": "back left sage-green and antique-gold bracer sleeve with poised open hand",
        "leg_front": "front right leg in soft sage trouser and dark-brown antique-gold boot",
        "leg_back": "back left leg in soft sage trouser and dark-brown antique-gold boot",
        "weapon": "ornamental matte-jade and antique-gold Green Dragon ceremonial polearm prop",
        "prop": "floating matte celadon-jade coiled dragon medallion emblem",
    },
    "11_zhuge_liang": {
        "zh": "诸葛亮", "book": "三国",
        "desc": (
            "serene wise Q-chibi master strategist Zhuge Liang (MATCH THE SCHOLAR REFERENCE CLOSELY!), calm wise "
            "gentle expression with neat small goatee and mustache, tall folded warm espresso-brown antique-gold-"
            "striped scholar silk crown with celadon-jade cloud clasp and sage-celadon flowing ribbons, warm cream-"
            "ivory celadon-jade and matte antique-gold cloud-and-star embroidered wide-sleeved scholar robe (NO "
            "Taoist taiji symbol, purely historical Three Kingdoms strategist), holding a fluffy snow-cream feather "
            "fan with jade-gold handle and small bronze-celadon star-compass disc"
        ),
        "cell_0_2": "flowing dark-chestnut back hair with sage-celadon cloud-patterned crown ribbons",
        "cell_1_0": "soft celadon-jade cream-ivory and antique-gold scholar shoulder shawl",
        "torso": "SLEEVELESS cream-ivory celadon-jade and antique-gold cloud-embroidered scholar bodice (NO sleeves)",
        "skirt_front": "layered warm cream-ivory celadon-jade and star-patterned front scholar robe panel",
        "skirt_back": "wide sweeping celadon-jade and warm-ivory back scholar robe hem",
        "arm_front": "front right wide flowing cream-ivory and celadon-trimmed scholar sleeve with holding hand",
        "arm_back": "back left wide flowing cream-ivory and celadon-trimmed scholar sleeve with open palm",
        "leg_front": "front right leg in loose ivory trouser and warm-brown antique-gold scholar boot",
        "leg_back": "back left leg in loose ivory trouser and warm-brown antique-gold scholar boot",
        "weapon": "fluffy snow-cream white feather fan with antique-gold jade-gemmed handle and celadon tassel",
        "prop": "floating matte celadon-and-bronze eight-point star compass disc emblem",
    },
    "12_lin_chong": {
        "zh": "林冲", "book": "水浒",
        "desc": (
            "upright gallant Q-chibi martial instructor Lin Chong, composed noble smile and neat light stubble, "
            "warm espresso-slate Song military cap with antique-silver and muted-crimson ribbon, parchment-ivory "
            "slate-blue and muted-terracotta snow-cloud light armor coat and flowing slate cape, holding an "
            "ornamental antique-silver crimson-tasseled ceremonial long spear prop, small snowflake-jade emblem"
        ),
        "cell_0_2": "ONLY loose flowing dark-chestnut back hair strands and muted-crimson ribbon tails (STRICTLY NO hat, NO cap, NO helmet)",
        "cell_1_0": "muted slate-blue and warm-ivory fur-trimmed winter shoulder cape",
        "torso": "SLEEVELESS slate-blue parchment-ivory and antique-silver instructor armor bodice (NO sleeves)",
        "skirt_front": "layered slate-blue cream and antique-silver front martial armor skirt",
        "skirt_back": "sweeping slate-blue and warm-ivory back cloak hem",
        "arm_front": "front right warm-ivory and slate-blue bracer sleeve with empty gripping hand",
        "arm_back": "back left warm-ivory and slate-blue bracer sleeve with steady open hand",
        "leg_front": "front right leg in cream trouser and dark-umber silver-trimmed boot",
        "leg_back": "back left leg in cream trouser and dark-umber silver-trimmed boot",
        "weapon": "ornamental antique-silver and muted-crimson tasseled ceremonial serpent spear prop",
        "prop": "floating matte frost-ivory and slate-blue snowflake medallion emblem",
    },
    "13_lu_zhishen": {
        "zh": "鲁智深", "book": "水浒",
        "desc": (
            "jolly hearty Q-chibi heroic monk Lu Zhishen, warm booming smile, round rosy face with neat dark-brown "
            "stubble and antique-bronze crescent headband, warm-ochre earthy-terracotta and cream-ivory traveling "
            "martial monk robe with large wooden prayer beads around neck, holding an ornamental antique-bronze "
            "ceremonial monk staff prop, small matte bronze-gold bell medallion emblem"
        ),
        "cell_0_2": "fluttering muted-terracotta and warm-ochre headband ribbons",
        "cell_1_0": "earthy terracotta-ochre traveling monk shoulder shawl with wooden beads",
        "torso": "SLEEVELESS warm-ochre cream-ivory and muted-terracotta martial monk robe bodice (NO sleeves)",
        "skirt_front": "layered earthy-ochre and warm-terracotta belted front monk robe skirt",
        "skirt_back": "sweeping warm-ochre and cream back monk robe hem",
        "arm_front": "front right cream and warm-ochre rolled martial sleeve with empty gripping hand",
        "arm_back": "back left cream and warm-ochre rolled martial sleeve with hearty fist",
        "leg_front": "front right leg in cream trouser and warm-brown monk cloth boot",
        "leg_back": "back left leg in cream trouser and warm-brown monk cloth boot",
        "weapon": "ornamental antique-bronze ringed ceremonial monk staff prop",
        "prop": "floating matte antique-bronze auspicious bell and bead medallion emblem",
    },
    "14_li_kui": {
        "zh": "李逵", "book": "水浒",
        "desc": (
            "boisterous adorable burly Q-chibi hero Li Kui, big cheerful grin, spiky dark-chestnut hair tied with "
            "a muted-terracotta cloth bandana, sturdy warm-charcoal burnt-ochre and parchment-ivory sleeveless-vest "
            "hero tunic with red sash, holding an ornamental antique-iron ceremonial short axe prop, accompanied by "
            "a matching off-hand ornamental mini ceremonial axe emblem"
        ),
        "cell_0_2": "fluttering muted-terracotta and ochre cloth bandana back tails",
        "cell_1_0": "wide knotted terracotta-red and antique-gold back waist sash ribbon",
        "torso": "SLEEVELESS warm-charcoal parchment-ivory and burnt-ochre sturdy martial vest bodice (NO sleeves)",
        "skirt_front": "layered charcoal-brown terracotta and antique-gold front hero waist skirt",
        "skirt_back": "sweeping charcoal-brown and terracotta back sash hem",
        "arm_front": "front right cream and warm-charcoal wrist-wrapped strong arm with empty gripping hand",
        "arm_back": "back left cream and warm-charcoal wrist-wrapped strong arm with cheerful fist",
        "leg_front": "front right leg in slate-brown trouser and sturdy bronze-trimmed boot",
        "leg_back": "back left leg in slate-brown trouser and sturdy bronze-trimmed boot",
        "weapon": "ornamental antique-iron and brass-studded ceremonial short axe prop (main hand)",
        "prop": "matching ornamental antique-iron ceremonial short axe prop (off hand)",
    },
    "15_erlangshen": {
        "zh": "二郎神", "book": "封神",
        "desc": (
            "regal composed Q-chibi celestial general Erlang Shen, serene noble expression with delicate painted "
            "golden-amber third-eye mark on forehead, dark-chestnut hair under an antique-gold silver phoenix-wing "
            "coronet, parchment-ivory antique-gold and soft-indigo cloud-pattern celestial armor robe and flowing "
            "pale-indigo cape, holding an ornamental antique-silver gold three-pointed ceremonial spear prop, small "
            "matte gold-indigo celestial eye medallion emblem"
        ),
        "cell_0_2": "flowing dark-chestnut back hair with antique-gold and soft-indigo coronet ribbons",
        "cell_1_0": "soft pale-indigo and antique-gold cloud-trimmed celestial shoulder cape",
        "torso": "SLEEVELESS parchment-ivory antique-gold and soft-indigo celestial scale armor bodice (NO sleeves)",
        "skirt_front": "layered antique-gold cream and soft-indigo cloud-embroidered front armor skirt",
        "skirt_back": "sweeping pale-indigo and parchment-ivory back celestial cape hem",
        "arm_front": "front right ivory and antique-gold armored bracer sleeve with empty gripping hand",
        "arm_back": "back left ivory and antique-gold armored bracer sleeve with poised open hand",
        "leg_front": "front right leg in ivory trouser and muted-indigo antique-gold cloud boot",
        "leg_back": "back left leg in ivory trouser and muted-indigo antique-gold cloud boot",
        "weapon": "ornamental antique-silver and antique-gold three-pointed double-edged ceremonial spear prop",
        "prop": "floating matte antique-gold and soft-indigo celestial cloud-eye medallion emblem",
    },
    "16_sha_wujing": {
        "zh": "沙悟净", "book": "西游",
        "desc": (
            "gentle dependable Q-chibi river guardian Sha Wujing, kind warm smile and neat dark-brown beard, "
            "antique-gold crescent brow circlet, soft river-teal parchment-ivory and muted-amber traveling robe with "
            "decorative round warm-amber wooden bead necklace (family-friendly beads, NO skulls), holding an "
            "ornamental antique-gold river-teal crescent ceremonial spade staff prop, small river-pearl emblem"
        ),
        "cell_0_2": "fluttering soft river-teal and antique-gold headband back ribbons",
        "cell_1_0": "soft river-teal and warm-amber cloud-patterned traveling shoulder shawl",
        "torso": "SLEEVELESS river-teal parchment-ivory and muted-amber traveling robe bodice with wooden beads (NO sleeves)",
        "skirt_front": "layered river-teal cream and antique-gold wave-trimmed front traveling skirt",
        "skirt_back": "sweeping river-teal and warm-ivory back robe hem",
        "arm_front": "front right warm-ivory and river-teal cuffed traveling sleeve with empty gripping hand",
        "arm_back": "back left warm-ivory and river-teal cuffed traveling sleeve with steady open hand",
        "leg_front": "front right leg in soft ivory trouser and dark-brown teal-trimmed boot",
        "leg_back": "back left leg in soft ivory trouser and dark-brown teal-trimmed boot",
        "weapon": "ornamental antique-gold and river-teal crescent ceremonial spade staff prop",
        "prop": "floating matte river-teal and warm-pearl wave medallion emblem",
    },
}

# Build unified 32-hero spec table (01..16 + Wave 3 17..24 + Wave 4 25..32)
ALL_32_HERO_SPECS: dict[str, dict] = {}
for k, v in WAVE12_HERO_SPECS.items():
    ALL_32_HERO_SPECS[k] = v
for k, v in w3.HERO_SPECS.items():
    d = dict(v)
    d["cell_0_2"] = v["hair_back"]
    d["cell_1_0"] = v["cape_scarf"]
    ALL_32_HERO_SPECS[k] = d
for k, v in w4.WAVE4_HERO_SPECS.items():
    d = dict(v)
    d["cell_0_2"] = v["hair_back"]
    d["cell_1_0"] = v["cape_scarf"]
    ALL_32_HERO_SPECS[k] = d

# Honor the user's exact Style 5 Liu Bei & Zhou Yu references directly in their descriptions!
ALL_32_HERO_SPECS["17_liu_bei"]["desc"] = (
    "warm benevolent Q-chibi Shu sovereign Liu Bei (MATCH THE LIU BEI REFERENCE CLOSELY!), gentle kindly smile, "
    "plump rosy cheeks, neat dark-chestnut mustache and short chin beard, sage-green and matte antique-gold jade-"
    "gemmed Shu crown, warm parchment-ivory sage-jade and matte antique-gold cloud-embroidered Shu lord robe with "
    "warm vermilion-terracotta waist sash and jade clasp, holding twin antique-gold jade-hilted ceremonial swords, "
    "small matte celadon-gold benevolence medallion emblem"
)
ALL_32_HERO_SPECS["25_zhou_yu"]["desc"] = (
    "handsome dashing Q-chibi Wu grand commander Zhou Yu (MATCH THE ZHOU YU REFERENCE CLOSELY!), confident gentle "
    "smile, flowing wavy dark-chestnut hair tied in a high bun with antique-gold jade-center crown and muted "
    "terracotta-crimson cloud ribbons, warm parchment-ivory matte antique-gold scale armor tunic and muted "
    "terracotta-crimson flowing cloud cape with round celadon jade belt pendant, holding an ornamental crimson-gold "
    "Wu commander ceremonial sword prop (and bamboo tassel charm), small matte terracotta-gold phoenix medallion"
)

# 16 pairs with tailored archetype anchors from the user's 4 Style 5 references
# anchor keys: "female", "male_cute", "male_hero", "scholar"
STYLE5_HERO_PAIRS = [
    ("sp_pair01_wukong_zhaoyun", "01_sun_wukong", "02_zhao_yun", ["male_hero", "male_cute"]),
    ("sp_pair02_wusong_nezha", "03_wu_song", "04_nezha", ["male_hero", "male_cute"]),
    ("sp_pair03_tieshan_diaochan", "05_tieshan_gongzhu", "06_diao_chan", ["female"]),
    ("sp_pair04_husanniang_daji", "07_hu_sanniang", "08_daji", ["female"]),
    ("sp_pair05_lvbu_guanyu", "09_lv_bu", "10_guan_yu", ["male_hero", "male_cute"]),
    ("sp_pair06_zhugeliang_linchong", "11_zhuge_liang", "12_lin_chong", ["scholar", "male_hero"]),
    ("sp_pair07_luzhishen_likui", "13_lu_zhishen", "14_li_kui", ["male_cute", "male_hero"]),
    ("sp_pair08_erlangshen_shawujing", "15_erlangshen", "16_sha_wujing", ["male_hero", "male_cute"]),
    ("sp_pair09_liubei_zhangfei", "17_liu_bei", "18_zhang_fei", ["male_cute", "male_hero"]),
    ("sp_pair10_caocao_sunshangxiang", "19_cao_cao", "20_sun_shangxiang", ["male_cute", "female"]),
    ("sp_pair11_songjiang_wuyong", "21_song_jiang", "22_wu_yong", ["male_cute", "scholar"]),
    ("sp_pair12_lujunyi_yanqing", "23_lu_junyi", "24_yan_qing", ["male_hero", "male_cute"]),
    ("sp_pair13_zhouyu_machao", "25_zhou_yu", "26_ma_chao", ["male_hero", "female"]),
    ("sp_pair14_huangzhong_simayi", "27_huang_zhong", "28_sima_yi", ["male_cute", "scholar"]),
    ("sp_pair15_huarong_shijin", "29_hua_rong", "30_shi_jin", ["male_hero", "male_cute"]),
    ("sp_pair16_qinming_ruanxiaoqi", "31_qin_ming", "32_ruan_xiaoqi", ["male_hero", "male_cute"]),
]


def _anchor_paths(image_repo: Path) -> dict[str, Path]:
    base = image_repo / "designs" / STYLE5_DIR_NAME / "_style_anchor"
    return {
        "female": base / "sp_anchor_female.png",
        "male_cute": base / "sp_anchor_male_cute.png",
        "male_hero": base / "sp_anchor_male_hero.png",
        "scholar": base / "sp_anchor_scholar.png",
    }


def _prompt_pair(left_desc: str, right_desc: str) -> str:
    return (
        "2D RPG character concept sheet containing TWO distinct full-body Chinese classic Q-chibi heroes standing "
        "side-by-side on a 100% pure transparent RGBA background (wide empty transparent gap in the center between "
        "them, NO ground, NO cast shadow, NO text, NO Chinese characters, NO letters, NO UI frame). "
        f"ART STYLE (LOCK 100% TO THE REFERENCE IMAGE(S)): {STYLE5_ART_DESC}. "
        "Harmonize every outfit color into this warm matte antique-pastel gouache palette (soft ivory, muted coral/"
        "terracotta, celadon-sage, dusty rose, soft slate-indigo, antique gold — NEVER harsh neon). "
        "2.5D RPG 3/4 oblique facing-right standing pose (~24 degrees slight top-down angle, feet solidly grounded, "
        "full body from crown to boots with generous empty transparent margin). "
        f"LEFT CHARACTER: {left_desc}. RIGHT CHARACTER: {right_desc}. "
        "Zero Taoist motifs (NO Taoist robes, NO taiji yin-yang symbols). Clean pure transparent background only."
    )


def _prompt_sheet_a(spec: dict, profile: dict) -> str:
    grid = [x[0] for x in profile["sheetAGrid"]]
    return (
        "2D skeletal animation character parts sprite sheet in an EXACT 3-column x 2-row grid on a 100% pure "
        "transparent RGBA background (wide empty transparent margins between all 6 cells, NO grid lines, NO borders, "
        "NO text, NO letters, NO full-body character figure, NO floating emblem beside the head). "
        "CRITICAL LAYOUT LOCK: Match the EXACT 3x2 grid placement, orientation, scale, and separation of Reference Image 1 "
        "(template sheet). CRITICAL IDENTITY & ART STYLE LOCK: Match the EXACT character design, face, hair, colors, "
        "velvety matte gouache shading, and soft warm espresso-brown hand-inked outlines of Reference Image 2 (master). "
        f"STYLE: {STYLE5_ART_DESC}. "
        "Every single one of the 6 cells MUST contain ONLY its single isolated detached part facing 3/4 right: "
        f"Top-Left (col 1, row 1): ONLY detached chibi head with normal warm expression ({grid[0]}, NO neck, NO body, NO emblem); "
        f"Top-Center (col 2, row 1): ONLY identical detached chibi head with cute squeezed-shut wincing hit expression ({grid[1]}, NO body, NO emblem); "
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
        "(template sheet). CRITICAL IDENTITY & STYLE LOCK: Match the EXACT costume materials, muted warm gouache pastel "
        "palette, and soft espresso-brown lineart of Reference Image 2 (master) and Reference Image 3 (Sheet A). "
        f"STYLE: {STYLE5_ART_DESC}. "
        "Every cell MUST contain ONLY its isolated detached part facing right: "
        f"Top-Left (col 1, row 1): ONLY detached {spec['arm_front']} (holding nothing); "
        f"Top-Center (col 2, row 1): ONLY detached {spec['arm_back']} (holding nothing); "
        f"Top-Right (col 3, row 1): ONLY detached {spec['skirt_back']} (keep compact inside Top-Right cell, do NOT overlap Top-Center); "
        f"Bottom-Left (col 1, row 2): ONLY detached {spec['leg_front']}; "
        f"Bottom-Center (col 2, row 2): ONLY detached {spec['leg_back']}; "
        f"Bottom-Right (col 3, row 2): TWO well-separated upright items side-by-side — LEFT item: {spec['weapon']} "
        f"(upright vertical); RIGHT item: {spec['prop']} (matte antique-pastel medallion, generous gap from weapon)."
    )


def run_stage_masters(image_repo: Path, workers: int, only: set[str] | None) -> None:
    anchors = _anchor_paths(image_repo)
    base_dir = image_repo / "designs" / STYLE5_DIR_NAME
    qa_dir = image_repo / "designs" / STYLE5_QA_DIR_NAME
    qa_dir.mkdir(parents=True, exist_ok=True)

    tasks = []
    for pair_slug, l_id, r_id, a_keys in STYLE5_HERO_PAIRS:
        l_cid, r_cid = f"sp_{l_id}", f"sp_{r_id}"
        if only and l_id not in only and r_id not in only and l_cid not in only and r_cid not in only and pair_slug not in only:
            continue
        refs = [anchors[k] for k in a_keys]
        pair_out = base_dir / "_masters" / f"{pair_slug}.png"
        prompt = _prompt_pair(ALL_32_HERO_SPECS[l_id]["desc"], ALL_32_HERO_SPECS[r_id]["desc"])
        tasks.append((pair_slug, prompt, refs, pair_out, base_dir / l_cid / "master.png", base_dir / r_cid / "master.png"))

    w3.log(f"=== Style 5 Stage 1 (Masters): {len(tasks)} pair tasks (up to 32 heroes), workers={workers} ===")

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

    all_ids = list(ALL_32_HERO_SPECS.keys())
    for idx, chunk in enumerate((all_ids[:16], all_ids[16:]), 1):
        items = [(f"sp_{hid} ({ALL_32_HERO_SPECS[hid]['zh']})", base_dir / f"sp_{hid}" / "master.png") for hid in chunk]
        w3.build_contact_sheet(items, qa_dir / f"stage1_masters_part{idx}.png", cols=4)
    w3.log(f"Style 5 Stage 1 QA sheets written to {qa_dir} (errors={len(errors)})")
    if errors:
        raise RuntimeError(f"Style 5 Stage 1 had {len(errors)} error(s): {errors[:3]}")


def _enumerate_style5_rigs(image_repo: Path) -> list[dict]:
    tpl_a = image_repo / "qdao_original_roster_v14_hd/action-remake-20261001/characters/01_ice_sword_girl/unity_2d_rig/sheets/sheet_a_core_parts.png"
    tpl_b = image_repo / "qdao_original_roster_v14_hd/action-remake-20261001/characters/01_ice_sword_girl/unity_2d_rig/sheets/sheet_b_limbs_weapons.png"
    base_dir = image_repo / "designs" / STYLE5_DIR_NAME
    rigs = []
    for idx, (hid, spec) in enumerate(ALL_32_HERO_SPECS.items()):
        cid = f"sp_{hid}"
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
            "prompt_a": _prompt_sheet_a(spec, prof),
            "prompt_b": _prompt_sheet_b(spec),
        })
    return rigs


def run_stage_sheets(image_repo: Path, workers: int, only: set[str] | None) -> None:
    rigs = [r for r in _enumerate_style5_rigs(image_repo) if not only or r["id"] in only or r["base_id"] in only or r["group"] in only]
    w3.log(f"=== Style 5 Stage 2 (Sheet A + B): {len(rigs)} rigs ({len(rigs)*2} sheets), workers={workers} ===")

    def _work(rig):
        master = rig["dir"] / "master.png"
        if not master.is_file():
            raise FileNotFoundError(f"Missing master.png for {rig['id']}")
        sheet_a = rig["dir"] / "sheets" / "sheet_a_core_parts.png"
        sheet_b = rig["dir"] / "sheets" / "sheet_b_limbs_weapons.png"
        w3.call_openai_image(rig["prompt_a"], [rig["tpl_a"], master], sheet_a, size="1536x1024")
        w3.call_openai_image(rig["prompt_b"], [rig["tpl_b"], master, sheet_a], sheet_b, size="1536x1024")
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
    w3.log(f"Style 5 Stage 2 complete (errors={len(errors)})")
    if errors:
        raise RuntimeError(f"Style 5 Stage 2 had {len(errors)} error(s): {errors[:3]}")


def run_stage_pack(image_repo: Path, only: set[str] | None) -> None:
    rigs = [r for r in _enumerate_style5_rigs(image_repo) if not only or r["id"] in only or r["base_id"] in only or r["group"] in only]
    w3.log(f"=== Style 5 Stage 3 (Pack + Unity Sync): {len(rigs)} rigs ===")
    res_dir = CLIENT_ROOT / "Assets/Resources/World/Characters/2DRig"
    res_dir.mkdir(parents=True, exist_ok=True)
    for rig in rigs:
        sa = rig["dir"] / "sheets" / "sheet_a_core_parts.png"
        sb = rig["dir"] / "sheets" / "sheet_b_limbs_weapons.png"
        if not sa.is_file() or not sb.is_file():
            raise FileNotFoundError(f"Missing sheets for {rig['id']}")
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

    qa_dir = image_repo / "designs" / STYLE5_QA_DIR_NAME
    base_dir = image_repo / "designs" / STYLE5_DIR_NAME
    all_ids = list(ALL_32_HERO_SPECS.keys())
    for idx, chunk in enumerate((all_ids[:16], all_ids[16:]), 1):
        items = [(f"sp_{hid} ({ALL_32_HERO_SPECS[hid]['zh']})", base_dir / f"sp_{hid}" / "package/previews/assembled_neutral.png")
                 for hid in chunk if (base_dir / f"sp_{hid}" / "package/previews/assembled_neutral.png").is_file()]
        if items:
            w3.build_contact_sheet(items, qa_dir / f"stage3_assembled_part{idx}.png", cols=4)
    w3.log(f"Style 5 Stage 3 complete: packed={len(rigs)}, QA sheets in {qa_dir}")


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
