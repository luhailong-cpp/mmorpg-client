#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Import the 10 approved Pure Q-Version Pets (20 Base + Spring Festival Fortune skins, native E + W views)
into mmorpg-client/Assets/Resources/World/Pets/QdaoPureQPets20261203/.

Usage (from mmorpg-client root):
    python tools/import_pure_q_pets.py --image-repo F:\\work\\image
"""

from __future__ import annotations

import argparse
import hashlib
import json
import shutil
from pathlib import Path
from PIL import Image

REPO_ROOT = Path(__file__).resolve().parents[1]
OUT_ROOT = REPO_ROOT / "Assets" / "Resources" / "World" / "Pets" / "QdaoPureQPets20261203"

# (pet_art_id, display_name, pet_table_ids, model_ids, e_rel_from_image_repo, w_rel_from_image_repo)
PURE_Q_PETS = [
    ("21-chitu-horse", "小赤兔", [21], [1021],
     "designs/classics-beast-pets-pure-q-20261202/01-chitu-horse/base_E.png",
     "designs/classics-pets-pure-q-w-views-20261203/21-chitu-horse/base_W.png"),
    ("21-chitu-horse-spring", "马上有财·小赤兔", [], [],
     "designs/classics-beast-pets-pure-q-20261202/01-chitu-horse/spring_skin_E.png",
     "designs/classics-pets-pure-q-w-views-20261203/21-chitu-horse/spring_skin_W.png"),
    ("22-dilu-horse", "小的卢", [22], [1022],
     "designs/classics-beast-pets-pure-q-20261202/02-dilu-horse/base_E.png",
     "designs/classics-pets-pure-q-w-views-20261203/22-dilu-horse/base_W.png"),
    ("22-dilu-horse-spring", "瑞雪跃财·小的卢", [], [],
     "designs/classics-beast-pets-pure-q-20261202/02-dilu-horse/spring_skin_E.png",
     "designs/classics-pets-pure-q-w-views-20261203/22-dilu-horse/spring_skin_W.png"),
    ("23-jingyang-tiger", "小景阳虎", [23], [1023],
     "designs/classics-beast-pets-pure-q-20261202/03-jingyang-tiger/base_E.png",
     "designs/classics-pets-pure-q-w-views-20261203/23-jingyang-tiger/base_W.png"),
    ("23-jingyang-tiger-spring", "福虎进宝·小景阳虎", [], [],
     "designs/classics-beast-pets-pure-q-20261202/03-jingyang-tiger/spring_skin_E.png",
     "designs/classics-pets-pure-q-w-views-20261203/23-jingyang-tiger/spring_skin_W.png"),
    ("24-white-dragon-horse", "小白龙马", [24], [1024],
     "designs/classics-beast-pets-pure-q-20261202/04-white-dragon-horse/base_E.png",
     "designs/classics-pets-pure-q-w-views-20261203/24-white-dragon-horse/base_W.png"),
    ("24-white-dragon-horse-spring", "龙马精神·小白龙马", [], [],
     "designs/classics-beast-pets-pure-q-20261202/04-white-dragon-horse/spring_skin_E.png",
     "designs/classics-pets-pure-q-w-views-20261203/24-white-dragon-horse/spring_skin_W.png"),
    ("25-xiaotian-dog", "小哮天犬", [25], [1025],
     "designs/classics-beast-pets-pure-q-20261202/05-xiaotian-dog/base_E.png",
     "designs/classics-pets-pure-q-w-views-20261203/25-xiaotian-dog/base_W.png"),
    ("25-xiaotian-dog-spring", "旺财神犬·小哮天犬", [], [],
     "designs/classics-beast-pets-pure-q-20261202/05-xiaotian-dog/spring_skin_E.png",
     "designs/classics-pets-pure-q-w-views-20261203/25-xiaotian-dog/spring_skin_W.png"),
    ("26-nine-tailed-fox", "小九尾狐", [26], [1026],
     "designs/classics-beast-pets-pure-q-20261202/06-nine-tailed-fox/base_E.png",
     "designs/classics-pets-pure-q-w-views-20261203/26-nine-tailed-fox/base_W.png"),
    ("26-nine-tailed-fox-spring", "九尾纳福·小九尾狐", [], [],
     "designs/classics-beast-pets-pure-q-20261202/06-nine-tailed-fox/spring_skin_E.png",
     "designs/classics-pets-pure-q-w-views-20261203/26-nine-tailed-fox/spring_skin_W.png"),
    ("27-jade-qilin", "小玉麒麟", [27], [1027],
     "designs/classics-beast-pets-pure-q-20261202/07-jade-qilin/base_E.png",
     "designs/classics-pets-pure-q-w-views-20261203/27-jade-qilin/base_W.png"),
    ("27-jade-qilin-spring", "祥麟献瑞·小玉麒麟", [], [],
     "designs/classics-beast-pets-pure-q-20261202/07-jade-qilin/spring_skin_E.png",
     "designs/classics-pets-pure-q-w-views-20261203/27-jade-qilin/spring_skin_W.png"),
    ("28-sibuxiang", "小四不相", [28], [1028],
     "designs/classics-beast-pets-pure-q-20261202/08-sibuxiang/base_E.png",
     "designs/classics-pets-pure-q-w-views-20261203/28-sibuxiang/base_W.png"),
    ("28-sibuxiang-spring", "福鹿迎春·小四不相", [], [],
     "designs/classics-beast-pets-pure-q-20261202/08-sibuxiang/spring_skin_E.png",
     "designs/classics-pets-pure-q-w-views-20261203/28-sibuxiang/spring_skin_W.png"),
    ("29-zhubajie", "小猪八戒", [29], [1029],
     "designs/classics-hero-pets-pure-q-20261201/12-zhubajie/base_E.png",
     "designs/classics-pets-pure-q-w-views-20261203/29-zhubajie/base_W.png"),
    ("29-zhubajie-spring", "金猪招财·小猪八戒", [], [],
     "designs/classics-hero-pets-pure-q-20261201/12-zhubajie/spring_skin_E.png",
     "designs/classics-pets-pure-q-w-views-20261203/29-zhubajie/spring_skin_W.png"),
    ("30-yutujing", "小玉兔精", [30], [1030],
     "designs/classics-hero-pets-pure-q-20261201/15-yutujing/base_E.png",
     "designs/classics-pets-pure-q-w-views-20261203/30-yutujing/base_W.png"),
    ("30-yutujing-spring", "福兔纳财·小玉兔精", [], [],
     "designs/classics-hero-pets-pure-q-20261201/15-yutujing/spring_skin_E.png",
     "designs/classics-pets-pure-q-w-views-20261203/30-yutujing/spring_skin_W.png"),
    # ── 十二生肖神兽（12 只 × 基础/春节 = 24 套外观） ──
    ("31-zodiac-rat", "灵宝金鼠", [31], [1031],
     "designs/zodiac-12-pets-pure-q-20261206/concepts/31-zodiac-rat/base_E.png",
     "designs/zodiac-12-pets-pure-q-20261206/concepts/31-zodiac-rat/base_W.png"),
    ("31-zodiac-rat-spring", "招财金鼠", [], [],
     "designs/zodiac-12-pets-pure-q-20261206/concepts/31-zodiac-rat/spring_skin_E.png",
     "designs/zodiac-12-pets-pure-q-20261206/concepts/31-zodiac-rat/spring_skin_W.png"),
    ("32-zodiac-ox", "拓荒玄牛", [32], [1032],
     "designs/zodiac-12-pets-pure-q-20261206/concepts/32-zodiac-ox/base_E.png",
     "designs/zodiac-12-pets-pure-q-20261206/concepts/32-zodiac-ox/base_W.png"),
    ("32-zodiac-ox-spring", "金牛献瑞", [], [],
     "designs/zodiac-12-pets-pure-q-20261206/concepts/32-zodiac-ox/spring_skin_E.png",
     "designs/zodiac-12-pets-pure-q-20261206/concepts/32-zodiac-ox/spring_skin_W.png"),
    ("33-zodiac-tiger", "啸风白虎", [33], [1033],
     "designs/zodiac-12-pets-pure-q-20261206/concepts/33-zodiac-tiger/base_E.png",
     "designs/zodiac-12-pets-pure-q-20261206/concepts/33-zodiac-tiger/base_W.png"),
    ("33-zodiac-tiger-spring", "瑞虎纳福", [], [],
     "designs/zodiac-12-pets-pure-q-20261206/concepts/33-zodiac-tiger/spring_skin_E.png",
     "designs/zodiac-12-pets-pure-q-20261206/concepts/33-zodiac-tiger/spring_skin_W.png"),
    ("34-zodiac-rabbit", "玉蟾灵兔", [34], [1034],
     "designs/zodiac-12-pets-pure-q-20261206/concepts/34-zodiac-rabbit/base_E.png",
     "designs/zodiac-12-pets-pure-q-20261206/concepts/34-zodiac-rabbit/base_W.png"),
    ("34-zodiac-rabbit-spring", "瑞兔呈祥", [], [],
     "designs/zodiac-12-pets-pure-q-20261206/concepts/34-zodiac-rabbit/spring_skin_E.png",
     "designs/zodiac-12-pets-pure-q-20261206/concepts/34-zodiac-rabbit/spring_skin_W.png"),
    ("35-zodiac-dragon", "青霄应龙", [35], [1035],
     "designs/zodiac-12-pets-pure-q-20261206/concepts/35-zodiac-dragon/base_E.png",
     "designs/zodiac-12-pets-pure-q-20261206/concepts/35-zodiac-dragon/base_W.png"),
    ("35-zodiac-dragon-spring", "金龙贺岁", [], [],
     "designs/zodiac-12-pets-pure-q-20261206/concepts/35-zodiac-dragon/spring_skin_E.png",
     "designs/zodiac-12-pets-pure-q-20261206/concepts/35-zodiac-dragon/spring_skin_W.png"),
    ("36-zodiac-snake", "碧玉灵蛇", [36], [1036],
     "designs/zodiac-12-pets-pure-q-20261206/concepts/36-zodiac-snake/base_E.png",
     "designs/zodiac-12-pets-pure-q-20261206/concepts/36-zodiac-snake/base_W.png"),
    ("36-zodiac-snake-spring", "金蛇纳福", [], [],
     "designs/zodiac-12-pets-pure-q-20261206/concepts/36-zodiac-snake/spring_skin_E.png",
     "designs/zodiac-12-pets-pure-q-20261206/concepts/36-zodiac-snake/spring_skin_W.png"),
    ("37-zodiac-horse", "踏霄天马", [37], [1037],
     "designs/zodiac-12-pets-pure-q-20261206/concepts/37-zodiac-horse/base_E.png",
     "designs/zodiac-12-pets-pure-q-20261206/concepts/37-zodiac-horse/base_W.png"),
    ("37-zodiac-horse-spring", "锦马送福", [], [],
     "designs/zodiac-12-pets-pure-q-20261206/concepts/37-zodiac-horse/spring_skin_E.png",
     "designs/zodiac-12-pets-pure-q-20261206/concepts/37-zodiac-horse/spring_skin_W.png"),
    ("38-zodiac-goat", "祥云仙羊", [38], [1038],
     "designs/zodiac-12-pets-pure-q-20261206/concepts/38-zodiac-goat/base_E.png",
     "designs/zodiac-12-pets-pure-q-20261206/concepts/38-zodiac-goat/base_W.png"),
    ("38-zodiac-goat-spring", "喜羊开泰", [], [],
     "designs/zodiac-12-pets-pure-q-20261206/concepts/38-zodiac-goat/spring_skin_E.png",
     "designs/zodiac-12-pets-pure-q-20261206/concepts/38-zodiac-goat/spring_skin_W.png"),
    ("39-zodiac-monkey", "灵桃仙猴", [39], [1039],
     "designs/zodiac-12-pets-pure-q-20261206/concepts/39-zodiac-monkey/base_E.png",
     "designs/zodiac-12-pets-pure-q-20261206/concepts/39-zodiac-monkey/base_W.png"),
    ("39-zodiac-monkey-spring", "金猴献桃", [], [],
     "designs/zodiac-12-pets-pure-q-20261206/concepts/39-zodiac-monkey/spring_skin_E.png",
     "designs/zodiac-12-pets-pure-q-20261206/concepts/39-zodiac-monkey/spring_skin_W.png"),
    ("40-zodiac-rooster", "司晨金凤鸡", [40], [1040],
     "designs/zodiac-12-pets-pure-q-20261206/concepts/40-zodiac-rooster/base_E.png",
     "designs/zodiac-12-pets-pure-q-20261206/concepts/40-zodiac-rooster/base_W.png"),
    ("40-zodiac-rooster-spring", "锦鸡报喜", [], [],
     "designs/zodiac-12-pets-pure-q-20261206/concepts/40-zodiac-rooster/spring_skin_E.png",
     "designs/zodiac-12-pets-pure-q-20261206/concepts/40-zodiac-rooster/spring_skin_W.png"),
    ("41-zodiac-dog", "瑞狮灵犬", [41], [1041],
     "designs/zodiac-12-pets-pure-q-20261206/concepts/41-zodiac-dog/base_E.png",
     "designs/zodiac-12-pets-pure-q-20261206/concepts/41-zodiac-dog/base_W.png"),
    ("41-zodiac-dog-spring", "旺财瑞犬", [], [],
     "designs/zodiac-12-pets-pure-q-20261206/concepts/41-zodiac-dog/spring_skin_E.png",
     "designs/zodiac-12-pets-pure-q-20261206/concepts/41-zodiac-dog/spring_skin_W.png"),
    ("42-zodiac-pig", "福禄金猪", [42], [1042],
     "designs/zodiac-12-pets-pure-q-20261206/concepts/42-zodiac-pig/base_E.png",
     "designs/zodiac-12-pets-pure-q-20261206/concepts/42-zodiac-pig/base_W.png"),
    ("42-zodiac-pig-spring", "金猪聚宝", [], [],
     "designs/zodiac-12-pets-pure-q-20261206/concepts/42-zodiac-pig/spring_skin_E.png",
     "designs/zodiac-12-pets-pure-q-20261206/concepts/42-zodiac-pig/spring_skin_W.png"),
]


def sha256_file(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest().lower()


def verify_png(path: Path) -> None:
    if not path.is_file():
        raise FileNotFoundError(f"Missing PNG: {path}")
    im = Image.open(path)
    if im.size != (1024, 1024) or im.mode != "RGBA":
        raise ValueError(f"Invalid PNG format {path}: {im.size} {im.mode}")


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--image-repo", required=True, help="Path to local image repo checkout")
    args = parser.parse_args()
    img_root = Path(args.image_repo).resolve()

    OUT_ROOT.mkdir(parents=True, exist_ok=True)
    catalog_entries = []

    for pet_id, display_name, pet_table_ids, model_ids, e_rel, w_rel in PURE_Q_PETS:
        e_src = img_root / e_rel
        w_src = img_root / w_rel
        verify_png(e_src)
        verify_png(w_src)
        e_sha = sha256_file(e_src)
        w_sha = sha256_file(w_src)
        if e_sha == w_sha:
            raise ValueError(f"{pet_id}: W view must be independently authored, not identical to E view")

        pet_dir = OUT_ROOT / pet_id
        e_dir = pet_dir / "idle" / "E"
        w_dir = pet_dir / "idle" / "W"
        e_dir.mkdir(parents=True, exist_ok=True)
        w_dir.mkdir(parents=True, exist_ok=True)

        shutil.copy2(e_src, pet_dir / "portrait.png")
        shutil.copy2(e_src, e_dir / "01.png")
        shutil.copy2(w_src, w_dir / "01.png")

        manifest = {
            "schemaVersion": 1,
            "characterId": pet_id,
            "frameWidth": 1024,
            "frameHeight": 1024,
            "pixelsPerUnit": 160,
            "pivotX": 0.5,
            "pivotY": 0.08,
            "clips": [
                {
                    "action": "idle",
                    "direction": "E",
                    "frameCount": 1,
                    "frameDurationMs": 1000,
                    "frameDurationsMs": [1000],
                    "eventFrame": -1,
                    "frameWidth": 1024,
                    "frameHeight": 1024,
                    "pixelsPerUnit": 160.0,
                    "overridePivot": True,
                    "pivotX": 0.5,
                    "pivotY": 0.08,
                },
                {
                    "action": "idle",
                    "direction": "W",
                    "frameCount": 1,
                    "frameDurationMs": 1000,
                    "frameDurationsMs": [1000],
                    "eventFrame": -1,
                    "frameWidth": 1024,
                    "frameHeight": 1024,
                    "pixelsPerUnit": 160.0,
                    "overridePivot": True,
                    "pivotX": 0.5,
                    "pivotY": 0.08,
                },
            ],
        }
        (pet_dir / "manifest.json").write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        catalog_entries.append({
            "id": pet_id,
            "displayName": display_name,
            "petTableIds": pet_table_ids,
            "modelIds": model_ids,
        })
        print(f"IMPORTED {pet_id} ({display_name}): E={e_sha[:10]} W={w_sha[:10]}")

    catalog = {"schemaVersion": 1, "pets": catalog_entries}
    (OUT_ROOT / "catalog.json").write_text(json.dumps(catalog, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"DONE: Imported {len(catalog_entries)} Pure Q pet appearances into {OUT_ROOT}")


if __name__ == "__main__":
    main()
