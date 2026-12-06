"""Unity 2D 骨骼拆件切分、PSB 多层导出、30fps 平滑插值与蓝图交付单元测试。"""
from __future__ import annotations

import json
from pathlib import Path
import struct
import sys
import tempfile
import unittest

import numpy as np
from PIL import Image

TOOLS_DIR = Path(__file__).resolve().parents[1] / "unity_2d_rig"
if str(TOOLS_DIR) not in sys.path:
    sys.path.insert(0, str(TOOLS_DIR))

import build_2d_rig_assets as rig  # noqa: E402


class Unity2dRigAssetsTests(unittest.TestCase):
    def test_catmull_rom_30fps_loop_is_continuous_and_bounded(self) -> None:
        clip = rig.DEFAULT_30FPS_CLIPS["run"]
        kfs = clip["keyframes"]
        times = [k["t"] for k in kfs]
        vals = [k["rot"]["Bone_LegFront"] for k in kfs]
        samples = [rig.catmull_rom_eval(times, vals, clip["durationSec"] * (i / 29.0), True) for i in range(29)]
        # 首尾过渡连续，且相邻 30fps 帧角速度变化平顺（无跳帧突刺）
        max_step = max(abs(samples[(i + 1) % len(samples)] - samples[i]) for i in range(len(samples)))
        self.assertLess(max_step, 12.0)

    def test_build_rig_package_slices_13_parts_writes_valid_psb_and_syncs_unity_meta(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            sheet_a_path = root / "sheet_a.png"
            sheet_b_path = root / "sheet_b.png"
            out_dir = root / "out"
            fake_unity = root / "unity"

            # 合成 3x2 干净模拟拆件图（Sheet A 6块，Sheet B 前5格各1块 + 第6格左右2块）
            def make_sheet(split_last: bool) -> Image.Image:
                arr = np.zeros((300, 450, 4), dtype=np.uint8)
                for row in range(2):
                    for col in range(3):
                        x0, y0 = col * 150, row * 150
                        if split_last and row == 1 and col == 2:
                            arr[y0 + 25 : y0 + 130, x0 + 20 : x0 + 55] = (60, 180, 250, 255)
                            arr[y0 + 40 : y0 + 115, x0 + 95 : x0 + 130] = (90, 160, 240, 255)
                        else:
                            arr[y0 + 25 : y0 + 125, x0 + 35 : x0 + 115] = (120 + col * 20, 140 + row * 30, 210, 255)
                return Image.fromarray(arr, mode="RGBA")

            make_sheet(False).save(sheet_a_path)
            make_sheet(True).save(sheet_b_path)

            summary = rig.build_rig_package(root, sheet_a_path, sheet_b_path, out_dir, unity_project_root=fake_unity)
            self.assertEqual(summary["partCount"], 13)
            self.assertEqual(set(summary["clips30fps"]), {"idle", "run", "attack", "cast", "hit"})

            psb_bytes = Path(summary["psbPath"]).read_bytes()
            sig, ver = struct.unpack(">4sH", psb_bytes[:6])
            self.assertEqual(sig, b"8BPS")
            self.assertEqual(ver, 2)  # Photoshop Large Document (.psb)

            bp = json.loads(Path(summary["blueprintPath"]).read_text(encoding="utf-8"))
            self.assertEqual(bp["targetFps"], 30)
            self.assertEqual(len(bp["partAssets"]), 13)
            self.assertTrue((out_dir / "previews" / "run_30fps.gif").is_file())
            self.assertTrue((out_dir / "previews" / "motion_30fps_strip.png").is_file())

            unity_parts = fake_unity / "Assets" / "Art" / "Characters" / "2DRig" / "01_ice_sword_girl" / "Parts"
            self.assertTrue((unity_parts / "weapon_ice_sword.png").is_file())
            self.assertTrue((unity_parts / "weapon_ice_sword.png.meta").is_file())
            self.assertTrue((unity_parts / "prop_talisman.png.meta").is_file())

    def test_profile_driven_sun_wukong_rig_syncs_under_character_id_and_composites_scenes(self) -> None:
        profile_path = TOOLS_DIR / "profiles" / "01_sun_wukong.json"
        self.assertTrue(profile_path.is_file())

        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            sheet_a_path = root / "sheet_a.png"
            sheet_b_path = root / "sheet_b.png"
            tianyong_path = root / "tianyong.png"
            battle_path = root / "battle.png"
            out_dir = root / "out"
            fake_unity = root / "unity"

            def make_sheet(split_last: bool) -> Image.Image:
                arr = np.zeros((300, 450, 4), dtype=np.uint8)
                for row in range(2):
                    for col in range(3):
                        x0, y0 = col * 150, row * 150
                        if split_last and row == 1 and col == 2:
                            arr[y0 + 20 : y0 + 135, x0 + 25 : x0 + 50] = (200, 40, 30, 255)
                            arr[y0 + 45 : y0 + 110, x0 + 85 : x0 + 135] = (255, 200, 40, 255)
                        else:
                            arr[y0 + 25 : y0 + 125, x0 + 35 : x0 + 115] = (180 + col * 15, 110 + row * 20, 60, 255)
                return Image.fromarray(arr, mode="RGBA")

            make_sheet(False).save(sheet_a_path)
            make_sheet(True).save(sheet_b_path)
            Image.new("RGBA", (1920, 1080), (210, 200, 180, 255)).save(tianyong_path)
            Image.new("RGBA", (1280, 720), (190, 175, 155, 255)).save(battle_path)

            summary = rig.build_rig_package(
                source_root=None,
                sheet_a=sheet_a_path,
                sheet_b=sheet_b_path,
                output_dir=out_dir,
                unity_project_root=fake_unity,
                profile_path=profile_path,
                tianyong_bg=tianyong_path,
                battle_bg=battle_path,
            )
            self.assertEqual(summary["characterId"], "01_sun_wukong")
            self.assertEqual(summary["partCount"], 13)
            self.assertEqual(len(summary["scenePreviews"]), 2)
            self.assertTrue((out_dir / "01_sun_wukong_rig.psb").is_file())
            self.assertTrue((out_dir / "previews" / "tianyong_scene_preview.png").is_file())
            self.assertTrue((out_dir / "previews" / "battle_arena_preview.png").is_file())

            unity_parts = fake_unity / "Assets" / "Art" / "Characters" / "2DRig" / "01_sun_wukong" / "Parts"
            self.assertTrue((unity_parts / "weapon_jingu_bang.png").is_file())
            self.assertTrue((unity_parts / "weapon_jingu_bang.png.meta").is_file())
            self.assertTrue((unity_parts / "prop_cloud_seal.png.meta").is_file())
            self.assertTrue((unity_parts / "crown_feathers.png").is_file())
            self.assertTrue((fake_unity / "Assets" / "Art" / "Characters" / "2DRig" / "01_sun_wukong" / "rig_blueprint.json.meta").is_file())

    def test_extract_grid_cells_ignores_faint_border_alpha_haze(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            sheet_path = Path(tmp) / "hazy_sheet.png"
            # 模拟 AI 透明图顶部残留极淡底雾（alpha=18）覆盖相邻格间隙
            arr = np.zeros((300, 450, 4), dtype=np.uint8)
            arr[0:150, :] = (255, 255, 255, 18)
            for row in range(2):
                for col in range(3):
                    x0, y0 = col * 150, row * 150
                    arr[y0 + 25 : y0 + 125, x0 + 35 : x0 + 115] = (180, 90, 70, 255)
            Image.fromarray(arr, mode="RGBA").save(sheet_path)

            parts = rig.extract_grid_cells(sheet_path, rig.SHEET_A_GRID)
            self.assertEqual(len(parts), 6)
            for name, _, _ in rig.SHEET_A_GRID:
                w, h = parts[name].size
                self.assertGreaterEqual(w, 80)
                self.assertLessEqual(w, 120)
                self.assertGreaterEqual(h, 100)


if __name__ == "__main__":
    unittest.main()
