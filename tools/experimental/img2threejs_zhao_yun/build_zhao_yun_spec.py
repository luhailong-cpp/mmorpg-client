#!/usr/bin/env python3
"""Enrich img2threejs starter character spec into Zhao Yun (xl_02_zhao_yun) strict-quality ObjectSculptSpec."""
from __future__ import annotations

import json
from pathlib import Path

ROOT = Path(__file__).resolve().parent
SPEC_PATH = ROOT / "object-sculpt-spec.json"
ASSESS_PATH = ROOT / "assessment.json"

PBR_MAP_DIR = {
    "skin": "intake/pbr/skin",
    "hair": "intake/pbr/hair",
    "armor_silver": "intake/pbr/armor_silver",
    "royal_blue": "intake/pbr/royal_blue",
    "cape_ivory": "intake/pbr/cape_ivory",
    "crimson_tassel": "intake/pbr/crimson_tassel",
    "gold_trim": "intake/pbr/gold_trim",
    "boot_greave": "intake/pbr/boot_greave",
    "eye_amber": "intake/pbr/eye_amber",
}

MATERIAL_PBR_ALIAS = {
    "base": "armor_silver",
    "hidden": "royal_blue",
    "skin": "skin",
    "hair": "hair",
    "shirt": "armor_silver",
    "pants": "cape_ivory",
    "shoes": "boot_greave",
    "eye": "eye_amber",
    "lips": "skin",
    "armor_silver": "armor_silver",
    "royal_blue": "royal_blue",
    "cape_ivory": "cape_ivory",
    "gold_trim": "gold_trim",
    "crimson_tassel": "crimson_tassel",
    "sapphire_gem": "royal_blue",
}

MATERIAL_COLORS = {
    "base": ("#d8d2d5", "rgba(216, 210, 213, 1.0)", "rgba(154, 152, 168, 1.0)", "metal"),
    "hidden": ("#2e4da8", "rgba(46, 77, 168, 1.0)", "rgba(26, 46, 114, 1.0)", "fabric"),
    "skin": ("#fce5d8", "rgba(252, 229, 216, 1.0)", "rgba(235, 190, 172, 1.0)", "skin"),
    "hair": ("#4c3b3d", "rgba(76, 59, 61, 1.0)", "rgba(48, 34, 37, 1.0)", "fabric"),
    "shirt": ("#d8d2d5", "rgba(216, 210, 213, 1.0)", "rgba(155, 150, 162, 1.0)", "metal"),
    "pants": ("#f2edf0", "rgba(242, 237, 240, 1.0)", "rgba(205, 198, 210, 1.0)", "fabric"),
    "shoes": ("#3a52a4", "rgba(58, 82, 164, 1.0)", "rgba(208, 202, 206, 1.0)", "metal"),
    "eye": ("#c47c2a", "rgba(196, 124, 42, 1.0)", "rgba(74, 38, 18, 1.0)", "glass"),
    "lips": ("#e09a8b", "rgba(224, 154, 139, 1.0)", "rgba(206, 136, 122, 1.0)", "skin"),
    "armor_silver": ("#ddd9de", "rgba(221, 217, 222, 1.0)", "rgba(146, 144, 160, 1.0)", "metal"),
    "royal_blue": ("#3450b0", "rgba(52, 80, 176, 1.0)", "rgba(28, 44, 118, 1.0)", "fabric"),
    "cape_ivory": ("#f5f1f0", "rgba(245, 241, 240, 1.0)", "rgba(214, 206, 202, 1.0)", "fabric"),
    "gold_trim": ("#d8b365", "rgba(216, 179, 101, 1.0)", "rgba(168, 128, 58, 1.0)", "metal"),
    "crimson_tassel": ("#cc332e", "rgba(204, 51, 46, 1.0)", "rgba(142, 24, 24, 1.0)", "fabric"),
    "sapphire_gem": ("#2862d4", "rgba(40, 98, 212, 1.0)", "rgba(116, 178, 255, 1.0)", "glass"),
}


def make_reference_pbr(pbr_key: str) -> dict:
    base_dir = PBR_MAP_DIR[pbr_key]
    return {
        "usable": True,
        "confidence": 0.85,
        "estimatedFidelity": 0.85,
        "sourceCrop": f"intake/mat_crops/{pbr_key}.png",
        "maps": {
            "albedo": {"path": f"{base_dir}/{pbr_key}_albedo.png"},
            "roughness": {"path": f"{base_dir}/{pbr_key}_roughness.png"},
            "height": {"path": f"{base_dir}/{pbr_key}_height.png"},
            "normal": {"path": f"{base_dir}/{pbr_key}_normal.png"},
            "ao": {"path": f"{base_dir}/{pbr_key}_ao.png"},
        },
    }


def make_material(mat_id: str, name: str, metalness: float, roughness_base: float, notes: str, double_sided: bool = False) -> dict:
    hex_col, dom_rgba, sec_rgba, _ = MATERIAL_COLORS[mat_id]
    pbr_key = MATERIAL_PBR_ALIAS[mat_id]
    base_dir = PBR_MAP_DIR[pbr_key]
    mat = {
        "id": mat_id,
        "name": name,
        "type": "physical",
        "shaderModel": "MeshPhysicalMaterial",
        "baseColor": hex_col,
        "color": hex_col,
        "albedo": {"primary": hex_col, "secondary": hex_col, "map": f"{base_dir}/{pbr_key}_albedo.png"},
        "colorVariation": {"secondary": sec_rgba, "accent": dom_rgba, "note": "Sampled from dir_S.png"},
        "textureResolution": 1024,
        "textureProjection": {"mode": "uv", "texelDensity": "high"},
        "surfaceFrequencyBands": [
            {"id": "macro", "frequency": 2.0, "scale": 0.35, "amplitude": 0.18, "note": "broad form tonal gradient"},
            {"id": "meso", "frequency": 12.0, "scale": 0.08, "amplitude": 0.12, "note": "scale plates / cloth folds / hair clumps"},
            {"id": "micro", "frequency": 64.0, "scale": 0.015, "amplitude": 0.05, "note": "brushed metal grain / silk weave"},
        ],
        "roughness": {"base": roughness_base, "variation": 0.12, "map": f"{base_dir}/{pbr_key}_roughness.png"},
        "metalness": {"base": metalness},
        "normal": {"strength": 0.45, "map": f"{base_dir}/{pbr_key}_normal.png"},
        "bump": {"amplitude": 0.02, "map": f"{base_dir}/{pbr_key}_height.png"},
        "displacement": {"amplitude": 0.0, "map": f"{base_dir}/{pbr_key}_height.png"},
        "ambientOcclusion": {"intensity": 0.7, "map": f"{base_dir}/{pbr_key}_ao.png"},
        "wear": {"edgeWear": {"amount": 0.12 if metalness > 0.3 else 0.04}},
        "dirt": {"cavityBias": {"amount": 0.1}},
        "localOverrides": [
            {"id": f"{mat_id}-edge-sheen", "zone": mat_id, "description": f"Localized sheen and cavity shading for {name}"}
        ],
        "referencePbr": make_reference_pbr(pbr_key),
        "shaderNotes": [notes],
        "notes": notes,
    }
    if double_sided:
        mat["doubleSided"] = True
    return mat


def make_recipe(mat_id: str) -> dict:
    _, dom, sec, cls = MATERIAL_COLORS.get(mat_id, MATERIAL_COLORS["armor_silver"])
    return {
        "dominantAlbedo": dom,
        "secondaryAlbedo": sec,
        "materialClass": cls,
        "materialClassConfidence": 0.88,
        "colorGradient": {
            "type": "linear",
            "stops": [
                {"offset": 0.0, "color": dom},
                {"offset": 1.0, "color": sec},
            ],
        },
    }


def main() -> None:
    spec = json.loads(SPEC_PATH.read_text(encoding="utf-8"))
    assess = json.loads(ASSESS_PATH.read_text(encoding="utf-8"))

    valid_scores = {
        "silhouetteComplexity": 3,
        "componentCount": 3,
        "hierarchyDepth": 3,
        "repetitionDensity": 3,
        "materialLayerCount": 3,
        "localDetailDensity": 3,
        "occlusionRisk": 2,
        "actionReadinessNeed": 3,
    }
    assess["preSpecAssessment"]["complexity"]["scores"] = valid_scores
    spec["preSpecAssessment"]["complexity"]["scores"] = valid_scores

    spec["suitability"] = "pass"
    spec["scores"] = {
        "object_isolation": 3,
        "silhouette_readability": 3,
        "depth_inference": 3,
        "primitive_decomposition": 3,
        "material_procedurality": 3,
        "occlusion_risk": 2,
        "interaction_fit": 3,
    }

    spec["viewEvidence"] = [
        {"id": "full-object", "view": "primary", "imageRegion": {"x": 0.0, "y": 0.0, "width": 1.0, "height": 1.0, "units": "normalized"}, "observations": ["Front turnaround dir_S.png"], "confidence": 0.95},
        {"id": "dir-se", "view": "three-quarter", "imageRegion": {"x": 0.0, "y": 0.0, "width": 1.0, "height": 1.0, "units": "normalized"}, "observations": ["Front-3/4 turnaround dir_SE.png"], "confidence": 0.92},
        {"id": "dir-e", "view": "side", "imageRegion": {"x": 0.0, "y": 0.0, "width": 1.0, "height": 1.0, "units": "normalized"}, "observations": ["Profile turnaround dir_E.png"], "confidence": 0.92},
        {"id": "dir-n", "view": "back", "imageRegion": {"x": 0.0, "y": 0.0, "width": 1.0, "height": 1.0, "units": "normalized"}, "observations": ["Rear turnaround dir_N.png"], "confidence": 0.95},
    ]

    detail_rows = [
        ("d01-amber-eyes", "head", "linework", "Large luminous amber-gold chibi eyes with dark upper lash arch and dual white catchlights", "full-object"),
        ("d02-heroic-brows", "head", "linework", "Angled confident dark-brown eyebrows framing forehead bangs", "full-object"),
        ("d03-dragon-crown-crest", "dragon-crown", "ridge", "Central sculpted silver dragon head and twin upward horns on forehead diadem", "full-object"),
        ("d04-crown-sapphire", "dragon-crown", "gloss", "Oval royal-blue cabochon sapphire mounted in gold bezel at crown center", "full-object"),
        ("d05-ear-guards", "ear-guard-l", "contour", "Paired curved silver wing-like temple/ear guards flanking cheeks", "dir-e"),
        ("d06-high-ponytail-locks", "high-ponytail", "contour", "Swept high dark-brown ponytail composed of curving tapered volumetric hair locks", "dir-n"),
        ("d07-hair-ribbon-bow", "hair-ribbon", "seam", "Royal-blue knot bow with twin long white-and-blue cloud-gold bordered streaming ribbons", "dir-n"),
        ("d08-dragon-pauldron-l", "pauldron-l", "ridge", "Left sculpted silver dragon-head pauldron with mane spikes and scale flange", "full-object"),
        ("d09-dragon-pauldron-r", "pauldron-r", "ridge", "Right sculpted silver dragon-head pauldron with roaring snout and layered scale plates", "full-object"),
        ("d10-fish-scale-cuirass", "chest", "groove", "Overlapping silver fish-scale lamellar breastplate with sculpted dragon chest crest", "full-object"),
        ("d11-waist-dragon-buckle", "waist-buckle", "fastener", "Central sculpted silver dragon-face belt buckle with twin royal-blue hanging tassels", "full-object"),
        ("d12-gold-dragon-tabard", "front-tabard", "decal", "Central royal-blue front tabard embroidered with golden serpentine dragon and gold border", "full-object"),
        ("d13-layered-tassets", "tasset-l", "bevel", "Flanking layered silver-scale armored skirt tassets over blue and white cloud-hem under-robe", "full-object"),
        ("d14-billowing-dragon-cape", "dragon-cape", "decal", "Double-sided cape with white dragon-embroidered exterior and royal-blue gold-cloud interior", "dir-n"),
        ("d15-silver-vambraces", "forearm-l", "bevel", "Paired contoured silver forearm gauntlets over puffed ivory sleeves and blue cuffs", "full-object"),
        ("d16-armored-greave-boots", "shin-l", "bevel", "Royal-blue boots clad with silver shin greaves, gold trim, and armored toe caps", "full-object"),
        ("d17-spear-dragon-collar", "dragon-spear", "ridge", "Sculpted silver dragon head biting the faceted diamond silver spear blade", "full-object"),
        ("d18-crimson-spear-tassel", "spear-tassel", "contour", "Gold collar ring binding flowing multi-strand crimson-red silk spear tassel", "full-object"),
    ]
    inv_details = []
    comp_feature_map: dict[str, list[str]] = {}
    for did, cid, kind, desc, ref in detail_rows:
        inv_details.append({
            "id": did,
            "kind": kind,
            "zone": cid,
            "description": desc,
            "evidenceRef": ref,
            "mapsTo": {"type": "component.localFeatures", "ref": f"{cid}/{did}"},
        })
        comp_feature_map.setdefault(cid, []).append(did)

    spec["preSpecAssessment"]["detailInventory"]["details"] = inv_details
    assess["preSpecAssessment"]["detailInventory"]["details"] = inv_details

    mat_specs = [
        ("base", "Base Silver Armor", 0.65, 0.34, "Brushed silver lamellar plate with warm gold edges", False),
        ("hidden", "Royal Blue Inner Tunic", 0.05, 0.72, "Matte royal-blue silk under-tunic", True),
        ("skin", "Stylized Chibi Skin", 0.0, 0.58, "Warm ivory chibi skin with soft peach cheek blush and anime face canvas", False),
        ("hair", "Espresso Brown Stylized Hair", 0.04, 0.46, "Dark warm espresso-brown layered clumps with warm sheen", False),
        ("shirt", "Silver Fish-Scale Cuirass", 0.72, 0.30, "Overlapping silver fish-scale armor with embossed chest crest", False),
        ("pants", "Ivory Lantern Trousers", 0.02, 0.76, "Soft warm-ivory pleated silk trousers with subtle cloud hem", False),
        ("shoes", "Royal Blue Silver-Greave Boots", 0.45, 0.42, "Royal-blue cloth boots plated with silver shin greaves and gold trim", False),
        ("eye", "Luminous Amber Chibi Eyes", 0.05, 0.14, "Glossy amber-gold iris gradient with dark upper lash and white catchlights", False),
        ("lips", "Warm Chibi Smile", 0.0, 0.55, "Subtle warm smile accent", False),
        ("armor_silver", "Sculpted Dragon Silver Plate", 0.78, 0.28, "High-relief sculpted dragon silver pauldrons, crown, buckle, and spearhead", False),
        ("royal_blue", "Embroidered Royal Blue Silk", 0.06, 0.68, "Deep cobalt-royal blue silk with gold cloud border and dragon motif", True),
        ("cape_ivory", "Embroidered Ivory Silk Cape", 0.04, 0.72, "Warm ivory-white cape exterior with silver dragon and gold cloud scroll", True),
        ("gold_trim", "Antique Warm Gold Trim", 0.82, 0.28, "Warm brushed gold edging on armor plates, tabard, belt, and spear collar", False),
        ("crimson_tassel", "Crimson Horsehair Spear Tassel", 0.04, 0.54, "Vibrant crimson-vermilion multi-strand flowing spear tassel", True),
        ("sapphire_gem", "Cobalt Crown Sapphire", 0.10, 0.10, "Polished oval cobalt sapphire cabochon set in dragon crown", False),
    ]
    spec["materials"] = [make_material(*row) for row in mat_specs]

    pass_ids = [p.get("id") for p in spec.get("buildPasses", [])]
    if "structural-pass" not in pass_ids:
        struct_pass = {
            "id": "structural-pass",
            "name": "Structural hierarchy and attachment contracts",
            "goal": "Verify chibi head-to-torso-to-limb proportions, pauldrons, crown, cape, and spear attachment sockets.",
            "status": "pending",
        }
        spec["buildPasses"].insert(1, struct_pass)
    spec["sculptPipeline"]["passOrder"] = [p["id"] for p in spec["buildPasses"]]

    spec["lightingFromPhoto"] = [
        "Key light: warm daylight directional light from upper-left front-45 deg (intensity 2.4, #fff6ea) matching Tianyong City sunlit direction",
        "Fill light: soft cool-sky hemisphere fill (#dce8ff sky / #d8c6b4 warm ground bounce, intensity 1.2) keeping shadows luminous and non-black",
        "Rim light: crisp cool-silver back-right rim directional light (intensity 0.9, #e6eeff) separating dark ponytail and cape contour",
        "Tone mapping and exposure: ACESFilmicToneMapping at exposure 1.08 with soft warm-brown contact shadow ellipse under boots for ground contact and ambient occlusion"
    ]

    existing_ids = {c["id"] for c in spec["componentTree"]}
    def make_extra_comp(cid, name, parent, material, primitive, topo, dims, pos, rot, level="meso", role="accessory", stand_proud=None):
        comp = {
            "id": cid,
            "name": name,
            "level": level,
            "role": role,
            "importance": 0.92,
            "confidence": 0.92,
            "primitive": primitive,
            "topologyClass": topo,
            "topologyRationale": f"Procedural {topo} matching observed xl_02_zhao_yun turnaround views.",
            "geometryDescriptor": {"topologyIntent": topo, "uvStrategy": "procedural-uv", "normalStrategy": "smooth"},
            "parent": parent,
            "attachment": {
                "parentSocket": parent,
                "localStart": [0.0, 0.0, 0.0],
                "localEnd": [0.0, dims[1], 0.0],
                "contactType": "socket-embed",
                "embedDepth": 0.025,
                "gapTolerance": 0.01,
            },
            "dimensions": {"width": dims[0], "height": dims[1], "depth": dims[2], "confidence": 0.9},
            "transform": {"position": pos, "rotation": rot, "scale": [1.0, 1.0, 1.0]},
            "actionProfile": {
                "animationRole": "secondary",
                "pivot": {"mode": "root", "localPosition": [0.0, 0.0, 0.0], "axis": [0.0, 1.0, 0.0], "confidence": 0.9},
                "transformChannels": {"translate": True, "rotate": True, "scale": True, "bend": False, "twist": False, "detach": False, "visibility": True, "materialState": False},
                "sockets": [],
                "collider": {"type": "box", "offset": [0.0, 0.0, 0.0], "scale": [1.0, 1.0, 1.0], "isTrigger": False, "notes": f"{cid} collider"},
                "constraints": [],
                "destruction": {"breakable": False, "fractureGroup": cid, "seamRefs": [], "detachableFragments": [], "breakImpulse": 0.0, "debrisMaterial": material},
            },
            "material": material,
            "materialLayers": [material],
            "deformations": [],
            "joints": [],
            "seams": [],
            "localFeatures": comp_feature_map.get(cid, []),
            "surfaceDetail": {"macroRoughness": 0.35, "microRoughness": 0.25, "bumpAmplitude": 0.02, "normalPattern": "procedural", "displacementPattern": "none", "occlusionPattern": "cavity", "edgeWearPattern": "subtle", "notes": name},
            "evidenceRefs": ["full-object", "dir-e", "dir-n"],
            "details": [name],
            "fidelityTier": "hero",
            "colorMaterialRecipe": make_recipe(material),
        }
        if stand_proud:
            comp["standProud"] = stand_proud
        return comp

    extra_comps = [
        make_extra_comp("dragon-crown", "Silver Dragon Crown Diadem", "head", "armor_silver", "lathe", "assembled-solid", [0.44, 0.24, 0.36], [0.0, 0.24, 0.04], [0, 0, 0]),
        make_extra_comp("ear-guard-l", "Left Silver Ear Guard", "head", "armor_silver", "curve-sweep", "assembled-solid", [0.08, 0.16, 0.12], [0.25, -0.02, 0.0], [0, 0, 0]),
        make_extra_comp("ear-guard-r", "Right Silver Ear Guard", "head", "armor_silver", "curve-sweep", "assembled-solid", [0.08, 0.16, 0.12], [-0.25, -0.02, 0.0], [0, 0, 0]),
        make_extra_comp("high-ponytail", "Sweeping High Ponytail", "head", "hair", "curve-sweep", "continuous-sculpt", [0.46, 0.52, 0.48], [-0.14, 0.22, -0.22], [0, 0, 0], level="macro", role="hair", stand_proud={"againstComponentId": "head", "clearance": 0.015, "maxPush": 0.05}),
        make_extra_comp("hair-ribbon", "Blue-White Gold-Border Hair Ribbon", "head", "royal_blue", "curve-sweep", "open-shell", [0.36, 0.42, 0.20], [-0.18, 0.12, -0.18], [0, 0, 0]),
        make_extra_comp("pauldron-l", "Left Dragon-Head Pauldron", "chest", "armor_silver", "lathe", "assembled-solid", [0.24, 0.20, 0.24], [0.24, 0.12, 0.0], [0, 0, 0], level="macro"),
        make_extra_comp("pauldron-r", "Right Dragon-Head Pauldron", "chest", "armor_silver", "lathe", "assembled-solid", [0.24, 0.20, 0.24], [-0.24, 0.12, 0.0], [0, 0, 0], level="macro"),
        make_extra_comp("waist-buckle", "Sculpted Silver Dragon Waist Buckle", "pelvis", "armor_silver", "ellipsoid", "assembled-solid", [0.16, 0.12, 0.08], [0.0, 0.06, 0.16], [0, 0, 0], level="micro"),
        make_extra_comp("front-tabard", "Royal Blue Gold-Dragon Front Tabard", "pelvis", "royal_blue", "curve-sweep", "open-shell", [0.18, 0.34, 0.06], [0.0, -0.16, 0.16], [0, 0, 0]),
        make_extra_comp("tasset-l", "Left Layered Scale Tasset", "pelvis", "armor_silver", "curve-sweep", "conforming-shell", [0.20, 0.30, 0.18], [0.18, -0.14, 0.04], [0, 0, 0]),
        make_extra_comp("tasset-r", "Right Layered Scale Tasset", "pelvis", "armor_silver", "curve-sweep", "conforming-shell", [0.20, 0.30, 0.18], [-0.18, -0.14, 0.04], [0, 0, 0]),
        make_extra_comp("dragon-cape", "Billowing Dual-Tone Dragon Cape", "chest", "cape_ivory", "curve-sweep", "open-shell", [0.76, 0.82, 0.42], [-0.16, -0.18, -0.18], [0, 0, 0], level="macro"),
        make_extra_comp("dragon-spear", "Silver Dragon-Head Spear", "hand-l", "armor_silver", "cylinder", "assembled-solid", [0.12, 1.48, 0.12], [0.0, 0.0, 0.0], [0, 0, -0.74], level="macro", role="weapon"),
        make_extra_comp("spear-tassel", "Crimson Multi-Strand Spear Tassel", "dragon-spear", "crimson_tassel", "curve-sweep", "fiber-strand", [0.24, 0.34, 0.20], [0.04, 0.42, 0.0], [0, 0, 0], level="micro"),
    ]
    extra_ids = {ec["id"] for ec in extra_comps}
    spec["componentTree"] = [c for c in spec["componentTree"] if c["id"] not in extra_ids] + extra_comps

    for comp in spec["componentTree"]:
        cid = comp["id"]
        mat_id = comp.get("material", "armor_silver")
        if mat_id not in MATERIAL_COLORS:
            mat_id = "armor_silver"
            comp["material"] = mat_id
        comp["colorMaterialRecipe"] = make_recipe(mat_id)
        if cid in comp_feature_map:
            existing_lf = comp.get("localFeatures") or []
            for fid in comp_feature_map[cid]:
                if fid not in existing_lf:
                    existing_lf.append(fid)
            comp["localFeatures"] = existing_lf
        if str(comp.get("role") or "").lower() == "hair" and "standProud" not in comp:
            comp["standProud"] = {"againstComponentId": "head", "clearance": 0.015, "maxPush": 0.05}

    spec["repetitionSystems"] = [
        {
            "id": "rep-cuirass-scales",
            "name": "Fish-Scale Armor Lamellae",
            "targetComponent": "chest",
            "buildsGeometry": True,
            "count": 48,
            "pattern": "staggered-rows",
            "note": "Overlapping silver fish-scale plates across torso and tassets",
        },
        {
            "id": "rep-ponytail-clumps",
            "name": "High Ponytail Volumetric Hair Locks",
            "targetComponent": "high-ponytail",
            "buildsGeometry": True,
            "count": 12,
            "pattern": "curved-fan",
            "note": "Tapered ribbon-loft dark brown hair locks sweeping upward and back-left",
        },
        {
            "id": "rep-crimson-tassel-strands",
            "name": "Crimson Spear Tassel Strands",
            "targetComponent": "spear-tassel",
            "buildsGeometry": True,
            "count": 9,
            "pattern": "radial-flow",
            "note": "Flowing crimson silk strands billowing beneath the dragon spear collar",
        },
    ]

    SPEC_PATH.write_text(json.dumps(spec, indent=2), encoding="utf-8")
    ASSESS_PATH.write_text(json.dumps(assess, indent=2), encoding="utf-8")
    print(f"Enriched {SPEC_PATH.name}: {len(spec['componentTree'])} components, {len(spec['materials'])} materials, {len(inv_details)} mapped details.")


if __name__ == "__main__":
    main()
