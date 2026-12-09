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

    def test_biped_run_clip_uses_flight_gait_knee_bend_and_hip_twist(self) -> None:
        clip = rig.DEFAULT_30FPS_CLIPS["run"]
        self.assertAlmostEqual(clip["durationSec"], 0.533, places=3)
        kfs = clip["keyframes"]
        self.assertEqual(len(kfs), 9)
        self.assertEqual(kfs[0]["rot"], kfs[-1]["rot"])
        self.assertEqual(kfs[0]["pelvisPos"], kfs[-1]["pelvisPos"])
        # 跑步物理：腾空大跨步帧骨盆高于落地缓冲帧，且双膝向后屈曲（负角度）+ 对称扭胯
        self.assertGreater(kfs[0]["pelvisPos"][1], kfs[1]["pelvisPos"][1])
        self.assertLess(kfs[2]["rot"]["Bone_LegBackKnee"], -60.0)
        self.assertLess(kfs[6]["rot"]["Bone_LegFrontKnee"], -60.0)
        self.assertGreater(kfs[0]["bonePos"]["Bone_LegFront"][0], 40.0)
        self.assertLess(kfs[0]["bonePos"]["Bone_LegBack"][0], -40.0)
        # 跑步反相摆臂：F0 前腿前迈时前手后摆/后手前抬；F4 前腿后蹬时前手前摆/后手收于身后，摆幅 >= 80° 且伴随肩部扭转
        self.assertLess(kfs[0]["rot"]["Bone_ArmFront"], -50.0)
        self.assertGreater(kfs[4]["rot"]["Bone_ArmFront"], 15.0)
        self.assertGreaterEqual(kfs[4]["rot"]["Bone_ArmFront"] - kfs[0]["rot"]["Bone_ArmFront"], 80.0)
        self.assertGreater(kfs[0]["rot"]["Bone_ArmBack"], 0.0)
        self.assertLess(kfs[4]["rot"]["Bone_ArmBack"], -80.0)
        self.assertLess(kfs[0]["bonePos"]["Bone_ArmFront"][0], -15.0)
        self.assertGreater(kfs[4]["bonePos"]["Bone_ArmFront"][0], 15.0)
        self.assertLess(kfs[4]["bonePos"]["Bone_ArmBack"][0], kfs[0]["bonePos"]["Bone_ArmBack"][0] - 50.0)
        # 手持符箓（01_ice_sword_girl 距肩 < 170px）不施加悬空补偿，紧贴后手掌心
        self.assertNotIn("Bone_Talisman", kfs[4]["bonePos"])

    def test_biped_run_clip_stabilizes_distant_floating_seal_without_detaching_held_offhand_weapon(self) -> None:
        wukong = json.loads((TOOLS_DIR / "profiles" / "01_sun_wukong.json").read_text(encoding="utf-8"))
        clip = rig.build_biped_run_clip([b["name"] for b in wukong["layout"]["bones"]], wukong["layout"])
        # 孙悟空悬空祥云印距肩 > 170px：后手大摆 -90° 时应反算补偿，避免法印下砸到膝盖
        self.assertIn("Bone_CloudSeal", clip["keyframes"][4]["bonePos"])
        ys = []
        for kf in clip["keyframes"][:8]:
            wb = rig.evaluate_bone_world_transforms(wukong["layout"], tuple(kf["pelvisPos"]), kf["rot"], {k: tuple(v) for k, v in kf["bonePos"].items()})
            ys.append(wb["Bone_CloudSeal"][1])
        self.assertLess(max(ys) - min(ys), 65.0)

        # 双斧类副手武器（即便距肩 >= 170px）必须紧握在后手不悬空漂移
        dual_axe_layout = json.loads(json.dumps(wukong["layout"]))
        for p in dual_axe_layout["parts"]:
            if p["bone"] == "Bone_CloudSeal":
                p["id"] = "prop_twin_axe_off"
        axe_clip = rig.build_biped_run_clip([b["name"] for b in dual_axe_layout["bones"]], dual_axe_layout)
        self.assertNotIn("Bone_CloudSeal", axe_clip["keyframes"][4]["bonePos"])

    def test_creature_run_clip_builders_produce_closed_8phase_curves_with_anatomical_knees(self) -> None:
        # 四足：前膝向后折（负角），后跗向前聚（正角），首尾闭合
        quad_prof = json.loads((TOOLS_DIR / "pet_profiles" / "21-chitu-horse.json").read_text(encoding="utf-8"))
        q_clip = rig.build_run_clip_for_layout(quad_prof["layout"])
        self.assertEqual(len(q_clip["keyframes"]), 9)
        self.assertEqual(q_clip["keyframes"][0]["rot"], q_clip["keyframes"][-1]["rot"])
        self.assertLess(min(k["rot"]["Bone_LegFNKnee"] for k in q_clip["keyframes"]), -60.0)
        self.assertGreater(max(k["rot"]["Bone_LegBNKnee"] for k in q_clip["keyframes"]), 40.0)
        self.assertIn("Bone_LegFN", q_clip["keyframes"][0]["bonePos"])

        # 羽禽：反相双腿 + 禽类跗关节正向屈曲 + 双翼振翅
        bird_prof = json.loads((TOOLS_DIR / "pet_profiles" / "40-zodiac-rooster.json").read_text(encoding="utf-8"))
        b_clip = rig.build_run_clip_for_layout(bird_prof["layout"])
        self.assertEqual(len(b_clip["keyframes"]), 9)
        self.assertEqual(b_clip["keyframes"][0]["rot"], b_clip["keyframes"][-1]["rot"])
        self.assertGreater(max(k["rot"]["Bone_LegNearKnee"] for k in b_clip["keyframes"]), 45.0)
        self.assertIn("Bone_LegNear", b_clip["keyframes"][0]["bonePos"])

        # 腾龙与灵蛇/锦鲤：8 相位连续闭合行波
        for prof_name, primary_bone in (("35-zodiac-dragon.json", "Bone_BodyMid"), ("36-zodiac-snake.json", "Bone_CoilLower")):
            prof = json.loads((TOOLS_DIR / "pet_profiles" / prof_name).read_text(encoding="utf-8"))
            c = rig.build_run_clip_for_layout(prof["layout"])
            self.assertEqual(len(c["keyframes"]), 9)
            self.assertEqual(c["keyframes"][0]["rot"], c["keyframes"][-1]["rot"])
            self.assertGreater(max(k["rot"][primary_bone] for k in c["keyframes"]), 10.0)
            self.assertLess(min(k["rot"][primary_bone] for k in c["keyframes"]), -10.0)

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

    def test_extract_grid_cells_keeps_overhanging_cape_intact_and_assigns_aux_droplet_by_box_edge(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            sheet_path = Path(tmp) / "cape_and_droplet.png"
            # 600x400 (cw=200, ch=200): top-right wide cape overhangs slightly across x=400 (x=365..592, width=227 > 1.15*200)
            arr = np.zeros((400, 600, 4), dtype=np.uint8)
            arr[40:140, 30:130] = (180, 90, 70, 255)      # arm_front
            arr[40:140, 220:320] = (180, 120, 70, 255)    # arm_back
            arr[40:155, 365:592] = (200, 50, 50, 255)     # wide overhanging cape_scarf
            arr[230:370, 50:140] = (90, 90, 180, 255)     # leg_front
            arr[230:370, 250:340] = (90, 120, 180, 255)   # leg_back
            # bottom-right weapons_cell: skinny weapon at x=410..438 + wide emblem at x=495..590 + droplet at x=474..486 (near emblem edge)
            arr[220:380, 410:438] = (230, 190, 60, 255)
            arr[250:350, 495:590] = (50, 160, 240, 255)
            arr[290:306, 474:486] = (60, 190, 255, 255)
            Image.fromarray(arr, mode="RGBA").save(sheet_path)

            parts = rig.extract_grid_cells(sheet_path, rig.SHEET_B_GRID)
            # Wide cape/skirt_back stays intact (~227px + pad), arm_back stays clean (~100px + pad, no overhang corner)
            self.assertLessEqual(parts["arm_back"].width, 130)
            self.assertGreaterEqual(parts["skirt_back"].width, 225)
            # Skinny weapon stays skinny (~28px + pad), droplet stays with wide emblem
            self.assertLessEqual(parts["weapon_ice_sword"].width, 55)
            self.assertGreaterEqual(parts["prop_talisman"].width, 115)


if __name__ == "__main__":
    unittest.main()
