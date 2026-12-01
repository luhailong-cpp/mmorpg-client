"""Blender 无头批量渲染器：从标准化 .blend 母版一键输出 8 方向及战斗斜角透明 PNG 序列帧。

用法：
  # 渲染全部标准动作（run 8向×16帧 + idle 8向×8帧 + attack/cast/hit SE/NW）
  blender -b tools/blender_3d_to_2d/poc_01_ice_sword_girl/qdao_master_stage.blend \
      --python tools/blender_3d_to_2d/render_qdao_character.py -- \
      --character-id 01_ice_sword_girl \
      --output-dir tools/blender_3d_to_2d/poc_01_ice_sword_girl/raw_renders

  # 同时输出 35°/38°/42° 俯角标定小样（用于叠入天墉城/战斗八卦台肉眼锁死唯一角度）
  blender -b tools/blender_3d_to_2d/poc_01_ice_sword_girl/qdao_master_stage.blend \
      --python tools/blender_3d_to_2d/render_qdao_character.py -- \
      --character-id 01_ice_sword_girl \
      --output-dir tools/blender_3d_to_2d/poc_01_ice_sword_girl/raw_renders \
      --pitch-compare 35,38,42 --actions idle,run,attack
"""
from __future__ import annotations

import argparse
import json
import math
from pathlib import Path
import sys

import bpy
from bpy_extras.object_utils import world_to_camera_view
from mathutils import Euler, Vector

# 与客户端 QdaoBoySpriteAnimator.DirectionNames 顺序和朝向一致
ALL_DIRECTIONS = ("N", "NE", "E", "SE", "S", "SW", "W", "NW")
BATTLE_OBLIQUE_DIRECTIONS = ("SE", "NW")
DIRECTION_YAW_DEGREES = {
    "N": 180.0,
    "NE": 135.0,
    "E": 90.0,
    "SE": 45.0,
    "S": 0.0,
    "SW": -45.0,
    "W": -90.0,
    "NW": -135.0,
}

# 与客户端 QdaoArchivedActions20261005 合同一致的标准动作时序规格（eventFrame 为 0 基）
DEFAULT_ACTION_SPECS = {
    "idle": {"frameCount": 8, "frameDurationMs": 120.0, "eventFrame": -1, "loop": True, "directions": ALL_DIRECTIONS},
    "run": {"frameCount": 16, "frameDurationMs": 60.0, "eventFrame": -1, "loop": True, "directions": ALL_DIRECTIONS},
    "attack": {"frameCount": 12, "frameDurationMs": 30.0, "eventFrame": 5, "loop": False, "directions": BATTLE_OBLIQUE_DIRECTIONS},
    "cast": {"frameCount": 16, "frameDurationMs": 45.0, "eventFrame": 8, "loop": False, "directions": BATTLE_OBLIQUE_DIRECTIONS},
    "hit": {"frameCount": 6, "frameDurationMs": 40.0, "eventFrame": -1, "loop": False, "directions": BATTLE_OBLIQUE_DIRECTIONS},
}


def parse_args() -> argparse.Namespace:
    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    parser = argparse.ArgumentParser(description="《五行奇谈》Blender 3D→2D 八方向批渲染脚本")
    parser.add_argument("--character-id", required=True, help="角色 ID，例如 01_ice_sword_girl")
    parser.add_argument("--output-dir", required=True, help="原始透明 PNG 输出目录")
    parser.add_argument("--actions", default="idle,run,attack,cast,hit", help="逗号分隔的动作列表")
    parser.add_argument("--directions", default="", help="可选：强行覆写所有动作渲染方向，逗号分隔")
    parser.add_argument("--resolution", type=int, default=0, help="可选：覆盖渲染分辨率（0=沿用母版）")
    parser.add_argument("--pitch", type=float, default=-1.0, help="可选：覆盖母版相机俯角（度）")
    parser.add_argument("--pitch-compare", default="", help="可选：输出多俯角标定对比图，例如 35,38,42")
    parser.add_argument("--samples", type=int, default=0, help="可选：覆盖 Eevee 采样数")
    parser.add_argument("--frame-limit", type=int, default=0, help="可选：每个动作最多渲染前 N 帧（快速预览用）")
    parser.add_argument("--include-cardinal-battle", action="store_true", help="战斗动作同时渲染 E/W 备用方向")
    return parser.parse_args(argv)


def position_camera_for_feet_pivot(
    cam_obj: bpy.types.Object, pitch_deg: float, ortho_scale: float, feet_pivot_y: float
) -> None:
    pitch_rad = math.radians(pitch_deg)
    cam_obj.data.ortho_scale = ortho_scale
    cam_obj.rotation_euler = Euler((math.radians(90.0 - pitch_deg), 0.0, 0.0), "XYZ")
    dist = 12.0
    screen_up_offset = (0.5 - feet_pivot_y) * ortho_scale
    target_center = Vector((0.0, math.sin(pitch_rad) * screen_up_offset, math.cos(pitch_rad) * screen_up_offset))
    cam_back = Vector((0.0, -math.cos(pitch_rad) * dist, math.sin(pitch_rad) * dist))
    cam_obj.location = target_center + cam_back


def find_armature() -> bpy.types.Object | None:
    for obj in bpy.data.objects:
        if obj.type == "ARMATURE":
            return obj
    return None


def sample_frame_numbers(action: bpy.types.Action, count: int, loop: bool) -> list[float]:
    f_start, f_end = action.frame_range
    if count <= 1 or abs(f_end - f_start) < 1e-4:
        return [float(f_start)] * max(1, count)
    # 循环动作终点与起点重合，均分 [start, end) 避免末帧与首帧重复停顿
    span = float(f_end - f_start)
    if loop:
        return [float(f_start) + span * (i / count) for i in range(count)]
    return [float(f_start) + span * (i / (count - 1)) for i in range(count)]


def set_scene_subframe(scene: bpy.types.Scene, frame_value: float) -> None:
    whole = int(math.floor(frame_value))
    sub = float(frame_value - whole)
    scene.frame_set(whole, subframe=sub)


def main() -> None:
    args = parse_args()
    scene = bpy.context.scene
    out_dir = Path(args.output_dir).resolve()
    out_dir.mkdir(parents=True, exist_ok=True)

    cam = scene.camera or bpy.data.objects.get("QdaoOrthoCam")
    turntable = bpy.data.objects.get("QdaoTurntableRoot")
    if cam is None or turntable is None:
        raise RuntimeError("母版场景缺少 QdaoOrthoCam 或 QdaoTurntableRoot，请先由 build_master_stage.py 生成母版。")

    pitch_deg = float(args.pitch if args.pitch > 0 else scene.get("qdao_camera_pitch_deg", 38.0))
    ortho_scale = float(scene.get("qdao_ortho_scale", cam.data.ortho_scale))
    feet_pivot_y = float(scene.get("qdao_feet_pivot_y", 0.08))

    if args.resolution > 0:
        scene.render.resolution_x = args.resolution
        scene.render.resolution_y = args.resolution
    if args.samples > 0 and hasattr(scene, "eevee") and hasattr(scene.eevee, "taa_render_samples"):
        scene.eevee.taa_render_samples = args.samples

    position_camera_for_feet_pivot(cam, pitch_deg, ortho_scale, feet_pivot_y)
    bpy.context.view_layer.update()

    arm = find_armature()
    requested_actions = [a.strip() for a in args.actions.split(",") if a.strip()]
    override_dirs = [d.strip().upper() for d in args.directions.split(",") if d.strip()]

    # 可选：输出多俯角标定对比图（固定在 idle 第 1 帧的 SE/S/NW 方向）
    pitch_compare_outputs = []
    if args.pitch_compare.strip():
        compare_dir = out_dir / "_pitch_compare"
        compare_dir.mkdir(parents=True, exist_ok=True)
        if arm and arm.animation_data and "idle" in bpy.data.actions:
            arm.animation_data.action = bpy.data.actions["idle"]
            scene.frame_set(int(bpy.data.actions["idle"].frame_range[0]))
        for p_str in args.pitch_compare.split(","):
            p_val = float(p_str.strip())
            position_camera_for_feet_pivot(cam, p_val, ortho_scale, feet_pivot_y)
            for d_name in ("SE", "S", "NW"):
                turntable.rotation_euler = Euler((0.0, 0.0, math.radians(DIRECTION_YAW_DEGREES[d_name])), "XYZ")
                bpy.context.view_layer.update()
                out_file = compare_dir / f"pitch_{int(round(p_val))}_{d_name}.png"
                scene.render.filepath = str(out_file)
                bpy.ops.render.render(write_still=True)
                pitch_compare_outputs.append(str(out_file.relative_to(out_dir).as_posix()))
        # 还原锁定俯角
        position_camera_for_feet_pivot(cam, pitch_deg, ortho_scale, feet_pivot_y)
        bpy.context.view_layer.update()

    # 计算世界原点 (0,0,0) 在渲染图像中的数学投影像素位置（左上角为 (0,0)）
    origin_ndc = world_to_camera_view(scene, cam, Vector((0.0, 0.0, 0.0)))
    res_x = int(scene.render.resolution_x)
    res_y = int(scene.render.resolution_y)
    foot_pixel_x = float(origin_ndc.x * res_x)
    foot_pixel_y = float((1.0 - origin_ndc.y) * res_y)

    rendered_clips = []
    for action_name in requested_actions:
        spec = DEFAULT_ACTION_SPECS.get(action_name)
        if spec is None:
            raise ValueError(f"未识别的动作名: {action_name}")
        bl_action = bpy.data.actions.get(action_name)
        if arm is not None and bl_action is not None:
            if arm.animation_data is None:
                arm.animation_data_create()
            arm.animation_data.action = bl_action
            frame_count = spec["frameCount"]
            if args.frame_limit > 0:
                frame_count = min(frame_count, args.frame_limit)
            sample_frames = sample_frame_numbers(bl_action, frame_count, spec["loop"])
        else:
            # 静态导入模型尚未绑动作时，允许仅渲染 1 帧多向静姿用于视觉核验
            if action_name != "idle":
                print(f"[QdaoRender] Skip missing Blender Action '{action_name}'")
                continue
            frame_count = 1
            sample_frames = [1.0]

        if override_dirs:
            directions = tuple(override_dirs)
        else:
            directions = spec["directions"]
            if args.include_cardinal_battle and action_name in ("attack", "cast", "hit"):
                directions = tuple(dict.fromkeys((*directions, "E", "W")))

        for direction in directions:
            if direction not in DIRECTION_YAW_DEGREES:
                raise ValueError(f"非法方向: {direction}")
            turntable.rotation_euler = Euler((0.0, 0.0, math.radians(DIRECTION_YAW_DEGREES[direction])), "XYZ")
            clip_dir = out_dir / action_name / direction
            clip_dir.mkdir(parents=True, exist_ok=True)
            files = []
            for idx, f_val in enumerate(sample_frames, start=1):
                set_scene_subframe(scene, f_val)
                bpy.context.view_layer.update()
                out_file = clip_dir / f"{idx:02d}.png"
                scene.render.filepath = str(out_file)
                bpy.ops.render.render(write_still=True)
                files.append(str(out_file.relative_to(out_dir).as_posix()))

            rendered_clips.append(
                {
                    "action": action_name,
                    "direction": direction,
                    "frameCount": len(files),
                    "frameDurationMs": spec["frameDurationMs"],
                    "eventFrame": spec["eventFrame"] if spec["eventFrame"] < len(files) else -1,
                    "files": files,
                }
            )

    meta = {
        "schemaVersion": 1,
        "pipeline": "blender-3d-to-2d-v1",
        "blenderVersion": bpy.app.version_string,
        "renderEngine": scene.render.engine,
        "characterId": args.character_id,
        "resolution": [res_x, res_y],
        "cameraPitchDeg": pitch_deg,
        "orthoScale": ortho_scale,
        "feetPivotY": feet_pivot_y,
        "projectedFootPixel": [round(foot_pixel_x, 3), round(foot_pixel_y, 3)],
        "battleEastDirection": "SE",
        "battleWestDirection": "NW",
        "pitchCompareFiles": pitch_compare_outputs,
        "clips": rendered_clips,
    }
    meta_path = out_dir / "render_meta.json"
    meta_path.write_text(json.dumps(meta, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"[QdaoRender] Completed {len(rendered_clips)} clips -> {meta_path}")


if __name__ == "__main__":
    main()
