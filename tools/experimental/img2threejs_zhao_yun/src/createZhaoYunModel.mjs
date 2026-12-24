// Procedural Three.js 3D Character Model — Zhao Yun (xl_02_zhao_yun · Style 7 Chibi · Pass 5 Authentic Overhaul)
// Features:
//  - 1:1 inverse-spherical projected face & authentic embroidered dragon/cape/tabard textures from dir_S.png & dir_N.png
//  - Flat ribbon-blade anime hair locks (M-part fluffy bangs, long cheek sideburns, sweeping S-wave high ponytail)
//  - Sculpted silver dragon pauldrons/crown/buckle, wide 4-layer A-line battle skirt, zero crude torus/octahedron primitives
//  - Preserves all 30 hierarchical animation joints for ZhaoYun3DActorController.cs

import * as THREE from 'three';

function makeCanvas(w, h) {
  const c = document.createElement('canvas');
  c.width = w;
  c.height = h;
  return c;
}

function imageToCanvasTexture(img, isColor = true, repeat = false) {
  const c = makeCanvas(img.naturalWidth || img.width, img.naturalHeight || img.height);
  const ctx = c.getContext('2d');
  ctx.drawImage(img, 0, 0);
  const tex = new THREE.CanvasTexture(c);
  tex.colorSpace = isColor ? THREE.SRGBColorSpace : THREE.NoColorSpace;
  tex.wrapS = repeat ? THREE.RepeatWrapping : THREE.ClampToEdgeWrapping;
  tex.wrapT = repeat ? THREE.RepeatWrapping : THREE.ClampToEdgeWrapping;
  tex.anisotropy = 4;
  tex.needsUpdate = true;
  return tex;
}

function makeFallbackSolidTex(hex) {
  const c = makeCanvas(16, 16);
  const ctx = c.getContext('2d');
  ctx.fillStyle = hex;
  ctx.fillRect(0, 0, 16, 16);
  const tex = new THREE.CanvasTexture(c);
  tex.colorSpace = THREE.SRGBColorSpace;
  return tex;
}

// -----------------------------------------------------------------------------
// 1. Sculptural Geometry Builders (Ribbon-Blade Anime Hair, Curved Armor, IK)
// -----------------------------------------------------------------------------

/**
 * Wide, flat, softly arched anime hair/tassel ribbon-blade lock (NOT a thick round sausage!).
 * Keeps sharp graceful silhouette from all 360° angles with smooth normals.
 */
function buildTaperedLockGeometry(points, widthBase, thickBase, radialSegs = 8, tubularSegs = 18, twistRad = 0) {
  const curve = new THREE.CatmullRomCurve3(points.map(p => new THREE.Vector3(p[0], p[1], p[2])));
  const frames = curve.computeFrenetFrames(tubularSegs, false);

  const positions = [];
  const uvs = [];
  const indices = [];

  for (let i = 0; i <= tubularSegs; i++) {
    const t = i / tubularSegs;
    const pt = curve.getPointAt(t);
    const N = frames.normals[i];
    const B = frames.binormals[i];

    // Smooth fuller swell near root/mid, crisp wispy point at tip
    const wProfile = t < 0.16
      ? 0.78 + (t / 0.16) * 0.22
      : Math.pow(Math.max(0.012, 1.0 - (t - 0.16) / 0.84), 0.72);
    const dProfile = Math.pow(Math.max(0.015, 1.0 - t), 0.82);

    const w = widthBase * wProfile;
    const d = thickBase * dProfile;
    const twist = twistRad * t;
    const ct = Math.cos(twist), st = Math.sin(twist);

    for (let j = 0; j <= radialSegs; j++) {
      const u = j / radialSegs;
      const theta = u * Math.PI * 2;
      const lx = Math.cos(theta) * w;
      const ly = Math.sin(theta) * d;
      const rx = lx * ct - ly * st;
      const ry = lx * st + ly * ct;

      positions.push(
        pt.x + N.x * rx + B.x * ry,
        pt.y + N.y * rx + B.y * ry,
        pt.z + N.z * rx + B.z * ry
      );
      uvs.push(u, t);
    }
  }

  const stride = radialSegs + 1;
  for (let i = 0; i < tubularSegs; i++) {
    for (let j = 0; j < radialSegs; j++) {
      const a = i * stride + j;
      const b = (i + 1) * stride + j;
      const c = (i + 1) * stride + (j + 1);
      const d = i * stride + (j + 1);
      indices.push(a, b, d, b, c, d);
    }
  }

  const geo = new THREE.BufferGeometry();
  geo.setAttribute('position', new THREE.Float32BufferAttribute(positions, 3));
  geo.setAttribute('uv', new THREE.Float32BufferAttribute(uvs, 2));
  geo.setIndex(indices);
  geo.computeVertexNormals();
  return geo;
}

/**
 * Curved, camera-aligned anime hair blade: explicitly oriented along a chosen outward normal
 * so bangs drape smoothly flat over the forehead/cheeks instead of twisting awkwardly via Frenet frames!
 */
function buildOrientedHairLock(points, outwardHint, widthBase, thickBase, tubularSegs = 16) {
  const curve = new THREE.CatmullRomCurve3(points.map(p => new THREE.Vector3(p[0], p[1], p[2])));
  const hint = new THREE.Vector3(outwardHint[0], outwardHint[1], outwardHint[2]).normalize();
  const radialSegs = 8;
  const positions = [];
  const uvs = [];
  const indices = [];

  for (let i = 0; i <= tubularSegs; i++) {
    const t = i / tubularSegs;
    const pt = curve.getPointAt(t);
    const tang = curve.getTangentAt(t).normalize();
    let side = new THREE.Vector3().crossVectors(tang, hint);
    if (side.lengthSq() < 1e-5) side.set(1, 0, 0);
    side.normalize();
    const out = new THREE.Vector3().crossVectors(side, tang).normalize();

    const wProfile = t < 0.18
      ? 0.80 + (t / 0.18) * 0.20
      : Math.pow(Math.max(0.012, 1.0 - (t - 0.18) / 0.82), 0.70);
    const dProfile = Math.pow(Math.max(0.015, 1.0 - t), 0.78);

    const w = widthBase * wProfile;
    const d = thickBase * dProfile;

    for (let j = 0; j <= radialSegs; j++) {
      const u = j / radialSegs;
      const theta = u * Math.PI * 2;
      const sx = Math.cos(theta) * w;
      // Gently curved lens cross-section (slightly convex outward, flatter inside)
      const sy = Math.sin(theta) * d + (1.0 - Math.cos(theta) * Math.cos(theta)) * d * 0.25;
      positions.push(
        pt.x + side.x * sx + out.x * sy,
        pt.y + side.y * sx + out.y * sy,
        pt.z + side.z * sx + out.z * sy
      );
      uvs.push(u, t);
    }
  }

  const stride = radialSegs + 1;
  for (let i = 0; i < tubularSegs; i++) {
    for (let j = 0; j < radialSegs; j++) {
      const a = i * stride + j;
      const b = (i + 1) * stride + j;
      const c = (i + 1) * stride + (j + 1);
      const d = i * stride + (j + 1);
      indices.push(a, b, d, b, c, d);
    }
  }

  const geo = new THREE.BufferGeometry();
  geo.setAttribute('position', new THREE.Float32BufferAttribute(positions, 3));
  geo.setAttribute('uv', new THREE.Float32BufferAttribute(uvs, 2));
  geo.setIndex(indices);
  geo.computeVertexNormals();
  return geo;
}

function buildClothSheetGeometry(uSegs, vSegs, evalPoint, flipNormals = false) {
  const positions = [];
  const uvs = [];
  const indices = [];

  for (let iv = 0; iv <= vSegs; iv++) {
    const v = iv / vSegs;
    for (let iu = 0; iu <= uSegs; iu++) {
      const u = iu / uSegs;
      const p = evalPoint(u, v);
      positions.push(p[0], p[1], p[2]);
      uvs.push(u, 1.0 - v);
    }
  }

  const stride = uSegs + 1;
  for (let iv = 0; iv < vSegs; iv++) {
    for (let iu = 0; iu < uSegs; iu++) {
      const a = iv * stride + iu;
      const b = (iv + 1) * stride + iu;
      const c = (iv + 1) * stride + (iu + 1);
      const d = iv * stride + (iu + 1);
      if (!flipNormals) indices.push(a, b, d, b, c, d);
      else indices.push(a, d, b, b, d, c);
    }
  }

  const geo = new THREE.BufferGeometry();
  geo.setAttribute('position', new THREE.Float32BufferAttribute(positions, 3));
  geo.setAttribute('uv', new THREE.Float32BufferAttribute(uvs, 2));
  geo.setIndex(indices);
  geo.computeVertexNormals();
  return geo;
}

/**
 * Chibi head geometry matching bake_authentic_textures.py's exact inverse-spherical projection!
 */
function buildChibiHeadGeometry(rx = 0.295, ry = 0.268, rz = 0.255) {
  const geo = new THREE.SphereGeometry(1.0, 56, 40);
  geo.rotateY(-Math.PI / 2); // u=0.5 faces +Z

  const pos = geo.attributes.position;
  for (let i = 0; i < pos.count; i++) {
    let x = pos.getX(i);
    let y = pos.getY(i);
    let z = pos.getZ(i);

    const lowerT = Math.max(0, -y);
    const cheekSwell = 1.0 + 0.085 * Math.exp(-Math.pow((y + 0.28) / 0.26, 2));
    const chinPinch = 1.0 - 0.28 * Math.pow(lowerT, 2.0);
    x *= rx * cheekSwell * chinPinch;
    y *= ry * (y < 0 ? 0.96 : 1.03);

    // Gently flatten front face plane so anime eyes sit cleanly without bulbous ball distortion
    let zScale = rz;
    if (z > 0.15) {
      zScale *= 1.0 - 0.085 * Math.exp(-Math.pow((y + 0.12) / 0.38, 2));
    }
    z *= zScale;
    if (z > 0 && y < -0.52 * ry) {
      z -= 0.018 * Math.pow((-y / ry - 0.52) / 0.48, 2);
    }
    pos.setXYZ(i, x, y, z);
  }
  geo.computeVertexNormals();
  return geo;
}

/**
 * Rich, sculpted stylized Silver Dragon Head ornament (sweeping brow, roaring jaw, layered mane plumes).
 */
function buildDragonHeadOrnament(silverMat, goldMat, scale = 1.0) {
  const g = new THREE.Group();
  g.name = 'DragonOrnament';

  // Sculpted upper cranium & roaring snout
  const headLoft = buildTaperedLockGeometry([
    [0, 0.008, -0.068],
    [0, 0.018, 0.006],
    [0, 0.008, 0.066],
    [0, 0.000, 0.112],
  ], 0.052, 0.042, 10, 12);
  g.add(new THREE.Mesh(headLoft, silverMat));

  // Upturned dragon nose ridge
  const noseCrest = buildTaperedLockGeometry([
    [0, 0.030, 0.012],
    [0, 0.032, 0.068],
    [0, 0.044, 0.108],
  ], 0.016, 0.011, 6, 8);
  g.add(new THREE.Mesh(noseCrest, goldMat));

  // Expressive open lower jaw
  const jawLoft = buildTaperedLockGeometry([
    [0, -0.022, -0.012],
    [0, -0.034, 0.046],
    [0, -0.028, 0.092],
  ], 0.036, 0.015, 8, 8);
  g.add(new THREE.Mesh(jawLoft, silverMat));

  for (const s of [-1, 1]) {
    // Fierce flared brow ridge
    const brow = buildTaperedLockGeometry([
      [s * 0.016, 0.032, 0.058],
      [s * 0.048, 0.044, 0.020],
      [s * 0.068, 0.058, -0.032],
    ], 0.018, 0.012, 6, 8);
    g.add(new THREE.Mesh(brow, silverMat));

    const eye = new THREE.Mesh(new THREE.SphereGeometry(0.010, 8, 8), goldMat);
    eye.position.set(s * 0.038, 0.018, 0.048);
    g.add(eye);

    // Sweeping arched horns
    const horn = buildTaperedLockGeometry([
      [s * 0.028, 0.038, 0.004],
      [s * 0.066, 0.090, -0.036],
      [s * 0.088, 0.148, -0.072],
    ], 0.018, 0.013, 6, 10);
    g.add(new THREE.Mesh(horn, silverMat));

    // Dramatic flowing 4-plume carved silver mane fanning back like dir_S.png!
    for (let k = 0; k < 4; k++) {
      const mane = buildTaperedLockGeometry([
        [s * 0.042, 0.026 - k * 0.017, -0.006 - k * 0.010],
        [s * (0.092 + k * 0.012), 0.044 - k * 0.024, -0.052 - k * 0.014],
        [s * (0.132 + k * 0.010), 0.026 - k * 0.030, -0.102 - k * 0.012],
      ], 0.020, 0.009, 6, 8);
      g.add(new THREE.Mesh(mane, silverMat));
    }
  }

  g.scale.setScalar(scale);
  return g;
}

function buildSpearBladeGeometry(length = 0.48, halfW = 0.076, halfD = 0.024) {
  const verts = new Float32Array([
    0, 0, 0,
    halfW, length * 0.24, 0,
    0, length * 0.21, halfD,
    -halfW, length * 0.24, 0,
    0, length * 0.21, -halfD,
    0, length, 0,
  ]);
  const idx = [
    0, 2, 1,  0, 3, 2,  0, 4, 3,  0, 1, 4,
    1, 2, 5,  2, 3, 5,  3, 4, 5,  4, 1, 5,
  ];
  const geo = new THREE.BufferGeometry();
  geo.setAttribute('position', new THREE.BufferAttribute(verts, 3));
  geo.setIndex(idx);
  const faceted = geo.toNonIndexed();
  faceted.computeVertexNormals();
  return faceted;
}

function aimTwoBoneArm(shoulderPos, targetPos, polePos, L1, L2, upperArmGroup, forearmGroup) {
  const toTarget = new THREE.Vector3().subVectors(targetPos, shoulderPos);
  const maxDist = (L1 + L2) * 0.992;
  const minDist = Math.abs(L1 - L2) + 0.01;
  const d = THREE.MathUtils.clamp(toTarget.length(), minDist, maxDist);
  const dir = toTarget.clone().normalize();

  const cosA = THREE.MathUtils.clamp((L1 * L1 + d * d - L2 * L2) / (2 * L1 * d), -1, 1);
  const sinA = Math.sqrt(Math.max(0, 1 - cosA * cosA));

  const toPole = new THREE.Vector3().subVectors(polePos, shoulderPos);
  const bendDir = toPole.sub(dir.clone().multiplyScalar(toPole.dot(dir)));
  if (bendDir.lengthSq() < 1e-6) bendDir.set(0, -1, -1);
  bendDir.normalize();

  const elbowPos = shoulderPos.clone()
    .addScaledVector(dir, L1 * cosA)
    .addScaledVector(bendDir, L1 * sinA);

  const upperDir = new THREE.Vector3().subVectors(elbowPos, shoulderPos).normalize();
  const foreDir = new THREE.Vector3().subVectors(targetPos, elbowPos).normalize();

  const down = new THREE.Vector3(0, -1, 0);
  const qUpper = new THREE.Quaternion().setFromUnitVectors(down, upperDir);
  upperArmGroup.quaternion.copy(qUpper);

  const localForeDir = foreDir.clone().applyQuaternion(qUpper.clone().invert()).normalize();
  const qFore = new THREE.Quaternion().setFromUnitVectors(down, localForeDir);
  forearmGroup.quaternion.copy(qFore);
}

// -----------------------------------------------------------------------------
// 2. Main Model Factory: createZhaoYunModel({ bakedImages })
// -----------------------------------------------------------------------------

export function createZhaoYunModel(options = {}) {
  const root = new THREE.Group();
  root.name = 'ZhaoYun_Root';

  const imgs = options.bakedImages || {};
  const texOr = (key, fallbackHex, repeat = false) =>
    imgs[key] ? imageToCanvasTexture(imgs[key], true, repeat) : makeFallbackSolidTex(fallbackHex);

  const faceTex = texOr('tex_face', '#fde7db', false);
  const scaleTex = texOr('tex_scale_armor', '#ebe8f4', true);
  scaleTex.repeat.set(2.0, 2.0);
  const tabardTex = texOr('tex_tabard', '#3254c4', false);
  const capeOuterTex = texOr('tex_cape_outer', '#faf6f4', false);
  const capeInnerTex = texOr('tex_cape_inner', '#3254c4', false);
  const hairTex = texOr('tex_hair', '#4c3633', false);
  const ribbonTex = texOr('tex_ribbon', '#3254c4', false);
  const clothIvoryTex = texOr('tex_cloth_ivory', '#faf6f3', false);

  // Named materials so glb_to_unity_dae.py + ZhaoYun3DExperimentalBuilder.cs bind exact QdaoAnimeToon presets!
  const mat = (name, props) => {
    const m = new THREE.MeshStandardMaterial(props);
    m.name = name;
    return m;
  };

  const skinMat = mat('Mat_Skin', { color: 0xfde7db, roughness: 0.72, metalness: 0.0 });
  const faceMat = mat('Mat_Face', { map: faceTex, color: 0xffffff, roughness: 0.70, metalness: 0.0 });
  const hairMat = mat('Mat_Hair', { map: hairTex, color: 0xffffff, roughness: 0.62, metalness: 0.02 });
  const silverMat = mat('Mat_SilverArmor', { color: 0xf0eef6, roughness: 0.36, metalness: 0.42 });
  const scaleArmorMat = mat('Mat_ScaleArmor', {
    map: scaleTex,
    color: 0xffffff,
    roughness: 0.44,
    metalness: 0.28,
    side: THREE.DoubleSide,
  });
  // Soft champagne antique gold (NOT glaring plastic yellow!)
  const goldMat = mat('Mat_ChampagneGold', { color: 0xe2c788, roughness: 0.34, metalness: 0.48 });
  const royalBlueMat = mat('Mat_RoyalBlue', { color: 0x3358cc, roughness: 0.72, metalness: 0.02, side: THREE.DoubleSide });
  const tabardMat = mat('Mat_Tabard', { map: tabardTex, color: 0xffffff, roughness: 0.68, metalness: 0.04, side: THREE.DoubleSide });
  const ivoryClothMat = mat('Mat_IvoryCloth', { map: clothIvoryTex, color: 0xffffff, roughness: 0.74, metalness: 0.0, side: THREE.DoubleSide });
  const capeOuterMat = mat('Mat_CapeOuter', { map: capeOuterTex, color: 0xffffff, roughness: 0.72, metalness: 0.02, side: THREE.FrontSide });
  const capeInnerMat = mat('Mat_CapeInner', { map: capeInnerTex, color: 0xffffff, roughness: 0.72, metalness: 0.02, side: THREE.FrontSide });
  const ribbonMat = mat('Mat_Ribbon', { map: ribbonTex, color: 0xffffff, roughness: 0.66, metalness: 0.02, side: THREE.DoubleSide });
  const crimsonMat = mat('Mat_CrimsonTassel', { color: 0xd8322c, roughness: 0.56, metalness: 0.02 });
  const spearShaftMat = mat('Mat_SpearShaft', { color: 0x5c667e, roughness: 0.36, metalness: 0.55 });
  const spearBladeMat = mat('Mat_SpearBlade', { color: 0xf4f6fc, roughness: 0.22, metalness: 0.65 });
  const sapphireMat = mat('Mat_SapphireGem', {
    color: 0x2b6ff0, emissive: 0x163c9e, emissiveIntensity: 0.55, roughness: 0.16, metalness: 0.12
  });
  const bootSoleMat = mat('Mat_BootSole', { color: 0x524c58, roughness: 0.80, metalness: 0.02 });

  // ===========================================================================
  // HIERARCHICAL RIG JOINTS (all 30 names preserved 1:1 for Unity animation!)
  // ===========================================================================
  const joints = {};
  const addJoint = (name, parent, x, y, z) => {
    const j = new THREE.Group();
    j.name = name;
    j.position.set(x, y, z);
    parent.add(j);
    joints[name] = j;
    return j;
  };

  // Classic cute 2.2-head chibi hero proportion matching dir_S.png (shows puffy trousers + winged boots cleanly!)
  const hips = addJoint('Hips', root, 0, 0.56, 0);
  const spine = addJoint('Spine', hips, 0, 0.08, 0);
  const chest = addJoint('Chest', spine, 0, 0.16, 0);
  const neck = addJoint('Neck', chest, 0, 0.145, 0);
  const head = addJoint('Head', neck, 0, 0.23, 0.012);

  // ===========================================================================
  // A. AUTHENTIC CHIBI HEAD, LUSH FLUFFY M-PART BANGS, LONG SIDEBURNS & SWEEPING PONYTAIL
  // ===========================================================================
  const headMesh = new THREE.Mesh(buildChibiHeadGeometry(0.295, 0.268, 0.255), faceMat);
  headMesh.name = 'HeadMesh';
  headMesh.castShadow = true;
  head.add(headMesh);

  const neckMesh = new THREE.Mesh(new THREE.CylinderGeometry(0.068, 0.084, 0.11, 16), skinMat);
  neckMesh.position.set(0, 0.02, 0);
  neck.add(neckMesh);

  for (const s of [-1, 1]) {
    const ear = new THREE.Mesh(new THREE.SphereGeometry(0.052, 14, 12), skinMat);
    ear.scale.set(0.48, 0.96, 0.68);
    ear.position.set(s * 0.282, -0.055, -0.012);
    ear.rotation.z = -s * 0.18;
    head.add(ear);
  }

  const scalpGroup = new THREE.Group();
  scalpGroup.name = 'HairBase';
  head.add(scalpGroup);

  // Full voluminous warm-chestnut hair dome tucked slightly back so sculpted M-part bangs frame forehead cleanly!
  const scalpCap = new THREE.Mesh(
    new THREE.SphereGeometry(0.312, 42, 32, 0, Math.PI * 2, 0, Math.PI * 0.56),
    hairMat
  );
  scalpCap.scale.set(1.06, 1.04, 1.04);
  scalpCap.position.set(0, 0.018, -0.040);
  scalpCap.rotation.x = -0.46;
  scalpGroup.add(scalpCap);

  // Soft layered ribbon-blade anime bangs curving in authentic M-part silhouette framing brows cleanly!
  const orientedBangs = [
    // Lush arched M-part curtain bangs draping down to kiss the upper eyebrow arch (matching dir_S_face_grid.png!)
    { pts: [[0.008, 0.265, 0.165], [0.068, 0.205, 0.258], [0.128, 0.118, 0.254], [0.162, 0.055, 0.228]], out: [0.30, 0.30, 1], w: 0.072, d: 0.024 },
    { pts: [[-0.008, 0.265, 0.165], [-0.068, 0.205, 0.258], [-0.128, 0.118, 0.254], [-0.162, 0.055, 0.228]], out: [-0.30, 0.30, 1], w: 0.072, d: 0.024 },
    // Secondary fuller mid-forehead swept bangs hugging outer brow arch
    { pts: [[0.045, 0.268, 0.142], [0.132, 0.198, 0.236], [0.208, 0.105, 0.215], [0.248, 0.022, 0.175]], out: [0.55, 0.25, 0.80], w: 0.076, d: 0.025 },
    { pts: [[-0.045, 0.268, 0.142], [-0.132, 0.198, 0.236], [-0.208, 0.105, 0.215], [-0.248, 0.022, 0.175]], out: [-0.55, 0.25, 0.80], w: 0.076, d: 0.025 },
    // Delicate thin central wispy curls dipping gracefully toward mid-forehead inside the M-part!
    { pts: [[0.042, 0.248, 0.200], [0.054, 0.168, 0.260], [0.018, 0.102, 0.262]], out: [0.1, 0.25, 1], w: 0.026, d: 0.011 },
    { pts: [[-0.042, 0.248, 0.200], [-0.054, 0.168, 0.260], [-0.018, 0.102, 0.262]], out: [-0.1, 0.25, 1], w: 0.026, d: 0.011 },
    // Fluffy swept outer temple locks framing outer eye corners
    { pts: [[0.102, 0.252, 0.108], [0.225, 0.168, 0.190], [0.302, 0.065, 0.155], [0.342, -0.008, 0.102]], out: [0.8, 0.2, 0.5], w: 0.070, d: 0.024 },
    { pts: [[-0.102, 0.252, 0.108], [-0.225, 0.168, 0.190], [-0.302, 0.065, 0.155], [-0.342, -0.008, 0.102]], out: [-0.8, 0.2, 0.5], w: 0.070, d: 0.024 },
    // Outer lively upward-curled anime hair tufts (wide charming 2D silhouette!)
    { pts: [[0.155, 0.215, 0.050], [0.288, 0.130, 0.102], [0.368, 0.052, 0.072], [0.408, 0.078, 0.028]], out: [1, 0.2, 0.2], w: 0.056, d: 0.020 },
    { pts: [[-0.155, 0.215, 0.050], [-0.288, 0.130, 0.102], [-0.368, 0.052, 0.072], [-0.408, 0.078, 0.028]], out: [-1, 0.2, 0.2], w: 0.056, d: 0.020 },
    // LONG soft cheek-framing sideburns (鬓角) draping past ears to chin/shoulders!
    { pts: [[0.218, 0.150, 0.025], [0.308, 0.032, 0.072], [0.298, -0.092, 0.075], [0.248, -0.198, 0.058]], out: [0.95, 0, 0.3], w: 0.056, d: 0.021 },
    { pts: [[-0.218, 0.150, 0.025], [-0.308, 0.032, 0.072], [-0.298, -0.092, 0.075], [-0.248, -0.198, 0.058]], out: [-0.95, 0, 0.3], w: 0.056, d: 0.021 },
    // Secondary wispy inner-cheek sideburn locks behind ears
    { pts: [[0.238, 0.082, -0.045], [0.318, -0.042, -0.025], [0.290, -0.172, -0.010], [0.232, -0.240, 0.010]], out: [1, -0.1, -0.1], w: 0.050, d: 0.018 },
    { pts: [[-0.238, 0.082, -0.045], [-0.318, -0.042, -0.025], [-0.290, -0.172, -0.010], [-0.232, -0.240, 0.010]], out: [-1, -0.1, -0.1], w: 0.050, d: 0.018 },
    // Lush crown top-volume hair waves framing crown diadem cleanly
    { pts: [[0.030, 0.298, 0.055], [0.145, 0.276, 0.145], [0.252, 0.202, 0.150]], out: [0.35, 0.85, 0.35], w: 0.076, d: 0.026 },
    { pts: [[-0.030, 0.298, 0.055], [-0.145, 0.276, 0.145], [-0.252, 0.202, 0.150]], out: [-0.35, 0.85, 0.35], w: 0.076, d: 0.026 },
    // Rear nape tapered hair layers
    { pts: [[0.14, 0.02, -0.25], [0.165, -0.115, -0.268], [0.115, -0.225, -0.215]], out: [0.4, 0, -0.9], w: 0.068, d: 0.024 },
    { pts: [[-0.14, 0.02, -0.25], [-0.165, -0.115, -0.268], [-0.115, -0.225, -0.215]], out: [-0.4, 0, -0.9], w: 0.068, d: 0.024 },
    { pts: [[0.0, 0.03, -0.275], [0.0, -0.120, -0.292], [0.0, -0.235, -0.235]], out: [0, 0, -1], w: 0.078, d: 0.026 },
  ];
  for (const spec of orientedBangs) {
    const mesh = new THREE.Mesh(buildOrientedHairLock(spec.pts, spec.out, spec.w, spec.d, 16), hairMat);
    mesh.castShadow = true;
    scalpGroup.add(mesh);
  }

  // Sweeping Dramatic High Ponytail (sweeps WIDE & GRACEFULLY to back-left -X like dir_S.png, NOT straight up!)
  const ponytailRoot = addJoint('PonytailRoot', head, -0.04, 0.255, -0.12);

  const tieCushion = new THREE.Mesh(new THREE.SphereGeometry(0.115, 18, 14), hairMat);
  tieCushion.scale.set(1.20, 1.02, 1.15);
  tieCushion.position.set(-0.075, 0.065, -0.060);
  ponytailRoot.add(tieCushion);

  // Prominent Royal-Blue Silk Bow at ponytail base
  const bowKnot = new THREE.Mesh(new THREE.SphereGeometry(0.062, 14, 12), royalBlueMat);
  bowKnot.scale.set(1.25, 0.85, 0.82);
  bowKnot.position.set(-0.105, 0.048, -0.015);
  ponytailRoot.add(bowKnot);
  for (const s of [-1, 1]) {
    const bowWing = new THREE.Mesh(buildClothSheetGeometry(6, 10, (u, v) => {
      const w = 0.052 * Math.sin(v * Math.PI);
      const x = -0.105 + s * (0.02 + v * 0.115);
      const y = 0.062 + Math.sin(v * Math.PI) * 0.045 + (u - 0.5) * w * 1.4;
      const z = -0.010 - v * 0.045 + (u - 0.5) * w * 0.5;
      return [x, y, z];
    }), royalBlueMat);
    ponytailRoot.add(bowWing);
  }

  // 16 Wide Wind-Swept Ribbon-Blade Ponytail Waves (matching dir_S.png & dir_N.png dynamic cascade!)
  const ponyWaves = [
    [[0, 0.06, -0.02], [-0.18, 0.24, -0.10], [-0.42, 0.16, -0.18], [-0.66, -0.04, -0.18], [-0.82, -0.02, -0.12]],
    [[0.02, 0.07, -0.04], [-0.14, 0.27, -0.15], [-0.36, 0.22, -0.25], [-0.58, 0.04, -0.28], [-0.74, 0.02, -0.22]],
    [[-0.02, 0.05, 0.00], [-0.22, 0.17, -0.08], [-0.46, 0.05, -0.12], [-0.68, -0.10, -0.10], [-0.84, -0.08, -0.04]],
    [[0, 0.04, -0.05], [-0.19, 0.14, -0.18], [-0.41, -0.02, -0.24], [-0.62, -0.16, -0.20], [-0.75, -0.18, -0.12]],
    [[0.03, 0.05, -0.06], [-0.10, 0.20, -0.22], [-0.28, 0.10, -0.32], [-0.48, -0.06, -0.34], [-0.64, -0.12, -0.28]],
    [[-0.04, 0.03, -0.02], [-0.24, 0.08, -0.12], [-0.48, -0.08, -0.15], [-0.66, -0.20, -0.10], [-0.76, -0.24, -0.03]],
    [[0, 0.08, -0.02], [-0.16, 0.29, -0.06], [-0.36, 0.24, -0.12], [-0.58, 0.12, -0.12]],
    [[0.02, 0.06, -0.05], [-0.17, 0.21, -0.20], [-0.38, 0.12, -0.28], [-0.60, 0.00, -0.30]],
    [[-0.02, 0.02, -0.04], [-0.18, 0.04, -0.16], [-0.36, -0.12, -0.22], [-0.55, -0.24, -0.18]],
    [[0.02, 0.02, -0.06], [-0.10, 0.08, -0.23], [-0.26, -0.08, -0.32], [-0.44, -0.20, -0.30]],
    [[-0.05, 0.07, -0.01], [-0.26, 0.20, -0.06], [-0.50, 0.10, -0.08], [-0.72, 0.04, -0.05]],
    [[0.01, 0.05, -0.06], [-0.20, 0.11, -0.23], [-0.42, 0.00, -0.30], [-0.64, -0.10, -0.26]],
    [[-0.03, 0.06, -0.03], [-0.22, 0.25, -0.14], [-0.48, 0.18, -0.20], [-0.70, 0.08, -0.16]],
    [[0.0, 0.03, -0.03], [-0.25, 0.12, -0.09], [-0.52, -0.02, -0.11], [-0.76, -0.06, -0.06]],
  ];
  for (let i = 0; i < ponyWaves.length; i++) {
    const w = i < 4 ? 0.092 : i < 9 ? 0.074 : 0.058;
    const d = w * 0.34; // sleek layered ribbon-blade waves (NOT stiff tubes!)
    const mesh = new THREE.Mesh(buildOrientedHairLock(ponyWaves[i], [0, 0.65, 0.75], w, d, 18), hairMat);
    mesh.castShadow = true;
    ponytailRoot.add(mesh);
  }

  // Twin Long Dramatic Blue-and-White Cloud-Gold Hair Ribbons sweeping gracefully left
  const ribbonRoot = addJoint('HairRibbonRoot', ponytailRoot, -0.11, 0.03, -0.01);
  const rib1 = new THREE.Mesh(buildClothSheetGeometry(8, 24, (u, v) => {
    const halfW = 0.054 + 0.032 * Math.sin(v * Math.PI);
    const x = -0.04 - v * 0.58 - Math.sin(v * 3.8) * 0.075;
    const y = -0.02 - v * 0.66 + Math.sin(v * 3.0) * 0.055;
    const z = -0.01 - v * 0.14 + Math.cos(v * 3.5) * 0.045;
    return [x + (u - 0.5) * halfW * 1.15, y, z + (u - 0.5) * halfW * 1.25];
  }), ribbonMat);
  ribbonRoot.add(rib1);

  const rib2 = new THREE.Mesh(buildClothSheetGeometry(8, 22, (u, v) => {
    const halfW = 0.046 + 0.024 * Math.sin(v * Math.PI);
    const x = -0.02 - v * 0.64 - Math.cos(v * 3.2) * 0.055;
    const y = -0.03 - v * 0.48 - Math.sin(v * 2.8) * 0.040;
    const z = -0.04 - v * 0.22 - Math.sin(v * 3.0) * 0.045;
    return [x + (u - 0.5) * halfW, y + (u - 0.5) * halfW * 0.55, z + (u - 0.5) * halfW];
  }), ivoryClothMat);
  ribbonRoot.add(rib2);

  // Ornate Silver Dragon Crown Diadem hugging forehead hairline cleanly
  const crownGroup = new THREE.Group();
  crownGroup.name = 'DragonCrown';
  crownGroup.position.set(0, 0.210, 0.055);
  head.add(crownGroup);

  for (const s of [-1, 1]) {
    const wing = buildTaperedLockGeometry([
      [0, 0.008, 0.218],
      [s * 0.098, 0.040, 0.195],
      [s * 0.190, 0.018, 0.128],
      [s * 0.258, -0.038, 0.015],
    ], 0.032, 0.016, 8, 14);
    crownGroup.add(new THREE.Mesh(wing, silverMat));

    const goldFiligree = buildTaperedLockGeometry([
      [0, -0.010, 0.222],
      [s * 0.094, 0.016, 0.200],
      [s * 0.182, -0.002, 0.134],
      [s * 0.246, -0.048, 0.025],
    ], 0.009, 0.007, 6, 12);
    crownGroup.add(new THREE.Mesh(goldFiligree, goldMat));

    const sideFin = buildTaperedLockGeometry([
      [s * 0.105, 0.038, 0.182],
      [s * 0.178, 0.092, 0.140],
      [s * 0.215, 0.145, 0.092],
    ], 0.020, 0.010, 6, 10);
    crownGroup.add(new THREE.Mesh(sideFin, silverMat));
  }

  // Central sapphire cabochon in sleek thin gold bezel
  const gemBezel = new THREE.Mesh(new THREE.TorusGeometry(0.031, 0.006, 8, 18), goldMat);
  gemBezel.position.set(0, 0.008, 0.228);
  gemBezel.scale.set(0.84, 1.20, 1.0);
  crownGroup.add(gemBezel);
  const sapphire = new THREE.Mesh(new THREE.SphereGeometry(0.029, 14, 12), sapphireMat);
  sapphire.position.set(0, 0.008, 0.229);
  sapphire.scale.set(0.80, 1.14, 0.55);
  crownGroup.add(sapphire);

  const crownDragon = buildDragonHeadOrnament(silverMat, goldMat, 1.24);
  crownDragon.position.set(0, 0.092, 0.165);
  crownDragon.rotation.x = -0.14;
  crownGroup.add(crownDragon);

  for (const s of [-1, 1]) {
    const antler = new THREE.Mesh(buildTaperedLockGeometry([
      [s * 0.052, 0.088, 0.150],
      [s * 0.118, 0.195, 0.105],
      [s * 0.092, 0.285, 0.058],
    ], 0.021, 0.014, 6, 12), silverMat);
    crownGroup.add(antler);
  }

  // Paired Silver Winged Ear/Temple Guards
  for (const s of [-1, 1]) {
    const eg = new THREE.Group();
    eg.name = s > 0 ? 'EarGuard_L' : 'EarGuard_R';
    eg.position.set(s * 0.292, 0.012, 0.015);
    const wingUpper = new THREE.Mesh(buildTaperedLockGeometry([
      [0, -0.075, -0.016],
      [s * 0.028, 0.032, -0.006],
      [s * 0.020, 0.150, -0.038],
    ], 0.034, 0.014, 6, 10), silverMat);
    const wingFlare = new THREE.Mesh(buildTaperedLockGeometry([
      [0, -0.022, -0.016],
      [s * 0.042, 0.016, -0.056],
      [s * 0.054, 0.068, -0.108],
    ], 0.026, 0.010, 6, 8), silverMat);
    eg.add(wingUpper, wingFlare);
    head.add(eg);
  }

  // ===========================================================================
  // B. TORSO: HANFU CROSSED COLLAR, WATERCOLOR SCALE CUIRASS, FILIGREE YOKE & BIG DRAGON PAULDRONS
  // ===========================================================================
  const collar = new THREE.Mesh(new THREE.CylinderGeometry(0.118, 0.148, 0.095, 22), royalBlueMat);
  collar.position.set(0, 0.125, 0);
  chest.add(collar);

  // Authentic crossed Hanfu white silk collar lapels (V-front)
  for (const s of [-1, 1]) {
    const lapel = new THREE.Mesh(buildTaperedLockGeometry([
      [s * 0.110, 0.155, 0.040],
      [s * 0.055, 0.115, 0.130],
      [-s * 0.015, 0.072, 0.152],
    ], 0.020, 0.010, 6, 10), ivoryClothMat);
    chest.add(lapel);
  }

  const cuirassPts = [
    new THREE.Vector2(0.130, -0.20),
    new THREE.Vector2(0.152, -0.09),
    new THREE.Vector2(0.190, 0.02),
    new THREE.Vector2(0.198, 0.10),
    new THREE.Vector2(0.142, 0.148),
  ];
  const cuirassMesh = new THREE.Mesh(new THREE.LatheGeometry(cuirassPts, 30), scaleArmorMat);
  cuirassMesh.scale.set(1.08, 1.0, 0.86);
  cuirassMesh.castShadow = true;
  chest.add(cuirassMesh);

  // Sculpted V-shaped silver chest filigree yoke (replaces ugly octahedron soap bar!)
  for (const s of [-1, 1]) {
    const yokeArm = new THREE.Mesh(buildTaperedLockGeometry([
      [0, 0.032, 0.172],
      [s * 0.075, 0.082, 0.158],
      [s * 0.158, 0.120, 0.095],
      [s * 0.198, 0.105, 0.008],
    ], 0.026, 0.012, 8, 12), silverMat);
    chest.add(yokeArm);

    const yokeGold = new THREE.Mesh(buildTaperedLockGeometry([
      [0, 0.018, 0.175],
      [s * 0.078, 0.068, 0.162],
      [s * 0.158, 0.106, 0.100],
    ], 0.008, 0.006, 6, 10), goldMat);
    chest.add(yokeGold);
  }
  // Delicate diamond silver filigree brooch at V-center
  const chestCrest = new THREE.Mesh(buildTaperedLockGeometry([
    [0, 0.105, 0.168],
    [0, 0.055, 0.180],
    [0, -0.005, 0.168],
  ], 0.028, 0.011, 6, 8), silverMat);
  chest.add(chestCrest);

  // Vibrant Royal-Blue Waist Sash + Sleek Engraved Band + Sculpted Silver Dragon Buckle + Twin Blue Tassels
  const waistBelt = new THREE.Mesh(new THREE.CylinderGeometry(0.162, 0.172, 0.082, 26), royalBlueMat);
  waistBelt.scale.set(1.10, 1.0, 0.88);
  waistBelt.position.set(0, 0.055, 0);
  hips.add(waistBelt);

  const beltBand = new THREE.Mesh(new THREE.CylinderGeometry(0.167, 0.171, 0.024, 26), goldMat);
  beltBand.scale.set(1.10, 1.0, 0.89);
  beltBand.position.set(0, 0.056, 0);
  hips.add(beltBand);

  const waistBuckle = buildDragonHeadOrnament(silverMat, goldMat, 0.96);
  waistBuckle.position.set(0, 0.054, 0.158);
  hips.add(waistBuckle);

  for (const s of [-1, 1]) {
    const cord = new THREE.Mesh(new THREE.CylinderGeometry(0.008, 0.008, 0.065, 8), goldMat);
    cord.position.set(s * 0.095, 0.012, 0.156);
    hips.add(cord);
    const tassel = new THREE.Mesh(new THREE.ConeGeometry(0.028, 0.105, 10), royalBlueMat);
    tassel.position.set(s * 0.102, -0.058, 0.158);
    hips.add(tassel);
  }

  // BOLD SCULPTED SILVER DRAGON-HEAD PAULDRONS (zero thick yellow donut rings!)
  for (const s of [-1, 1]) {
    const pg = new THREE.Group();
    pg.name = s > 0 ? 'Pauldron_L' : 'Pauldron_R';
    pg.position.set(s * 0.228, 0.098, 0.010);

    // Tier-1 sculpted scale shoulder dome
    const dome = new THREE.Mesh(
      new THREE.SphereGeometry(0.146, 20, 16, 0, Math.PI * 2, 0, Math.PI * 0.56),
      scaleArmorMat
    );
    dome.scale.set(1.24, 0.82, 1.12);
    dome.rotation.z = -s * 0.36;
    dome.castShadow = true;
    pg.add(dome);

    // Tier-2 flared outer silver-scale shoulder skirt
    const flange = new THREE.Mesh(buildClothSheetGeometry(10, 6, (u, v) => {
      const ang = (u - 0.5) * Math.PI * 1.18 + (s > 0 ? Math.PI * 0.5 : -Math.PI * 0.5);
      const r = 0.135 + v * 0.065;
      const y = -0.018 - v * 0.072;
      return [Math.sin(ang) * r, y, Math.cos(ang) * r * 0.96];
    }), scaleArmorMat);
    flange.rotation.z = -s * 0.24;
    pg.add(flange);

    // Sleek contoured thin champagne-gold trim along lower pauldron rim
    const trim = new THREE.Mesh(buildTaperedLockGeometry([
      [s * 0.02, -0.068, 0.155],
      [s * 0.155, -0.088, 0.095],
      [s * 0.185, -0.095, -0.010],
      [s * 0.135, -0.080, -0.125],
    ], 0.012, 0.008, 6, 12), goldMat);
    pg.add(trim);

    // Proud iconic silver dragon head crest resting atop the shoulder!
    const pDragon = buildDragonHeadOrnament(silverMat, goldMat, 1.24);
    pDragon.position.set(s * 0.028, 0.074, 0.048);
    pDragon.rotation.y = s * 0.45;
    pDragon.rotation.x = 0.06;
    pg.add(pDragon);

    chest.add(pg);
  }

  // ===========================================================================
  // C. WIDE 4-LAYER A-LINE BATTLE SKIRT (Authentic Dragon Tabard + Flared Scale Tassets + Blue & Ivory Skirts!)
  // ===========================================================================
  const frontTabard = addJoint('FrontTabard', hips, 0, 0.02, 0.162);
  const tabardMesh = new THREE.Mesh(buildClothSheetGeometry(8, 16, (u, v) => {
    const w = 0.142 + v * 0.065;
    const x = (u - 0.5) * w;
    const y = -v * 0.32;
    const z = Math.sin(v * Math.PI * 0.6) * 0.048 + v * 0.052;
    return [x, y, z];
  }), tabardMat);
  tabardMesh.castShadow = true;
  frontTabard.add(tabardMesh);

  // Wide regal flared A-line tassets + double-layer blue & ivory battle skirts (revealing puffy pants & winged boots!)
  const tassetConfigs = [
    { name: 'Tasset_L', yaw: Math.PI * 0.32, x: 0.165, z: 0.065 },
    { name: 'Tasset_R', yaw: -Math.PI * 0.32, x: -0.165, z: 0.065 },
    { name: 'Tasset_SideL', yaw: Math.PI * 0.58, x: 0.175, z: -0.032 },
    { name: 'Tasset_SideR', yaw: -Math.PI * 0.58, x: -0.175, z: -0.032 },
    { name: 'Tasset_BackL', yaw: Math.PI * 0.84, x: 0.112, z: -0.120 },
    { name: 'Tasset_BackR', yaw: -Math.PI * 0.84, x: -0.112, z: -0.120 },
  ];
  for (const tc of tassetConfigs) {
    const tg = addJoint(tc.name, hips, tc.x, 0.025, tc.z);
    tg.rotation.y = tc.yaw;

    // Layer 1: Wide flared pearl-silver scale armor plate with arched edge
    const plate = new THREE.Mesh(buildClothSheetGeometry(8, 10, (u, v) => {
      const w = 0.17 + v * 0.15;
      const arch = Math.cos((u - 0.5) * Math.PI) * 0.034;
      const tipDrop = Math.cos((u - 0.5) * Math.PI) * 0.036 * v;
      return [(u - 0.5) * w, -v * 0.215 - tipDrop, arch + 0.025 + v * 0.145];
    }), scaleArmorMat);
    plate.castShadow = true;
    tg.add(plate);

    // Sleek contoured champagne-gold edge hem
    const hemTrim = new THREE.Mesh(buildTaperedLockGeometry([
      [-0.155, -0.215, 0.168],
      [0, -0.252, 0.204],
      [0.155, -0.215, 0.168],
    ], 0.010, 0.007, 6, 10), goldMat);
    tg.add(hemTrim);

    // Layer 2: Wide vibrant watercolor royal-blue battle skirt fanning cleanly outward
    const blueSkirt = new THREE.Mesh(buildClothSheetGeometry(8, 10, (u, v) => {
      const w = 0.19 + v * 0.22;
      const arch = Math.cos((u - 0.5) * Math.PI) * 0.034;
      const wave = Math.sin(u * Math.PI * 2.0) * 0.016 * v;
      return [(u - 0.5) * w, -0.03 - v * 0.265, arch + 0.004 + v * 0.190 + wave];
    }), capeInnerMat);
    tg.add(blueSkirt);

    // Layer 3: Flowing cloud-damask ivory silk inner under-skirt peeking below blue hem!
    const whiteSkirt = new THREE.Mesh(buildClothSheetGeometry(8, 10, (u, v) => {
      const w = 0.18 + v * 0.24;
      const arch = Math.cos((u - 0.5) * Math.PI) * 0.030;
      const wave = Math.cos(u * Math.PI * 2.0) * 0.018 * v;
      return [(u - 0.5) * w, -0.06 - v * 0.275, arch - 0.014 + v * 0.215 + wave];
    }), ivoryClothMat);
    tg.add(whiteSkirt);
  }

  // ===========================================================================
  // D. BILLOWING DOUBLE-SIDED DRAGON CAPE (Authentic dir_N Silver Dragon Outer + Royal-Blue Cloud Inner!)
  // ===========================================================================
  const capeRoot = addJoint('CapeRoot', chest, 0, 0.118, -0.150);

  const evalCapeOuter = (u, v) => {
    const span = 0.30 + v * 1.04;
    const sweepLeft = -Math.pow(v, 1.12) * 0.64;
    const lobeWave = Math.sin(u * Math.PI * 3.0 - v * 2.2) * (0.016 + v * 0.088);
    const hemCurl = Math.sin(u * Math.PI * 2.0) * Math.pow(v, 1.9) * 0.072;
    const shoulderArch = (1.0 - v) * (1.0 - Math.pow((u - 0.5) * 2.0, 2)) * 0.026;
    const x = (u - 0.5) * span + sweepLeft;
    const y = -v * 0.76 + hemCurl + Math.pow(v, 1.7) * 0.09 * (1 - u);
    const z = -0.015 - shoulderArch - v * 0.34 - Math.pow(v, 1.4) * 0.18 + lobeWave;
    return [x, y, z];
  };
  const evalCapeInner = (u, v) => {
    const p = evalCapeOuter(u, v);
    return [p[0] + 0.004, p[1] - 0.002, p[2] + 0.016];
  };

  const capeOuterMesh = new THREE.Mesh(buildClothSheetGeometry(24, 24, evalCapeOuter, true), capeOuterMat);
  capeOuterMesh.name = 'CapeOuterWhite';
  capeOuterMesh.castShadow = true;
  capeRoot.add(capeOuterMesh);

  const capeInnerMesh = new THREE.Mesh(buildClothSheetGeometry(24, 24, evalCapeInner, false), capeInnerMat);
  capeInnerMesh.name = 'CapeInnerBlue';
  capeRoot.add(capeInnerMesh);

  // ===========================================================================
  // E. ARTICULATED LEGS, PUFFY IVORY LANTERN TROUSERS & WINGED SILVER-BLUE GREAVE BOOTS
  // ===========================================================================
  for (const s of [-1, 1]) {
    const tag = s > 0 ? 'L' : 'R';
    const hipJ = addJoint(`Hip${tag}`, hips, s * 0.145, -0.04, 0);
    hipJ.rotation.z = s * 0.07;

    // Puffy draped ivory silk lantern trousers peeking beneath skirt above boots
    const pantPts = [
      new THREE.Vector2(0.064, -0.265),
      new THREE.Vector2(0.122, -0.205),
      new THREE.Vector2(0.114, -0.145),
      new THREE.Vector2(0.080, -0.070),
      new THREE.Vector2(0.074, 0.0),
    ];
    const pant = new THREE.Mesh(new THREE.LatheGeometry(pantPts, 18), ivoryClothMat);
    pant.castShadow = true;
    hipJ.add(pant);

    const kneeJ = addJoint(`Knee${tag}`, hipJ, 0, -0.25, 0);
    kneeJ.rotation.z = -s * 0.04;

    const bootShaft = new THREE.Mesh(new THREE.CylinderGeometry(0.076, 0.064, 0.22, 16), royalBlueMat);
    bootShaft.position.set(0, -0.11, 0);
    kneeJ.add(bootShaft);

    // Sculpted flared silver winged shin-greave (flipNormals=true so outward +Z faces camera cleanly!)
    const greaveSheet = new THREE.Mesh(buildClothSheetGeometry(10, 8, (u, v) => {
      const ang = (u - 0.5) * Math.PI * 1.15;
      const kneePeak = (1.0 - v) * Math.cos((u - 0.5) * Math.PI) * 0.056;
      const r = THREE.MathUtils.lerp(0.089, 0.072, v);
      const y = 0.008 + kneePeak - v * 0.22;
      return [Math.sin(ang) * r, y, Math.cos(ang) * r + 0.006];
    }, true), silverMat);
    kneeJ.add(greaveSheet);

    // Delicate thin gold top boot cuff rim
    const cuffRim = new THREE.Mesh(buildTaperedLockGeometry([
      [-0.078, -0.004, 0.015],
      [0, 0.048, 0.095],
      [0.078, -0.004, 0.015],
    ], 0.009, 0.006, 6, 10), goldMat);
    kneeJ.add(cuffRim);

    const footJ = addJoint(`Foot${tag}`, kneeJ, 0, -0.22, 0.015);
    footJ.rotation.y = s * 0.16;

    const footBody = new THREE.Mesh(new THREE.SphereGeometry(0.076, 16, 12), royalBlueMat);
    footBody.scale.set(0.98, 0.68, 1.56);
    footBody.position.set(0, -0.016, 0.036);
    footJ.add(footBody);

    const toeCap = new THREE.Mesh(new THREE.SphereGeometry(0.065, 14, 10), silverMat);
    toeCap.scale.set(0.95, 0.64, 0.96);
    toeCap.position.set(0, -0.020, 0.084);
    footJ.add(toeCap);

    const sole = new THREE.Mesh(new THREE.CylinderGeometry(0.068, 0.073, 0.024, 16), bootSoleMat);
    sole.scale.set(1.0, 1.0, 1.60);
    sole.position.set(0, -0.046, 0.036);
    footJ.add(sole);
  }

  // ===========================================================================
  // F. ARTICULATED ARMS WITH 2-BONE IK GRIPPING THE SILVER DRAGON SPEAR (ZERO UGLY DONUT RINGS!)
  // ===========================================================================
  const L1 = 0.165;
  const L2 = 0.155;

  const shoulderL = addJoint('ShoulderL', chest, 0.222, 0.050, 0.022);
  const upperArmL = addJoint('UpperArmL', shoulderL, 0, 0, 0);
  const forearmL = addJoint('ForearmL', upperArmL, 0, -L1, 0);
  const handL = addJoint('HandL', forearmL, 0, -L2, 0);

  const shoulderR = addJoint('ShoulderR', chest, -0.222, 0.050, 0.022);
  const upperArmR = addJoint('UpperArmR', shoulderR, 0, 0, 0);
  const forearmR = addJoint('ForearmR', upperArmR, 0, -L1, 0);
  const handR = addJoint('HandR', forearmR, 0, -L2, 0);

  for (const [ua, fa, ha, s] of [[upperArmL, forearmL, handL, 1], [upperArmR, forearmR, handR, -1]]) {
    // Tapered puffy silk sleeve (lathe contour, NOT a uniform balloon!)
    const sleevePts = [
      new THREE.Vector2(0.054, -L1),
      new THREE.Vector2(0.094, -L1 * 0.68),
      new THREE.Vector2(0.088, -L1 * 0.34),
      new THREE.Vector2(0.068, 0.0),
    ];
    const sleeve = new THREE.Mesh(new THREE.LatheGeometry(sleevePts, 16), ivoryClothMat);
    ua.add(sleeve);

    const blueBand = new THREE.Mesh(new THREE.CylinderGeometry(0.062, 0.056, 0.052, 14), royalBlueMat);
    blueBand.position.set(0, -L1 * 0.90, 0);
    ua.add(blueBand);

    // Sculpted tapered silver vambrace with flared armored elbow cuff
    const vambPts = [
      new THREE.Vector2(0.048, -L2 * 0.94),
      new THREE.Vector2(0.054, -L2 * 0.50),
      new THREE.Vector2(0.072, -L2 * 0.06),
      new THREE.Vector2(0.064, 0.0),
    ];
    const vambrace = new THREE.Mesh(new THREE.LatheGeometry(vambPts, 16), silverMat);
    vambrace.castShadow = true;
    fa.add(vambrace);

    // Sleek delicate gold filigree band at wrist (thin, NOT a thick torus donut!)
    const wristGold = new THREE.Mesh(new THREE.CylinderGeometry(0.051, 0.050, 0.014, 16), goldMat);
    wristGold.position.set(0, -L2 * 0.88, 0);
    fa.add(wristGold);

    const palm = new THREE.Mesh(new THREE.SphereGeometry(0.047, 14, 12), skinMat);
    palm.scale.set(1.0, 1.05, 0.92);
    palm.position.set(0, -0.014, 0);
    ha.add(palm);

    const thumb = new THREE.Mesh(new THREE.CapsuleGeometry(0.015, 0.024, 6, 8), skinMat);
    thumb.position.set(-s * 0.035, -0.012, 0.026);
    thumb.rotation.z = s * 0.55;
    ha.add(thumb);
  }

  // Spear Socket positioned cleanly in front of Chest so BOTH hands wrap squarely around the shaft!
  const weaponSocket = addJoint('WeaponSocket', chest, 0.07, -0.08, 0.255);
  weaponSocket.rotation.set(0.05, 0.04, -0.68);

  weaponSocket.updateMatrix();
  const gripUpperInChest = new THREE.Vector3(0, 0.25, 0).applyMatrix4(weaponSocket.matrix);
  const gripLowerInChest = new THREE.Vector3(0, -0.25, 0).applyMatrix4(weaponSocket.matrix);

  aimTwoBoneArm(shoulderL.position, gripUpperInChest, new THREE.Vector3(0.46, -0.10, 0.04), L1, L2, upperArmL, forearmL);
  aimTwoBoneArm(shoulderR.position, gripLowerInChest, new THREE.Vector3(-0.46, -0.14, 0.02), L1, L2, upperArmR, forearmR);

  // Silver Dragon-Head Spear (亮银龙胆枪)
  const spearRoot = addJoint('SpearRoot', weaponSocket, 0, 0, 0);

  const shaft = new THREE.Mesh(new THREE.CylinderGeometry(0.020, 0.019, 1.30, 14), spearShaftMat);
  shaft.position.set(0, 0.06, 0);
  shaft.castShadow = true;
  spearRoot.add(shaft);

  const pommelCollar = new THREE.Mesh(new THREE.CylinderGeometry(0.034, 0.024, 0.085, 12), silverMat);
  pommelCollar.position.set(0, -0.61, 0);
  spearRoot.add(pommelCollar);
  const pommelTip = new THREE.Mesh(new THREE.ConeGeometry(0.030, 0.125, 8), silverMat);
  pommelTip.rotation.x = Math.PI;
  pommelTip.position.set(0, -0.71, 0);
  spearRoot.add(pommelTip);

  const spearDragon = buildDragonHeadOrnament(silverMat, goldMat, 1.12);
  spearDragon.position.set(0, 0.74, 0.0);
  spearDragon.rotation.set(-Math.PI * 0.5, 0, 0);
  spearRoot.add(spearDragon);

  const tasselRing = new THREE.Mesh(new THREE.CylinderGeometry(0.032, 0.032, 0.022, 16), goldMat);
  tasselRing.position.set(0, 0.675, 0);
  spearRoot.add(tasselRing);

  const blade = new THREE.Mesh(buildSpearBladeGeometry(0.48, 0.076, 0.024), spearBladeMat);
  blade.position.set(0, 0.78, 0);
  blade.castShadow = true;
  spearRoot.add(blade);

  // Lush Flame-Curved Crimson Silk Spear Tassel (ribbon-blade silk strands!)
  const tasselRoot = addJoint('SpearTasselRoot', spearRoot, 0.02, 0.67, 0.0);
  const tasselStrands = [
    [[0, 0, 0], [0.13, -0.04, 0.03], [0.29, -0.15, 0.04], [0.39, -0.34, 0.02], [0.28, -0.50, 0.0]],
    [[0, 0, 0], [0.17, -0.02, -0.02], [0.36, -0.10, -0.05], [0.50, -0.24, -0.04], [0.44, -0.38, -0.02]],
    [[0, 0, 0], [0.10, -0.07, 0.04], [0.22, -0.22, 0.06], [0.26, -0.40, 0.03], [0.15, -0.53, 0.01]],
    [[0, 0, 0], [0.15, -0.05, -0.04], [0.31, -0.19, -0.06], [0.38, -0.37, -0.04], [0.24, -0.49, -0.02]],
    [[0, 0, 0], [0.19, 0.01, 0.01], [0.39, -0.05, 0.02], [0.54, -0.18, 0.01]],
    [[0, 0, 0], [0.09, -0.08, -0.02], [0.18, -0.25, -0.04], [0.19, -0.43, -0.03]],
    [[0, 0, 0], [0.14, -0.06, 0.05], [0.27, -0.20, 0.07], [0.35, -0.37, 0.05]],
    [[0, 0, 0], [0.12, -0.03, -0.05], [0.26, -0.14, -0.08], [0.39, -0.29, -0.06]],
    [[0, 0, 0], [0.16, -0.04, 0.00], [0.32, -0.16, 0.00], [0.41, -0.32, 0.00]],
    [[0, 0, 0], [0.11, -0.05, 0.02], [0.24, -0.17, 0.03], [0.30, -0.33, 0.01]],
  ];
  for (let i = 0; i < tasselStrands.length; i++) {
    const w = i < 4 ? 0.054 : 0.038;
    const strand = new THREE.Mesh(
      buildOrientedHairLock(tasselStrands[i], [0, 0.2, 1], w, w * 0.34, 16),
      crimsonMat
    );
    tasselRoot.add(strand);
  }

  // Ground alignment so soles rest cleanly at y = 0.0
  root.updateMatrixWorld(true);
  const box = new THREE.Box3().setFromObject(root);
  if (Number.isFinite(box.min.y)) {
    hips.position.y -= box.min.y;
  }

  // ===========================================================================
  // G. RUNTIME METADATA, RIG HANDLE & ANIMATION TICK
  // ===========================================================================
  const restPose = {};
  for (const [k, j] of Object.entries(joints)) {
    restPose[k] = { pos: j.position.clone(), quat: j.quaternion.clone() };
  }

  function applyPose(time, mode = 'idle') {
    for (const [k, j] of Object.entries(joints)) {
      j.position.copy(restPose[k].pos);
      j.quaternion.copy(restPose[k].quat);
    }

    if (mode === 'idle') {
      const b = Math.sin(time * 2.4);
      const b2 = Math.sin(time * 2.4 - 0.8);
      hips.position.y += b * 0.012;
      chest.rotation.x += b * 0.022;
      head.rotation.y += Math.sin(time * 1.1) * 0.04;
      ponytailRoot.rotation.z += b2 * 0.045;
      capeRoot.rotation.x += b2 * 0.04;
      tasselRoot.rotation.z += Math.sin(time * 3.6) * 0.08;
    } else if (mode === 'run') {
      const p = time * 11.5;
      const s = Math.sin(p), c = Math.cos(p);
      hips.position.y += Math.abs(s) * 0.055;
      spine.rotation.x += 0.14;
      spine.rotation.y += s * 0.14;
      head.rotation.x -= 0.09;
      joints.HipL.rotation.x += s * 0.72;
      joints.KneeL.rotation.x += Math.max(0, -c) * 0.85;
      joints.HipR.rotation.x -= s * 0.72;
      joints.KneeR.rotation.x += Math.max(0, c) * 0.85;
      ponytailRoot.rotation.x += 0.18 + Math.sin(p - 0.7) * 0.12;
      capeRoot.rotation.x += 0.24 + Math.sin(p - 0.9) * 0.10;
      tasselRoot.rotation.z += Math.sin(p * 1.2) * 0.16;
    } else if (mode === 'attack') {
      const cyc = (time % 0.85) / 0.85;
      const thrust = cyc < 0.35
        ? -Math.sin((cyc / 0.35) * Math.PI * 0.5) * 0.45
        : cyc < 0.60
          ? -0.45 + ((cyc - 0.35) / 0.25) * 1.35
          : 0.90 * (1.0 - (cyc - 0.60) / 0.40);
      spine.rotation.y += thrust * 0.38;
      weaponSocket.position.z += thrust * 0.24;
      weaponSocket.rotation.z += thrust * 0.50;
      capeRoot.rotation.x += Math.abs(thrust) * 0.18;
      tasselRoot.rotation.z -= thrust * 0.28;
    }
  }

  root.userData.sculptRuntime = {
    targetId: 'zhao-yun',
    sourceCharacterId: 'xl_02_zhao_yun',
    nodes: joints,
    sockets: { weapon: weaponSocket, head, chest, hips },
    colliders: [{ id: 'body-capsule', radius: 0.34, height: 1.55 }],
  };
  root.userData.rig = {
    bound: true,
    joints,
    jointNames: Object.keys(joints),
  };
  root.userData.tick = applyPose;

  if (options.initialPose && options.initialPose !== 'rest') {
    applyPose(0, options.initialPose);
  }

  return root;
}
