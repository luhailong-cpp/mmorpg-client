#!/usr/bin/env python3
"""Resumable Wave 4 (Three Kingdoms & Water Margin) gpt-image-2.6-sunburst art & 2D Rig orchestrator.

Reuses core helpers from run_wave3_art_pipeline.py to deliver 60 brand-new seats:
- 32 Playable Heroes (8 heroes x 4 styles, WITH 30fps run + 4 battle clips)
- 8 Battle-Only Pets (51..58, 4 battle clips, NO run)
- 8 Battle-Only Monsters/Bosses (m09..m16, 4 battle clips, NO run)
- 12 City NPCs (33..44, locked 2.5D ~24 deg top-down oblique perspective)
"""
from __future__ import annotations

import argparse
from concurrent.futures import ThreadPoolExecutor, as_completed
import hashlib
import json
from pathlib import Path
import shutil
import sys

from PIL import Image, ImageDraw

SCRIPT_DIR = Path(__file__).resolve().parent
sys.path.insert(0, str(SCRIPT_DIR))
import build_2d_rig_assets as rig_builder  # noqa: E402
import run_wave3_art_pipeline as w3  # noqa: E402

CLIENT_ROOT = w3.CLIENT_ROOT
DEFAULT_IMAGE_REPO = w3.DEFAULT_IMAGE_REPO
STYLE_CONFIGS = w3.STYLE_CONFIGS

WAVE4_HERO_SPECS = {
    "25_zhou_yu": {
        "zh": "周瑜", "book": "三国",
        "desc": (
            "graceful handsome young Wu grand commander Zhou Yu, confident warm smile, dark brown hair tied high "
            "with a crimson-gold phoenix jade crown and red-gold ribbons, snow-white brilliant-crimson and bright-gold "
            "cloud-embroidered Wu commander light-armor robe and flowing cape, holding an ornamental crimson-gold "
            "Wu commander ceremonial sword prop, floating glowing crimson-gold Chibi phoenix emblem"
        ),
        "hair_back": "flowing dark-brown back ponytail with crimson-gold phoenix crown ribbons",
        "cape_scarf": "brilliant-crimson and bright-gold embroidered Wu commander shoulder cape",
        "torso": "SLEEVELESS snow-white crimson and gold cloud-embroidered Wu commander bodice (NO sleeves)",
        "skirt_front": "layered crimson-white-gold commander front armor skirt with jade tassel",
        "skirt_back": "sweeping crimson and bright-gold back commander cloak hem",
        "arm_front": "front right snow-white and crimson gold-trimmed sleeve with empty gripping hand",
        "arm_back": "back left snow-white and crimson gold-trimmed sleeve with graceful open hand",
        "leg_front": "front right leg in ivory trouser and crimson-gold Wu commander boot",
        "leg_back": "back left leg in ivory trouser and crimson-gold Wu commander boot",
        "weapon": "ornamental crimson-and-gold Wu commander ceremonial sword prop",
        "prop": "floating crimson-gold Chibi fire-phoenix medallion emblem",
    },
    "26_ma_chao": {
        "zh": "马超", "book": "三国",
        "desc": (
            "dashing heroic Xiliang silver-armored general Ma Chao, bright determined smile, sleek dark hair under a "
            "gleaming white-silver lion-crest helmet with ice-blue flowing ribbons, snow-white gleaming-silver and "
            "sky-azure lion-motif light armor short robe and silver-blue cape, holding an ornamental silver-lion "
            "ceremonial long lance prop, floating icy-silver Xiliang lion wind emblem"
        ),
        "hair_back": "flowing dark back hair with ice-blue helmet ribbons",
        "cape_scarf": "sky-azure and gleaming-silver Xiliang short shoulder cape with white fur trim",
        "torso": "SLEEVELESS snow-white gleaming-silver and sky-azure lion-chestplate armor tunic (NO sleeves)",
        "skirt_front": "layered silver-plate and sky-azure lion-motif front waist tasset",
        "skirt_back": "sweeping sky-azure and white back cape hem",
        "arm_front": "front right silver-and-azure armored bracer sleeve with empty gripping hand",
        "arm_back": "back left silver-and-azure armored bracer sleeve with open hand",
        "leg_front": "front right leg in silver armored greave and sky-azure cloud boot",
        "leg_back": "back left leg in silver armored greave and sky-azure cloud boot",
        "weapon": "ornamental gleaming-silver lion-crest ceremonial long lance prop",
        "prop": "floating ice-blue and silver Xiliang lion medallion emblem",
    },
    "27_huang_zhong": {
        "zh": "黄忠", "book": "三国",
        "desc": (
            "vigorous cheerful Q-chibi veteran Shu archer general Huang Zhong, bright spirited eyes and neat fluffy "
            "snow-white beard, silver-white hair under a warm-bronze golden general helmet with crimson plume, "
            "snow-white warm-gold and crimson tiger-scale light armor short robe, holding an ornamental golden-bronze "
            "carved heavy ceremonial bow prop, floating radiant golden sun-arrow medallion emblem"
        ),
        "hair_back": "silver-white back hair with flowing crimson helmet plume",
        "cape_scarf": "crimson and warm-gold veteran archer shoulder cloak",
        "torso": "SLEEVELESS snow-white warm-gold and crimson bronze-scale light armor tunic (NO sleeves)",
        "skirt_front": "layered warm-gold and crimson front archer waist armor skirt",
        "skirt_back": "flowing crimson and warm-gold back veteran cloak hem",
        "arm_front": "front right bronze-gold archer bracer sleeve with empty gripping hand",
        "arm_back": "back left bronze-gold archer bracer sleeve with open archer hand",
        "leg_front": "front right leg in warm-gold armored greave and crimson-bronze boot",
        "leg_back": "back left leg in warm-gold armored greave and crimson-bronze boot",
        "weapon": "ornamental golden-bronze carved heavy ceremonial longbow prop",
        "prop": "floating radiant golden sun-arrow medallion emblem",
    },
    "28_sima_yi": {
        "zh": "司马懿", "book": "三国",
        "desc": (
            "composed sharp-witted Q-chibi Wei grand strategist Sima Yi, poised subtle smile, sleek ink-black hair "
            "under a midnight-indigo and silver-wolf crest nobleman crown with dark-violet ribbons (strictly noble "
            "strategist robe, NO Taoist robe, NO taiji yin-yang, NO talisman), snow-white deep-indigo and amethyst "
            "silver-cloud embroidered strategist robe and cape, holding an ornamental obsidian-silver feather folding "
            "fan prop, floating silver-violet wolf-star astrolabe medallion emblem"
        ),
        "hair_back": "sleek long ink-black back hair with deep-violet crown ribbons",
        "cape_scarf": "midnight-indigo and silver-trimmed strategist shoulder mantle",
        "torso": "SLEEVELESS snow-white deep-indigo and amethyst silver-embroidered strategist bodice (NO sleeves, NO taiji)",
        "skirt_front": "layered midnight-indigo and silver-cloud front strategist robe panels",
        "skirt_back": "wide sweeping deep-indigo and amethyst back cloak hem",
        "arm_front": "front right broad indigo-and-silver strategist sleeve with empty holding hand",
        "arm_back": "back left broad indigo-and-silver strategist sleeve with graceful open hand",
        "leg_front": "front right leg in dark-indigo trouser and silver-trimmed noble boot",
        "leg_back": "back left leg in dark-indigo trouser and silver-trimmed noble boot",
        "weapon": "ornamental obsidian-and-silver feather ceremonial folding fan prop",
        "prop": "floating silver-violet starry wolf-crest medallion emblem (no yin-yang)",
    },
    "29_hua_rong": {
        "zh": "花荣", "book": "水浒",
        "desc": (
            "handsome radiant Q-chibi Liangshan master archer Hua Rong (Little Li Guang), cheerful bright smile, "
            "high dark-brown ponytail with gleaming silver-gold wing circlet and crimson silk ribbons, crisp snow-white "
            "sky-azure and bright-gold cloud-brocade silver-trimmed archer tunic and quiver scarf, holding an "
            "ornamental gleaming-silver feathered ceremonial bow prop, floating golden-feather arrow medallion emblem"
        ),
        "hair_back": "high dark-brown back ponytail with flowing crimson silk ribbons",
        "cape_scarf": "snow-white sky-azure and gold archer shoulder capelet",
        "torso": "SLEEVELESS snow-white sky-azure and silver-gold archer brocade bodice (NO sleeves)",
        "skirt_front": "crisp layered white and sky-azure archer front waist robe panels with gold trim",
        "skirt_back": "fluttering sky-azure and ivory back archer cloak hem",
        "arm_front": "front right white-and-azure silver-bracer archer sleeve with empty holding hand",
        "arm_back": "back left white-and-azure silver-bracer archer sleeve with open archer hand",
        "leg_front": "front right leg in snow-white trouser and sky-azure silver-trimmed boot",
        "leg_back": "back left leg in snow-white trouser and sky-azure silver-trimmed boot",
        "weapon": "ornamental gleaming-silver wing-carved ceremonial bow prop",
        "prop": "floating golden-and-silver feathered arrow ring medallion emblem",
    },
    "30_shi_jin": {
        "zh": "史进", "book": "水浒",
        "desc": (
            "spirited youthful Q-chibi Liangshan hero Shi Jin (Nine-Tattooed Dragon), upbeat confident grin, fluffy "
            "dark hair bound with a jade-green and gold dragon-motif cloth headband and crimson knot, crisp snow-white "
            "emerald-jade and bright-gold nine-dragon embroidered martial short tunic (ornate blue-green dragon embroidery "
            "on jacket — family-friendly fully clothed), holding an ornamental jade-and-gold dragon ceremonial long staff "
            "prop, floating emerald-gold coiling dragon cloud medallion emblem"
        ),
        "hair_back": "fluffy dark back hair with jade-and-red headband ribbon tails",
        "cape_scarf": "emerald-jade and bright-gold dragon-embroidered short martial scarf",
        "torso": "SLEEVELESS snow-white emerald-jade and gold dragon-embroidered short martial vest (NO sleeves)",
        "skirt_front": "agile emerald-jade and white split martial front waist sash with gold dragon border",
        "skirt_back": "fluttering emerald-jade and gold back martial sash hem",
        "arm_front": "front right emerald-and-gold dragon-embroidered martial sleeve with empty gripping hand",
        "arm_back": "back left emerald-and-gold dragon-embroidered martial sleeve with clenched fist",
        "leg_front": "front right leg in white martial trouser and jade-gold laced boot",
        "leg_back": "back left leg in white martial trouser and jade-gold laced boot",
        "weapon": "ornamental jade-and-gold coiling-dragon ceremonial long staff prop",
        "prop": "floating emerald-and-gold dragon cloud medallion emblem",
    },
    "31_qin_ming": {
        "zh": "秦明", "book": "水浒",
        "desc": (
            "fiery energetic Q-chibi Liangshan vanguard general Qin Ming (Thunderbolt Fire), lively bold grin, spiky "
            "auburn-brown hair topped with a blazing crimson-and-gold flame-crest brow helm, snow-white blazing-scarlet "
            "and warm-gold flame-embroidered light armor tunic and cape, holding an ornamental golden flame-ringed "
            "ceremonial wolf-tooth mace prop, floating blazing scarlet-gold thunder-fire medallion emblem"
        ),
        "hair_back": "fluffy spiky auburn-brown back hair with fiery red helmet ribbons",
        "cape_scarf": "blazing-scarlet and bright-gold flame-edged warrior shoulder cape",
        "torso": "SLEEVELESS snow-white scarlet and warm-gold flame-scale warrior armor tunic (NO sleeves)",
        "skirt_front": "layered scarlet and dark-gold flame-bordered front armor tasset",
        "skirt_back": "sweeping blazing-scarlet and gold back cape hem",
        "arm_front": "front right scarlet-and-gold armored bracer sleeve with empty gripping hand",
        "arm_back": "back left scarlet-and-gold armored bracer sleeve with clenched fist",
        "leg_front": "front right leg in charcoal-gold greave and scarlet-gold warrior boot",
        "leg_back": "back left leg in charcoal-gold greave and scarlet-gold warrior boot",
        "weapon": "ornamental bright-gold flame-ringed ceremonial mace prop",
        "prop": "floating blazing scarlet-gold thunderbolt flame medallion emblem",
    },
    "32_ruan_xiaoqi": {
        "zh": "阮小七", "book": "水浒",
        "desc": (
            "breezy cheerful Q-chibi Liangshan naval hero Ruan Xiaoqi, sunny carefree smile, tousled dark-brown curled "
            "hair bound with an ocean-blue seashell-and-silver headband, crisp snow-white turquoise-ocean-blue and "
            "warm-gold crashing-wave embroidered naval hero short tunic with crimson rope belt, holding an ornamental "
            "aqua-gold wave-crest ceremonial trident prop, floating shimmering ocean-wave dragon medallion emblem"
        ),
        "hair_back": "tousled dark-brown curled back hair with ocean-blue headband tails",
        "cape_scarf": "ocean-blue and white wave-scalloped naval shoulder scarf",
        "torso": "SLEEVELESS snow-white ocean-blue and warm-gold wave-patterned naval short tunic with red belt (NO sleeves)",
        "skirt_front": "agile ocean-blue and ivory crashing-wave front naval waist skirt",
        "skirt_back": "fluttering turquoise-blue wave-patterned back sash hem",
        "arm_front": "front right rolled ocean-blue and gold wave-cuff sleeve with empty gripping hand",
        "arm_back": "back left rolled ocean-blue and gold wave-cuff sleeve with open hand",
        "leg_front": "front right leg in ivory naval trouser and ocean-blue gold-trimmed boot",
        "leg_back": "back left leg in ivory naval trouser and ocean-blue gold-trimmed boot",
        "weapon": "ornamental aqua-and-gold wave-crest ceremonial trident prop",
        "prop": "floating shimmering ocean-wave aqua dragon medallion emblem",
    },
}

WAVE4_HERO_PAIRS = [
    ("pair5_zhouyu_machao", "25_zhou_yu", "26_ma_chao"),
    ("pair6_huangzhong_simayi", "27_huang_zhong", "28_sima_yi"),
    ("pair7_huarong_shijin", "29_hua_rong", "30_shi_jin"),
    ("pair8_qinming_ruanxiaoqi", "31_qin_ming", "32_ruan_xiaoqi"),
]

WAVE4_PET_SPECS = {
    "51-fire-phoenix-chick": {
        "zh": "赤壁小火凤", "book": "三国", "anatomy": "winged",
        "desc": (
            "adorable pure-Q 2-head-tall chibi fire-phoenix chick companion (Chibi Flame Phoenix), fluffy scarlet-red "
            "and warm-golden plumage, cute spiky golden-flame crown crest, huge sparkling amber starry eyes and tiny "
            "golden beak, spreadable warm-flame feathered wings, radiant scarlet-gold ribbon tail feathers and cute "
            "golden claws with jade anklets, floating golden-crimson fire-feather medallion emblem"
        ),
        "head_detail": "cute round chibi scarlet-and-gold fire phoenix chick head with big amber starry eyes and tiny golden beak",
        "tail_plume": "fan-shaped radiant scarlet-and-gold layered flame phoenix tail feathers",
        "torso_body": "plump chibi scarlet-gold and cream-chest round fire-phoenix body (STRICTLY NO WINGS and NO LEGS attached)",
        "collar_ruff": "warm-gold and emerald silk neck collar with small crimson flame jewel",
        "prop_cast_seal": "floating crimson-gold Chibi flame feather medallion emblem",
        "wing_near": "near-side spread scarlet-and-gold flame-tipped feathered phoenix wing",
        "wing_far": "far-side spread scarlet-and-gold flame-tipped feathered phoenix wing",
        "head_comb": "radiant golden-flame phoenix feather crown crest",
        "leg_desc": "cute chibi golden phoenix claw leg with emerald-gold anklet",
        "tail_ribbon": "fluttering crimson-gold flame silk tail streamer",
    },
    "52-xiliang-lion": {
        "zh": "西凉小锦狮", "book": "三国", "anatomy": "quadruped",
        "desc": (
            "adorable pure-Q 2-head-tall snow-cream and pale-gold chibi Xiliang guardian lion cub (Ma Chao's companion), "
            "extra-fluffy snow-white and warm-gold curly lion mane, sparkling ice-blue starry eyes, wearing gleaming "
            "silver-and-sky-blue Xiliang light brocade saddle blanket and silver bell collar, cute fluffy tufted lion "
            "tail, floating icy-silver lion crest medallion emblem"
        ),
        "head_detail": "fluffy snow-cream chibi lion cub head with extra-fluffy snow-gold mane and sparkling ice-blue eyes",
        "tail": "cute snow-cream lion tail with fluffy pale-gold tuft",
        "torso_body": "plump snow-cream chibi lion cub torso wearing sky-blue and silver brocade saddle (STRICTLY NO LEGS attached)",
        "collar_ornament": "sky-blue and gleaming-silver neck collar with shiny silver bell",
        "prop_cast_seal": "floating ice-blue and silver Xiliang lion medallion emblem",
        "leg_desc": "fluffy snow-cream chibi lion cub paw leg with silver-blue ankle wrap",
        "head_crest": "gleaming silver-and-sapphire mini lion forehead jewel",
        "saddle_charm": "mini sky-blue silver tassel saddle charm",
    },
    "53-jiangdong-crane": {
        "zh": "江东小白鹤", "book": "三国", "anatomy": "winged",
        "desc": (
            "adorable pure-Q 2-head-tall snow-white chibi Jiangdong auspicious little crane companion, round snow-white "
            "plumage with elegant teal-ink wingtips, cute bright-red crane crown dot, big gentle emerald-amber eyes and "
            "cute golden beak, spreadable snow-white and teal-tipped crane wings, graceful jade-and-crimson silk collar "
            "bow, fluffy white tail feathers, floating jade-cloud crane medallion emblem"
        ),
        "head_detail": "cute round snow-white chibi crane head with bright-red crown dot, sparkling amber eyes and cute golden beak",
        "tail_plume": "graceful snow-white and ink-teal layered crane tail feathers",
        "torso_body": "plump snow-white chibi little crane body (STRICTLY NO WINGS and NO LEGS attached)",
        "collar_ruff": "jade-green and crimson silk neck bow with white pearl pendant",
        "prop_cast_seal": "floating jade-and-ivory Jiangdong cloud crane medallion emblem",
        "wing_near": "near-side spread snow-white crane wing with elegant ink-teal feather tips",
        "wing_far": "far-side spread snow-white crane wing with elegant ink-teal feather tips",
        "head_comb": "cute crimson-and-gold mini lotus crane crown ornament",
        "leg_desc": "slender cute golden-amber chibi crane leg with crimson ribbon anklet",
        "tail_ribbon": "graceful jade-and-ivory silk tail ribbon",
    },
    "54-wei-wolf-pup": {
        "zh": "冢虎小墨狼", "book": "三国", "anatomy": "quadruped",
        "desc": (
            "adorable pure-Q 2-head-tall midnight-indigo and silver-furred chibi Wei spirit wolf pup (Sima Yi's "
            "clever wolf companion), perky pointed wolf ears with silver-amethyst moon crest, clever sparkling violet-gold "
            "eyes, wearing a royal midnight-blue and silver cloud-embroidered mini mantle saddle and silver bell collar, "
            "big super-fluffy silver-tipped indigo wolf tail, floating silver-violet crescent wolf medallion emblem"
        ),
        "head_detail": "fluffy midnight-indigo and silver chibi wolf pup head with perky ears, moon jewel and sparkling violet-gold eyes",
        "tail": "big super-fluffy midnight-indigo wolf tail with gleaming silver tip",
        "torso_body": "plump midnight-indigo and silver chibi wolf pup torso wearing silver-violet mantle saddle (STRICTLY NO LEGS attached)",
        "collar_ornament": "amethyst-and-silver crescent neck collar with gleaming silver bell",
        "prop_cast_seal": "floating silver-violet crescent moon wolf medallion emblem",
        "leg_desc": "fluffy midnight-indigo chibi wolf pup leg with silver paw cuff",
        "head_crest": "amethyst-and-silver mini crescent moon forehead ornament",
        "saddle_charm": "mini silver-violet star tassel saddle pendant",
    },
    "55-liangshan-carp": {
        "zh": "水泊金锦鲤", "book": "水浒", "anatomy": "floating_koi",
        "desc": (
            "adorable pure-Q 2-head-tall chubby auspicious Liangshan golden-vermilion koi carp spirit pet floating "
            "gracefully on a sparkling turquoise water-wave cloud bed, plump snow-white vermilion-orange and bright-gold "
            "koi markings, big sparkling aqua-gold round eyes and cute smiling fish mouth with tiny golden whiskers, "
            "mini golden lotus crown, flowing silk-like golden pectoral fins and huge lacy golden koi tail, floating "
            "aqua-gold treasure koi wave medallion emblem"
        ),
        "head_detail": "cute chubby vermilion-white-gold chibi koi fish head with big sparkling eyes, smiling mouth and tiny gold whiskers",
        "tail_tip": "lacy wide translucent vermilion-and-gold fan-shaped koi tail fin",
        "coil_upper": "plump front vermilion-white-gold scaled koi carp upper body with golden collar band (NO fins)",
        "coil_lower": "graceful curving vermilion-and-white scaled koi carp lower body tapering to tail",
        "prop_cast_seal": "floating aqua-and-gold treasure pearl koi wave medallion emblem",
        "cloud_base": "sparkling turquoise-and-foam splashing water wave cloud pedestal",
        "collar_ribbon": "vermilion-and-gold lotus silk collar ribbon with tiny golden bell",
        "lotus_crown": "delicate mini golden-pink blooming lotus crown crest",
        "fin_left": "flowing translucent golden-orange silk-like left koi pectoral fin",
        "fin_right": "flowing translucent golden-orange silk-like right koi pectoral fin",
        "back_aura": "shimmering aqua-blue and gold water-splash halo ribbon",
    },
    "56-qingzhou-bear": {
        "zh": "黑风小萌熊", "book": "水浒", "anatomy": "quadruped",
        "desc": (
            "adorable pure-Q 2-head-tall chubby warm-cocoa-black and cream-chested chibi mountain bear cub companion "
            "(Liangshan forest cub), cute round bear ears with a cheerful vermilion-and-gold cloth headband, bright "
            "warm honey-amber eyes, wearing a festive crimson-and-gold forest brocade saddle pack with golden acorns "
            "and bell collar, cute fluffy round bear tail, floating golden forest-fruit medallion emblem"
        ),
        "head_detail": "chubby warm-cocoa chibi bear cub head with round ears, red-gold headband and sparkling honey-amber eyes",
        "tail": "cute plump fluffy round cocoa-brown chibi bear tail",
        "torso_body": "chubby cocoa-brown and cream-chest chibi bear cub torso wearing crimson-gold saddle pack (STRICTLY NO LEGS attached)",
        "collar_ornament": "crimson-and-gold brocade neck collar with oversized golden bell",
        "prop_cast_seal": "floating golden-jade forest acorn and leaf medallion emblem",
        "leg_desc": "chubby cocoa-brown chibi bear cub paw leg with warm-gold wrist wrap",
        "head_crest": "mini vermilion-and-gold knotted forest headband ribbon",
        "saddle_charm": "mini hanging golden gourd-and-tassel saddle charm",
    },
    "57-jiazhou-hound": {
        "zh": "梁山金猎犬", "book": "水浒", "anatomy": "quadruped",
        "desc": (
            "adorable pure-Q 2-head-tall agile chestnut-gold and cream-bellied chibi mountain hunter hound companion "
            "(distinct from dark Xiaotian Dog and Shiba Inu: sleek amber-chestnut coat, tall alert hound ears, bright "
            "emerald-gold eyes), wearing a forest-emerald and gold hunter cape saddle blanket with crimson knot collar, "
            "perky golden feathered hound tail, floating emerald-gold wind-bell medallion emblem"
        ),
        "head_detail": "alert chestnut-gold and cream chibi hunter hound head with tall pointed ears and sparkling emerald-gold eyes",
        "tail": "perky chestnut-gold feathered hound tail with cream tip",
        "torso_body": "sleek plump chestnut-gold chibi hound torso wearing forest-emerald and gold hunter saddle (STRICTLY NO LEGS attached)",
        "collar_ornament": "forest-emerald and crimson knotted hunter collar with shiny golden bell",
        "prop_cast_seal": "floating emerald-and-gold forest wind-bell medallion emblem",
        "leg_desc": "agile chestnut-gold chibi hound leg with cream paw and green ankle band",
        "head_crest": "mini forest-emerald feather and gold forehead charm",
        "saddle_charm": "mini hunter horn-and-gold tassel saddle pendant",
    },
    "58-taohua-deer": {
        "zh": "桃花小灵鹿", "book": "水浒", "anatomy": "quadruped",
        "desc": (
            "adorable pure-Q 2-head-tall rosy-apricot and ivory spotted chibi peach-blossom spirit fawn companion "
            "(Mount Taohua auspicious deer), petite golden antlers sprouting tiny pink peach blossoms, sparkling rose-amber "
            "starry eyes, wearing a pastel-pink emerald-jade and gold flower-petal cape saddle and jade bell collar, "
            "fluffy snow-white little deer tail, floating pink-gold peach-blossom fawn medallion emblem"
        ),
        "head_detail": "sweet rosy-apricot chibi fawn head with tiny golden peach-blossom antlers and sparkling rose-amber starry eyes",
        "tail": "cute fluffy snow-white and peach-tipped chibi fawn tail",
        "torso_body": "plump spotted apricot-ivory chibi fawn torso wearing pink-jade flower-petal saddle (STRICTLY NO LEGS attached)",
        "collar_ornament": "sakura-pink and emerald-jade floral collar with golden bell",
        "prop_cast_seal": "floating sakura-pink and gold blooming peach-blossom medallion emblem",
        "leg_desc": "dainty apricot-ivory chibi fawn leg with tiny bright-gold hoof",
        "head_crest": "delicate pink peach-blossom floral wreath forehead accent",
        "saddle_charm": "mini jade-and-pink blossom tassel saddle charm",
    },
}

WAVE4_PET_PAIRS = [
    ("w4_pet_pair1_phoenix_lion", "51-fire-phoenix-chick", "52-xiliang-lion"),
    ("w4_pet_pair2_crane_wolf", "53-jiangdong-crane", "54-wei-wolf-pup"),
    ("w4_pet_pair3_carp_bear", "55-liangshan-carp", "56-qingzhou-bear"),
    ("w4_pet_pair4_hound_deer", "57-jiazhou-hound", "58-taohua-deer"),
]

WAVE4_MONSTER_SPECS = {
    "m09_yuan_shao": {
        "zh": "四世三公·袁绍", "book": "三国Boss",
        "desc": (
            "haughty aristocratic Q-chibi RPG boss Yuan Shao the Hebei Alliance Lord, comical pompous confident grin, "
            "neat styled dark mustache, tall extravagant bright-gold and jade-beaded nobleman crown, opulent ivory-white "
            "royal-gold and deep-sapphire cloud-dragon aristocratic armor robe and flowing cape, holding an ornamental "
            "bright-gold jade-hilted ceremonial sword prop, floating golden noble goblet crest medallion emblem"
        ),
        "hair_back": "neat dark back hair with royal-gold and sapphire crown ribbons",
        "cape_scarf": "royal-sapphire and dazzling bright-gold aristocratic shoulder cloak",
        "torso": "SLEEVELESS ivory-white bright-gold and sapphire noble armor tunic bodice (NO sleeves)",
        "skirt_front": "opulent gold-and-sapphire dragon-bordered aristocratic front robe apron",
        "skirt_back": "wide royal-sapphire and bright-gold back cloak hem",
        "arm_front": "front right opulent gold-and-sapphire sleeve with empty gripping hand",
        "arm_back": "back left opulent gold-and-sapphire sleeve with commanding open hand",
        "leg_front": "front right leg in ivory trouser and bright-gold noble boot",
        "leg_back": "back left leg in ivory trouser and bright-gold noble boot",
        "weapon": "ornamental bright-gold jade-hilted ceremonial noble sword prop",
        "prop": "floating bright-gold Hebei noble crest medallion emblem",
    },
    "m10_yan_liang": {
        "zh": "河北名将·颜良", "book": "三国精英",
        "desc": (
            "stalwart bold Q-chibi RPG elite general Yan Liang the Hebei Vanguard, fierce-cute determined grin, "
            "gleaming crimson-gold winged iron war helm with tall cobalt-blue plume, deep-navy charcoal-iron and "
            "bright-gold heavy lamellar vanguard armor tunic and cobalt cloak, holding an ornamental dark-gold heavy "
            "crescent ceremonial blade prop, floating cobalt-gold battle-crest medallion emblem"
        ),
        "hair_back": "tall flowing cobalt-blue helmet plume and dark back hair",
        "cape_scarf": "deep-cobalt and bright-gold heavy vanguard shoulder cape",
        "torso": "SLEEVELESS charcoal-iron deep-navy and bright-gold lamellar armor tunic (NO sleeves)",
        "skirt_front": "heavy charcoal-iron and bright-gold plated front waist armor skirt",
        "skirt_back": "sweeping deep-cobalt and gold back cape hem",
        "arm_front": "front right iron-and-gold armored bracer sleeve with empty gripping hand",
        "arm_back": "back left iron-and-gold armored bracer sleeve with clenched fist",
        "leg_front": "front right leg in dark-iron greave and cobalt-gold heavy boot",
        "leg_back": "back left leg in dark-iron greave and cobalt-gold heavy boot",
        "weapon": "ornamental dark-gold heavy crescent ceremonial blade prop",
        "prop": "floating cobalt-and-gold Baima vanguard crest medallion emblem",
    },
    "m11_meng_huo": {
        "zh": "南蛮王·孟获", "book": "三国Boss",
        "desc": (
            "boisterous chubby Q-chibi RPG boss Meng Huo the Nanman King, cheerful hearty roaring grin, fluffy wild "
            "dark hair topped with a colorful golden-horned feather-and-emerald Nanman king crown, rich terracotta-red "
            "emerald-green and warm-gold tribal brocade chieftain tunic with fluffy white fur trim, holding an "
            "ornamental golden beast-crest ceremonial spear prop, floating golden-emerald Nanman elephant medallion emblem"
        ),
        "hair_back": "fluffy wild dark back hair with colorful emerald-and-red feather accents",
        "cape_scarf": "white fur and vibrant emerald-terracotta tribal chieftain shoulder mantle",
        "torso": "SLEEVELESS terracotta-red emerald-green and warm-gold tribal brocade king tunic (NO sleeves)",
        "skirt_front": "layered emerald-gold and terracotta colorful tribal front waist kilt",
        "skirt_back": "flowing terracotta-and-fur tribal back cloak tail",
        "arm_front": "front right sturdy warm-bronze gold-bangle arm with empty gripping hand",
        "arm_back": "back left sturdy warm-bronze gold-bangle arm with clenched fist",
        "leg_front": "front right sturdy leg in emerald tribal wrap and gold-trimmed boot",
        "leg_back": "back left sturdy leg in emerald tribal wrap and gold-trimmed boot",
        "weapon": "ornamental golden beast-crest ceremonial tribal spear prop",
        "prop": "floating golden-emerald Nanman auspicious elephant medallion emblem",
    },
    "m12_zhu_rong": {
        "zh": "火神后裔·祝融", "book": "三国女Boss",
        "desc": (
            "vivacious fiery Q-chibi RPG boss Lady Zhurong the Flame Chieftainess, confident sparkling amber eyes and "
            "spirited smile, flowing dark-auburn hair crowned with a dazzling scarlet-gold peacock-flame tiara, "
            "vibrant flame-scarlet warm-gold and emerald tribal brocade martial dress with golden bangles (family-friendly "
            "fully clothed), holding an ornamental blazing crimson-gold flame ring hoop prop, floating glowing fire-phoenix "
            "medallion emblem"
        ),
        "hair_back": "long flowing dark-auburn back hair with scarlet-gold flame hair ribbons",
        "cape_scarf": "vibrant flame-scarlet and gold peacock-feather shoulder sash",
        "torso": "SLEEVELESS flame-scarlet warm-gold and emerald tribal embroidered martial bodice (NO sleeves)",
        "skirt_front": "layered flame-scarlet emerald and bright-gold ruffled tribal front martial skirt",
        "skirt_back": "fluttering blazing-scarlet and gold back ribbon skirt tail",
        "arm_front": "front right scarlet-gold cuffed tribal sleeve with empty gripping hand",
        "arm_back": "back left scarlet-gold cuffed tribal sleeve with graceful open hand",
        "leg_front": "front right leg in gold-laced emerald tribal wrap and scarlet-gold boot",
        "leg_back": "back left leg in gold-laced emerald tribal wrap and scarlet-gold boot",
        "weapon": "ornamental blazing crimson-and-gold ceremonial flame hoop ring prop",
        "prop": "floating radiant scarlet-gold flame phoenix medallion emblem",
    },
    "m13_gao_qiu": {
        "zh": "殿帅太尉·高俅", "book": "水浒Boss",
        "desc": (
            "scheming comical smug Q-chibi RPG final boss Grand Marshal Gao Qiu (Water Margin), sly theatrical smirk "
            "and twirled tiny mustache, tall black-and-gold long-winged Song court minister hat, extravagant deep-violet "
            "crimson and bright-gold brocade grand marshal court robe with jade belt, holding an ornamental golden "
            "cuju-ball topped ceremonial court scepter prop (referencing his famous cuju football legend), floating "
            "glowing golden royal seal-and-cuju medallion emblem"
        ),
        "hair_back": "neat dark back hair with black-gold long court hat rear wings",
        "cape_scarf": "extravagant deep-violet and bright-gold grand marshal court shawl",
        "torso": "SLEEVELESS deep-violet crimson and bright-gold embroidered grand marshal robe bodice (NO sleeves)",
        "skirt_front": "ornate deep-violet and bright-gold brocade front court robe panel with jade belt",
        "skirt_back": "wide sweeping deep-violet and crimson back court robe hem",
        "arm_front": "front right broad violet-and-gold court marshal sleeve with empty gripping hand",
        "arm_back": "back left broad violet-and-gold court marshal sleeve with scheming open hand",
        "leg_front": "front right leg in ivory silk trouser and black-gold official court boot",
        "leg_back": "back left leg in ivory silk trouser and black-gold official court boot",
        "weapon": "ornamental golden cuju-ball topped ceremonial court scepter prop",
        "prop": "floating bright-gold court seal and cuju medallion emblem",
    },
    "m14_xi_menqing": {
        "zh": "阳谷恶少·西门庆", "book": "水浒精英",
        "desc": (
            "flashy comical dandified Q-chibi RPG elite rival Ximen Qing (Water Margin), cheeky self-satisfied grin, "
            "jaunty purple-and-gold gentleman cloth cap tucked with a bright red peony flower, ostentatious plum-pink "
            "violet and flashy gold peony-embroidered silk dandy robe with jingling gold ingot belt, holding an "
            "ornamental gilded red-peony ceremonial folding fan prop, floating flashy golden ingot medallion emblem"
        ),
        "hair_back": "sleek dark back hair with violet-gold dandy cap ribbons",
        "cape_scarf": "flashy plum-pink and gold silk dandy shoulder stole",
        "torso": "SLEEVELESS plum-pink violet and flashy-gold peony-embroidered dandy tunic bodice (NO sleeves)",
        "skirt_front": "flashy violet and gold peony-patterned front silk robe hem with ingot belt",
        "skirt_back": "flowing plum-pink and gold back silk robe tail",
        "arm_front": "front right flashy violet-and-gold silk sleeve with empty holding hand",
        "arm_back": "back left flashy violet-and-gold silk sleeve with dramatic open hand",
        "leg_front": "front right leg in ivory silk trouser and purple-gold embroidered gentleman shoe",
        "leg_back": "back left leg in ivory silk trouser and purple-gold embroidered gentleman shoe",
        "weapon": "ornamental gilded crimson-peony ceremonial folding fan prop",
        "prop": "floating flashy golden ingot and lucky coin medallion emblem",
    },
    "m15_zhu_biao": {
        "zh": "祝家庄悍将·祝彪", "book": "水浒精英",
        "desc": (
            "stern disciplined Q-chibi RPG elite estate knight Zhu Biao (Zhu Family Manor champion), focused keen eyes, "
            "gleaming dark-silver iron manor helmet with emerald-green plume, deep-forest-green dark-silver and "
            "antique-gold fortified estate lamellar armor tunic and forest cape, holding an ornamental dark-silver "
            "green-tasseled ceremonial lance prop, floating emerald-silver manor iron banner medallion emblem"
        ),
        "hair_back": "flowing emerald-green helmet plume and dark back hair",
        "cape_scarf": "deep-forest-green and silver-trimmed estate knight shoulder cape",
        "torso": "SLEEVELESS deep-forest-green dark-silver and antique-gold estate lamellar armor bodice (NO sleeves)",
        "skirt_front": "layered dark-silver and forest-green plated front estate armor skirt",
        "skirt_back": "sweeping forest-green and dark-silver back knight cloak hem",
        "arm_front": "front right dark-silver and forest-green armored sleeve with empty gripping hand",
        "arm_back": "back left dark-silver and forest-green armored sleeve with clenched fist",
        "leg_front": "front right leg in dark-silver greave and forest-green armored boot",
        "leg_back": "back left leg in dark-silver greave and forest-green armored boot",
        "weapon": "ornamental dark-silver green-tasseled ceremonial lance prop",
        "prop": "floating emerald-and-silver iron manor crest medallion emblem",
    },
    "m16_shi_wengong": {
        "zh": "曾头市教头·史文恭", "book": "水浒Boss",
        "desc": (
            "cool formidable Q-chibi RPG boss Master Shi Wengong (Zengtou City Chief Instructor), calm icy confident "
            "gaze, gleaming frost-silver high martial helmet with crisp snow-white plume, slate-grey gleaming-silver "
            "and frost-indigo elite heavy armor robe and long flowing indigo cloak, holding an ornamental frost-silver "
            "ceremonial long lance prop, floating icy-silver star-arrow medallion emblem"
        ),
        "hair_back": "long crisp snow-white helmet plume and dark back hair",
        "cape_scarf": "frost-indigo and gleaming-silver long elite instructor shoulder cloak",
        "torso": "SLEEVELESS slate-grey frost-silver and indigo elite heavy armor tunic bodice (NO sleeves)",
        "skirt_front": "layered frost-silver and deep-indigo plated front heavy armor skirt",
        "skirt_back": "wide sweeping frost-indigo and silver back cloak tail",
        "arm_front": "front right frost-silver and indigo armored bracer sleeve with empty gripping hand",
        "arm_back": "back left frost-silver and indigo armored bracer sleeve with clenched fist",
        "leg_front": "front right leg in gleaming frost-silver greave and indigo armored boot",
        "leg_back": "back left leg in gleaming frost-silver greave and indigo armored boot",
        "weapon": "ornamental frost-silver carved ceremonial long lance prop",
        "prop": "floating icy-silver and indigo frost-star arrow medallion emblem",
    },
}

WAVE4_MONSTER_PAIRS = [
    ("w4_mon_pair1_yuanshao_yanliang", "m09_yuan_shao", "m10_yan_liang"),
    ("w4_mon_pair2_menghuo_zhurong", "m11_meng_huo", "m12_zhu_rong"),
    ("w4_mon_pair3_gaoqiu_ximenqing", "m13_gao_qiu", "m14_xi_menqing"),
    ("w4_mon_pair4_zhubiao_shiwengong", "m15_zhu_biao", "m16_shi_wengong"),
]

WAVE4_NPC_SPECS = {
    "33-tk-sunquan": {
        "zh": "碧眼吴主·孙权", "role": "江东/帮会总管",
        "desc": (
            "regal charismatic Q-chibi Three Kingdoms Wu sovereign Sun Quan, warm poised smile, bright emerald-jade "
            "eyes and neat stylish short auburn beard, golden-jade Wu sovereign crown with crimson tassels, snow-white "
            "crimson and jade-green imperial cloud robe holding a golden jade court scepter tablet"
        ),
    },
    "34-tk-guojia": {
        "zh": "鬼才·郭嘉", "role": "奇遇/星象情报",
        "desc": (
            "clever relaxed Q-chibi Three Kingdoms young strategist Guo Jia, playful knowing smile, dark hair loosely "
            "bound with an azure-silver ribbon, pale-ivory slate-blue and antique-gold refined scholar coat holding "
            "an elegant blue-and-white porcelain tea cup and rolled map scroll (NO Taoist robe, NO taiji)"
        ),
    },
    "35-tk-xunyu": {
        "zh": "王佐·荀彧", "role": "内政/福利官",
        "desc": (
            "dignified benevolent Q-chibi Three Kingdoms chief advisor Xun Yu, serene warm smile, neat black-and-gold "
            "Han court scholar cap, crisp snow-white sapphire-blue and gold ceremonial court robes holding an ivory "
            "imperial jade seal box with red silk ribbon"
        ),
    },
    "36-tk-luxun": {
        "zh": "儒将·陆逊", "role": "演武/战术导师",
        "desc": (
            "youthful refined Q-chibi Three Kingdoms scholar-general Lu Xun, calm bright smile, dark hair tied with "
            "a jade-and-crimson headband crown, crisp ivory-white emerald-jade and crimson light scholar-commander robe "
            "holding an unfolded tactical map scroll and wooden baton"
        ),
    },
    "37-tk-dianwei": {
        "zh": "古之恶来·典韦", "role": "城门/护卫队长",
        "desc": (
            "dependable cheerful burly Q-chibi Three Kingdoms bodyguard captain Dian Wei, friendly hearty grin, short "
            "spiky dark hair with iron-gold brow guard, sturdy charcoal-bronze and crimson guard armor tunic resting "
            "an ornamental blunt bronze guard halberd upright at his side"
        ),
    },
    "38-tk-zhenji": {
        "zh": "洛神·甄姬", "role": "锦衣/染坊掌柜",
        "desc": (
            "ethereal graceful Q-chibi Three Kingdoms beauty Lady Zhen Ji, gentle luminous smile, dark hair in a "
            "pearl-and-moonstone cloud updo, flowing pale-lavender snow-white and frost-blue silk court gown draped "
            "with shimmering pastel silk fabric bolts over her arm"
        ),
    },
    "39-wm-gudasao": {
        "zh": "母大虫·顾大嫂", "role": "市集/杂货老板娘",
        "desc": (
            "lively spirited FEMALE Q-chibi Water Margin heroine and market-inn landlady Lady Gu Dasao (clearly a "
            "woman, smooth clean feminine face with rosy cheeks and bright expressive eyelashes, strictly NO beard "
            "and NO mustache), feminine glossy dark hair pinned in a neat side-braided bun adorned with golden "
            "hairpins and a bright-amber floral cloth headscarf, practical warm-amber crimson and ivory Song-dynasty "
            "female market apron blouse and pleated skirt holding a brass balance scale and overflowing wicker basket "
            "of fresh market goods"
        ),
    },
    "40-wm-huyanzhuo": {
        "zh": "双鞭·呼延灼", "role": "军马/灵宠驯养师",
        "desc": (
            "upright seasoned Q-chibi Water Margin cavalry commander Hu Yanzhuo, steady proud smile, silver-trimmed "
            "black iron equestrian cap and neat mustache, indigo-grey and bronze-gold cavalry coat holding a braided "
            "ceremonial bridle and twin ornamental bronze training rods"
        ),
    },
    "41-wm-xiaorang": {
        "zh": "圣手书生·萧让", "role": "书画/碑帖任务",
        "desc": (
            "gentle scholarly Q-chibi Water Margin master calligrapher Xiao Rang, serene mild smile, classic Song "
            "ivory-and-teal soft scholar headscarf (strictly Confucian calligrapher, NO Taoist robe, NO taiji), "
            "celadon-white and ink-blue scholar robe holding a calligraphy brush and blank parchment scroll (NO text)"
        ),
    },
    "42-wm-jindajian": {
        "zh": "玉臂匠·金大坚", "role": "宝石/玉印雕刻师",
        "desc": (
            "focused cheerful Q-chibi Water Margin master jade carver Jin Dajian, warm artisan smile, neat hair tied "
            "with a jade-green artisan cloth band, warm-ochre ivory and emerald craftsman vest holding a gleaming "
            "carved emerald jade seal and tiny jeweler chisel"
        ),
    },
    "43-wm-lingzhen": {
        "zh": "轰天雷·凌振", "role": "烟花/节庆工匠",
        "desc": (
            "enthusiastic playful Q-chibi Water Margin master pyrotechnician Ling Zhen, excited cheerful grin, messy "
            "dark hair with brass goggles perched on his red headband, festive crimson-charcoal and gold artisan "
            "workshop coat hugging a colorful festive red-and-gold firework tube decorated with cloud patterns (NO text)"
        ),
    },
    "44-wm-lizhong": {
        "zh": "打虎将·李忠", "role": "武馆/切磋武师",
        "desc": (
            "friendly down-to-earth Q-chibi Water Margin street martial instructor Li Zhong, amiable smile, dark hair "
            "tied in a warm-brown cloth headband, tidy tan-brown and emerald martial practice jacket with cloth sash "
            "holding a polished wooden quarterstaff and herbal ointment jar"
        ),
    },
}

WAVE4_NPC_PAIRS = [
    ("w4_npc_pair1_sunquan_guojia", "33-tk-sunquan", "34-tk-guojia"),
    ("w4_npc_pair2_xunyu_luxun", "35-tk-xunyu", "36-tk-luxun"),
    ("w4_npc_pair3_dianwei_zhenji", "37-tk-dianwei", "38-tk-zhenji"),
    ("w4_npc_pair4_gudasao_huyanzhuo", "39-wm-gudasao", "40-wm-huyanzhuo"),
    ("w4_npc_pair5_xiaorang_jindajian", "41-wm-xiaorang", "42-wm-jindajian"),
    ("w4_npc_pair6_lingzhen_lizhong", "43-wm-lingzhen", "44-wm-lizhong"),
]


def prompt_koi_sheet_a(spec: dict) -> str:
    return (
        "Unity 2D skeletal rig modular FLOATING CLOUD KOI CARP PET part sheet A on a 100% pure transparent RGBA background. "
        "Reference image 1 = exact full-canvas 3-column by 2-row (3x2) floating serpent/koi Sheet A layout; "
        "Reference image 2 = exact adorable pure-Q golden-vermilion koi carp pet master to preserve 1:1. "
        "CRITICAL FULL-CANVAS RULES: DO NOT draw a full-body assembled pet anywhere on the canvas! "
        "Fill the ENTIRE 1536x1024 canvas with ONLY 6 completely separated floating parts in 3 columns x 2 rows "
        "with WIDE transparent gaps (NO grid lines, NO borders, NO text, NO metal joint rings). "
        f"Row 1 Col 1 (top-left): head_normal — ONLY the koi carp head ({spec['head_detail']}), facing 3/4 front-right SE, happy expression. "
        f"Row 1 Col 2 (top-center): head_hit — ONLY the exact same koi carp head facing 3/4 front-right SE with cute squeezed '> <' hit expression. "
        f"Row 1 Col 3 (top-right): tail_tip — {spec['tail_tip']}. "
        f"Row 2 Col 1 (bottom-left): coil_upper — {spec['coil_upper']}. "
        f"Row 2 Col 2 (bottom-center): coil_lower — {spec['coil_lower']}. "
        f"Row 2 Col 3 (bottom-right): prop_cast_seal — {spec['prop_cast_seal']}."
    )


def prompt_koi_sheet_b(spec: dict) -> str:
    return (
        "Unity 2D skeletal rig modular FLOATING CLOUD KOI CARP PET part sheet B on a 100% pure transparent RGBA background. "
        "Reference image 1 = exact full-canvas 3-column by 2-row (3x2) floating serpent/koi Sheet B layout; "
        "Reference image 2 = koi pet master; Reference image 3 = Sheet A already generated (match colors & lineart 1:1). "
        "CRITICAL FULL-CANVAS RULES: DO NOT draw a full-body assembled pet anywhere on the canvas! "
        "Fill the ENTIRE 1536x1024 canvas with ONLY 6 completely separated floating parts in 3 columns x 2 rows "
        "with WIDE transparent gaps (NO grid lines, NO borders, NO text, NO metal joint rings). "
        f"Row 1 Col 1 (top-left): cloud_base — {spec['cloud_base']}. "
        f"Row 1 Col 2 (top-center): collar_ribbon — {spec['collar_ribbon']}. "
        f"Row 1 Col 3 (top-right): lotus_crown — {spec['lotus_crown']}. "
        f"Row 2 Col 1 (bottom-left): spirit_ribbon_left — {spec['fin_left']}. "
        f"Row 2 Col 2 (bottom-center): spirit_ribbon_right — {spec['fin_right']}. "
        f"Row 2 Col 3 (bottom-right): back_aura — {spec['back_aura']}."
    )


def _prompt_pair(style_prompt: str, l_desc: str, r_desc: str, subject: str) -> str:
    return (
        f"2D game {subject} concept sheet with TWO distinct full-body characters standing side-by-side on a "
        f"100% pure transparent background (wide empty transparent gap in the center between them, NO ground, "
        f"NO cast shadow, NO text, NO border, NO frames). {style_prompt} "
        f"LEFT character: {l_desc}. RIGHT character: {r_desc}. "
        "Both stand in clear full-body 3/4 front-right SE (~22-24 deg oblique top-down) poses, bright soft "
        "upper-left daylight cel-shading, ZERO blur, ZERO text or labels."
    )


def run_stage_masters(image_repo: Path, workers: int, only: set[str] | None) -> None:
    tasks = []
    for scfg in STYLE_CONFIGS:
        anchor = image_repo / scfg["anchor_rel"]
        base_dir = image_repo / "designs" / scfg["dir_name"]
        for pair_slug, l_base, r_base in WAVE4_HERO_PAIRS:
            l_id = f"{scfg['prefix']}{l_base}"
            r_id = f"{scfg['prefix']}{r_base}"
            if only and l_id not in only and r_id not in only and scfg["key"] not in only:
                continue
            pair_out = base_dir / "_masters" / f"w4_{scfg['key']}_{pair_slug}.png"
            tasks.append((
                f"hero:{scfg['key']}:{pair_slug}",
                _prompt_pair(scfg["style_prompt"], WAVE4_HERO_SPECS[l_base]["desc"], WAVE4_HERO_SPECS[r_base]["desc"], "character"),
                [anchor], pair_out, base_dir / l_id / "master.png", base_dir / r_id / "master.png",
            ))

    pet_a1 = image_repo / "designs/classics-beast-pets-pure-q-20261202/01-chitu-horse/base_E.png"
    pet_a2 = image_repo / "designs/classics-beast-pets-pure-q-20261202/07-jade-qilin/base_E.png"
    pet_dir = image_repo / "designs/three-kingdoms-water-margin-pets-20261206"
    pet_style = (
        "MATCH THE EXACT PURE-Q MYTHICAL BEAST ART STYLE of the reference images: cute chunky 2-head-tall chibi "
        "animal proportions, crisp clean dark warm-brown hand-drawn ink lineart, luminous soft cel-shading + warm "
        "daylight highlights, sparkling jewel round eyes, cheerful friendly expressions, ZERO glow smog, ZERO text."
    )
    for pair_slug, l_id, r_id in WAVE4_PET_PAIRS:
        if only and l_id not in only and r_id not in only and "pets" not in only:
            continue
        pair_out = pet_dir / "_masters" / f"{pair_slug}.png"
        tasks.append((
            f"pet:{pair_slug}",
            _prompt_pair(pet_style, WAVE4_PET_SPECS[l_id]["desc"], WAVE4_PET_SPECS[r_id]["desc"], "mythical pet companion"),
            [pet_a1, pet_a2], pair_out, pet_dir / l_id / "master.png", pet_dir / r_id / "master.png",
        ))

    d3_anchor = image_repo / STYLE_CONFIGS[0]["anchor_rel"]
    mon_dir = image_repo / "designs/three-kingdoms-water-margin-monsters-20261206"
    mon_style = (
        "MATCH THE EXACT CRISP HIGH-DEF Q-CHIBI ART STYLE of the reference image (D3-CRISP HD): cute expressive "
        "2.1-head-tall chibi proportions with theatrical comedic RPG villain/rival charm (family-friendly, ZERO "
        "gore, ZERO horror, ZERO Taoist symbols), razor-sharp crisp dark warm-brown thin ink lineart, clean "
        "high-contrast cel-shading, bright daylight lighting."
    )
    for pair_slug, l_id, r_id in WAVE4_MONSTER_PAIRS:
        if only and l_id not in only and r_id not in only and "monsters" not in only:
            continue
        pair_out = mon_dir / "_masters" / f"{pair_slug}.png"
        tasks.append((
            f"monster:{pair_slug}",
            _prompt_pair(mon_style, WAVE4_MONSTER_SPECS[l_id]["desc"], WAVE4_MONSTER_SPECS[r_id]["desc"], "RPG battle boss/rival"),
            [d3_anchor], pair_out, mon_dir / l_id / "master.png", mon_dir / r_id / "master.png",
        ))

    w3.log(f"=== Wave 4 Stage 1 (Masters): {len(tasks)} pair tasks, workers={workers} ===")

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

    qa_dir = image_repo / "designs/three-kingdoms-water-margin-wave4-qa-20261207"
    for scfg in STYLE_CONFIGS:
        base_dir = image_repo / "designs" / scfg["dir_name"]
        items = [(f"{scfg['prefix']}{hid} ({WAVE4_HERO_SPECS[hid]['zh']})", base_dir / f"{scfg['prefix']}{hid}" / "master.png")
                 for hid in WAVE4_HERO_SPECS]
        w3.build_contact_sheet(items, qa_dir / f"stage1_masters_{scfg['key']}.png", cols=4)
    w3.build_contact_sheet([(f"{pid} ({WAVE4_PET_SPECS[pid]['zh']})", pet_dir / pid / "master.png") for pid in WAVE4_PET_SPECS],
                           qa_dir / "stage1_masters_pets.png", cols=4)
    w3.build_contact_sheet([(f"{mid} ({WAVE4_MONSTER_SPECS[mid]['zh']})", mon_dir / mid / "master.png") for mid in WAVE4_MONSTER_SPECS],
                           qa_dir / "stage1_masters_monsters.png", cols=4)
    w3.log(f"Wave 4 Stage 1 QA sheets written to {qa_dir} (errors={len(errors)})")
    if errors:
        raise RuntimeError(f"Wave 4 Stage 1 had {len(errors)} error(s): {errors[:3]}")


def run_stage_npcs(image_repo: Path, workers: int, only: set[str] | None) -> None:
    persp_ref = CLIENT_ROOT / "Assets/Resources/World/Tianyong/Npcs/Sprites/01-yang-biaotou.png"
    style_ref = image_repo / STYLE_CONFIGS[0]["anchor_rel"]
    npc_dir = image_repo / "designs/three-kingdoms-water-margin-npcs-20261206"
    unity_npc_sprites = CLIENT_ROOT / "Assets/Resources/World/Tianyong/Npcs/Sprites"

    tasks = []
    for pair_slug, l_id, r_id in WAVE4_NPC_PAIRS:
        if only and l_id not in only and r_id not in only and "npcs" not in only:
            continue
        pair_out = npc_dir / "_masters" / f"{pair_slug}.png"
        prompt = (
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
            f"LEFT NPC: {WAVE4_NPC_SPECS[l_id]['desc']}. RIGHT NPC: {WAVE4_NPC_SPECS[r_id]['desc']}. "
            "Both stand comfortably in grounded town idle poses matching the exact 24-degree downward oblique camera perspective."
        )
        tasks.append((pair_slug, prompt, [persp_ref, style_ref], pair_out, l_id, r_id))

    w3.log(f"=== Wave 4 Stage NPCs: {len(tasks)} pair tasks (12 city NPCs), workers={workers} ===")

    def _work(item):
        pair_slug, prompt, refs, pair_out, l_id, r_id = item
        w3.call_openai_image(prompt, refs, pair_out, size="1536x1024")
        l_out = npc_dir / f"{l_id}.png"
        r_out = npc_dir / f"{r_id}.png"
        w3.split_pair_master(pair_out, l_out, r_out)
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
                w3.log(f"  [ERROR] {futs[f]}: {e}")

    qa_dir = image_repo / "designs/three-kingdoms-water-margin-wave4-qa-20261207"
    w3.build_contact_sheet([(f"{nid} ({WAVE4_NPC_SPECS[nid]['zh']})", npc_dir / f"{nid}.png") for nid in WAVE4_NPC_SPECS],
                           qa_dir / "stage_npcs_12.png", cols=4)

    tianyong_bg = CLIENT_ROOT / "Docs/VerificationEvidence/world-hud-20261022/00-closed_1920x1080.png"
    if tianyong_bg.is_file():
        bg = Image.open(tianyong_bg).convert("RGBA")
        placements = [
            ("33-tk-sunquan", 430, 620), ("34-tk-guojia", 610, 610), ("35-tk-xunyu", 790, 625),
            ("36-tk-luxun", 970, 620), ("37-tk-dianwei", 1150, 615), ("38-tk-zhenji", 1330, 625),
            ("39-wm-gudasao", 490, 810), ("40-wm-huyanzhuo", 670, 815), ("41-wm-xiaorang", 850, 820),
            ("42-wm-jindajian", 1030, 815), ("43-wm-lingzhen", 1210, 810), ("44-wm-lizhong", 1390, 820),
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

    w3.log(f"Wave 4 Stage NPCs complete: 12 NPCs synced (errors={len(errors)})")
    if errors:
        raise RuntimeError(f"Wave 4 Stage NPCs had {len(errors)} error(s): {errors[:3]}")


def _enumerate_wave4_rigs(image_repo: Path) -> list[dict]:
    tpl_human_a = image_repo / "qdao_original_roster_v14_hd/action-remake-20261001/characters/01_ice_sword_girl/unity_2d_rig/sheets/sheet_a_core_parts.png"
    tpl_human_b = image_repo / "qdao_original_roster_v14_hd/action-remake-20261001/characters/01_ice_sword_girl/unity_2d_rig/sheets/sheet_b_limbs_weapons.png"
    tpl_quad_a = image_repo / "designs/classics-pets-pure-q-2d-rig-20261204/21-chitu-horse/sheets/sheet_a_core_parts.png"
    tpl_quad_b = image_repo / "designs/classics-pets-pure-q-2d-rig-20261204/21-chitu-horse/sheets/sheet_b_limbs_weapons.png"
    tpl_wing_a = image_repo / "designs/zodiac-12-pets-pure-q-20261206/rigs/40-zodiac-rooster/sheets/sheet_a_core_parts.png"
    tpl_wing_b = image_repo / "designs/zodiac-12-pets-pure-q-20261206/rigs/40-zodiac-rooster/sheets/sheet_b_limbs_weapons.png"
    tpl_koi_a = image_repo / "designs/zodiac-12-pets-pure-q-20261206/rigs/36-zodiac-snake/sheets/sheet_a_core_parts.png"
    tpl_koi_b = image_repo / "designs/zodiac-12-pets-pure-q-20261206/rigs/36-zodiac-snake/sheets/sheet_b_limbs_weapons.png"

    rigs = []
    for scfg in STYLE_CONFIGS:
        base_dir = image_repo / "designs" / scfg["dir_name"]
        for base_slug, spec in WAVE4_HERO_SPECS.items():
            rig_id = f"{scfg['prefix']}{base_slug}"
            rigs.append({
                "kind": "hero", "group": scfg["key"], "id": rig_id, "zh": spec["zh"],
                "dir": base_dir / rig_id,
                "profile": SCRIPT_DIR / "profiles" / f"{rig_id}.json",
                "unity_subdir": "Characters/2DRig",
                "portrait_dst": CLIENT_ROOT / "Assets/Resources/World/Characters/2DRig" / f"{rig_id}_portrait.png",
                "tpl_a": tpl_human_a, "tpl_b": tpl_human_b,
                "prompt_a": w3.prompt_humanoid_sheet_a(spec, scfg["style_prompt"]),
                "prompt_b": w3.prompt_humanoid_sheet_b(spec, scfg["style_prompt"]),
            })

    pet_dir = image_repo / "designs/three-kingdoms-water-margin-pets-20261206"
    for pid, spec in WAVE4_PET_SPECS.items():
        anat = spec["anatomy"]
        if anat == "winged":
            ta, tb, pa, pb = tpl_wing_a, tpl_wing_b, w3.prompt_winged_sheet_a(spec), w3.prompt_winged_sheet_b(spec)
        elif anat == "floating_koi":
            ta, tb, pa, pb = tpl_koi_a, tpl_koi_b, prompt_koi_sheet_a(spec), prompt_koi_sheet_b(spec)
        else:
            ta, tb, pa, pb = tpl_quad_a, tpl_quad_b, w3.prompt_quadruped_sheet_a(spec), w3.prompt_quadruped_sheet_b(spec)
        rigs.append({
            "kind": "pet", "group": "pets", "id": pid, "zh": spec["zh"],
            "dir": pet_dir / pid,
            "profile": SCRIPT_DIR / "pet_profiles" / f"{pid}.json",
            "unity_subdir": "Pets/2DRig",
            "portrait_dst": CLIENT_ROOT / "Assets/Resources/World/Pets/2DRig" / f"{pid}_portrait.png",
            "tpl_a": ta, "tpl_b": tb, "prompt_a": pa, "prompt_b": pb,
        })

    mon_dir = image_repo / "designs/three-kingdoms-water-margin-monsters-20261206"
    d3_style = STYLE_CONFIGS[0]["style_prompt"]
    for mid, spec in WAVE4_MONSTER_SPECS.items():
        rigs.append({
            "kind": "monster", "group": "monsters", "id": mid, "zh": spec["zh"],
            "dir": mon_dir / mid,
            "profile": SCRIPT_DIR / "monster_profiles" / f"{mid}.json",
            "unity_subdir": "Monsters/2DRig",
            "portrait_dst": CLIENT_ROOT / "Assets/Resources/World/Monsters/2DRig" / f"{mid}_portrait.png",
            "tpl_a": tpl_human_a, "tpl_b": tpl_human_b,
            "prompt_a": w3.prompt_humanoid_sheet_a(spec, d3_style),
            "prompt_b": w3.prompt_humanoid_sheet_b(spec, d3_style),
        })
    return rigs


def run_stage_sheets(image_repo: Path, workers: int, only: set[str] | None) -> None:
    rigs = [r for r in _enumerate_wave4_rigs(image_repo)
            if not only or r["id"] in only or r["group"] in only or r["kind"] in only]
    w3.log(f"=== Wave 4 Stage 2 (Sheet A + B): {len(rigs)} rigs ({len(rigs)*2} sheets), workers={workers} ===")

    def _work(r):
        master = r["dir"] / "master.png"
        if not master.is_file():
            raise FileNotFoundError(f"Missing master.png for {r['id']}: {master}")
        sheets_dir = r["dir"] / "sheets"
        sheet_a = sheets_dir / "sheet_a_core_parts.png"
        sheet_b = sheets_dir / "sheet_b_limbs_weapons.png"
        if not w3.is_valid_done(sheet_a):
            w3.call_openai_image(r["prompt_a"], [r["tpl_a"], master], sheet_a, size="1536x1024")
        if not w3.is_valid_done(sheet_b):
            w3.call_openai_image(r["prompt_b"], [r["tpl_b"], master, sheet_a], sheet_b, size="1536x1024")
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
    w3.log(f"Wave 4 Stage 2 complete (errors={len(errors)})")
    if errors:
        raise RuntimeError(f"Wave 4 Stage 2 had {len(errors)} error(s): {errors[:5]}")


def run_stage_pack(image_repo: Path, only: set[str] | None) -> None:
    rigs = [r for r in _enumerate_wave4_rigs(image_repo)
            if not only or r["id"] in only or r["group"] in only or r["kind"] in only]
    tianyong_bg = CLIENT_ROOT / "Docs/VerificationEvidence/world-hud-20261022/00-closed_1920x1080.png"
    battle_bg = CLIENT_ROOT.parent / "docs/assets/battle-formation-preview.jpg"
    if not tianyong_bg.is_file():
        tianyong_bg = None
    if not battle_bg.is_file():
        battle_bg = None

    w3.log(f"=== Wave 4 Stage 3 (Pack + Unity Sync): {len(rigs)} rigs ===")
    summaries = []
    for r in rigs:
        sheet_a = r["dir"] / "sheets/sheet_a_core_parts.png"
        sheet_b = r["dir"] / "sheets/sheet_b_limbs_weapons.png"
        if not sheet_a.is_file() or not sheet_b.is_file():
            w3.log(f"  [SKIP] missing sheets for {r['id']}")
            continue
        summary = rig_builder.build_rig_package(
            source_root=None, sheet_a=sheet_a, sheet_b=sheet_b, output_dir=r["dir"],
            unity_project_root=CLIENT_ROOT, profile_path=r["profile"],
            tianyong_bg=tianyong_bg if r["kind"] == "hero" else None,
            battle_bg=battle_bg, unity_art_subdir=r["unity_subdir"],
        )
        src_port = r["dir"] / "portrait_1024.png"
        if src_port.is_file():
            dst_port = r["portrait_dst"]
            dst_port.parent.mkdir(parents=True, exist_ok=True)
            rig_builder.write_unity_meta(dst_port.parent, CLIENT_ROOT, is_sprite=False)
            shutil.copy2(src_port, dst_port)
            rig_builder.write_unity_meta(dst_port, CLIENT_ROOT, is_sprite=True, pivot=(0.5, 0.5), ppu=100.0)
        summaries.append({**summary, "kind": r["kind"], "group": r["group"], "zh": r["zh"]})
        w3.log(f"  [PACKED] {r['id']} -> parts={summary['partCount']} clips={summary['clips30fps']} psb={summary['psbBytes']}B")

    qa_dir = image_repo / "designs/three-kingdoms-water-margin-wave4-qa-20261207"
    by_group: dict[str, list[tuple[str, Path]]] = {}
    for r in _enumerate_wave4_rigs(image_repo):
        by_group.setdefault(r["group"], []).append((f"{r['id']} ({r['zh']})", r["dir"] / "previews/assembled_neutral.png"))
    for grp, items in by_group.items():
        w3.build_contact_sheet(items, qa_dir / f"stage3_assembled_{grp}.png", cols=4)

    qa_dir.mkdir(parents=True, exist_ok=True)
    (qa_dir / "wave4_pack_summary.json").write_text(
        json.dumps({"packedCount": len(summaries), "items": summaries}, ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8",
    )
    w3.log(f"Wave 4 Stage 3 complete: packed={len(summaries)}, QA sheets in {qa_dir}")


def main() -> None:
    parser = argparse.ArgumentParser(description="Wave 4 Three Kingdoms & Water Margin art + 2DRig pipeline")
    parser.add_argument("--stage", required=True, choices=["masters", "sheets", "pack", "npcs"])
    parser.add_argument("--image-repo", default=str(DEFAULT_IMAGE_REPO))
    parser.add_argument("--workers", type=int, default=3)
    parser.add_argument("--only", default="")
    args = parser.parse_args()
    image_repo = Path(args.image_repo).resolve()
    only = {x.strip() for x in args.only.split(",") if x.strip()} or None

    if args.stage == "masters":
        run_stage_masters(image_repo, args.workers, only)
    elif args.stage == "npcs":
        run_stage_npcs(image_repo, args.workers, only)
    elif args.stage == "sheets":
        run_stage_sheets(image_repo, args.workers, only)
    elif args.stage == "pack":
        run_stage_pack(image_repo, only)


if __name__ == "__main__":
    main()
