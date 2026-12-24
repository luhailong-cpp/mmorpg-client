#!/usr/bin/env python3
"""Convert an img2threejs binary GLB (.glb) directly to Unity-native COLLADA (.dae) + PNG textures + URP material manifest.
Zero external binary dependencies (pure Python + numpy). Preserves full node hierarchy, UVs, normals, and materials.
"""
from __future__ import annotations

import json
import math
import os
import struct
import sys
from pathlib import Path
from xml.sax.saxutils import escape

import numpy as np
from PIL import Image, ImageOps
import io


COMPONENT_DTYPES = {
    5120: np.int8,
    5121: np.uint8,
    5122: np.int16,
    5123: np.uint16,
    5125: np.uint32,
    5126: np.float32,
}
TYPE_COUNTS = {
    "SCALAR": 1,
    "VEC2": 2,
    "VEC3": 3,
    "VEC4": 4,
    "MAT4": 16,
}


def load_glb(path: Path) -> tuple[dict, bytes]:
    raw = path.read_bytes()
    magic, version, total_len = struct.unpack_from("<III", raw, 0)
    if magic != 0x46546C67:
        raise ValueError(f"Not a valid GLB file: {path}")
    json_len, json_type = struct.unpack_from("<II", raw, 12)
    gltf = json.loads(raw[20 : 20 + json_len].decode("utf-8"))
    bin_offset = 20 + json_len
    bin_len, bin_type = struct.unpack_from("<II", raw, bin_offset)
    bin_data = raw[bin_offset + 8 : bin_offset + 8 + bin_len]
    return gltf, bin_data


def read_accessor(gltf: dict, bin_data: bytes, acc_idx: int) -> np.ndarray:
    acc = gltf["accessors"][acc_idx]
    bv = gltf["bufferViews"][acc["bufferView"]]
    dtype = np.dtype(COMPONENT_DTYPES[acc["componentType"]])
    n_comp = TYPE_COUNTS[acc["type"]]
    count = acc["count"]
    offset = bv.get("byteOffset", 0) + acc.get("byteOffset", 0)
    stride = bv.get("byteStride")
    item_bytes = dtype.itemsize * n_comp
    if not stride or stride == item_bytes:
        arr = np.frombuffer(bin_data, dtype=dtype, count=count * n_comp, offset=offset)
        return arr.reshape((count, n_comp)) if n_comp > 1 else arr.copy()
    # Strided buffer view
    out = np.empty((count, n_comp), dtype=dtype)
    for i in range(count):
        base = offset + i * stride
        out[i] = np.frombuffer(bin_data, dtype=dtype, count=n_comp, offset=base)
    return out if n_comp > 1 else out.reshape((count,))


def node_matrix_row_major(node: dict) -> np.ndarray:
    if "matrix" in node:
        # glTF matrix is column-major -> transpose to row-major
        return np.array(node["matrix"], dtype=np.float64).reshape((4, 4)).T
    t = node.get("translation", [0.0, 0.0, 0.0])
    q = node.get("rotation", [0.0, 0.0, 0.0, 1.0])
    s = node.get("scale", [1.0, 1.0, 1.0])
    qx, qy, qz, qw = q
    xx, yy, zz = qx * qx, qy * qy, qz * qz
    xy, xz, yz = qx * qy, qx * qz, qy * qz
    wx, wy, wz = qw * qx, qw * qy, qw * qz
    r = np.array(
        [
            [1 - 2 * (yy + zz), 2 * (xy - wz), 2 * (xz + wy), 0.0],
            [2 * (xy + wz), 1 - 2 * (xx + zz), 2 * (yz - wx), 0.0],
            [2 * (xz - wy), 2 * (yz + wx), 1 - 2 * (xx + yy), 0.0],
            [0.0, 0.0, 0.0, 1.0],
        ],
        dtype=np.float64,
    )
    m = np.eye(4, dtype=np.float64)
    m[:3, 0] = r[:3, 0] * s[0]
    m[:3, 1] = r[:3, 1] * s[1]
    m[:3, 2] = r[:3, 2] * s[2]
    m[0, 3], m[1, 3], m[2, 3] = t[0], t[1], t[2]
    return m


def safe_id(prefix: str, idx: int, name: str | None = None) -> str:
    if not name:
        return f"{prefix}_{idx}"
    cleaned = "".join(ch if (ch.isalnum() or ch == "_") else "_" for ch in name)
    if not cleaned or cleaned[0].isdigit():
        cleaned = f"{prefix}_{cleaned}"
    return f"{cleaned}_{idx}"


def convert(glb_path: Path, out_dir: Path) -> None:
    gltf, bin_data = load_glb(glb_path)
    out_dir.mkdir(parents=True, exist_ok=True)
    tex_dir = out_dir / "Textures"
    tex_dir.mkdir(parents=True, exist_ok=True)

    # 1. Extract all embedded PNG images (unflip vertically from glTF top-left back to Unity/COLLADA bottom-left!)
    image_files: list[str] = []
    for idx, img in enumerate(gltf.get("images", [])):
        bv = gltf["bufferViews"][img["bufferView"]]
        offset = bv.get("byteOffset", 0)
        length = bv["byteLength"]
        ext = "png" if "png" in img.get("mimeType", "image/png") else "jpg"
        fname = f"zhao_yun_tex_{idx:02d}.{ext}"
        raw_bytes = bin_data[offset : offset + length]
        with Image.open(io.BytesIO(raw_bytes)) as pil_img:
            ImageOps.flip(pil_img).save(tex_dir / fname)
        image_files.append(fname)

    textures = gltf.get("textures", [])
    materials = gltf.get("materials", [])
    meshes = gltf.get("meshes", [])
    nodes = gltf.get("nodes", [])

    # 2. Build deterministic material IDs + URP manifest
    mat_ids: list[str] = []
    manifest_mats: list[dict] = []

    def tex_info(tex_ref: dict | None) -> tuple[str | None, list[float]]:
        if not isinstance(tex_ref, dict):
            return None, [1.0, 1.0]
        t_idx = tex_ref.get("index")
        if t_idx is None or t_idx >= len(textures):
            return None, [1.0, 1.0]
        src_idx = textures[t_idx].get("source")
        fname = image_files[src_idx] if (src_idx is not None and src_idx < len(image_files)) else None
        scale = [1.0, 1.0]
        ext = tex_ref.get("extensions", {}).get("KHR_texture_transform")
        if isinstance(ext, dict) and isinstance(ext.get("scale"), list):
            scale = [float(ext["scale"][0]), float(ext["scale"][1])]
        return fname, scale

    for idx, m in enumerate(materials):
        mid = f"ZY_Mat_{idx:02d}"
        mat_ids.append(mid)
        pbr = m.get("pbrMetallicRoughness", {})
        bc = pbr.get("baseColorFactor", [1.0, 1.0, 1.0, 1.0])
        metallic = float(pbr.get("metallicFactor", 0.0))
        roughness = float(pbr.get("roughnessFactor", 0.6))
        bc_tex, uv_scale = tex_info(pbr.get("baseColorTexture"))
        norm_tex, _ = tex_info(m.get("normalTexture"))
        emissive = m.get("emissiveFactor", [0.0, 0.0, 0.0])
        manifest_mats.append(
            {
                "id": mid,
                "index": idx,
                "name": m.get("name") or mid,
                "doubleSided": bool(m.get("doubleSided", False)),
                "baseColor": [round(float(x), 4) for x in bc],
                "metallic": round(metallic, 4),
                "roughness": round(roughness, 4),
                "emissive": [round(float(x), 4) for x in emissive],
                "baseColorTex": bc_tex,
                "normalTex": norm_tex,
                "uvScale": [round(uv_scale[0], 4), round(uv_scale[1], 4)],
            }
        )

    # 3. Emit COLLADA 1.4.1 XML
    lines: list[str] = [
        '<?xml version="1.0" encoding="utf-8"?>',
        '<COLLADA xmlns="http://www.collada.org/2005/11/COLLADASchema" version="1.4.1">',
        "  <asset>",
        "    <contributor><authoring_tool>img2threejs glb_to_unity_dae.py</authoring_tool></contributor>",
        '    <unit name="meter" meter="1.0"/>',
        "    <up_axis>Y_UP</up_axis>",
        "  </asset>",
    ]

    # Library images
    lines.append("  <library_images>")
    for idx, fname in enumerate(image_files):
        lines.append(f'    <image id="img_{idx:02d}" name="img_{idx:02d}"><init_from>Textures/{escape(fname)}</init_from></image>')
    lines.append("  </library_images>")

    # Library effects + materials
    lines.append("  <library_effects>")
    for m_info in manifest_mats:
        mid = m_info["id"]
        r, g, b, a = m_info["baseColor"]
        lines.append(f'    <effect id="{mid}_fx">')
        lines.append("      <profile_COMMON>")
        if m_info["baseColorTex"]:
            img_idx = image_files.index(m_info["baseColorTex"])
            lines.append(f'        <newparam sid="{mid}_surf"><surface type="2D"><init_from>img_{img_idx:02d}</init_from></surface></newparam>')
            lines.append(f'        <newparam sid="{mid}_samp"><sampler2D><source>{mid}_surf</source></sampler2D></newparam>')
        lines.append('        <technique sid="common"><phong>')
        if m_info["baseColorTex"]:
            lines.append(f'          <diffuse><texture texture="{mid}_samp" texcoord="UVMap"/></diffuse>')
        else:
            lines.append(f"          <diffuse><color>{r:.4f} {g:.4f} {b:.4f} {a:.4f}</color></diffuse>")
        lines.append("        </phong></technique>")
        lines.append("      </profile_COMMON>")
        lines.append("    </effect>")
    lines.append("  </library_effects>")

    lines.append("  <library_materials>")
    for m_info in manifest_mats:
        mid = m_info["id"]
        lines.append(f'    <material id="{mid}" name="{mid}"><instance_effect url="#{mid}_fx"/></material>')
    lines.append("  </library_materials>")

    # Library geometries
    lines.append("  <library_geometries>")
    total_tris = 0
    for m_idx, mesh in enumerate(meshes):
        gid = f"mesh_{m_idx:03d}"
        mname = escape(mesh.get("name") or gid)
        lines.append(f'    <geometry id="{gid}" name="{mname}">')
        lines.append("      <mesh>")

        for p_idx, prim in enumerate(mesh.get("primitives", [])):
            attrs = prim.get("attributes", {})
            pos = read_accessor(gltf, bin_data, attrs["POSITION"]).astype(np.float32)
            v_count = pos.shape[0]

            if "NORMAL" in attrs:
                nrm = read_accessor(gltf, bin_data, attrs["NORMAL"]).astype(np.float32)
            else:
                nrm = np.tile(np.array([0.0, 1.0, 0.0], dtype=np.float32), (v_count, 1))

            if "TEXCOORD_0" in attrs:
                # Keep original Three.js/glTF v (1=top, 0=bottom) paired with vertically unflipped PNGs -> 1:1 Unity UV!
                uv = read_accessor(gltf, bin_data, attrs["TEXCOORD_0"]).astype(np.float32).copy()
            else:
                uv = np.zeros((v_count, 2), dtype=np.float32)

            if "indices" in prim:
                indices = read_accessor(gltf, bin_data, prim["indices"]).astype(np.int64).reshape(-1)
            else:
                indices = np.arange(v_count, dtype=np.int64)

            tri_count = len(indices) // 3
            total_tris += tri_count
            pid = f"{gid}_p{p_idx}"

            pos_str = " ".join(f"{v:.5f}" for v in pos.reshape(-1))
            nrm_str = " ".join(f"{v:.5f}" for v in nrm.reshape(-1))
            uv_str = " ".join(f"{v:.5f}" for v in uv.reshape(-1))

            lines.append(f'        <source id="{pid}_pos"><float_array id="{pid}_pos_arr" count="{v_count * 3}">{pos_str}</float_array><technique_common><accessor source="#{pid}_pos_arr" count="{v_count}" stride="3"><param name="X" type="float"/><param name="Y" type="float"/><param name="Z" type="float"/></accessor></technique_common></source>')
            lines.append(f'        <source id="{pid}_nrm"><float_array id="{pid}_nrm_arr" count="{v_count * 3}">{nrm_str}</float_array><technique_common><accessor source="#{pid}_nrm_arr" count="{v_count}" stride="3"><param name="X" type="float"/><param name="Y" type="float"/><param name="Z" type="float"/></accessor></technique_common></source>')
            lines.append(f'        <source id="{pid}_uv"><float_array id="{pid}_uv_arr" count="{v_count * 2}">{uv_str}</float_array><technique_common><accessor source="#{pid}_uv_arr" count="{v_count}" stride="2"><param name="S" type="float"/><param name="T" type="float"/></accessor></technique_common></source>')
            lines.append(f'        <vertices id="{pid}_vtx"><input semantic="POSITION" source="#{pid}_pos"/></vertices>')

            mat_idx = prim.get("material", 0)
            mat_sym = mat_ids[mat_idx] if mat_idx < len(mat_ids) else mat_ids[0]
            # Interleaved indices: pos, nrm, uv all share vertex index
            interleaved = np.repeat(indices, 3)
            p_str = " ".join(str(int(x)) for x in interleaved)
            lines.append(f'        <triangles material="{mat_sym}" count="{tri_count}">')
            lines.append(f'          <input semantic="VERTEX" source="#{pid}_vtx" offset="0"/>')
            lines.append(f'          <input semantic="NORMAL" source="#{pid}_nrm" offset="1"/>')
            lines.append(f'          <input semantic="TEXCOORD" source="#{pid}_uv" offset="2" set="0"/>')
            lines.append(f"          <p>{p_str}</p>")
            lines.append("        </triangles>")

        lines.append("      </mesh>")
        lines.append("    </geometry>")
    lines.append("  </library_geometries>")

    # Library visual scenes (preserving exact named joint hierarchy!)
    lines.append("  <library_visual_scenes>")
    lines.append('    <visual_scene id="Scene" name="Scene">')

    def emit_node(n_idx: int, indent: str) -> None:
        node = nodes[n_idx]
        raw_name = node.get("name") or f"Node_{n_idx:03d}"
        nid = safe_id("n", n_idx, raw_name)
        mat = node_matrix_row_major(node)
        m_str = " ".join(f"{v:.6f}" for v in mat.reshape(-1))
        lines.append(f'{indent}<node id="{nid}" name="{escape(raw_name)}" type="NODE">')
        lines.append(f"{indent}  <matrix>{m_str}</matrix>")
        if "mesh" in node:
            m_idx = node["mesh"]
            mesh = meshes[m_idx]
            gid = f"mesh_{m_idx:03d}"
            used_mats = sorted({p.get("material", 0) for p in mesh.get("primitives", [])})
            lines.append(f'{indent}  <instance_geometry url="#{gid}">')
            lines.append(f"{indent}    <bind_material><technique_common>")
            for mi in used_mats:
                msym = mat_ids[mi] if mi < len(mat_ids) else mat_ids[0]
                lines.append(f'{indent}      <instance_material symbol="{msym}" target="#{msym}"><bind_vertex_input semantic="UVMap" input_semantic="TEXCOORD" input_set="0"/></instance_material>')
            lines.append(f"{indent}    </technique_common></bind_material>")
            lines.append(f"{indent}  </instance_geometry>")
        for child_idx in node.get("children", []):
            emit_node(child_idx, indent + "  ")
        lines.append(f"{indent}</node>")

    scene_idx = gltf.get("scene", 0)
    root_nodes = gltf.get("scenes", [{}])[scene_idx].get("nodes", [])
    for rn in root_nodes:
        emit_node(rn, "      ")

    lines.append("    </visual_scene>")
    lines.append("  </library_visual_scenes>")
    lines.append('  <scene><instance_visual_scene url="#Scene"/></scene>')
    lines.append("</COLLADA>")

    dae_path = out_dir / "zhao_yun_img2threejs.dae"
    dae_path.write_text("\n".join(lines), encoding="utf-8")

    manifest_path = out_dir / "materials_manifest.json"
    manifest_path.write_text(
        json.dumps(
            {
                "modelFile": dae_path.name,
                "sourceGlb": glb_path.name,
                "triangles": total_tris,
                "nodes": len(nodes),
                "meshes": len(meshes),
                "textures": image_files,
                "materials": manifest_mats,
            },
            indent=2,
        ),
        encoding="utf-8",
    )

    print(
        f"OK: Wrote {dae_path} ({dae_path.stat().st_size} bytes), "
        f"{len(image_files)} textures, {len(manifest_mats)} materials, {len(nodes)} nodes, {total_tris} tris."
    )


if __name__ == "__main__":
    if len(sys.argv) < 3:
        print("Usage: python glb_to_unity_dae.py <input.glb> <output_dir>")
        sys.exit(2)
    convert(Path(sys.argv[1]).resolve(), Path(sys.argv[2]).resolve())
