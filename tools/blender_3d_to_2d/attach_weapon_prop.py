"""在 Blender 中为已绑骨角色挂接独立武器道具（如孙悟空的 Q 版金箍棒），避免 AI-3D 建模手武粘连。

用法（追加到母版 .blend）：
  blender -b tools/blender_3d_to_2d/poc_sun_wukong/sun_wukong_stage.blend \
      --python tools/blender_3d_to_2d/attach_weapon_prop.py -- \
      --weapon jingu_bang --save
"""
from __future__ import annotations

import argparse
import math
from pathlib import Path
import sys

import bpy
from mathutils import Euler

HAND_BONE_CANDIDATES = (
    "mixamorig:RightHand",
    "RightHand",
    "hand_R",
    "Hand_R",
    "hand.R",
    "arm_R",
    "Bip01_R_Hand",
    "J_Bip_R_Hand",
)


def parse_args() -> argparse.Namespace:
    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    parser = argparse.ArgumentParser(description="为《五行奇谈》Q 版角色挂接独立武器道具")
    parser.add_argument("--weapon", default="jingu_bang", choices=("jingu_bang",), help="内置武器类型")
    parser.add_argument("--bone", default="", help="可选：手动指定挂接骨骼名（缺省自动探测右手骨）")
    parser.add_argument("--length", type=float, default=1.95, help="金箍棒总长度（米），默认 1.95")
    parser.add_argument("--radius", type=float, default=0.042, help="金箍棒棒身半径（米），默认 0.042")
    parser.add_argument("--outline-thickness", type=float, default=0.008, help="描边厚度（米）")
    parser.add_argument("--save", action="store_true", help="保存回当前 .blend 文件")
    return parser.parse_args(argv)


def create_simple_npr(name: str, color: tuple[float, float, float, float], shadow: tuple[float, float, float, float]):
    mat = bpy.data.materials.get(name)
    if mat is not None:
        return mat
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    diff = nt.nodes.new("ShaderNodeBsdfDiffuse")
    diff.inputs["Color"].default_value = (1.0, 1.0, 1.0, 1.0)
    s2rgb = nt.nodes.new("ShaderNodeShaderToRGB")
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.interpolation = "EASE"
    ramp.color_ramp.elements[0].position = 0.30
    ramp.color_ramp.elements[0].color = shadow
    ramp.color_ramp.elements[1].position = 0.78
    ramp.color_ramp.elements[1].color = (1.06, 1.04, 1.00, 1.0)
    rgb = nt.nodes.new("ShaderNodeRGB")
    rgb.outputs["Color"].default_value = color
    mix = nt.nodes.new("ShaderNodeMix")
    mix.data_type = "RGBA"
    mix.blend_type = "MULTIPLY"
    mix.inputs["Factor"].default_value = 0.85
    emit = nt.nodes.new("ShaderNodeEmission")
    emit.inputs["Strength"].default_value = 1.0
    nt.links.new(diff.outputs["BSDF"], s2rgb.inputs["Shader"])
    nt.links.new(s2rgb.outputs["Color"], ramp.inputs["Fac"])
    nt.links.new(rgb.outputs["Color"], mix.inputs[6])
    nt.links.new(ramp.outputs["Color"], mix.inputs[7])
    nt.links.new(mix.outputs[2], emit.inputs["Color"])
    nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])
    return mat


def get_outline_mat():
    mat = bpy.data.materials.get("QdaoOutlineMat")
    if mat is not None:
        return mat
    mat = bpy.data.materials.new("QdaoOutlineMat")
    mat.use_nodes = True
    mat.use_backface_culling = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    emit = nt.nodes.new("ShaderNodeEmission")
    emit.inputs["Color"].default_value = (0.16, 0.11, 0.09, 1.0)
    nt.links.new(emit.outputs["Emission"], out.inputs["Surface"])
    return mat


def add_outline(obj: bpy.types.Object, outline_mat: bpy.types.Material, thickness: float) -> None:
    if thickness <= 0.0:
        return
    obj.data.materials.append(outline_mat)
    mod = obj.modifiers.new("QdaoOutline", type="SOLIDIFY")
    mod.thickness = thickness
    mod.offset = 1.0
    mod.use_flip_normals = True
    mod.material_offset = len(obj.data.materials) - 1
    mod.use_rim = False


def build_jingu_bang(length: float, radius: float, outline_thickness: float) -> bpy.types.Object:
    """构建高辨识度 Q 版金箍棒（赤红棒身 + 两端鎏金粗箍 + 装饰环箍）。"""
    root = bpy.data.objects.new("Weapon_RuyiJinguBang", None)
    bpy.context.scene.collection.objects.link(root)

    mat_red = create_simple_npr("WeaponRedShaft", (0.76, 0.14, 0.12, 1.0), (0.48, 0.10, 0.12, 1.0))
    mat_gold = create_simple_npr("WeaponGoldCap", (0.98, 0.78, 0.24, 1.0), (0.68, 0.48, 0.18, 1.0))
    outline = get_outline_mat()

    def make_cyl(name: str, r: float, depth: float, z_loc: float, mat):
        bpy.ops.mesh.primitive_cylinder_add(vertices=20, radius=r, depth=depth, location=(0.0, 0.0, z_loc))
        o = bpy.context.active_object
        o.name = name
        o.data.materials.append(mat)
        for poly in o.data.polygons:
            poly.use_smooth = True
        add_outline(o, outline, outline_thickness)
        o.parent = root
        return o

    cap_len = length * 0.20
    shaft_len = length - 2.0 * cap_len
    make_cyl("JinguBang_Shaft", radius, shaft_len, 0.0, mat_red)
    for sign, suffix in ((1.0, "Top"), (-1.0, "Bot")):
        cap_z = sign * (shaft_len * 0.5 + cap_len * 0.5)
        make_cyl(f"JinguBang_GoldCap_{suffix}", radius * 1.18, cap_len, cap_z, mat_gold)
        collar_z = sign * (shaft_len * 0.5 + 0.02)
        make_cyl(f"JinguBang_Collar_{suffix}", radius * 1.32, 0.055, collar_z, mat_gold)
    return root


def find_armature_and_hand(explicit_bone: str):
    for obj in bpy.data.objects:
        if obj.type != "ARMATURE":
            continue
        bones = obj.data.bones
        if explicit_bone and explicit_bone in bones:
            return obj, explicit_bone
        for cand in HAND_BONE_CANDIDATES:
            if cand in bones:
                return obj, cand
        for b in bones:
            low = b.name.lower()
            if "hand" in low and ("r" in low or "right" in low):
                return obj, b.name
    return None, ""


def main() -> None:
    args = parse_args()
    weapon = build_jingu_bang(args.length, args.radius, args.outline_thickness)
    arm, bone_name = find_armature_and_hand(args.bone)
    if arm is not None and bone_name:
        weapon.parent = arm
        weapon.parent_type = "BONE"
        weapon.parent_bone = bone_name
        weapon.rotation_euler = Euler((math.radians(90.0), 0.0, 0.0), "XYZ")
        print(f"[QdaoWeapon] Attached {weapon.name} -> {arm.name}:{bone_name}")
    else:
        turntable = bpy.data.objects.get("QdaoTurntableRoot")
        if turntable:
            weapon.parent = turntable
        weapon.location = (-0.52, 0.0, 0.95)
        weapon.rotation_euler = Euler((0.0, math.radians(15.0), 0.0), "XYZ")
        print(f"[QdaoWeapon] No hand bone found; placed {weapon.name} beside turntable root")

    if args.save and bpy.data.filepath:
        bpy.ops.wm.save_as_mainfile(filepath=bpy.data.filepath)
        print(f"[QdaoWeapon] Saved {Path(bpy.data.filepath)}")


if __name__ == "__main__":
    main()
