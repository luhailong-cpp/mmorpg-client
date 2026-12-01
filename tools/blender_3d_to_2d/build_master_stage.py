"""构建《五行奇谈》全局唯一 2.5D Q 版角色 3D→2D Blender 渲染母版。

用法（无头命令行）：
  # 1. 生成含 2.3 头身道家标定素体与 5 段标准动作的验收母版
  blender -b --python tools/blender_3d_to_2d/build_master_stage.py -- \
      --output tools/blender_3d_to_2d/poc_01_ice_sword_girl/qdao_master_stage.blend \
      --with-calibration-hero

  # 2. 导入外部 AI-3D / 美术 .glb 或 .fbx 模型，自动归一化身高、挂接国风 NPR 材质与染色细描边
  blender -b --python tools/blender_3d_to_2d/build_master_stage.py -- \
      --output tools/blender_3d_to_2d/poc_01_ice_sword_girl/01_ice_sword_girl_stage.blend \
      --import-model path/to/01_ice_sword_girl.glb \
      --target-height 1.80 --pitch 38
"""
from __future__ import annotations

import argparse
import math
from pathlib import Path
import sys

import bpy
from mathutils import Euler, Vector

# 与客户端 QdaoBoySpriteAnimator.DirectionNames 严格一一对应的 8 方向顺时针角度定义：
# 角色原始正面朝 -Y（面向相机 S）；绕 Z 轴旋转角色后：
#   0: N  (背向相机) = 180°
#   1: NE (背右)     = 135°
#   2: E  (朝右)     =  90°
#   3: SE (右前斜角) =  45°
#   4: S  (正对相机) =   0°
#   5: SW (左前斜角) = -45°
#   6: W  (朝左)     = -90°
#   7: NW (背左斜角) = -135°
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

DEFAULT_PITCH_DEGREES = 24.0
DEFAULT_TARGET_HEIGHT_M = 1.80
DEFAULT_ORTHO_SCALE = 2.65
DEFAULT_FEET_PIVOT_Y = 0.08
DEFAULT_RESOLUTION = 1024


def parse_args() -> argparse.Namespace:
    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    parser = argparse.ArgumentParser(description="构建《五行奇谈》3D→2D Blender 全局渲染母版")
    parser.add_argument("--output", required=True, help="输出的 .blend 文件路径")
    parser.add_argument("--pitch", type=float, default=DEFAULT_PITCH_DEGREES, help="正交相机俯角（度），Q版2.5D黄金默认 24")
    parser.add_argument("--ortho-scale", type=float, default=DEFAULT_ORTHO_SCALE, help="正交视野高度（米），默认 2.65")
    parser.add_argument("--resolution", type=int, default=DEFAULT_RESOLUTION, help="方形渲染像素分辨率，默认 1024")
    parser.add_argument("--target-height", type=float, default=DEFAULT_TARGET_HEIGHT_M, help="角色归一化身高（米），默认 1.80")
    parser.add_argument("--feet-pivot-y", type=float, default=DEFAULT_FEET_PIVOT_Y, help="脚底基线占画布底边比例，默认 0.08")
    parser.add_argument("--outline-thickness", type=float, default=0.010, help="染色细描边厚度（米），默认 0.010")
    parser.add_argument("--model-yaw-offset", type=float, default=0.0, help="导入外部模型朝向修正偏角（度），例如 +Y朝前时传 180")
    parser.add_argument("--import-model", default="", help="可选：导入 .glb/.gltf/.fbx 外部角色模型路径")
    parser.add_argument("--with-calibration-hero", action="store_true", help="生成内置 2.3 头身道家冰剑标定素体与示例动作")
    return parser.parse_args(argv)


def reset_scene() -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)


def configure_render(scene: bpy.types.Scene, resolution: int) -> None:
    available_engines = {item.identifier for item in scene.render.bl_rna.properties["engine"].enum_items}
    if "BLENDER_EEVEE_NEXT" in available_engines:
        scene.render.engine = "BLENDER_EEVEE_NEXT"
    elif "BLENDER_EEVEE" in available_engines:
        scene.render.engine = "BLENDER_EEVEE"
    else:
        scene.render.engine = "CYCLES"

    scene.render.resolution_x = resolution
    scene.render.resolution_y = resolution
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = True
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.image_settings.color_depth = "8"
    scene.render.image_settings.compression = 15

    # 使用 Standard 色彩管理而非高压缩 AgX/Filmic，确保手绘国风色彩与 2D 地图明度饱和度一致。
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    scene.view_settings.exposure = 0.0
    scene.view_settings.gamma = 1.0

    if hasattr(scene, "eevee"):
        eevee = scene.eevee
        if hasattr(eevee, "taa_render_samples"):
            eevee.taa_render_samples = 16
        if hasattr(eevee, "use_shadows"):
            eevee.use_shadows = True
        if hasattr(eevee, "use_gtao"):
            eevee.use_gtao = False


def setup_world_and_lights(scene: bpy.types.Scene) -> None:
    world = bpy.data.worlds.new("QdaoWorld")
    scene.world = world
    world.use_nodes = True
    nodes = world.node_tree.nodes
    bg = nodes.get("Background")
    if bg:
        # 柔和暖白天光底色，给暗部留出层次对比。
        bg.inputs["Color"].default_value = (0.72, 0.78, 0.88, 1.0)
        bg.inputs["Strength"].default_value = 0.22

    # 主光：左上暖日光，方向与天墉城/战斗八卦台建筑投影一致。
    key_data = bpy.data.lights.new("QdaoSunKey", type="SUN")
    key_data.energy = 1.95
    key_data.color = (1.0, 0.96, 0.88)
    key_data.angle = math.radians(10.0)
    key_obj = bpy.data.objects.new("QdaoSunKey", key_data)
    key_obj.rotation_euler = Euler((math.radians(48.0), math.radians(-22.0), math.radians(38.0)), "XYZ")
    scene.collection.objects.link(key_obj)

    # 补光：右下柔和天青反光，提亮阴影面层次但保留明暗交界线。
    fill_data = bpy.data.lights.new("QdaoSunFill", type="SUN")
    fill_data.energy = 0.32
    fill_data.color = (0.80, 0.88, 1.0)
    fill_data.angle = math.radians(28.0)
    fill_obj = bpy.data.objects.new("QdaoSunFill", fill_data)
    fill_obj.rotation_euler = Euler((math.radians(52.0), math.radians(20.0), math.radians(-140.0)), "XYZ")
    scene.collection.objects.link(fill_obj)

    # 轮廓顶侧背光：极轻量，拉开头发和肩部轮廓。
    rim_data = bpy.data.lights.new("QdaoSunRim", type="SUN")
    rim_data.energy = 0.25
    rim_data.color = (1.0, 0.97, 0.92)
    rim_obj = bpy.data.objects.new("QdaoSunRim", rim_data)
    rim_obj.rotation_euler = Euler((math.radians(28.0), 0.0, math.radians(165.0)), "XYZ")
    scene.collection.objects.link(rim_obj)


def setup_camera(scene: bpy.types.Scene, pitch_deg: float, ortho_scale: float, feet_pivot_y: float) -> bpy.types.Object:
    cam_data = bpy.data.cameras.new("QdaoOrthoCam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = ortho_scale
    cam_data.clip_start = 0.1
    cam_data.clip_end = 100.0
    cam_obj = bpy.data.objects.new("QdaoOrthoCam", cam_data)
    scene.collection.objects.link(cam_obj)
    scene.camera = cam_obj
    position_camera_for_feet_pivot(cam_obj, pitch_deg, ortho_scale, feet_pivot_y)
    return cam_obj


def position_camera_for_feet_pivot(
    cam_obj: bpy.types.Object, pitch_deg: float, ortho_scale: float, feet_pivot_y: float
) -> None:
    """精确摆放正交相机，使世界原点 (0,0,0) 恰好投影到画布底部上方 feet_pivot_y 比例处。"""
    pitch_rad = math.radians(pitch_deg)
    cam_obj.data.ortho_scale = ortho_scale
    # 相机沿 -Y 侧抬高俯视 +Y，X 旋转 = 90° - pitch。
    cam_obj.rotation_euler = Euler((math.radians(90.0 - pitch_deg), 0.0, 0.0), "XYZ")
    dist = 12.0
    # 画布中心在世界原点之上 offset_up（沿相机局部 +Y 轴）的距离：
    # 当脚底原点位于底边上方 feet_pivot_y，则距画布中心的垂直距离为 (0.5 - feet_pivot_y) * ortho_scale。
    screen_up_offset = (0.5 - feet_pivot_y) * ortho_scale
    # 相机局部 +Y 在世界坐标系的方向为 (0, sin(pitch), cos(pitch))
    # 相机局部 +Z（指向相机自身，背离视景）在世界坐标系的方向为 (0, -cos(pitch), sin(pitch))
    target_center = Vector((0.0, math.sin(pitch_rad) * screen_up_offset, math.cos(pitch_rad) * screen_up_offset))
    cam_back = Vector((0.0, -math.cos(pitch_rad) * dist, math.sin(pitch_rad) * dist))
    cam_obj.location = target_center + cam_back


def create_qdao_npr_material(
    name: str,
    base_color: tuple[float, float, float, float] = (0.85, 0.85, 0.85, 1.0),
    image: bpy.types.Image | None = None,
    shadow_tint: tuple[float, float, float, float] = (0.64, 0.57, 0.62, 1.0),
    emission_strength: float = 0.0,
) -> bpy.types.Material:
    """构建国风柔和赛璐璐 / 厚涂 NPR 材质：保留手绘色相、柔和暖冷色阶、杜绝塑料高光。"""
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    out.location = (700, 0)

    if emission_strength > 0.0:
        emit = nt.nodes.new("ShaderNodeEmission")
        emit.location = (420, 0)
        emit.inputs["Color"].default_value = base_color
        emit.inputs["Strength"].default_value = emission_strength
        nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])
        return mat

    # 基础漫反射采样光照方向（无镜面高光，彻底去塑料感）。
    diff = nt.nodes.new("ShaderNodeBsdfDiffuse")
    diff.location = (-360, 140)
    diff.inputs["Color"].default_value = (1.0, 1.0, 1.0, 1.0)
    diff.inputs["Roughness"].default_value = 0.8

    s2rgb = nt.nodes.new("ShaderNodeShaderToRGB")
    s2rgb.location = (-160, 140)
    nt.links.new(diff.outputs["BSDF"], s2rgb.inputs["Shader"])

    ramp = nt.nodes.new("ShaderNodeValToRGB")
    ramp.location = (40, 140)
    ramp.color_ramp.interpolation = "EASE"
    elems = ramp.color_ramp.elements
    elems[0].position = 0.30
    elems[0].color = shadow_tint
    elems[1].position = 0.78
    elems[1].color = (1.06, 1.04, 1.00, 1.0)
    mid = ramp.color_ramp.elements.new(0.54)
    mid.color = (0.91, 0.88, 0.87, 1.0)
    nt.links.new(s2rgb.outputs["Color"], ramp.inputs["Fac"])

    if image is not None:
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.location = (-160, -140)
        tex.image = image
        color_socket = tex.outputs["Color"]
    else:
        rgb = nt.nodes.new("ShaderNodeRGB")
        rgb.location = (-160, -140)
        rgb.outputs["Color"].default_value = base_color
        color_socket = rgb.outputs["Color"]

    mix = nt.nodes.new("ShaderNodeMix")
    mix.data_type = "RGBA"
    mix.blend_type = "MULTIPLY"
    mix.location = (320, 40)
    mix.inputs["Factor"].default_value = 0.85
    nt.links.new(color_socket, mix.inputs[6])
    nt.links.new(ramp.outputs["Color"], mix.inputs[7])

    # 用无光 Emission 输出最终手绘色值，避免二次环境衰减与不期望的镜面反射。
    final_emit = nt.nodes.new("ShaderNodeEmission")
    final_emit.location = (520, 40)
    final_emit.inputs["Strength"].default_value = 1.0
    nt.links.new(mix.outputs[2], final_emit.inputs["Color"])
    nt.links.new(final_emit.outputs["Emission"], out.inputs["Surface"])
    return mat


def create_outline_material(
    name: str = "QdaoOutlineMat",
    color: tuple[float, float, float, float] = (0.16, 0.11, 0.09, 1.0),
) -> bpy.types.Material:
    """深棕染色细描边材质（背面剔除 Inverted Hull，贴合国风手绘线稿，绝不用死黑粗边）。"""
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    mat.use_backface_culling = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    emit = nt.nodes.new("ShaderNodeEmission")
    emit.inputs["Color"].default_value = color
    emit.inputs["Strength"].default_value = 1.0
    nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])
    return mat


def add_dyed_outline(obj: bpy.types.Object, outline_mat: bpy.types.Material, thickness: float) -> None:
    if obj.type != "MESH" or thickness <= 0.0:
        return
    if outline_mat.name not in [m.name for m in obj.data.materials if m]:
        obj.data.materials.append(outline_mat)
    outline_index = len(obj.data.materials) - 1
    for idx, m in enumerate(obj.data.materials):
        if m and m.name == outline_mat.name:
            outline_index = idx
            break
    mod = obj.modifiers.get("QdaoOutline") or obj.modifiers.new("QdaoOutline", type="SOLIDIFY")
    mod.thickness = thickness
    mod.offset = 1.0
    mod.use_flip_normals = True
    mod.material_offset = outline_index
    mod.use_rim = False


def convert_imported_materials_to_qdao_npr(meshes: list[bpy.types.Object], outline_thickness: float) -> None:
    outline_mat = bpy.data.materials.get("QdaoOutlineMat") or create_outline_material()
    converted_cache: dict[str, bpy.types.Material] = {}
    for obj in meshes:
        new_mats = []
        for slot in obj.material_slots:
            src = slot.material
            if src is None:
                continue
            if src.name in converted_cache:
                new_mats.append(converted_cache[src.name])
                continue
            img = None
            base_col = (0.85, 0.85, 0.85, 1.0)
            if src.use_nodes and src.node_tree:
                for node in src.node_tree.nodes:
                    if node.type == "TEX_IMAGE" and node.image is not None:
                        img = node.image
                        break
                for node in src.node_tree.nodes:
                    if node.type == "BSDF_PRINCIPLED":
                        bc = node.inputs.get("Base Color")
                        if bc and not bc.is_linked:
                            base_col = tuple(bc.default_value)
                        break
            npr = create_qdao_npr_material(f"NPR_{src.name}", base_color=base_col, image=img)
            converted_cache[src.name] = npr
            new_mats.append(npr)
        obj.data.materials.clear()
        for m in new_mats:
            obj.data.materials.append(m)
        if not obj.data.materials:
            obj.data.materials.append(create_qdao_npr_material(f"NPR_{obj.name}"))
        add_dyed_outline(obj, outline_mat, outline_thickness)


def _link_primitive_to_bone(
    obj: bpy.types.Object, arm_obj: bpy.types.Object, bone_name: str, mat: bpy.types.Material, outline: bpy.types.Material, thickness: float
) -> bpy.types.Object:
    obj.data.materials.clear()
    obj.data.materials.append(mat)
    add_dyed_outline(obj, outline, thickness)
    for poly in obj.data.polygons:
        poly.use_smooth = True
    obj.parent = arm_obj
    obj.parent_type = "BONE"
    obj.parent_bone = bone_name
    return obj


def build_calibration_hero(scene: bpy.types.Scene, turntable: bpy.types.Object, outline_thickness: float) -> bpy.types.Object:
    """构建 2.3 头身道家冰剑少女标定素体与 5 段标准动作（用于零依赖验证管线与标定俯角）。"""
    outline_mat = create_outline_material("QdaoOutlineMat", (0.16, 0.11, 0.10, 1.0))
    mat_skin = create_qdao_npr_material("HeroSkin", (0.98, 0.85, 0.77, 1.0), shadow_tint=(0.82, 0.66, 0.62, 1.0))
    mat_hair = create_qdao_npr_material("HeroHair", (0.28, 0.18, 0.13, 1.0), shadow_tint=(0.45, 0.34, 0.32, 1.0))
    mat_robe = create_qdao_npr_material("HeroRobeBlue", (0.45, 0.72, 0.96, 1.0), shadow_tint=(0.50, 0.60, 0.78, 1.0))
    mat_inner = create_qdao_npr_material("HeroInnerWhite", (0.95, 0.96, 0.98, 1.0), shadow_tint=(0.74, 0.80, 0.90, 1.0))
    mat_gold = create_qdao_npr_material("HeroGoldTrim", (0.93, 0.78, 0.42, 1.0), shadow_tint=(0.70, 0.56, 0.36, 1.0))
    mat_boot = create_qdao_npr_material("HeroBoot", (0.92, 0.95, 0.99, 1.0), shadow_tint=(0.66, 0.74, 0.88, 1.0))
    mat_eye = create_qdao_npr_material("HeroEye", (0.12, 0.22, 0.38, 1.0), shadow_tint=(0.12, 0.22, 0.38, 1.0))
    mat_eye_hi = create_qdao_npr_material("HeroEyeHi", (1.0, 1.0, 1.0, 1.0), emission_strength=1.2)
    mat_sword = create_qdao_npr_material("HeroIceBlade", (0.36, 0.84, 1.0, 1.0), emission_strength=1.15)
    mat_talisman = create_qdao_npr_material("HeroTalisman", (0.38, 0.78, 1.0, 1.0), emission_strength=1.05)

    # 创建标准 Q 版简化人形骨架（总高 1.80m，头约占 0.76m → 标准 2.35 头身；整体朝 -Y 正对镜头 S）
    arm_data = bpy.data.armatures.new("QdaoHeroRig")
    arm_obj = bpy.data.objects.new("QdaoHeroRig", arm_data)
    scene.collection.objects.link(arm_obj)
    arm_obj.parent = turntable
    arm_obj.rotation_euler = Euler((0.0, 0.0, math.radians(180.0)), "XYZ")
    bpy.context.view_layer.objects.active = arm_obj
    bpy.ops.object.mode_set(mode="EDIT")
    eb = arm_data.edit_bones

    def add_bone(name: str, head: tuple[float, float, float], tail: tuple[float, float, float], parent_name: str | None = None):
        b = eb.new(name)
        b.head = Vector(head)
        b.tail = Vector(tail)
        if parent_name:
            b.parent = eb[parent_name]
        return b

    add_bone("root", (0, 0, 0.0), (0, 0, 0.20))
    add_bone("pelvis", (0, 0, 0.44), (0, 0, 0.62), "root")
    add_bone("spine", (0, 0, 0.62), (0, 0, 0.94), "pelvis")
    add_bone("head", (0, 0, 0.94), (0, 0, 1.62), "spine")
    add_bone("arm_L", (0.24, 0, 0.86), (0.48, -0.05, 0.60), "spine")
    add_bone("arm_R", (-0.24, 0, 0.86), (-0.48, -0.05, 0.60), "spine")
    add_bone("leg_L", (0.14, 0, 0.44), (0.14, 0, 0.04), "pelvis")
    add_bone("leg_R", (-0.14, 0, 0.44), (-0.14, 0, 0.04), "pelvis")
    add_bone("cape", (0, 0.14, 0.76), (0, 0.36, 0.28), "spine")
    bpy.ops.object.mode_set(mode="OBJECT")

    def spawn_uv_sphere(name: str, loc, scale, bone: str, mat: bpy.types.Material, segs: int = 24, out_t: float = outline_thickness):
        bpy.ops.mesh.primitive_uv_sphere_add(segments=segs, ring_count=16, radius=1.0, location=(0, 0, 0))
        o = bpy.context.active_object
        o.name = name
        o.scale = scale
        o.location = loc
        bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
        return _link_primitive_to_bone(o, arm_obj, bone, mat, outline_mat, out_t)

    def spawn_cone(name: str, r1: float, r2: float, depth: float, loc, rot, bone: str, mat: bpy.types.Material, out_t: float = outline_thickness):
        bpy.ops.mesh.primitive_cone_add(vertices=20, radius1=r1, radius2=r2, depth=depth, location=(0, 0, 0))
        o = bpy.context.active_object
        o.name = name
        o.rotation_euler = rot
        o.location = loc
        bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
        return _link_primitive_to_bone(o, arm_obj, bone, mat, outline_mat, out_t)

    # 头部、丸子头与发冠（在 bone 局部坐标下，bone.tail 位于局部 +Y）
    spawn_uv_sphere("HeadMesh", (0.0, -0.34, 0.0), (0.34, 0.33, 0.32), "head", mat_skin)
    spawn_uv_sphere("HairMain", (0.0, -0.32, 0.04), (0.37, 0.36, 0.36), "head", mat_hair)
    spawn_uv_sphere("HairBun", (0.0, 0.02, 0.14), (0.19, 0.18, 0.19), "head", mat_hair)
    spawn_uv_sphere("HairBackFlow", (0.0, -0.52, 0.28), (0.32, 0.24, 0.42), "spine", mat_hair)
    spawn_cone("Crown", 0.12, 0.04, 0.12, (0.0, -0.02, -0.02), (0, 0, 0), "head", mat_gold, outline_thickness * 0.6)
    # 眼睛（在角色前方即局部 -Z 方向）
    spawn_uv_sphere("Eye_L", (0.13, -0.36, -0.29), (0.055, 0.068, 0.03), "head", mat_eye, segs=12, out_t=0.0)
    spawn_uv_sphere("Eye_R", (-0.13, -0.36, -0.29), (0.055, 0.068, 0.03), "head", mat_eye, segs=12, out_t=0.0)
    spawn_uv_sphere("EyeHi_L", (0.115, -0.34, -0.315), (0.018, 0.022, 0.012), "head", mat_eye_hi, segs=8, out_t=0.0)
    spawn_uv_sphere("EyeHi_R", (-0.145, -0.34, -0.315), (0.018, 0.022, 0.012), "head", mat_eye_hi, segs=8, out_t=0.0)

    # 躯干与道袍裙摆
    spawn_cone("TorsoInner", 0.24, 0.15, 0.42, (0.0, -0.20, 0.0), (math.radians(90), 0, 0), "spine", mat_inner)
    spawn_cone("SkirtOuter", 0.36, 0.20, 0.46, (0.0, -0.10, 0.0), (math.radians(90), 0, 0), "pelvis", mat_robe)
    spawn_cone("WaistBelt", 0.23, 0.22, 0.08, (0.0, -0.32, 0.0), (math.radians(90), 0, 0), "spine", mat_gold, outline_thickness * 0.7)
    spawn_cone("CapeRibbon", 0.24, 0.14, 0.48, (0.0, -0.22, 0.0), (math.radians(90), 0, 0), "cape", mat_robe)

    # 左右广袖与手
    spawn_cone("Sleeve_L", 0.14, 0.07, 0.34, (0.0, -0.17, 0.0), (math.radians(90), 0, 0), "arm_L", mat_robe)
    spawn_uv_sphere("Hand_L", (0.0, -0.02, 0.0), (0.065, 0.065, 0.065), "arm_L", mat_skin, segs=12, out_t=outline_thickness * 0.6)
    spawn_cone("Sleeve_R", 0.14, 0.07, 0.34, (0.0, -0.17, 0.0), (math.radians(90), 0, 0), "arm_R", mat_robe)
    spawn_uv_sphere("Hand_R", (0.0, -0.02, 0.0), (0.065, 0.065, 0.065), "arm_R", mat_skin, segs=12, out_t=outline_thickness * 0.6)

    # 右手冰晶长剑 & 左手道家蓝符
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=(0, 0, 0))
    sword = bpy.context.active_object
    sword.name = "IceSword"
    sword.scale = (0.038, 0.34, 0.015)
    sword.location = (0.0, 0.02, -0.36)
    sword.rotation_euler = Euler((math.radians(90), 0, 0), "XYZ")
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    _link_primitive_to_bone(sword, arm_obj, "arm_R", mat_sword, outline_mat, outline_thickness * 0.65)

    bpy.ops.mesh.primitive_cube_add(size=1.0, location=(0, 0, 0))
    guard = bpy.context.active_object
    guard.name = "SwordGuard"
    guard.scale = (0.11, 0.035, 0.035)
    guard.location = (0.0, 0.02, -0.06)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    _link_primitive_to_bone(guard, arm_obj, "arm_R", mat_gold, outline_mat, outline_thickness * 0.6)

    bpy.ops.mesh.primitive_cube_add(size=1.0, location=(0, 0, 0))
    talisman = bpy.context.active_object
    talisman.name = "BlueTalisman"
    talisman.scale = (0.065, 0.11, 0.008)
    talisman.location = (0.03, 0.05, -0.05)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    _link_primitive_to_bone(talisman, arm_obj, "arm_L", mat_talisman, outline_mat, outline_thickness * 0.45)

    # 左右腿与白蓝仙靴（靴底精确踩在 Z = 0.0）
    spawn_cone("Leg_L", 0.075, 0.085, 0.26, (0.0, -0.26, 0.0), (math.radians(90), 0, 0), "leg_L", mat_skin, outline_thickness * 0.7)
    spawn_uv_sphere("Boot_L", (0.0, -0.04, -0.03), (0.095, 0.08, 0.13), "leg_L", mat_boot)
    spawn_cone("Leg_R", 0.075, 0.085, 0.26, (0.0, -0.26, 0.0), (math.radians(90), 0, 0), "leg_R", mat_skin, outline_thickness * 0.7)
    spawn_uv_sphere("Boot_R", (0.0, -0.04, -0.03), (0.095, 0.08, 0.13), "leg_R", mat_boot)

    # 创建 5 套标准循环/战斗动作并注册到 Blender Actions
    create_calibration_actions(arm_obj)
    return arm_obj


def _set_pose_key(arm_obj: bpy.types.Object, frame: int, poses: dict[str, tuple[tuple[float, float, float], tuple[float, float, float]]]) -> None:
    for bone_name, (loc, rot_deg) in poses.items():
        pb = arm_obj.pose.bones[bone_name]
        pb.rotation_mode = "XYZ"
        pb.location = Vector(loc)
        pb.rotation_euler = Euler(tuple(math.radians(v) for v in rot_deg), "XYZ")
        pb.keyframe_insert(data_path="location", frame=frame)
        pb.keyframe_insert(data_path="rotation_euler", frame=frame)


def create_calibration_actions(arm_obj: bpy.types.Object) -> None:
    if arm_obj.animation_data is None:
        arm_obj.animation_data_create()

    def build_action(name: str, keyframes: list[tuple[int, dict]]):
        act = bpy.data.actions.new(name)
        act.use_fake_user = True
        arm_obj.animation_data.action = act
        for pb in arm_obj.pose.bones:
            pb.rotation_mode = "XYZ"
            pb.location = Vector((0, 0, 0))
            pb.rotation_euler = Euler((0, 0, 0), "XYZ")
        for frame, poses in keyframes:
            _set_pose_key(arm_obj, frame, poses)
        return act

    neutral = {
        "pelvis": ((0, 0, 0), (0, 0, 0)),
        "spine": ((0, 0, 0), (0, 0, 0)),
        "head": ((0, 0, 0), (0, 0, 0)),
        "arm_L": ((0, 0, 0), (15, 0, -10)),
        "arm_R": ((0, 0, 0), (22, 0, 12)),
        "leg_L": ((0, 0, 0), (0, 0, 0)),
        "leg_R": ((0, 0, 0), (0, 0, 0)),
        "cape": ((0, 0, 0), (0, 0, 0)),
    }

    # 1. idle（8 帧呼吸循环，帧 1..9，导出 1..8；双脚严格踩地不动，仅上半身与发袖柔和呼吸）
    build_action(
        "idle",
        [
            (1, neutral),
            (5, {**neutral, "spine": ((0, 0.015, 0), (-4, 0, 0)),
                 "arm_L": ((0, 0, 0), (22, 0, -14)), "arm_R": ((0, 0, 0), (28, 0, 15)), "cape": ((0, 0, 0), (8, 0, 0))}),
            (9, neutral),
        ],
    )

    # 2. run（16 帧大世界奔跑循环，帧 1..17，导出 1..16，带明显重心起伏与肩胯反摆）
    build_action(
        "run",
        [
            (1, {"pelvis": ((0, -0.03, 0), (8, 12, 0)), "spine": ((0, 0, 0), (10, -10, 0)), "head": ((0, 0, 0), (-8, 0, 0)),
                 "arm_L": ((0, 0, 0), (-42, 0, -10)), "arm_R": ((0, 0, 0), (48, 0, 10)),
                 "leg_L": ((0, 0, 0), (48, 0, 0)), "leg_R": ((0, 0, 0), (-46, 0, 0)), "cape": ((0, 0, 0), (26, 0, 0))}),
            (5, {"pelvis": ((0, 0.06, 0), (6, 0, 0)), "spine": ((0, 0, 0), (8, 0, 0)), "head": ((0, 0, 0), (-4, 0, 0)),
                 "arm_L": ((0, 0, 0), (0, 0, -14)), "arm_R": ((0, 0, 0), (8, 0, 14)),
                 "leg_L": ((0, 0, 0), (4, 0, 0)), "leg_R": ((0, 0, 0), (-4, 0, 0)), "cape": ((0, 0, 0), (34, 0, 0))}),
            (9, {"pelvis": ((0, -0.03, 0), (8, -12, 0)), "spine": ((0, 0, 0), (10, 10, 0)), "head": ((0, 0, 0), (-8, 0, 0)),
                 "arm_L": ((0, 0, 0), (48, 0, -10)), "arm_R": ((0, 0, 0), (-42, 0, 10)),
                 "leg_L": ((0, 0, 0), (-46, 0, 0)), "leg_R": ((0, 0, 0), (48, 0, 0)), "cape": ((0, 0, 0), (26, 0, 0))}),
            (13, {"pelvis": ((0, 0.06, 0), (6, 0, 0)), "spine": ((0, 0, 0), (8, 0, 0)), "head": ((0, 0, 0), (-4, 0, 0)),
                  "arm_L": ((0, 0, 0), (0, 0, -14)), "arm_R": ((0, 0, 0), (8, 0, 14)),
                  "leg_L": ((0, 0, 0), (-4, 0, 0)), "leg_R": ((0, 0, 0), (4, 0, 0)), "cape": ((0, 0, 0), (34, 0, 0))}),
            (17, {"pelvis": ((0, -0.03, 0), (8, 12, 0)), "spine": ((0, 0, 0), (10, -10, 0)), "head": ((0, 0, 0), (-8, 0, 0)),
                  "arm_L": ((0, 0, 0), (-42, 0, -10)), "arm_R": ((0, 0, 0), (48, 0, 10)),
                  "leg_L": ((0, 0, 0), (48, 0, 0)), "leg_R": ((0, 0, 0), (-46, 0, 0)), "cape": ((0, 0, 0), (26, 0, 0))}),
        ],
    )

    # 3. attack（12 帧挥剑斩击，事件命中帧 = 第 6 帧）
    build_action(
        "attack",
        [
            (1, neutral),
            (4, {**neutral, "pelvis": ((0, -0.04, 0), (0, -28, 0)), "spine": ((0, 0, 0), (-10, -24, 0)),
                 "arm_R": ((0, 0, 0), (-70, 0, 35)), "arm_L": ((0, 0, 0), (30, 0, -20)),
                 "leg_R": ((0, 0, 0), (-22, 0, 0)), "leg_L": ((0, 0, 0), (22, 0, 0)), "cape": ((0, 0, 0), (12, 0, 0))}),
            (7, {**neutral, "pelvis": ((0, -0.06, -0.08), (12, 34, 0)), "spine": ((0, 0, 0), (18, 32, 0)),
                 "arm_R": ((0, 0, 0), (85, 0, -35)), "arm_L": ((0, 0, 0), (-30, 0, -10)),
                 "leg_R": ((0, 0, 0), (30, 0, 0)), "leg_L": ((0, 0, 0), (-28, 0, 0)), "cape": ((0, 0, 0), (42, 0, 0))}),
            (12, neutral),
        ],
    )

    # 4. cast（16 帧举符施法，事件释放帧 = 第 9 帧）
    build_action(
        "cast",
        [
            (1, neutral),
            (5, {**neutral, "pelvis": ((0, 0.04, 0), (-6, 0, 0)), "spine": ((0, 0, 0), (-12, 12, 0)),
                 "arm_L": ((0, 0, 0), (78, 0, -25)), "arm_R": ((0, 0, 0), (38, 0, 26)), "cape": ((0, 0, 0), (22, 0, 0))}),
            (10, {**neutral, "pelvis": ((0, 0.08, 0), (4, -10, 0)), "spine": ((0, 0, 0), (10, -12, 0)),
                  "arm_L": ((0, 0, 0), (108, 0, -10)), "arm_R": ((0, 0, 0), (-25, 0, 32)), "cape": ((0, 0, 0), (46, 0, 0))}),
            (16, neutral),
        ],
    )

    # 5. hit（6 帧受击后仰）
    build_action(
        "hit",
        [
            (1, neutral),
            (3, {**neutral, "pelvis": ((0, -0.05, 0.08), (-22, 0, 0)), "spine": ((0, 0, 0), (-24, 0, 0)),
                 "head": ((0, 0, 0), (-16, 0, 0)), "arm_L": ((0, 0, 0), (-35, 0, -35)), "arm_R": ((0, 0, 0), (-35, 0, 35)),
                 "cape": ((0, 0, 0), (-15, 0, 0))}),
            (6, neutral),
        ],
    )
    arm_obj.animation_data.action = bpy.data.actions["idle"]


def import_and_normalize_model(
    scene: bpy.types.Scene,
    turntable: bpy.types.Object,
    model_path: Path,
    target_height: float,
    outline_thickness: float,
    yaw_offset_deg: float = 0.0,
) -> None:
    before = set(bpy.data.objects)
    suffix = model_path.suffix.lower()
    if suffix in (".glb", ".gltf"):
        bpy.ops.import_scene.gltf(filepath=str(model_path))
    elif suffix == ".fbx":
        bpy.ops.import_scene.fbx(filepath=str(model_path))
    else:
        raise ValueError(f"不支持的 3D 格式（仅支持 .glb/.gltf/.fbx）: {model_path}")

    imported = [o for o in bpy.data.objects if o not in before]
    meshes = [o for o in imported if o.type == "MESH"]
    if not meshes:
        raise RuntimeError(f"导入模型中未找到网格对象: {model_path}")

    # 统一挂到转盘根下的模型归一化容器
    norm = bpy.data.objects.new("QdaoNormalizedModel", None)
    scene.collection.objects.link(norm)
    norm.parent = turntable
    if abs(yaw_offset_deg) > 1e-3:
        norm.rotation_euler = Euler((0.0, 0.0, math.radians(yaw_offset_deg)), "XYZ")
    roots = [o for o in imported if o.parent is None or o.parent not in imported]
    for root in roots:
        root.parent = norm

    bpy.context.view_layer.update()
    min_x = min_y = min_z = float("inf")
    max_x = max_y = max_z = float("-inf")
    for m in meshes:
        for corner in m.bound_box:
            wc = m.matrix_world @ Vector(corner)
            min_x, max_x = min(min_x, wc.x), max(max_x, wc.x)
            min_y, max_y = min(min_y, wc.y), max(max_y, wc.y)
            min_z, max_z = min(min_z, wc.z), max(max_z, wc.z)

    height = max(1e-4, max_z - min_z)
    scale = target_height / height
    center_x = 0.5 * (min_x + max_x)
    center_y = 0.5 * (min_y + max_y)
    norm.scale = (scale, scale, scale)
    norm.location = (-center_x * scale, -center_y * scale, -min_z * scale)
    bpy.context.view_layer.update()
    convert_imported_materials_to_qdao_npr(meshes, outline_thickness)


def main() -> None:
    args = parse_args()
    out_path = Path(args.output).resolve()
    out_path.parent.mkdir(parents=True, exist_ok=True)

    reset_scene()
    scene = bpy.context.scene
    configure_render(scene, args.resolution)
    setup_world_and_lights(scene)
    cam = setup_camera(scene, args.pitch, args.ortho_scale, args.feet_pivot_y)

    turntable = bpy.data.objects.new("QdaoTurntableRoot", None)
    turntable.empty_display_type = "ARROWS"
    scene.collection.objects.link(turntable)

    # 写入全局母版自定义属性供批量渲染脚本读取校验
    scene["qdao_pipeline_version"] = 1
    scene["qdao_camera_pitch_deg"] = float(args.pitch)
    scene["qdao_ortho_scale"] = float(args.ortho_scale)
    scene["qdao_feet_pivot_y"] = float(args.feet_pivot_y)
    scene["qdao_target_height_m"] = float(args.target_height)

    if args.import_model:
        import_and_normalize_model(
            scene,
            turntable,
            Path(args.import_model).resolve(),
            args.target_height,
            args.outline_thickness,
            args.model_yaw_offset,
        )
    elif args.with_calibration_hero:
        build_calibration_hero(scene, turntable, args.outline_thickness)

    bpy.ops.wm.save_as_mainfile(filepath=str(out_path))
    print(f"[QdaoMasterStage] Saved {out_path} (engine={scene.render.engine}, cam={cam.name}, pitch={args.pitch}deg)")


if __name__ == "__main__":
    main()
