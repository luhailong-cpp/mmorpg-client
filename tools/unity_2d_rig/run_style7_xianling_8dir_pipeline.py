#!/usr/bin/env python3
"""Style 7 (Xianling Humanoid-Pet Brushwork + Iconic Three Classics Silhouettes, prefix xl_)
Resumable 36-Hero 8-Direction (N/NE/E/SE/S/SW/W/NW) Master & 2D Rig Pipeline.

Stages:
  --stage masters_se : Generate native 1024x1024 transparent SE masters (1 call/hero)
  --stage dirs8      : Generate [S+N] & [E+NE] 1536x1024 turnaround sheets (2 calls/hero),
                       split & baseline-align into all 8 directions (N,NE,E,SE,S,SW,W,NW)
  --stage qa         : Build per-hero 8-dir turnaround sheets and roster contact grids
  --stage sync_dirs  : Sync 8-direction sprites + 1024 portraits into mmorpg-client Assets/
"""
from __future__ import annotations

import argparse
from concurrent.futures import ThreadPoolExecutor, as_completed
import json
import os
from pathlib import Path
import random
import shutil
import subprocess
import sys
import tempfile
import time

import numpy as np
from PIL import Image, ImageDraw

SCRIPT_DIR = Path(__file__).resolve().parent
CLIENT_ROOT = SCRIPT_DIR.parent.parent
DEFAULT_IMAGE_REPO = CLIENT_ROOT.parent.parent / "image"
INVOKE_SCRIPT = Path(os.environ.get("LOCALAPPDATA", "")) / "DaoGameImageApi" / "Invoke-ImageApi.ps1"

STYLE7_DIR_NAME = "three-classics-xianling-2d-rig"

STYLE_TECHNIQUE_ONLY = (
    "ART TECHNIQUE LOCK ONLY (from Reference Images): Copy ONLY the exquisite hand-painted Chinese watercolor & soft "
    "luminous gouache painting technique, whisper-fine warm-brown hand-inked contours, ultra-fine feathery hair "
    "strands, luminous crystalline warm-amber eyes with delicate lower catchlights, porcelain skin with subtle "
    "peach blush, and graceful agile 2.4-to-2.5 head-to-body chibi proportions of the Reference Images. "
    "CRITICAL NEGATIVE TRANSFER RULE: STRICTLY DO NOT COPY the reference characters' outfits, robes, sheer fairy "
    "sleeves, celadon-green floating ribbons, white blossom hairpins, jade-bead tassels, or pale celadon-cream color "
    "palette! Every character MUST wear their OWN 100% iconic historical/mythological armor, martial attire, bold "
    "signature color palette, and signature weapon so anyone instantly recognizes who they are in half a second! "
    "STRICTLY NO thick black comic outlines, NO flat cel-shading, NO muddy heavy impasto, NO neon glow, NO ground, "
    "NO shadow, NO background scenery, NO text, NO letters, NO border, NO UI. "
    "Single isolated full-body character on 100% pure transparent RGBA background, 3/4 oblique view facing right "
    "(EXACT 24-degree golden 2.5D top-down RPG camera pitch matching isometric painted city streets & 0.66 ground shadow ellipse — NEVER 0-degree flat side-scroller!), entire character including headgear, weapon, and boots cleanly framed "
    "inside the central 82% of the 1024x1024 canvas with generous transparent margin on all four sides and zero cropping."
)

# All 36 Three Classics characters (13 Three Kingdoms + 13 Water Margin + 10 Journey to the West)
# ref_group: "male" -> (14-feierling, 04-guideng), "female" -> (12-yuexianshi, 02-jiangling)
HERO_36_SPECS: list[dict] = [
    # ── Journey to the West (10) ──────────────────────────────────────────────────────────
    {
        "id": "xl_01_sun_wukong", "zh": "孙悟空", "book": "西游", "ref_group": "male",
        "brief": "Monkey King Sun Wukong with monkey ears, golden headband, phoenix crown + two long crimson-gold pheasant plumes, golden chainmail armor, tiger-skin waist skirt, crimson warrior cape, golden monkey tail, and straight red-gold Ruyi Jingu Bang staff",
        "se_desc": (
            "ICONIC CHARACTER (Journey to the West — SUN WUKONG / THE MONKEY KING, instantly recognizable as the Monkey King): "
            "Lively mischievous adorable chibi Monkey King with cute golden-brown monkey ears, fluffy golden-brown monkey hair, "
            "delicate pale-peach heart-shaped monkey face fur, bright fiery golden eyes, cheeky grin, and long curving golden monkey tail. "
            "Wearing tight golden headband (Jingu Zhou) + ornate bright-gold Phoenix-Wing Crown with TWO VERY LONG sweeping crimson-and-gold pheasant plumes. "
            "Gleaming bright GOLD chainmail & plate armor over crimson fitted martial tunic with tight golden bracers (NO sheer fairy sleeves), "
            "unmistakable yellow-and-black TIGER-SKIN WAIST SKIRT, fluttering crimson warrior cape, red-gold war boots. "
            "Resting the unmistakable straight cylindrical crimson-and-gold RUYI JINGU BANG iron staff across his shoulder."
        ),
    },
    {
        "id": "xl_04_nezha", "zh": "哪吒", "book": "西游", "ref_group": "male",
        "brief": "Young deity Nezha with twin round black hair buns tied with crimson ribbons, crimson-gold lotus belly-armor tunic, floating crimson Huntian Ling silk ribbon, golden Qiankun universal ring, and flaming Fire-Tipped Spear",
        "se_desc": (
            "ICONIC CHARACTER (Journey to the West — NEZHA / THIRD LOTUS PRINCE, instantly recognizable in 0.5s): "
            "Spirited fiery adorable chibi warrior boy with iconic TWIN ROUND JET-BLACK HAIR BUNS tied with bright crimson ribbons, "
            "bright determined amber eyes, crimson lotus mark on forehead. Wearing iconic vibrant CRIMSON-RED & BRIGHT-GOLD LOTUS-PETAL WARRIOR TUNIC "
            "(fitted martial chestplate & lotus-petal waist skirt, NO sheer fairy sleeves), bold billowing bright-crimson HUNTIAN LING magical silk sash looping dynamically behind his shoulders, "
            "flaming gold-and-red wind-fire cloud war boots. Gripping his iconic bright-gold & red-tasseled FIRE-TIPPED SPEAR (Huojian Qiang) in right hand "
            "and a gleaming golden QIANKUN RING (Universe Ring) in left hand."
        ),
    },
    {
        "id": "xl_05_tieshan_gongzhu", "zh": "铁扇公主", "book": "西游", "ref_group": "female",
        "brief": "Princess Iron Fan with regal gold-and-emerald phoenix crown, lush emerald-jade & crimson-gold embroidered princess war-gown, and giant iconic emerald banana-leaf fan (Bajiao Shan)",
        "se_desc": (
            "ICONIC CHARACTER (Journey to the West — PRINCESS IRON FAN / RAKSHASI, instantly recognizable): "
            "Regal, spirited, commanding chibi princess beauty with glossy jet-black hair in a noble high chignon crowned with an ornate antique-gold and vivid-emerald phoenix coronet, "
            "confident poised smile, luminous amber eyes, tiny crimson forehead jewel. Dressed in a rich EMERALD-GREEN, CRIMSON-GOLD, and ivory silk princess robe with sculpted gold cloud-shoulder accents "
            "and layered emerald-gold flame-motif skirt. Holding her UNMISTAKABLE LARGE VIVID EMERALD-GREEN BANANA-LEAF FAN (Bajiao Shan) framed in ornate gold ribs prominently at her side."
        ),
    },
    {
        "id": "xl_15_erlangshen", "zh": "二郎神", "book": "西游", "ref_group": "male",
        "brief": "Celestial General Erlang Shen with unmistakable vertical golden third eye on forehead, silver-gold three-pointed phoenix war crown, gleaming moon-white & gold celestial armor, royal navy-gold cape, and iconic Three-Pointed Double-Edged Glaive",
        "se_desc": (
            "ICONIC CHARACTER (Journey to the West — ERLANG SHEN / YANG JIAN, instantly recognizable): "
            "Noble, majestic, razor-sharp chibi celestial general with an UNMISTAKABLE VERTICAL GOLDEN THIRD EYE glowing subtly on his forehead between heroic eyebrows, "
            "sleek dark ink-black hair under a gleaming silver-and-gold winged celestial coronet with royal-blue crown ribbons. "
            "Wearing sculpted gleaming MOON-SILVER & IMPERIAL-GOLD CELESTIAL SCALE ARMOR (fitted armored sleeves & bracers, NO fairy gauze), "
            "royal navy-blue & gold dragon-cloud war cape, silver-gold armored boots. Gripping his UNMISTAKABLE SILVER-AND-GOLD THREE-POINTED DOUBLE-EDGED GLAIVE (Sanjian Liangren Dao)."
        ),
    },
    {
        "id": "xl_16_sha_wujing", "zh": "沙悟净", "book": "西游", "ref_group": "male",
        "brief": "Sha Wujing with bronze crescent brow circlet, neat dark-brown beard, giant string of smooth amber-gold prayer beads around neck, deep river-indigo & ochre traveling monk robe, and iconic Crescent Moon Spade Staff",
        "se_desc": (
            "ICONIC CHARACTER (Journey to the West — SHA WUJING / SANDY, instantly recognizable): "
            "Kind, dependable, sturdy chibi river-monk hero with a neat full dark-brown beard and mustache, warm resolute smile, "
            "shaved-front/long-back dark hair held by an iconic ANTIQUE-BRONZE CRESCENT MOON HEADBAND CIRCLET. "
            "Wearing a bold DEEP RIVER-INDIGO, WARM-OCHRE, and dark-teal martial monk traveling robe with an UNMISTAKABLE GIANT NECKLACE OF LARGE POLISHED AMBER-GOLD MONK PRAYER BEADS "
            "(family-friendly smooth carved wood/amber beads, NO skulls), rugged wrist wraps and dark monk boots. "
            "Holding his UNMISTAKABLE LONG CRESCENT-MOON SPADE STAFF (Xiangyao Baozhang — golden crescent blade on one end, flat spade on the other)."
        ),
    },
    {
        "id": "xl_33_tang_seng", "zh": "唐僧", "book": "西游", "ref_group": "male",
        "brief": "Monk Tang Sanzang wearing ornate five-petal golden Pilu Buddhist crown, snow-white inner monk robe draped in vivid crimson-and-gold embroidered Kasaya robe, holding iconic golden Nine-Ringed Khakkhara staff",
        "se_desc": (
            "ICONIC CHARACTER (Journey to the West — TANG SANZANG / MONK TANG, instantly recognizable in 0.5s): "
            "Serene, compassionate, handsome young chibi Buddhist master with gentle luminous eyes, peaceful warm smile, wearing the UNMISTAKABLE FIVE-PETAL GOLDEN BUDDHIST PILU CROWN (Wofo Guan) "
            "with scarlet-gold ribbon streamers. Dressed in crisp snow-white monk inner robes draped dramatically with the iconic IMPERIAL CRIMSON-RED & GLEAMING GOLD-BROCADE KASAYA (Jinlan Jiasha) "
            "fastened by an ornate golden ring clasp at his chest, holding Buddhist prayer beads in one hand and his UNMISTAKABLE TALL GOLDEN NINE-RINGED MONK STAFF (Jiuhuan Xizhang) in the other."
        ),
    },
    {
        "id": "xl_34_zhu_bajie", "zh": "猪八戒", "book": "西游", "ref_group": "male",
        "brief": "Humanoid chibi Zhu Bajie with adorable rosy pig ears, cheerful chubby cheeks, classic black silk monk cap with gold trim, navy-black wide monk robe with red-gold sash, and iconic Nine-Toothed Iron Rake",
        "se_desc": (
            "ICONIC CHARACTER (Journey to the West — HUMANOID CHIBI ZHU BAJIE, instantly recognizable & adorable): "
            "Jolly, lovable, charismatic humanoid chibi Zhu Bajie keeping the refined watercolor-gouache beauty of the style — cute soft pink-tinted pig ears peeking beneath his iconic BLACK SILK MONK CAP "
            "(with gold cloud border and short rear ties), rosy chubby cheerful cheeks, bright playful amber eyes and happy grin. "
            "Dressed in a classic deep charcoal-navy & ivory wide-belted monk tunic with a bold crimson-and-gold waist sash and sturdy black cloth boots. "
            "Shouldering his UNMISTAKABLE LARGE ANTIQUE-IRON & GOLD NINE-TOOTHED RAKE (Jiuchi Dingpa) proudly across his shoulder."
        ),
    },
    {
        "id": "xl_35_baigujing", "zh": "白骨精", "book": "西游", "ref_group": "female",
        "brief": "Lady White Bone with flowing silver-white hair, carved white-jade crown, striking obsidian-black, silver-white & deep-amethyst classical demoness gown, holding ornate carved white-jade bone-motif fan",
        "se_desc": (
            "ICONIC CHARACTER (Journey to the West — LADY WHITE BONE / BAIGUJING, alluring refined classical xianxia beauty, family-friendly & non-gory): "
            "Alluring, poised, mysterious chibi demoness beauty with long silky SILVER-WHITE HAIR styled in an aristocratic high chignon adorned with a sculpted ivory-jade & silver filigree crown, "
            "sharp captivating golden-amber eyes, tiny silver forehead mark, confident enigmatic smile. Dressed in a striking OBSIDIAN-BLACK, MOON-SILVER, and DEEP-AMETHYST layered classical robe "
            "with silver cloud embroidery and sleek dark-silver ribbons. Holding an exquisite carved ivory-jade & silver filigree folding fan (with subtle ethereal pale-silver wisp motif)."
        ),
    },
    {
        "id": "xl_36_yutu_jing", "zh": "玉兔精", "book": "西游", "ref_group": "female",
        "brief": "Jade Rabbit Princess with tall fluffy white rabbit ears, exotic Tianzhu golden floral tiara, moon-white, peach-coral & gold exotic palace dance gown, holding gleaming Moon-Jade Medicine Pestle",
        "se_desc": (
            "ICONIC CHARACTER (Journey to the West — JADE RABBIT PRINCESS / YUTU JING, instantly recognizable): "
            "Playful, enchanting chibi rabbit-spirit princess with TALL FLUFFY SNOW-WHITE RABBIT EARS (soft pink inner ears) rising proudly beside an ornate exotic Tianzhu golden-pearl forehead tiara, "
            "glossy warm-brown hair with braided side locks, sparkling rosy-amber eyes and cheeky sweet smile. Dressed in a radiant MOON-WHITE, PEACH-CORAL, and IMPERIAL-GOLD exotic palace dance dress "
            "with golden waist bangles and pearl chains. Holding her UNMISTAKABLE GLEAMING WHITE-JADE & GOLD MOON MEDICINE PESTLE (Daoyao Yuchu) playfully in hand."
        ),
    },
    {
        "id": "xl_37_hong_haier", "zh": "红孩儿", "book": "西游", "ref_group": "male",
        "brief": "Red Boy (Hong Haier) with spiky fiery crimson-tipped hair in topknot with golden flame rings, vermilion-red & gold flame-embroidered martial vest/dudou, fiery gold arm-ribbons, and flaming Fire-Tipped Spear",
        "se_desc": (
            "ICONIC CHARACTER (Journey to the West — RED BOY / HONG HAIER, instantly recognizable): "
            "Fierce, cheeky, adorable chibi fire-prince boy with spiky jet-black hair tipped in fiery vermilion-red tied in a high wild topknot with gleaming golden flame rings, "
            "fiery golden-amber eyes, bold mischievous grin. Dressed in a striking VERMILION-RED & BRIGHT-GOLD flame-embroidered traditional child-warrior vest (Dudou armor) "
            "with golden neck torque (Yingluo), red-gold martial shorts, golden ankle bracelets, and flame-patterned red war boots. "
            "Wielding his iconic blazing-gold & crimson-tasseled FIRE-TIPPED SPEAR (Huojian Qiang) with a subtle lick of painted watercolor flame on the spearhead."
        ),
    },

    # ── Romance of the Three Kingdoms (13) ────────────────────────────────────────────────
    {
        "id": "xl_02_zhao_yun", "zh": "赵云", "book": "三国", "ref_group": "male",
        "brief": "General Zhao Yun with high black ponytail, silver dragon crown + royal-blue/white ribbons, gleaming bright-silver dragon-scale armor, white & royal-blue dragon warrior cape, and straight silver dragon spear with crimson tassel",
        "se_desc": "Already approved in v2 pilot.",
    },
    {
        "id": "xl_06_diao_chan", "zh": "貂蝉", "book": "三国", "ref_group": "female",
        "brief": "Court dancer beauty Diaochan with crimson forehead huadian, tall jet-black chignon with gold phoenix buyao hairpins & crimson peonies, rose-crimson & blush-pink translucent gold-embroidered court dance gown, long flowing pink/crimson ribbons, and round crescent-moon peony fan",
        "se_desc": "Already approved in v2 pilot.",
    },
    {
        "id": "xl_09_lv_bu", "zh": "吕布", "book": "三国", "ref_group": "male",
        "brief": "Mighty Warrior Lu Bu wearing ornate purple-gold war crown with two super-long sweeping red-black pheasant plumes, jet-black & crimson-gold beast-head heavy armor, bold crimson cape, and iconic Fangtian Huaji crescent halberd",
        "se_desc": (
            "ICONIC CHARACTER (Romance of the Three Kingdoms — LU BU / FLYING GENERAL, instantly recognizable in 0.5s): "
            "Fierce, proud, unstoppable chibi warrior god with sharp heroic eyebrows, intense gleaming golden-amber eyes, proud smirk, dark ink-black hair under the UNMISTAKABLE PURPLE-GOLD WAR CROWN "
            "(Zijin Guan) topped with TWO VERY LONG SWEEPING CRIMSON-AND-BLACK PHEASANT PLUMES (Lingzi). "
            "Wearing sculpted OBSIDIAN-BLACK, IMPERIAL-GOLD, and CRIMSON-RED BEAST-HEAD HEAVY WAR ARMOR (fitted armored sleeves & beast pauldrons, NO fairy sleeves), "
            "massive fluttering crimson war cape, black-gold armored boots. Gripping his UNMISTAKABLE LONG BLACK-AND-GOLD FANGTIAN HUAJI (Sky Piercer Halberd with twin crescent blades and red tassel)."
        ),
    },
    {
        "id": "xl_10_guan_yu", "zh": "关羽", "book": "三国", "ref_group": "male",
        "brief": "General Guan Yu with unmistakable warm ruddy complexion, majestic long flowing black beard reaching his chest, emerald-green silk headscarf cap, vivid emerald-green & gold dragon war robe/armor, and iconic Green Dragon Crescent Blade",
        "se_desc": (
            "ICONIC CHARACTER (Romance of the Three Kingdoms — GUAN YU / LORD GUAN, MUST BE INSTANTLY RECOGNIZABLE): "
            "Majestic, righteous, dignified chibi general with iconic warm-ruddy healthy complexion, noble phoenix eyebrows, calm righteous eyes, and his UNMISTAKABLE LONG FLOWING JET-BLACK BEARD & MUSTACHE "
            "(Meirangong, reaching down to his chest!). Wearing his classic VIVID EMERALD-GREEN SILK WAR HEADSCARF CAP (Lujin) with golden dragon clasp. "
            "Dressed in rich EMERALD-GREEN & IMPERIAL-GOLD dragon-embroidered war robe layered over gleaming golden dragon-head shoulder armor and fitted armored bracers (NO fairy sleeves), "
            "emerald-green warrior cape, sturdy black-gold war boots. Holding his UNMISTAKABLE HUGE GREEN DRAGON CRESCENT BLADE (Qinglong Yanyue Dao — heavy curved gold-dragon polearm blade with red tassel)."
        ),
    },
    {
        "id": "xl_11_zhuge_liang", "zh": "诸葛亮", "book": "三国", "ref_group": "male",
        "brief": "Master Strategist Zhuge Liang wearing tall folded dark-silk scholar Lun-jin crown, serene wise expression with neat refined goatee, ivory-white & slate-blue crane-embroidered scholar robe, holding iconic white feather fan",
        "se_desc": (
            "ICONIC CHARACTER (Romance of the Three Kingdoms — ZHUGE LIANG / SLEEPING DRAGON, instantly recognizable; zero Taoist taiji symbols): "
            "Serene, brilliant, noble chibi master strategist with calm wise eyes, refined confident smile, and a neat elegant black mustache & short chin goatee. "
            "Wearing his UNMISTAKABLE TALL FOLDED BLACK-AND-GOLD SILK SCHOLAR CROWN (Lunjin) with jade clasp and pale-blue ribbons. "
            "Dressed in a dignified IVORY-WHITE, MIST-BLUE, and ANTIQUE-GOLD crane-and-cloud embroidered Han-dynasty scholar cloak robe (Hechang — crisp tailored silk, NOT translucent fairy gauze), "
            "holding his UNMISTAKABLE FLUFFY SNOW-WHITE FEATHER FAN (Yushan) prominently in his right hand."
        ),
    },
    {
        "id": "xl_17_liu_bei", "zh": "刘备", "book": "三国", "ref_group": "male",
        "brief": "Shu Sovereign Liu Bei wearing golden-jade Han imperial crown, warm benevolent smile with neat short mustache & chin beard, emerald-jade, ivory & imperial-gold dragon-embroidered sovereign robe, wielding twin Shu ceremonial swords",
        "se_desc": (
            "ICONIC CHARACTER (Romance of the Three Kingdoms — LIU BEI / SHU SOVEREIGN, instantly recognizable): "
            "Warm, benevolent, regal chibi Han sovereign with kindly steady amber eyes, gentle noble smile, and a neat dark-brown mustache & short chin beard. "
            "Wearing a stately IMPERIAL-GOLD & EMERALD-JADE Han royal crown with crimson silk ties. Dressed in rich IVORY-WHITE, EMERALD-JADE, and IMPERIAL-GOLD cloud-dragon embroidered sovereign armor-robe "
            "with fitted gold-trimmed sleeves, regal vermilion sash, and gold-trimmed boots. Wielding his UNMISTAKABLE TWIN JADE-AND-GOLD SHU SWORDS (Cixiong Shuanggu Jian — one sword in each hand!)."
        ),
    },
    {
        "id": "xl_18_zhang_fei", "zh": "张飞", "book": "三国", "ref_group": "male",
        "brief": "Fierce General Zhang Fei with wide bold eyebrows, hearty fearless grin, bristling black chin beard, red-gold leopard headband, obsidian-black & crimson tiger-fur heavy war armor, wielding iconic Eighteen-Foot Serpent Spear",
        "se_desc": (
            "ICONIC CHARACTER (Romance of the Three Kingdoms — ZHANG FEI, instantly recognizable in 0.5s): "
            "Boisterous, fearless, mighty chibi Shu vanguard general with bold fierce eyebrows, big sparkling eyes, hearty roaring grin, spiky jet-black hair with a red-and-gold headband, "
            "and his iconic neat bristling black chin beard & mustache (Yanhe Huxu). Wearing heavy OBSIDIAN-BLACK, BRONZE-GOLD, and CRIMSON-RED beast-head war armor with rugged dark fur collar "
            "and sturdy armored bracers (NO fairy sleeves), dark-red war cloak, heavy iron-gold boots. Wielding his UNMISTAKABLE BLACK-STEEL WAVY SERPENT-BLADE SPEAR (Zhangba Shemao) with crimson tassel."
        ),
    },
    {
        "id": "xl_19_cao_cao", "zh": "曹操", "book": "三国", "ref_group": "male",
        "brief": "Wei Lord Cao Cao with charismatic sharp eyes, neat styled mustache & goatee, royal purple-and-gold imperial crown, deep imperial-purple & black-gold dragon armor-cloak, holding iconic Yitian Sword",
        "se_desc": (
            "ICONIC CHARACTER (Romance of the Three Kingdoms — CAO CAO / LORD OF WEI, instantly recognizable): "
            "Charismatic, commanding, brilliant chibi warlord sovereign with sharp calculating amber eyes, confident imperial smirk, sleek black hair with a neat styled mustache & pointed goatee. "
            "Wearing a majestic ROYAL AMETHYST-PURPLE & IMPERIAL-GOLD Wei sovereign crown. Dressed in commanding DEEP IMPERIAL-PURPLE, OBSIDIAN-BLACK, and GLEAMING GOLD dragon-scale sovereign armor "
            "and a sweeping regal royal-purple fur-trimmed war cloak (NO fairy sleeves), gold-plated boots. Gripping his iconic ornate purple-and-gold YITIAN SWORD (Sword of Heaven) boldly in hand."
        ),
    },
    {
        "id": "xl_20_sun_shangxiang", "zh": "孙尚香", "book": "三国", "ref_group": "female",
        "brief": "Wu Princess Sun Shangxiang with bouncy high twin pigtails tied with crimson-gold ribbons, vibrant crimson-red, ivory & gold fitted martial princess outfit with archer bracers, wielding iconic carved crimson-gold Phoenix Bow",
        "se_desc": (
            "ICONIC CHARACTER (Romance of the Three Kingdoms — SUN SHANGXIANG / BOW-WAIST PRINCESS, instantly recognizable): "
            "Spirited, athletic, radiant chibi Wu warrior princess with glossy dark-brown hair tied in bouncy high twin martial pigtails with crimson silk ribbons and gold phoenix hairpins, "
            "bright confident smile, fiery amber eyes. Dressed in a crisp, agile VIBRANT CRIMSON-RED, IVORY-WHITE, and BRIGHT-GOLD fitted martial princess tunic & pleated battle skirt "
            "with sleek leather-and-gold archer forearm bracers, quiver of white-feathered arrows at her back/hip, and crimson-gold short martial boots (NO long fairy sleeves). "
            "Wielding her UNMISTAKABLE ORNATE CRIMSON-AND-GOLD CARVED PHOENIX RECURVE BOW (Xiaoji Gong)."
        ),
    },
    {
        "id": "xl_25_zhou_yu", "zh": "周瑜", "book": "三国", "ref_group": "male",
        "brief": "Wu Grand Commander Zhou Yu with handsome refined face, high black ponytail with gold-and-crimson Wu commander crown, snow-white & gleaming crimson-gold dragon-scale light armor, sweeping crimson war cape, holding Wu commander sword",
        "se_desc": (
            "ICONIC CHARACTER (Romance of the Three Kingdoms — ZHOU YU / GRAND COMMANDER OF WU, instantly recognizable): "
            "Dashing, handsome, cultured chibi Wu grand commander with graceful heroic eyebrows, warm confident smile, long sleek dark hair tied high in a gleaming GOLD-AND-CRIMSON Wu commander crown "
            "with fluttering scarlet ribbons. Dressed in exquisite SNOW-WHITE, VERMILION-CRIMSON, and IMPERIAL-GOLD light commander scale armor with fitted armored forearms, "
            "a dramatic sweeping SCARLET-CRIMSON & GOLD phoenix-embroidered war cape, and white-gold commander boots. Holding his ornate crimson-and-gold Wu commander ceremonial longsword cleanly in hand."
        ),
    },
    {
        "id": "xl_26_ma_chao", "zh": "马超", "book": "三国", "ref_group": "male",
        "brief": "Splendid Ma Chao wearing iconic Western-Liang gleaming silver lion helmet with long snow-white plume, gleaming silver-and-gold lion-head armor, snow-white & turquoise-gold cloak, wielding Tiger-Head Golden Spear",
        "se_desc": (
            "ICONIC CHARACTER (Romance of the Three Kingdoms — MA CHAO / SPLENDID MA CHAO, instantly recognizable): "
            "Dashing, fierce, dazzling chibi Western-Liang cavalry general wearing his UNMISTAKABLE GLEAMING SILVER LION-CREST WAR HELMET topped with a dramatic flowing snow-white horsehair plume, "
            "intense bright eyes, handsome bold features. Dressed in dazzling BRIGHT-SILVER & ANTIQUE-GOLD Western-Liang lion-head breastplate & pauldrons over a crisp snow-white & turquoise-teal war tunic "
            "with fitted armored bracers, fluttering snow-white cape, and silver-plated war boots. Wielding his UNMISTAKABLE GOLDEN TIGER-HEAD LONG SPEAR (Hutou Zhanjin Qiang) with white tassel."
        ),
    },
    {
        "id": "xl_27_huang_zhong", "zh": "黄忠", "book": "三国", "ref_group": "male",
        "brief": "Veteran General Huang Zhong with heroic snow-white eyebrows and full flowing snow-white beard, red-plumed gold general helmet, antique-gold & crimson heavy war armor, wielding iconic carved dragon war bow",
        "se_desc": (
            "ICONIC CHARACTER (Romance of the Three Kingdoms — VETERAN GENERAL HUANG ZHONG, instantly recognizable in 0.5s): "
            "Heroic, vigorous, beloved ELDER chibi general with iconic thick SNOW-WHITE EYEBROWS, sparkling sharp veteran eyes, hearty proud smile, and a FULL FLOWING SNOW-WHITE BEARD & MUSTACHE! "
            "Wearing a gleaming GOLD & CRIMSON-PLUMED general war helmet. Dressed in sturdy ANTIQUE-GOLD, CRIMSON-RED, and BRONZE heavy veteran war armor with fitted armored bracers, "
            "a quiver of gold-fletched war arrows slung cleanly behind his shoulder, crimson war cape, and bronze-gold war boots. Drawing/holding his UNMISTAKABLE POWERFUL GOLD-CARVED DRAGON GREATBOW."
        ),
    },
    {
        "id": "xl_28_sima_yi", "zh": "司马懿", "book": "三国", "ref_group": "male",
        "brief": "Grand Strategist Sima Yi with sharp keen wolf-like eyes, sleek silver-streaked black hair under tall obsidian-black & purple-gold strategist crown, neat goatee, dark obsidian-indigo & violet wolf-cloud grand cloak, holding dark iron-ribbed fan",
        "se_desc": (
            "ICONIC CHARACTER (Romance of the Three Kingdoms — SIMA YI / GRAND STRATEGIST OF WEI, instantly recognizable): "
            "Composed, razor-sharp, imposing chibi strategist with keen piercing golden-amber eyes, subtle knowing smirk, neat black mustache & pointed goatee, sleek dark hair under a tall "
            "OBSIDIAN-BLACK & VIOLET-GOLD Wei grand-chancellor crown. Dressed in dramatic OBSIDIAN-BLACK, DEEP-INDIGO, and ROYAL-VIOLET gold-embroidered heavy strategist robes & high-collared "
            "wolf-cloud cloak (crisp brocade, NO fairy gauze), holding an ornate black-and-gold iron-ribbed folding strategist fan."
        ),
    },

    # ── Water Margin (13) ─────────────────────────────────────────────────────────────────
    {
        "id": "xl_03_wu_song", "zh": "武松", "book": "水浒", "ref_group": "male",
        "brief": "Hero Wu Song with spiky black hair, bronze Xingzhe headband with red tie, charcoal-slate short martial tunic, wrapped forearms/shins, bold orange-black tiger-pelt shoulder drape, amber wine gourd with red rope at hip, and dual broad Chinese steel sabres",
        "se_desc": "Already approved in v2 pilot.",
    },
    {
        "id": "xl_07_hu_sanniang", "zh": "扈三娘", "book": "水浒", "ref_group": "female",
        "brief": "Ten-Foot Blue Hu Sanniang with high black martial ponytail, crimson-gold female warrior helmet with pheasant plumes, vivid crimson & steel-blue fitted female war armor, wielding iconic twin Sun-Moon Curved Sabres",
        "se_desc": (
            "ICONIC CHARACTER (Water Margin — HU SANNIANG / TEN-FOOT BLUE, instantly recognizable): "
            "Valiant, graceful, fierce chibi Liangshan female warrior with high glossy jet-black ponytail under an ornate crimson-and-gold female war coronet with two sleek crimson pheasant plumes, "
            "determined sparkling amber eyes, confident spirited smile. Dressed in sleek fitted CRIMSON-RED, DEEP-TEAL-BLUE, and BRIGHT-GOLD female light scale armor & martial waist plates "
            "with fitted bracers and crimson-gold war boots (NO fairy sleeves). Wielding her UNMISTAKABLE TWIN CURVED SUN-MOON SABRES (Riyue Shuangdao — one gleaming curved blade in each hand!)."
        ),
    },
    {
        "id": "xl_12_lin_chong", "zh": "林冲", "book": "水浒", "ref_group": "male",
        "brief": "Panther Head Lin Chong with noble resolute expression and neat short beard, classic Song black-and-red felt bamboo conical war hat/cap with crimson ribbon, slate-blue & ivory fur-collared winter warrior coat, wielding iconic red-tasseled Long Serpent Spear",
        "se_desc": (
            "ICONIC CHARACTER (Water Margin — LIN CHONG / PANTHER HEAD INSTRUCTOR, instantly recognizable): "
            "Gallant, stoic, noble chibi Song imperial martial instructor with resolute eyes, calm upright expression, neat dark-brown short beard & mustache, wearing a classic Song-dynasty "
            "dark-slate martial cap with crimson tassel ribbon (or tilted red-tasseled black warrior cap). Dressed in layered SLATE-BLUE, IVORY, and DARK-IRON light armor under a warm white-fur-trimmed "
            "winter marching cloak (recalling Wind & Snow at Mountain Spirit Temple), sturdy leather bracers and winter war boots. Gripping his UNMISTAKABLE LONG IRON-AND-SILVER SERPENT SPEAR with crimson tassel."
        ),
    },
    {
        "id": "xl_13_lu_zhishen", "zh": "鲁智深", "book": "水浒", "ref_group": "male",
        "brief": "Flowery Monk Lu Zhishen with smooth shaved bald monk head, antique-bronze crescent headband, full jolly dark-brown beard, giant dark-wood prayer beads, earthy ochre-crimson martial monk robe with bared strong arms, wielding heavy Buddhist Iron Staff",
        "se_desc": (
            "ICONIC CHARACTER (Water Margin — LU ZHISHEN / THE FLOWERY MONK, MUST BE INSTANTLY RECOGNIZABLE): "
            "Hearty, boisterous, lovable sturdy chibi martial monk with a SMOOTH SHAVED BALD MONK HEAD (STRICTLY BALD, NO hair!), gleaming antique-bronze crescent headband, "
            "big booming cheerful grin, thick eyebrows, and a FULL NEAT DARK-BROWN BEARD! Wearing a giant necklace of dark mahogany Buddhist prayer beads over a rugged earthy OCHRE-BROWN & DARK-CRIMSON "
            "half-bared martial monk robe (subtle traditional ink flower-scroll motif on forearm, wrapped strong wrists, cloth monk leggings & straw/cloth sandals). "
            "Shouldering his UNMISTAKABLE HEAVY ANTIQUE-IRON BUDDHIST ZEN STAFF (Shuimao Chanzhang — ringed iron polearm)."
        ),
    },
    {
        "id": "xl_14_li_kui", "zh": "李逵", "book": "水浒", "ref_group": "male",
        "brief": "Black Whirlwind Li Kui with wild spiky jet-black hair tied in bold crimson bandana, tan healthy complexion, roaring cheerful grin, rugged charcoal-black & vermilion sleeveless short-cut vest, wielding iconic Twin Heavy Iron Battle Axes",
        "se_desc": (
            "ICONIC CHARACTER (Water Margin — LI KUI / THE BLACK WHIRLWIND, instantly recognizable in 0.5s): "
            "Wild, fierce, adorable burly chibi berserker hero with spiky jet-black hair bound by a knotted BRIGHT-CRIMSON CLOTH BANDANA, warm tan complexion, thick wild eyebrows, "
            "big roaring toothy grin and short bristling chin stubble. Wearing rugged OBSIDIAN-CHARCOAL & VERMILION sleeveless Song-dynasty short martial vest with sturdy leather bracers, "
            "thick knotted red waist sash, wrapped shin guards and dark martial boots (ZERO long sleeves, ZERO fairy ribbons!). "
            "Wielding his UNMISTAKABLE TWIN HEAVY BROAD IRON SHORT AXES (Shuang Banfu — one big gleaming forged-iron axe raised in each hand!)."
        ),
    },
    {
        "id": "xl_21_song_jiang", "zh": "宋江", "book": "水浒", "ref_group": "male",
        "brief": "Timely Rain Song Jiang wearing iconic Song-dynasty black-and-gold winged official cap (Futou), kind dignified face with neat mustache & goatee, deep indigo-blue & crimson-gold Song leader robe, holding ornate leader sword",
        "se_desc": (
            "ICONIC CHARACTER (Water Margin — SONG JIANG / TIMELY RAIN LIANGSHAN LEADER, instantly recognizable): "
            "Kind, dignified, authoritative chibi Liangshan chieftain wearing the UNMISTAKABLE SONG-DYNASTY BLACK-AND-GOLD LONG-WINGED OFFICIAL CAP (Zhanchi Futou), "
            "warm earnest eyes, benevolent smile, neat black mustache and short chin beard. Dressed in a stately DEEP INDIGO-BLUE, IVORY, and ANTIQUE-GOLD Song-dynasty official-leader brocade robe "
            "cinched with a bold crimson-red & jade leader waist belt and sturdy black official boots. Holding an ornate bronze-and-gold chieftain sword with crimson tassel."
        ),
    },
    {
        "id": "xl_22_wu_yong", "zh": "吴用", "book": "水浒", "ref_group": "male",
        "brief": "Resourceful Star Wu Yong wearing classic Song slate-blue scholar square kerchief cap (Dongpo Jin), clever gentle smile with neat small goatee, celadon-slate & ivory Song scholar gown, holding white-and-gold folding scholar fan",
        "se_desc": (
            "ICONIC CHARACTER (Water Margin — WU YONG / RESOURCEFUL STAR STRATEGIST, instantly recognizable): "
            "Clever, calm, refined chibi Song-dynasty military strategist wearing the classic Song-era SLATE-BLUE & GOLD SQUARE SCHOLAR CAP (Rujin / Dongpo Jin) with rear ribbon ties, "
            "intelligent bright eyes, knowing gentle smile, neat light mustache and small goatee. Dressed in a crisp SLATE-BLUE, IVORY-WHITE, and BRONZE-GOLD Song scholar long gown "
            "with neat belted waist and bronze copper-chain waist pendant, black scholar boots. Holding a crisp ivory-and-gold folding paper fan (and subtle twin bronze-coin charm)."
        ),
    },
    {
        "id": "xl_23_lu_junyi", "zh": "卢俊义", "book": "水浒", "ref_group": "male",
        "brief": "Jade Qilin Lu Junyi with tall regal golden Qilin crown & red plume, gleaming ivory-white & bright-gold Qilin-scale heavy war armor, flowing gold-trimmed white cloak, wielding iconic Golden Qilin Steel Spear",
        "se_desc": (
            "ICONIC CHARACTER (Water Margin — LU JUNYI / THE JADE QILIN, instantly recognizable): "
            "Tall-poised, noble, supreme martial chibi hero wearing an ornate IMPERIAL-GOLD QILIN WAR CROWN with vibrant crimson-red crest plume, heroic steady eyebrows, handsome aristocratic face. "
            "Dressed in magnificent IVORY-WHITE, IMPERIAL-GOLD, and JADE-ACCENTED Qilin-scale heavy war armor with sculpted golden Qilin shoulder plates and fitted armored bracers, "
            "a sweeping gold-bordered ivory war cloak, and gold-plated war boots. Gripping his UNMISTAKABLE LONG GLEAMING GOLDEN-STEEL QILIN SPEAR (Diangang Qiang) with red tassel."
        ),
    },
    {
        "id": "xl_24_yan_qing", "zh": "燕青", "book": "水浒", "ref_group": "male",
        "brief": "Prodigal Yan Qing wearing rakish Song-style felt hat tucked with a bright red blossom, dashing playful grin, sleek fitted emerald-teal & ivory martial tight tunic with sash, holding compact Song hand-crossbow & bamboo flute at waist",
        "se_desc": (
            "ICONIC CHARACTER (Water Margin — YAN QING / THE PRODIGAL, instantly recognizable): "
            "Dashing, nimble, handsome young chibi Song rogue-hero wearing a rakish dark-brown Song martial traveler hat tilted with a single VIVID SCARLET BLOSSOM tucked at the brim, "
            "bright playful eyes, charming confident grin. Dressed in a super-sleek, agile fitted EMERALD-TEAL, IVORY, and CHARCOAL Song short-cut martial jacket with wrapped forearms, "
            "a crimson wrestling waist sash holding a carved jade flute at his belt, snug dark trousers with wrapped shins and nimble boots. Holding his iconic compact carved wood-and-brass SONG HAND CROSSBOW (Nu)."
        ),
    },
    {
        "id": "xl_29_hua_rong", "zh": "花荣", "book": "水浒", "ref_group": "male",
        "brief": "Little Li Guang Hua Rong wearing sleek silver-white archer crown with white hawk plume, crisp frost-silver & azure-teal light archer armor, quiver of white-fletched arrows on back, wielding iconic Silver-Carved Great Bow",
        "se_desc": (
            "ICONIC CHARACTER (Water Margin — HUA RONG / LITTLE LI GUANG ARCHER, instantly recognizable): "
            "Handsome, sharp-eyed chibi Liangshan master archer with sleek dark hair in a gleaming SILVER ARCHER CORONET with crisp snow-white hawk plume, keen focused eyes, confident smile. "
            "Dressed in crisp FROST-SILVER, AZURE-TEAL, and SNOW-WHITE fitted light scale archer armor with streamlined leather-and-silver archery bracers, a full quiver of crisp white-feathered arrows "
            "slung cleanly behind his back, and silver-trimmed boots. Holding his UNMISTAKABLE LONG SILVER-AND-IVORY RECURVE GREAT BOW and nocked silver arrow."
        ),
    },
    {
        "id": "xl_30_shi_jin", "zh": "史进", "book": "水浒", "ref_group": "male",
        "brief": "Nine-Tattooed Dragons Shi Jin with high black topknot & crimson martial bandana, spirited grin, sleeveless crimson-and-black martial vest showing traditional azure dragon tattoo on arm, wielding iconic Three-Pointed Four-Ringed Long Halberd/Blade",
        "se_desc": (
            "ICONIC CHARACTER (Water Margin — SHI JIN / NINE-TATTOOED DRAGONS, instantly recognizable): "
            "Spirited, bold young chibi martial hero with black hair tied high in a bright CRIMSON-RED MARTIAL HEADBAND, bright fearless eyes and energetic grin. "
            "Dressed in a sharp sleeveless CRIMSON-RED, CHARCOAL-BLACK, and ANTIQUE-GOLD Song martial tunic vest with rolled-up sleeves proudly showing traditional delicate AZURE-BLUE DRAGON TATTOO ink "
            "coiling cleanly along his strong forearm/shoulder, wide red-gold martial sash, wrapped shins and sturdy martial boots. "
            "Wielding his UNMISTAKABLE LONG THREE-POINTED DOUBLE-EDGED RINGED POLEARM BLADE (Sanjian Liangren Sihuan Dao)."
        ),
    },
    {
        "id": "xl_31_qin_ming", "zh": "秦明", "book": "水浒", "ref_group": "male",
        "brief": "Fiery Thunderbolt Qin Ming wearing fierce scarlet-and-gold flame-crested war helmet, heavy dark-bronze & blazing-crimson scale armor, fiery red cape, wielding iconic Heavy Spiked Iron Wolf-Fang Mace",
        "se_desc": (
            "ICONIC CHARACTER (Water Margin — QIN MING / THE FIERY THUNDERBOLT, instantly recognizable): "
            "Fierce, passionate, unstoppable chibi vanguard general wearing a dramatic SCARLET-AND-GOLD FLAME-CRESTED WAR HELMET with red plume, blazing fiery eyebrows, bold battle-ready grin. "
            "Dressed in heavy DARK-BRONZE, BLAZING-CRIMSON, and BURNISHED-GOLD war armor with sculpted flame-motif pauldrons, fitted armored bracers, dramatic fluttering scarlet cape, "
            "and bronze-gold armored boots. Wielding his UNMISTAKABLE MASSIVE SPIKED IRON & GOLD WOLF-FANG WAR MACE (Langya Bang)."
        ),
    },
    {
        "id": "xl_32_ruan_xiaoqi", "zh": "阮小七", "book": "水浒", "ref_group": "male",
        "brief": "Living Yama Ruan Xiaoqi wearing woven bamboo river-warrior conical hat slung/worn with red sailor headband, rugged ocean-teal & dark-brown sleeveless water-hero short tunic with rope belt, wielding iconic Steel Water-Splitting Trident",
        "se_desc": (
            "ICONIC CHARACTER (Water Margin — RUAN XIAOQI / LIANGSHAN WATER CHIEFTAIN, instantly recognizable): "
            "Feisty, fearless, agile chibi Liangshan naval hero with tousled dark hair bound by a vivid CRIMSON SAILOR HEADBAND (with a traditional woven bamboo river conical hat slung behind his shoulder), "
            "bold mischievous grin, bright sharp eyes. Dressed in rugged OCEAN-TEAL, DARK-BROWN, and IVORY sleeveless Song water-warrior short tunic with braided hemp rope waist sash, "
            "wrapped forearms, rolled-up trousers and water-ready cloth sandals/wraps. Wielding his UNMISTAKABLE GLEAMING STEEL THREE-PRONGED WATER TRIDENT (Fenshui Gangcha) with red tassel."
        ),
    },
    # ── Journey to the West Wave 2 Expansion (+7 -> 17 total) ───────────────────────────────
    {
        "id": "xl_38_guanyin", "zh": "观音菩萨", "book": "西游", "ref_group": "female",
        "brief": "Guanyin Bodhisattva in pure ivory-white lotus silk robe and flowing white hooded veil over golden tiara, gentle serene compassionate smile, holding white jade pure vase (Yujing Ping) with fresh green willow branch",
        "se_desc": (
            "ICONIC CHARACTER (Journey to the West — GUANYIN BODHISATTVA, instantly recognizable in 0.5s): "
            "Serene, radiant, compassionate chibi deity with glossy ink-black hair coiled beneath an ornate antique-gold Amitabha tiara "
            "draped in her UNMISTAKABLE flowing PURE SNOW-WHITE SILK HOODED VEIL, warm luminous amber-brown eyes, tiny crimson bindi dot on forehead, gentle merciful smile. "
            "Wearing layered pure pearl-white & soft warm-gold lotus-bordered flowing silk robes with delicate gold-bead prayer necklace (NO celadon green robes). "
            "Cradling her UNMISTAKABLE WHITE JADE PURE VASE (Yujing Ping) in left hand and holding a fresh emerald-green WILLOW BRANCH (Yangliu Zhi) gracefully in right hand."
        ),
    },
    {
        "id": "xl_39_rulai_fo", "zh": "如来佛祖", "book": "西游", "ref_group": "male",
        "brief": "Tathagata Buddha (Rulai Fo) with iconic coiled indigo snail-shell hair and crown bump, radiant gentle golden-warm face, elongated earlobes, draped saffron-orange and imperial-gold kasaya patchwork robe, subtle warm golden circular halo behind head",
        "se_desc": (
            "ICONIC CHARACTER (Journey to the West — TATHAGATA BUDDHA / RULAI FO, instantly recognizable in 0.5s): "
            "Dignified, warm, majestic chibi Buddha with UNMISTAKABLE tightly coiled deep-indigo snail-shell hair (Luofa) and smooth top crown ushnisha, "
            "kind compassionate smiling warm eyes, tiny crimson urna dot on forehead, elongated noble earlobes, and a soft radiant circular antique-gold lotus halo behind his head. "
            "Draped in a resplendent SAFFRON-ORANGE, VERMILION & IMPERIAL-GOLD patchwork kasaya monastic robe folded over his shoulder with golden cloud trim. "
            "Right hand raised in a serene open-palm blessing mudra and left hand resting calmly with a tiny golden lotus bud, standing gracefully on golden lotus-trimmed sandals."
        ),
    },
    {
        "id": "xl_40_bailongma", "zh": "白龙马", "book": "西游", "ref_group": "male",
        "brief": "White Dragon Prince Ao Lie (Bailongma humanoid form) with flowing silver-white hair, cute gleaming twin pearl-white dragon horns, pearl-white and ice-azure dragon-scale prince armor, flowing water-blue sash, wielding crystal-silver White Dragon Spear",
        "se_desc": (
            "ICONIC CHARACTER (Journey to the West — WHITE DRAGON PRINCE AO LIE / BAILONGMA HUMANOID FORM, instantly recognizable): "
            "Dashing noble youthful chibi dragon prince with flowing lustrous SILVER-WHITE hair, UNMISTAKABLE cute gleaming twin pearlescent jade-white DRAGON HORNS curving cleanly from his temples, "
            "bright clear azure-blue eyes, heroic confident expression. Wearing sculpted gleaming PEARL-WHITE, ICE-AZURE & SILVER DRAGON-SCALE PRINCE ARMOR "
            "(fitted armored sleeves & dragon-claw bracers, NO fairy gauze), flowing deep-sapphire water-wave cape & silver-blue waist sash, silver-white armored war boots. "
            "Gripping a gleaming crystal-silver & azure-tasseled WHITE DRAGON SPEAR (Bailong Qiang)."
        ),
    },
    {
        "id": "xl_41_niumowang", "zh": "牛魔王", "book": "西游", "ref_group": "male",
        "brief": "Bull Demon King (Niumowang) with unmistakable large curved bronze ox horns, golden nose ring, bushy chestnut mane and beard, massive dark obsidian-iron and crimson-gold heavy demon-king armor, crimson cape, wielding giant dark-iron Mixed-Iron Cudgel",
        "se_desc": (
            "ICONIC CHARACTER (Journey to the West — BULL DEMON KING / NIUMOWANG, instantly recognizable in 0.5s): "
            "Mighty sturdy boisterous chibi demon-king warrior with UNMISTAKABLE LARGE CURVED DARK-BRONZE OX HORNS on his head, cute shiny golden bull nose ring, "
            "thick fiery-chestnut wild hair, bushy arched eyebrows and rugged dark beard, fierce cheerful golden eyes. "
            "Wearing heavy sculpted DARK OBSIDIAN-IRON & BRIGHT CRIMSON-GOLD BULL-HEAD PAULDRON ARMOR with massive spiked bracers, crimson-gold beast-pelt waist guard, and fluttering deep-crimson cape. "
            "Gripping his iconic heavy dark-iron & gold-banded MIXED-IRON CUDGEL (Huntie Gun) across his shoulder."
        ),
    },
    {
        "id": "xl_42_taibai_jinxing", "zh": "太白金星", "book": "西游", "ref_group": "male",
        "brief": "Taibai Jinxing celestial elder with long snow-white beard and brows, antique-gold and ivory celestial court Daoist crown, cream-gold and sky-blue crane-embroidered celestial robes, holding white horsetail whisk (Fuchen) and golden imperial edict scroll",
        "se_desc": (
            "ICONIC CHARACTER (Journey to the West — TAIBAI JINXING / GREAT WHITE PLANET ELDER, instantly recognizable): "
            "Kindly wise genial chibi celestial elder with long flowing SNOW-WHITE BEARD, bushy white smiling eyebrows, warm crinkly benevolent amber eyes, rosy elder cheeks, "
            "wearing an ornate tall antique-gold & ivory CELESTIAL COURT DAOIST CROWN (Wuyun Guan). "
            "Dressed in dignified warm-cream, pale sky-blue & antique-gold crane-and-cloud embroidered heavenly court robes with wide ceremonial cuffs and jade-gold belt. "
            "Holding a graceful carved-ivory WHITE HORSETAIL WHISK (Fuchen) in right hand and a glowing rolled IMPERIAL GOLDEN EDICT SCROLL (Yuzhi) in left hand."
        ),
    },
    {
        "id": "xl_43_yuhuang_dadi", "zh": "玉皇大帝", "book": "西游", "ref_group": "male",
        "brief": "Jade Emperor (Yuhuang Dadi) wearing unmistakable imperial 12-string pearl flat mortarboard emperor crown (Mianguan), dignified neat dark beard, resplendent bright imperial yellow and gold nine-dragon ceremonial robes, holding jade imperial tablet (Yugui)",
        "se_desc": (
            "ICONIC CHARACTER (Journey to the West — JADE EMPEROR / YUHUANG DADI, instantly recognizable in 0.5s): "
            "Supreme majestic noble chibi sovereign wearing the UNMISTAKABLE IMPERIAL GOLD-AND-JADE FLAT EMPEROR CROWN (Mianguan) with hanging pearl-bead curtains front and back, "
            "dignified neat dark imperial beard & mustache, serene commanding golden-amber eyes. "
            "Draped in resplendent BRIGHT IMPERIAL YELLOW & BURNISHED GOLD NINE-DRAGON CEREMONIAL EMPEROR ROBES (Longpao) with crimson-and-azure cloud-wave hem and jade dragon belt. "
            "Holding a ceremonial carved white-jade IMPERIAL SCEPTER TABLET (Yugui) respectfully before his chest."
        ),
    },
    {
        "id": "xl_44_puti_zushi", "zh": "菩提祖师", "book": "西游", "ref_group": "male",
        "brief": "Grandmaster Subhuti (Puti Zushi) transcendent immortal sage with long flowing silver hair and wispy white beard, serene wise smile, rustic ivory-hemp and deep-indigo cloud-trimmed immortal robe with amber beads, holding ancient whisk and bamboo staff",
        "se_desc": (
            "ICONIC CHARACTER (Journey to the West — GRANDMASTER SUBHUTI / PUTI ZUSHI, instantly recognizable): "
            "Transcendent, serene, wise chibi immortal grandmaster with long flowing silky SILVER-WHITE HAIR loosely bound with a simple wooden hairpin and a graceful long wispy white beard, "
            "warm knowing half-smile and deep luminous eyes. Wearing an unpretentious yet luminous IVORY-HEMP & WARM INDIGO cloud-hemmed immortal sage robe with large amber-wood prayer beads draped over his chest. "
            "Holding a soft white horsetail whisk (Fuchen) in one hand and a gnarled golden-brown ancient bamboo immortal staff in the other."
        ),
    },
    # ── Investiture of the Gods / Fengshen Yanyi (+8 -> 10 total with Nezha & Erlang Shen) ───
    {
        "id": "xl_45_taiyi_zhenren", "zh": "太乙真人", "book": "封神", "ref_group": "male",
        "brief": "Taiyi Zhenren jolly Kunlun immortal with round rosy smiling cheeks, neat dark topknot with golden lotus hairpin, warm ochre-gold and cinnabar-red cloud-trimmed Kunlun Daoist robe, golden gourd at waist, holding white whisk and Nine-Dragon Fire-Hood talisman",
        "se_desc": (
            "ICONIC CHARACTER (Investiture of the Gods — TAIYI ZHENREN, Master of Nezha, instantly recognizable): "
            "Jolly, warm-hearted, charismatic chibi Kunlun immortal with round cheerful rosy cheeks, sparkling merry amber eyes, neat dark-gray hair in a clean Daoist topknot pinned with a golden lotus hairpin. "
            "Wearing vibrant WARM OCHRE-GOLD, CINNABAR-RED & CREAM cloud-bordered Kunlun immortal robes with a gleaming bright-gold wine gourd (Jiu Hulu) strapped to his crimson belt. "
            "Holding a fluttering white horsetail whisk (Fuchen) in right hand and a miniature glowing antique-gold NINE-DRAGON FIRE HOOD bell-emblem (Jiulong Shenhuozhao) in left hand."
        ),
    },
    {
        "id": "xl_46_jiang_ziya", "zh": "姜子牙", "book": "封神", "ref_group": "male",
        "brief": "Jiang Ziya wise white-bearded prime minister of Zhou with tall indigo-gold Daoist scholar crown, royal-indigo and cream-gold prime minister robes, wielding golden Whip of Striking Gods (Dashen Bian) and unrolled golden Investiture Scroll",
        "se_desc": (
            "ICONIC CHARACTER (Investiture of the Gods — JIANG ZIYA / TAIGONG, instantly recognizable in 0.5s): "
            "Wise dignified white-bearded chibi grand strategist with long flowing silver-white beard, sharp benevolent amber eyes, wearing a tall ROYAL-INDIGO & ANTIQUE-GOLD DAOIST SCHOLAR CROWN. "
            "Dressed in stately royal-indigo, ivory & antique-gold embroidered Zhou Prime Minister robes with subtle eight-trigram gold-thread hem and jade waist pendant. "
            "Gripping his UNMISTAKABLE segmented bright-gold WHIP OF STRIKING GODS (Dashen Bian) in right hand and a partially unrolled glowing golden INVESTITURE SCROLL (Fengshen Bang) in left hand."
        ),
    },
    {
        "id": "xl_47_su_daji", "zh": "苏妲己", "book": "封神", "ref_group": "female",
        "brief": "Su Daji enchanting nine-tailed fox queen beauty with ornate crimson-gold phoenix hairpins, subtle fluffy snow-white fox ears and lush white-blush fox tails curving behind, sumptuous crimson-scarlet and peach-gold Shang court gown",
        "se_desc": (
            "ICONIC CHARACTER (Investiture of the Gods — SU DAJI / NINE-TAILED FOX QUEEN, instantly recognizable in 0.5s): "
            "Enchanting, alluring, playful chibi imperial beauty with glossy midnight-black hair piled high with ornate crimson-gold & ruby phoenix hairpins, "
            "luminous golden-amber fox-like upturned eyes, cute soft FLUFFY SNOW-WHITE FOX EARS peeking naturally from her hair, and lush curving SNOW-WHITE & BLUSH-PINK MULTI-TAILED FOX TAILS blooming gracefully behind her. "
            "Dressed in a sumptuous CRIMSON-SCARLET, PEACH-BLOSSOM & BURNISHED-GOLD Shang dynasty royal palace gown with floating vermilion silk ribbon."
        ),
    },
    {
        "id": "xl_48_shen_gongbao", "zh": "申公豹", "book": "封神", "ref_group": "male",
        "brief": "Shen Gongbao cunning dark-robed rival Daoist with sly smirk, narrow golden eyes, jagged obsidian-and-gold leopard-motif crown, midnight-plum and charcoal-gold leopard-trimmed Daoist battle robes, holding luminous white Kaitian Pearl and bronze ritual sword",
        "se_desc": (
            "ICONIC CHARACTER (Investiture of the Gods — SHEN GONGBAO, instantly recognizable): "
            "Sly, sharp-eyed, dramatic chibi rival Daoist with narrow cunning golden eyes, mischievous knowing smirk, sleek jet-black hair crowned by a sharp OBSIDIAN & ANTIQUE-GOLD leopard-crest coronet. "
            "Wearing dark MIDNIGHT-PLUM, CHARCOAL-BLACK & BURNISHED-GOLD Daoist battle robes accented with subtle golden leopard-spot trim along the shoulder mantle and dark leather bracers. "
            "Holding a jagged antique-bronze ritual sword in right hand and a glowing pearl-white HEAVEN-OPENING ORB (Kaitian Zhu) poised in left hand."
        ),
    },
    {
        "id": "xl_49_leizhenzi", "zh": "雷震子", "book": "封神", "ref_group": "male",
        "brief": "Leizhenzi iconic winged thunder demigod with spiky indigo hair, golden thunder circlet, huge sweeping dark-indigo and electric-gold feathered Wind-Thunder Wings spread behind back, bronze-gold and crimson warrior armor, wielding heavy golden Wind-Thunder Cudgel",
        "se_desc": (
            "ICONIC CHARACTER (Investiture of the Gods — LEIZHENZI / THUNDER GOD SON, instantly recognizable in 0.5s): "
            "Fierce heroic spirited chibi winged thunder warrior with charming light-indigo-tinted heroic complexion (cute & heroic, NOT scary), blazing golden eyes, spiky deep-indigo hair bound with a golden thunderbolt circlet, "
            "and UNMISTAKABLE LARGE SWEEPING DARK-INDIGO & ELECTRIC-GOLD FEATHERED WIND-THUNDER WINGS (Fenglei Chi) spread dramatically behind his shoulders. "
            "Wearing fitted burnished-bronze, crimson & antique-gold warrior chest-harness armor with tiger-tooth waist belt and war boots. "
            "Gripping his heavy golden-bronze WIND-THUNDER CUDGEL (Fenglei Gun) diagonally."
        ),
    },
    {
        "id": "xl_50_wen_zhong", "zh": "闻仲", "book": "封神", "ref_group": "male",
        "brief": "Grand Preceptor Wen Zhong with vertical golden third eye on forehead, stern silver-white beard, tall gold-winged Shang war crown, gleaming bronze-gold and deep-crimson heavy general armor, wielding twin bronze-gold Dragon-Coiled Battle Whips",
        "se_desc": (
            "ICONIC CHARACTER (Investiture of the Gods — GRAND PRECEPTOR WEN ZHONG, instantly recognizable): "
            "Austere, commanding, iron-willed chibi Shang Grand Preceptor with an UNMISTAKABLE VERTICAL GOLDEN THIRD EYE on his forehead, stern noble silver-white beard & eyebrows, "
            "wearing a tall antique-gold & crimson winged Shang preceptor war helmet. "
            "Wearing heavy gleaming BRONZE-GOLD & DEEP-CRIMSON Shang dynasty general lamellar armor with imposing lion-head pauldrons and flowing dark-crimson battle cape. "
            "Wielding his UNMISTAKABLE TWIN BRONZE-GOLD DRAGON-COILED BATTLE WHIPS (Jiaolong Jinbian), one in each hand."
        ),
    },
    {
        "id": "xl_51_yuanshi_tianzun", "zh": "元始天尊", "book": "封神", "ref_group": "male",
        "brief": "Yuanshi Tianzun Primordial Heavenly Sovereign with neat silver-white beard, towering radiant golden lotus Daoist crown, pure ivory-white and imperial-gold grand cloud-and-crane immortal robes, holding carved white-jade Ruyi Scepter",
        "se_desc": (
            "ICONIC CHARACTER (Investiture of the Gods — YUANSHI TIANZUN / PRIMORDIAL HEAVENLY SOVEREIGN, instantly recognizable): "
            "Supreme serene majestic chibi Daoist sovereign with dignified silver-white hair & neatly groomed silver beard, calm luminous eyes, "
            "wearing a towering ornate radiant IMPERIAL-GOLD LOTUS DAOIST CROWN (Wuliang Guan) with subtle golden sun-halo ornament. "
            "Draped in grand pure IVORY-WHITE, PALE GOLD & SKY-GOLD cloud-and-crane ceremonial sovereign robes with majestic gold-embroidered collar. "
            "Holding an exquisite carved white-jade & gold THREE-TREASURE RUYI SCEPTER (Sanbao Yuruyi) gracefully in front of him."
        ),
    },
    {
        "id": "xl_52_tongtian_jiaozhu", "zh": "通天教主", "book": "封神", "ref_group": "male",
        "brief": "Tongtian Jiaozhu proud gallant Sword Immortal Sovereign with flowing raven-black hair and sharp silver-gold sword-crest crown, regal deep-azure obsidian and gold sword-immortal robes, wielding gleaming Qingping Sword",
        "se_desc": (
            "ICONIC CHARACTER (Investiture of the Gods — TONGTIAN JIAOZHU / SWORD IMMORTAL SOVEREIGN, instantly recognizable): "
            "Proud, gallant, razor-sharp chibi immortal swordmaster with long flowing jet-black hair crowned by an ornate sharp SILVER-AND-GOLD SWORD-CREST CORONET, "
            "confident charismatic gaze with bright golden-amber eyes. Wearing regal DEEP-AZURE, OBSIDIAN-NAVY & BRIGHT-GOLD Jie-Sect sword-immortal robes "
            "with sculpted gold shoulder guards and fluttering azure-gold sword-tassel sash. Wielding his iconic gleaming emerald-and-gold QINGPING SWORD (Qingping Jian)."
        ),
    },
    # ── Three Kingdoms Wave 2 Expansion (+3 -> 16 total) ────────────────────────────────────
    {
        "id": "xl_53_da_qiao", "zh": "大乔", "book": "三国", "ref_group": "female",
        "brief": "Da Qiao gentle noble Jiangdong beauty with elegant Han double-looped black hair bun adorned with coral-pink camellia flowers and gold pearl pins, refined coral-peach and ivory Wu-court silk dress, holding round embroidered peach-blossom palace fan",
        "se_desc": (
            "ICONIC CHARACTER (Romance of the Three Kingdoms — DA QIAO OF JIANGDONG, instantly recognizable): "
            "Gentle, poised, luminous chibi Eastern Wu noblewoman with glossy dark-chestnut hair styled in an elegant Han double-looped chignon "
            "adorned with coral-pink camellia blossoms and delicate antique-gold pearl hairpins, warm tender amber eyes, soft graceful smile. "
            "Wearing a refined CORAL-PEACH, CREAM-IVORY & WARM-GOLD embroidered Jiangdong silk court dress with flowing layered sash (STRICTLY NO Taoist symbols, NO celadon fairy ribbons). "
            "Holding an exquisite round silk-embroidered PEACH-BLOSSOM PALACE FAN (Tuanshan) framed in gold."
        ),
    },
    {
        "id": "xl_54_xiao_qiao", "zh": "小乔", "book": "三国", "ref_group": "female",
        "brief": "Xiao Qiao vivacious sparkling Jiangdong beauty with lively twin high-looped hair buns tied with rose-crimson ribbons and gold hairpin bells, cheerful cherry-pink and sunlit-apricot Wu-court dress, holding twin silk folding fans",
        "se_desc": (
            "ICONIC CHARACTER (Romance of the Three Kingdoms — XIAO QIAO OF JIANGDONG, instantly recognizable): "
            "Vivacious, bright, mischievous chibi younger Jiangdong beauty with glossy jet-black hair in lively TWIN HIGH-LOOPED BUNS tied with bright rose-crimson & apricot silk ribbons "
            "and tiny antique-gold hairpin bells, sparkling cheerful eyes and sweet playful grin. "
            "Wearing a cheerful CHERRY-BLOSSOM PINK, SUNLIT-APRICOT & CREAM pleated Wu-court silk dress with fluttering rose-gold waist ribbons (STRICTLY NO Taoist symbols). "
            "Holding a pair of open silk-painted FOLDING FANS (Zheshan) playfully at her sides."
        ),
    },
    {
        "id": "xl_55_sun_quan", "zh": "孙权", "book": "三国", "ref_group": "male",
        "brief": "Sun Quan regal youthful Sovereign of Eastern Wu with distinctive royal crimson-gold dragon-phoenix crown, neat dark-auburn royal goatee, rich crimson-scarlet royal-gold and pearl-white Wu emperor war armor, crimson cape, gripping jeweled Han-Wu royal sword",
        "se_desc": (
            "ICONIC CHARACTER (Romance of the Three Kingdoms — SUN QUAN / EMPEROR OF EASTERN WU, instantly recognizable): "
            "Regal, determined, charismatic chibi young sovereign with distinctive bright warm-amber-jade eyes, sleek dark hair with subtle neat royal auburn-dark goatee, "
            "crowned by an ornate CRIMSON-AND-GOLD EASTERN WU ROYAL CROWN with twin gold dragon-crest fins. "
            "Wearing resplendent CRIMSON-SCARLET, IMPERIAL-GOLD & PEARL-WHITE Eastern Wu sovereign war armor over brocade battle robe with fluttering crimson tiger-dragon cape (STRICTLY NO Taoist symbols). "
            "Gripping a jeweled antique-gold & crimson-tasseled ROYAL WU SWORD (Guding Sovereign Blade)."
        ),
    },
    # ── Water Margin Wave 2 Expansion (+2 -> 15 total) ──────────────────────────────────────
    {
        "id": "xl_56_gongsun_sheng", "zh": "公孙胜", "book": "水浒", "ref_group": "male",
        "brief": "Gongsun Sheng (Dragon in the Clouds) dashing Liangshan martial Daoist strategist with neat dark beard, indigo-and-gold Daoist topknot cloth, crisp azure-blue and cream-hemp martial Daoist robe with wine gourd, wielding bronze Songwen Ancient Sword and golden talisman",
        "se_desc": (
            "ICONIC CHARACTER (Water Margin — GONGSUN SHENG / DRAGON IN THE CLOUDS, instantly recognizable): "
            "Dashing, sharp-witted chibi Liangshan martial Daoist hero with neat dark scholarly beard, dark hair tied cleanly in an INDIGO-AND-GOLD DAOIST TOPKNOT CLOTH (Hunyuan Jin), "
            "confident heroic amber eyes. Wearing a crisp AZURE-BLUE, CREAM-HEMP & BRONZE-TRIMMED Song dynasty martial Daoist robe with cloud-wave hem, sturdy leather waist sash, and hanging lacquer gourd. "
            "Wielding his iconic gleaming bronze SONGWEN ANCIENT SWORD (Songwen Gujian) in right hand and pinching a glowing golden paper talisman in left hand."
        ),
    },
    {
        "id": "xl_57_dai_zong", "zh": "戴宗", "book": "水浒", "ref_group": "male",
        "brief": "Dai Zong (Magic Traveller) nimble energetic Liangshan scout wearing red-and-indigo martial headscarf, agile slate-indigo and crimson Song scout tunic with travel pouch, iconic glowing golden Divine-Travel speed-talisman ribbons strapped around both shins, holding twin iron martial batons",
        "se_desc": (
            "ICONIC CHARACTER (Water Margin — DAI ZONG / SHENXING TAIBAO MAGIC TRAVELLER, instantly recognizable): "
            "Nimble, upbeat, athletic chibi Liangshan fleet-footed scout with bright energetic grin, dark hair bound tightly with a CRIMSON-AND-INDIGO SONG MARTIAL HEADSCARF (Toujin), "
            "wearing an agile fitted SLATE-INDIGO, CRIMSON & TAN Song martial scout tunic with leather cross-belt, travel pouch, and sturdy cloth gaiters (STRICTLY NO Taoist taiji symbols). "
            "UNMISTAKABLE SIGNATURE DETAIL: glowing golden-yellow DIVINE-TRAVEL TALISMAN SPEED RIBBONS (Shenxing Jiama) strapped neatly around BOTH calves/ankles trailing slight wind-gust ribbons! "
            "Holding a pair of compact iron-and-gold martial scout batons."
        ),
    },
]

HERO_56_SPECS = list(HERO_36_SPECS)
try:
    from style7_200_heroes_roster import HERO_144_EXPANSION_SPECS as _HERO_144_EXP
except Exception:
    _HERO_144_EXP = []
HERO_200_SPECS = list(HERO_56_SPECS) + list(_HERO_144_EXP)
HERO_BY_ID = {h["id"]: h for h in HERO_200_SPECS}


def _ps_quote(s: str) -> str:
    return "'" + s.replace("'", "''") + "'"


def _refs_for_hero(image_repo: Path, ref_group: str) -> list[Path]:
    legacy = image_repo / "designs" / "legacy-original-2d-rig"
    if ref_group == "female":
        return [legacy / "12-yuexianshi" / "master.png", legacy / "02-jiangling" / "master.png"]
    return [legacy / "14-feierling" / "master.png", legacy / "04-guideng" / "master.png"]


def _prompt_s_n(brief: str) -> str:
    return (
        "2D RPG character 2-view turnaround sheet showing TWO EXACT full-body views of the SAME character from the "
        "Reference Image standing side-by-side on a 100% pure transparent RGBA background with a WIDE EMPTY TRANSPARENT "
        "VERTICAL GAP down the exact center between the two figures (STRICTLY NO ground, NO shadow, NO text, NO labels, "
        "NO arrows, NO borders, NO divider line, NO extra props). "
        "100% IDENTITY & ART STYLE LOCK: Match the Reference Image's EXACT Chinese watercolor-gouache brushwork, soft "
        "fine warm-brown linework, hair filaments, luminous eyes, 2.5-head chibi proportions, exact armor/outfit pieces, "
        "exact colors, exact headgear, and exact weapon(s) — zero redesign, zero color drift! "
        f"CHARACTER: {brief}. "
        "Both figures MUST have the EXACT SAME height, head size, and EXACT 24-degree golden 2.5D top-down RPG camera pitch: "
        "LEFT FIGURE (SOUTH / PURE FRONT VIEW, 0 degrees): The EXACT same character facing STRAIGHT FORWARD directly "
        "at the camera (face, chest, belt, knees, and both boots oriented directly toward the viewer in a natural "
        "heroic standing pose, holding the exact same weapon cleanly without crossing the center gap). "
        "RIGHT FIGURE (NORTH / PURE BACK VIEW, 180 degrees): The EXACT same character seen STRAIGHT FROM BEHIND facing "
        "directly away from the camera (ZERO face visible — showing the full back of the head/hair/crown/plumes, full "
        "back of the armor/cape/back sash/tail/tiger-pelt, rear of boots, holding the exact same weapon naturally at "
        "their side/shoulder without crossing the center gap). "
        "Leave generous empty transparent margin around both figures and a wide clean gap in the middle."
    )


def _prompt_e_ne(brief: str) -> str:
    return (
        "2D RPG character 2-view turnaround sheet showing TWO EXACT full-body views of the SAME character from the "
        "Reference Image standing side-by-side on a 100% pure transparent RGBA background with a WIDE EMPTY TRANSPARENT "
        "VERTICAL GAP down the exact center between the two figures (STRICTLY NO ground, NO shadow, NO text, NO labels, "
        "NO arrows, NO borders, NO divider line, NO extra props). "
        "100% IDENTITY & ART STYLE LOCK: Match the Reference Image's EXACT Chinese watercolor-gouache brushwork, soft "
        "fine warm-brown linework, hair filaments, luminous eyes, 2.5-head chibi proportions, exact armor/outfit pieces, "
        "exact colors, exact headgear, and exact weapon(s) — zero redesign, zero color drift! "
        f"CHARACTER: {brief}. "
        "Both figures MUST have the EXACT SAME height, head size, and EXACT 24-degree golden 2.5D top-down RPG camera pitch: "
        "LEFT FIGURE (EAST / PURE 90-DEGREE RIGHT SIDE PROFILE): The EXACT same character facing STRICTLY TO THE RIGHT "
        "(pure side profile view -> showing side profile of nose/one eye/cheek, side view of crown/plumes, torso, cape, "
        "and boots stepping naturally toward the right, holding the exact same weapon cleanly without crossing the "
        "center gap). "
        "RIGHT FIGURE (NORTHEAST / 135-DEGREE THREE-QUARTER BACK-RIGHT VIEW): The EXACT same character turned AWAY from "
        "the camera at a 3/4 rear-right angle facing diagonally up-right (showing mainly the back-left of the head/hair/"
        "ponytail/crown, rear-side of shoulders, back armor/cape/tail, with only a tiny edge of the right cheek/brow "
        "glancing up-right — clearly a BACK-3/4 view, NOT a front view — boots angled away-right, holding the exact "
        "same weapon cleanly without crossing the center gap). "
        "Leave generous empty transparent margin around both figures and a wide clean gap in the middle."
    )


def call_image_api(prompt: str, refs: list[Path], out_png: Path, size: str = "1024x1024", max_retries: int = 5) -> dict:
    out_png.parent.mkdir(parents=True, exist_ok=True)
    receipt_path = Path(str(out_png) + ".generation.json")
    if out_png.is_file() and out_png.stat().st_size > 20_000 and receipt_path.is_file():
        return {"status": "cached", "output": str(out_png)}

    for attempt in range(1, max_retries + 1):
        with tempfile.NamedTemporaryFile("w", suffix=".txt", delete=False, encoding="utf-8") as tf:
            tf.write(prompt)
            tmp_prompt = Path(tf.name)
        try:
            ref_expr = "@(" + ",".join(_ps_quote(str(r)) for r in refs) + ")"
            ps_cmd = (
                f"& {_ps_quote(str(INVOKE_SCRIPT))} "
                f"-PromptFile {_ps_quote(str(tmp_prompt))} "
                f"-Output {_ps_quote(str(out_png))} "
                f"-Size {_ps_quote(size)} -Quality 'max' -Background 'transparent' "
                f"-Model 'gpt-image-2.6-sunburst' -Reference {ref_expr}; exit $LASTEXITCODE"
            )
            t0 = time.time()
            res = subprocess.run(
                ["pwsh", "-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", ps_cmd],
                capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=900,
            )
            elapsed = time.time() - t0
            if res.returncode == 0 and out_png.is_file() and out_png.stat().st_size > 20_000:
                rcpt = json.loads(receipt_path.read_text(encoding="utf-8")) if receipt_path.is_file() else {}
                print(f"  [OK] {out_png.parent.name}/{out_png.name} ({size}, {elapsed:.1f}s, slot={rcpt.get('key_slot')})", flush=True)
                return {"status": "generated", "output": str(out_png), "slot": rcpt.get("key_slot"), "elapsed_sec": round(elapsed, 1)}
            wait_s = random.uniform(6.0, 14.0) + attempt * 3.0
            print(f"  [RETRY {attempt}/{max_retries}] {out_png.name} rc={res.returncode} wait={wait_s:.1f}s | {(res.stderr or res.stdout)[-220:]}", flush=True)
            time.sleep(wait_s)
        finally:
            tmp_prompt.unlink(missing_ok=True)
    raise RuntimeError(f"Failed after {max_retries} retries: {out_png}")


def _normalize_to_1024(crop: Image.Image, target_height: int, feet_y: int) -> Image.Image:
    arr = np.array(crop, dtype=np.uint8)
    ys, xs = np.where(arr[:, :, 3] > 20)
    if len(xs) == 0:
        return Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    tight = crop.crop((int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1))
    scale = min(target_height / max(1, tight.height), 940.0 / max(1, tight.width))
    nw, nh = max(1, int(round(tight.width * scale))), max(1, int(round(tight.height * scale)))
    resized = tight.resize((nw, nh), Image.Resampling.LANCZOS)
    canvas = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    ox = (1024 - nw) // 2
    oy = max(12, min(1024 - nh - 12, feet_y - nh))
    canvas.alpha_composite(resized, (ox, oy))
    return canvas


def split_pair_and_normalize(pair_png: Path, left_out: Path, right_out: Path, se_ref_png: Path) -> None:
    se_arr = np.array(Image.open(se_ref_png).convert("RGBA"), dtype=np.uint8)
    se_ys, _ = np.where(se_arr[:, :, 3] > 20)
    target_h = int(se_ys.max() - se_ys.min() + 1) if len(se_ys) else 920
    feet_y = int(se_ys.max()) + 1 if len(se_ys) else 985

    im = Image.open(pair_png).convert("RGBA")
    arr = np.array(im, dtype=np.uint8)
    w, h = im.size
    col_mass = (arr[:, :, 3] > 20).sum(axis=0)
    lo, hi = int(w * 0.38), int(w * 0.62)
    seam = lo + int(np.argmin(col_mass[lo:hi]))
    _normalize_to_1024(im.crop((0, 0, seam, h)), target_h, feet_y).save(left_out)
    _normalize_to_1024(im.crop((seam, 0, w, h)), target_h, feet_y).save(right_out)


def build_8dir_sheet(base_dir: Path, hero: dict) -> Path:
    cid = hero["id"]
    dirs_dir = base_dir / cid / "directions"
    qa_dir = base_dir / "qa"
    qa_dir.mkdir(parents=True, exist_ok=True)
    order = [
        ("N", dirs_dir / "dir_N.png"), ("NE", dirs_dir / "dir_NE.png"),
        ("E", dirs_dir / "dir_E.png"), ("SE", dirs_dir / "dir_SE.png"),
        ("S", dirs_dir / "dir_S.png"), ("SW", dirs_dir / "dir_SW.png"),
        ("W", dirs_dir / "dir_W.png"), ("NW", dirs_dir / "dir_NW.png"),
    ]
    cell, pad, label_h = 384, 16, 30
    canvas = Image.new("RGBA", (4 * cell + 5 * pad, 2 * (cell + label_h) + 3 * pad), (248, 245, 238, 255))
    draw = ImageDraw.Draw(canvas)
    for idx, (tag, p) in enumerate(order):
        r, c = divmod(idx, 4)
        x, y = pad + c * (cell + pad), pad + r * (cell + label_h + pad)
        draw.rounded_rectangle([x, y, x + cell, y + cell + label_h], radius=10, fill=(255, 255, 255, 255), outline=(212, 198, 178, 255), width=2)
        if p.is_file():
            im = Image.open(p).convert("RGBA")
            im.thumbnail((cell - 12, cell - 12), Image.Resampling.LANCZOS)
            canvas.alpha_composite(im, (x + (cell - im.width) // 2, y + (cell - im.height) // 2))
        draw.text((x + 10, y + cell + 6), f"{cid} | {tag}", fill=(68, 54, 44, 255))
    out = qa_dir / f"{cid}_8dir_turnaround.png"
    canvas.save(out)
    return out


def run_masters_se(image_repo: Path, heroes: list[dict], workers: int) -> None:
    base_dir = image_repo / "designs" / STYLE7_DIR_NAME
    print(f"=== Stage masters_se: {len(heroes)} heroes, workers={workers} ===", flush=True)

    def _work(h: dict) -> str:
        out_png = base_dir / h["id"] / "master.png"
        prompt = f"{STYLE_TECHNIQUE_ONLY} {h['se_desc']}"
        refs = _refs_for_hero(image_repo, h["ref_group"])
        call_image_api(prompt, refs, out_png, size="1024x1024")
        return h["id"]

    with ThreadPoolExecutor(max_workers=workers) as ex:
        futs = {ex.submit(_work, h): h["id"] for h in heroes}
        for f in as_completed(futs):
            f.result()


def run_dirs8(image_repo: Path, heroes: list[dict], workers: int) -> None:
    base_dir = image_repo / "designs" / STYLE7_DIR_NAME
    print(f"=== Stage dirs8: {len(heroes)} heroes (2 calls/hero), workers={workers} ===", flush=True)

    def _work(h: dict) -> str:
        cid = h["id"]
        se_master = base_dir / cid / "master.png"
        if not se_master.is_file():
            raise FileNotFoundError(f"Missing SE master for {cid}: {se_master}")
        dirs_dir = base_dir / cid / "directions"
        dirs_dir.mkdir(parents=True, exist_ok=True)
        pair_sn = dirs_dir / "_pair_S_N.png"
        pair_ene = dirs_dir / "_pair_E_NE.png"
        call_image_api(_prompt_s_n(h["brief"]), [se_master], pair_sn, size="1536x1024")
        call_image_api(_prompt_e_ne(h["brief"]), [se_master], pair_ene, size="1536x1024")

        dir_se = dirs_dir / "dir_SE.png"
        shutil.copy2(se_master, dir_se)
        split_pair_and_normalize(pair_sn, dirs_dir / "dir_S.png", dirs_dir / "dir_N.png", se_master)
        split_pair_and_normalize(pair_ene, dirs_dir / "dir_E.png", dirs_dir / "dir_NE.png", se_master)
        Image.open(dir_se).transpose(Image.Transpose.FLIP_LEFT_RIGHT).save(dirs_dir / "dir_SW.png")
        Image.open(dirs_dir / "dir_E.png").transpose(Image.Transpose.FLIP_LEFT_RIGHT).save(dirs_dir / "dir_W.png")
        Image.open(dirs_dir / "dir_NE.png").transpose(Image.Transpose.FLIP_LEFT_RIGHT).save(dirs_dir / "dir_NW.png")
        build_8dir_sheet(base_dir, h)
        return cid

    with ThreadPoolExecutor(max_workers=workers) as ex:
        futs = {ex.submit(_work, h): h["id"] for h in heroes}
        for f in as_completed(futs):
            f.result()


def run_sync_unity(image_repo: Path, heroes: list[dict]) -> None:
    base_dir = image_repo / "designs" / STYLE7_DIR_NAME
    art_root = CLIENT_ROOT / "Assets" / "Art" / "Characters" / "2DRig"
    res_root = CLIENT_ROOT / "Assets" / "Resources" / "World" / "Characters" / "2DRig"
    res_root.mkdir(parents=True, exist_ok=True)
    synced = 0
    for h in heroes:
        cid = h["id"]
        src_dirs = base_dir / cid / "directions"
        src_master = base_dir / cid / "master.png"
        if not src_master.is_file():
            raise FileNotFoundError(f"Missing master: {src_master}")
        dst_dirs = art_root / cid / "directions"
        dst_dirs.mkdir(parents=True, exist_ok=True)
        for tag in ("N", "NE", "E", "SE", "S"):
            src_png = src_dirs / f"dir_{tag}.png"
            if not src_png.is_file():
                raise FileNotFoundError(f"Missing direction sprite: {src_png}")
            shutil.copy2(src_png, dst_dirs / f"dir_{tag}.png")
        shutil.copy2(src_master, res_root / f"{cid}_portrait.png")
        synced += 1
    print(f"=== Stage sync_unity complete: {synced}/{len(heroes)} heroes synced (5 canonical dirs + 1024 portrait each) ===", flush=True)


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--stage", choices=["masters_se", "dirs8", "sync_unity", "all"], default="all")
    ap.add_argument("--workers", type=int, default=3)
    ap.add_argument("--only", default="", help="Comma-separated hero IDs")
    ap.add_argument("--image-repo", default=str(DEFAULT_IMAGE_REPO))
    args = ap.parse_args()

    image_repo = Path(args.image_repo).resolve()
    only = {s.strip() for s in args.only.split(",") if s.strip()} if args.only else None
    heroes = [h for h in HERO_200_SPECS if not only or h["id"] in only]

    if args.stage in ("masters_se", "all"):
        run_masters_se(image_repo, heroes, args.workers)
    if args.stage in ("dirs8", "all"):
        run_dirs8(image_repo, heroes, args.workers)
    if args.stage in ("sync_unity", "all"):
        run_sync_unity(image_repo, heroes)
    return 0


if __name__ == "__main__":
    sys.exit(main())
