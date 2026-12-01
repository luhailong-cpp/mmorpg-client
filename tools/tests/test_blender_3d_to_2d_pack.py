"""3D→2D 序列帧后处理、脚底锚点锁死与交付清单单元测试。"""
from __future__ import annotations

import json
from pathlib import Path
import sys
import tempfile
import unittest

import numpy as np
from PIL import Image

TOOLS_DIR = Path(__file__).resolve().parents[1] / "blender_3d_to_2d"
if str(TOOLS_DIR) not in sys.path:
    sys.path.insert(0, str(TOOLS_DIR))

import pack_qdao_delivery as packer  # noqa: E402
import split_turnaround as splitter  # noqa: E402


class Blender3dTo2dPackTests(unittest.TestCase):
    def test_clean_alpha_removes_invisible_dust_and_locks_solid_core(self) -> None:
        arr = np.zeros((32, 32, 4), dtype=np.uint8)
        arr[2, 2] = (120, 80, 40, 2)       # 不可见尘点（alpha <= 3）
        arr[10:20, 10:20] = (90, 160, 230, 252)  # 近似不透明主体（alpha >= 250）
        cleaned = np.array(packer.clean_alpha_and_defringe(Image.fromarray(arr, mode="RGBA")))
        self.assertEqual(int(cleaned[2, 2, 3]), 0)
        self.assertEqual(int(cleaned[15, 15, 3]), 255)

    def test_pack_delivery_aligns_feet_within_one_pixel_and_writes_oblique_manifest(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            raw_dir = root / "raw"
            out_dir = root / "packed"

            # 构造带有偏移脚底的假渲染帧（1024x1024，主体高度 600px，底边在第 910 行）
            def make_frame(path: Path, shift_x: int = 0) -> None:
                path.parent.mkdir(parents=True, exist_ok=True)
                arr = np.zeros((256, 256, 4), dtype=np.uint8)
                arr[60:220, 96 + shift_x : 160 + shift_x] = (100, 180, 240, 255)
                Image.fromarray(arr, mode="RGBA").save(path)

            make_frame(raw_dir / "idle" / "SE" / "01.png", 0)
            make_frame(raw_dir / "idle" / "SE" / "02.png", 1)
            make_frame(raw_dir / "attack" / "SE" / "01.png", 2)
            make_frame(raw_dir / "attack" / "NW" / "01.png", -2)

            render_meta = {
                "schemaVersion": 1,
                "pipeline": "blender-3d-to-2d-v1",
                "characterId": "01_ice_sword_girl",
                "resolution": [256, 256],
                "cameraPitchDeg": 38.0,
                "feetPivotY": 0.08,
                "projectedFootPixel": [128.0, 220.0],
                "battleEastDirection": "SE",
                "battleWestDirection": "NW",
                "clips": [
                    {
                        "action": "idle",
                        "direction": "SE",
                        "frameCount": 2,
                        "frameDurationMs": 120.0,
                        "eventFrame": -1,
                        "files": ["idle/SE/01.png", "idle/SE/02.png"],
                    },
                    {
                        "action": "attack",
                        "direction": "SE",
                        "frameCount": 1,
                        "frameDurationMs": 30.0,
                        "eventFrame": 0,
                        "files": ["attack/SE/01.png"],
                    },
                    {
                        "action": "attack",
                        "direction": "NW",
                        "frameCount": 1,
                        "frameDurationMs": 30.0,
                        "eventFrame": 0,
                        "files": ["attack/NW/01.png"],
                    },
                ],
            }
            (raw_dir / "render_meta.json").write_text(json.dumps(render_meta), encoding="utf-8")

            audit = packer.pack_delivery(raw_dir, out_dir, target_size=512, feet_pivot_y=0.08)
            self.assertEqual(audit["targetSize"], 512)
            self.assertLessEqual(audit["maxIdleFootDeltaPx"], 1)
            self.assertEqual(audit["totalFrames"], 4)

            manifest = json.loads((out_dir / "manifest.json").read_text(encoding="utf-8"))
            self.assertEqual(manifest["schemaVersion"], 1)
            self.assertEqual(manifest["characterId"], "01_ice_sword_girl")
            self.assertEqual(manifest["frameWidth"], 512)
            self.assertEqual(manifest["pixelsPerUnit"], 52.0)
            self.assertEqual(manifest["battleEastDirection"], "SE")
            self.assertEqual(manifest["battleWestDirection"], "NW")
            self.assertTrue((out_dir / "_qa" / "contact_sheet.png").is_file())
            self.assertTrue((out_dir / "_qa" / "preview_idle_SE.gif").is_file())

    def test_split_three_views_produces_three_aligned_square_pngs(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            sheet = np.zeros((160, 360, 4), dtype=np.uint8)
            sheet[20:140, 20:90] = (80, 160, 240, 255)
            sheet[20:140, 145:215] = (90, 170, 230, 255)
            sheet[20:140, 270:340] = (100, 180, 220, 255)
            sheet_path = root / "sheet.png"
            Image.fromarray(sheet, mode="RGBA").save(sheet_path)
            outs = splitter.split_three_views(sheet_path, root / "views", size=256)
            self.assertEqual([p.name for p in outs], ["front.png", "side.png", "back.png"])
            bottoms = []
            for p in outs:
                im = Image.open(p)
                self.assertEqual(im.size, (256, 256))
                bounds = packer.measure_opaque_bounds(im)
                self.assertIsNotNone(bounds)
                bottoms.append(bounds[3])
            self.assertEqual(len(set(bottoms)), 1)

    def test_install_packed_to_client_writes_frames_manifest_and_meta(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            raw_dir = root / "raw"
            packed_dir = root / "packed"
            fake_project = root / "client"
            (raw_dir / "attack" / "SE").mkdir(parents=True, exist_ok=True)
            arr = np.zeros((128, 128, 4), dtype=np.uint8)
            arr[20:110, 40:88] = (120, 190, 250, 255)
            Image.fromarray(arr, mode="RGBA").save(raw_dir / "attack" / "SE" / "01.png")
            (raw_dir / "render_meta.json").write_text(
                json.dumps(
                    {
                        "schemaVersion": 1,
                        "characterId": "01_ice_sword_girl",
                        "resolution": [128, 128],
                        "cameraPitchDeg": 38.0,
                        "feetPivotY": 0.08,
                        "projectedFootPixel": [64.0, 110.0],
                        "battleEastDirection": "SE",
                        "battleWestDirection": "NW",
                        "clips": [
                            {
                                "action": "attack",
                                "direction": "SE",
                                "frameCount": 1,
                                "frameDurationMs": 30.0,
                                "eventFrame": 0,
                                "files": ["attack/SE/01.png"],
                            }
                        ],
                    }
                ),
                encoding="utf-8",
            )
            packer.pack_delivery(raw_dir, packed_dir, target_size=512)
            dry = packer.install_packed_to_client(packed_dir, fake_project, execute=False)
            self.assertEqual(dry["mode"], "dry_run")
            installed = packer.install_packed_to_client(packed_dir, fake_project, execute=True)
            self.assertEqual(installed["mode"], "installed")
            dst_root = fake_project / installed["targetRoot"]
            self.assertTrue((dst_root / "manifest.json").is_file())
            self.assertTrue((dst_root / "manifest.json.meta").is_file())
            self.assertTrue((dst_root / "attack" / "SE" / "01.png.meta").is_file())
            rt_manifest = json.loads((dst_root / "manifest.json").read_text(encoding="utf-8"))
            self.assertNotIn("frameSha256", rt_manifest)


if __name__ == "__main__":
    unittest.main()
