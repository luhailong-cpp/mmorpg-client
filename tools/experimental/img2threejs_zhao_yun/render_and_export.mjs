#!/usr/bin/env node
// Headless Chrome renderer + turntable capture + Three.js GLTFExporter (.glb) for Zhao Yun 3D.
// Uses local Chrome + playwright-core + three installed in IMG2THREEJS_DIR (or sibling scratch dir).

import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const img2Dir = process.env.IMG2THREEJS_DIR;
if (!img2Dir) {
  console.error('Set IMG2THREEJS_DIR to the img2threejs checkout containing node_modules/{three,playwright-core}');
  process.exit(1);
}

const playwrightUrl = pathToFileURL(path.join(img2Dir, 'node_modules/playwright-core/index.mjs')).href;
const { chromium } = await import(playwrightUrl);

const threeBuildDir = path.join(img2Dir, 'node_modules/three/build');
const threeExamplesDir = path.join(img2Dir, 'node_modules/three/examples/jsm');
const outDir = path.join(__dirname, 'renders');
fs.mkdirSync(outDir, { recursive: true });

const htmlPage = `<!doctype html>
<html>
<head>
<meta charset="utf-8" />
<style>
  html, body { margin: 0; padding: 0; overflow: hidden; background: transparent; }
  canvas { display: block; }
</style>
<script type="importmap">
{
  "imports": {
    "three": "/three/three.module.js",
    "three/addons/": "/three-addons/"
  }
}
</script>
</head>
<body>
<script type="module">
import * as THREE from 'three';
import { GLTFExporter } from 'three/addons/exporters/GLTFExporter.js';
import { createZhaoYunModel } from '/src/createZhaoYunModel.mjs';

const renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true, preserveDrawingBuffer: true });
renderer.setSize(1024, 1024);
renderer.setPixelRatio(1);
renderer.toneMapping = THREE.ACESFilmicToneMapping;
renderer.toneMappingExposure = 1.12;
renderer.outputColorSpace = THREE.SRGBColorSpace;
renderer.shadowMap.enabled = true;
document.body.appendChild(renderer.domElement);

const scene = new THREE.Scene();

// Bright warm daylight studio matching Tianyong City sunlit aesthetic
const hemi = new THREE.HemisphereLight(0xeef4ff, 0xe8d8c8, 1.35);
scene.add(hemi);

const keyLight = new THREE.DirectionalLight(0xfff7ec, 2.15);
keyLight.position.set(-2.6, 4.2, 3.4);
scene.add(keyLight);

const fillLight = new THREE.DirectionalLight(0xdce8ff, 0.95);
fillLight.position.set(2.8, 1.8, 2.2);
scene.add(fillLight);

const rimLight = new THREE.DirectionalLight(0xfff0dd, 1.05);
rimLight.position.set(1.6, 2.8, -3.6);
scene.add(rimLight);

const loadImage = (url) => new Promise((resolve, reject) => {
  const img = new Image();
  img.onload = () => resolve(img);
  img.onerror = (e) => reject(new Error('Failed to load ' + url));
  img.src = url;
});

const bakedKeys = [
  'tex_face', 'tex_scale_armor', 'tex_tabard', 'tex_cape_outer',
  'tex_cape_inner', 'tex_hair', 'tex_ribbon', 'tex_cloth_ivory',
];
const bakedImages = {};
await Promise.all(bakedKeys.map(async (k) => {
  bakedImages[k] = await loadImage('/baked_textures/' + k + '.png');
}));

const model = createZhaoYunModel({ bakedImages });
scene.add(model);

// Measure bounds for framing
model.updateMatrixWorld(true);
const bbox = new THREE.Box3().setFromObject(model);
const size = new THREE.Vector3();
const center = new THREE.Vector3();
bbox.getSize(size);
bbox.getCenter(center);

const camera = new THREE.PerspectiveCamera(32, 1, 0.05, 50);

window.__renderView = ({ yawDeg = 0, pitchDeg = 12, dist = 3.65, bg = null, mode = 'rest', time = 0 } = {}) => {
  if (mode === 'rest') {
    model.userData.tick(0, 'idle');
  } else {
    model.userData.tick(time, mode);
  }
  scene.background = bg ? new THREE.Color(bg) : null;
  const yaw = THREE.MathUtils.degToRad(yawDeg);
  const pitch = THREE.MathUtils.degToRad(pitchDeg);
  const cy = center.y * 0.98;
  camera.position.set(
    center.x + Math.sin(yaw) * Math.cos(pitch) * dist,
    cy + Math.sin(pitch) * dist,
    center.z + Math.cos(yaw) * Math.cos(pitch) * dist
  );
  camera.lookAt(center.x, cy, center.z);
  renderer.render(scene, camera);
  return {
    size: [size.x, size.y, size.z],
    center: [center.x, center.y, center.z],
    minY: bbox.min.y,
    maxY: bbox.max.y,
    triangles: renderer.info.render.triangles,
    calls: renderer.info.render.calls,
    joints: model.userData.rig.jointNames,
  };
};

window.__exportGlbBase64 = async () => {
  model.userData.tick(0, 'idle');
  model.updateMatrixWorld(true);
  // Strip live THREE.Object3D refs from userData so GLTFExporter doesn't dump 59MB into extras JSON
  const savedUserData = model.userData;
  model.userData = { targetId: 'zhao-yun', sourceCharacterId: 'xl_02_zhao_yun', pipeline: 'img2threejs' };
  const exporter = new GLTFExporter();
  const ab = await exporter.parseAsync(model, { binary: true, onlyVisible: true, embedImages: true });
  model.userData = savedUserData;
  const bytes = new Uint8Array(ab);
  let binary = '';
  const chunk = 0x8000;
  for (let i = 0; i < bytes.length; i += chunk) {
    binary += String.fromCharCode(...bytes.subarray(i, i + chunk));
  }
  return btoa(binary);
};

window.__ready = true;
</script>
</body>
</html>`;

const server = http.createServer((req, res) => {
  const url = (req.url || '/').split('?')[0];
  if (url === '/favicon.ico') {
    res.writeHead(204);
    res.end();
    return;
  }
  if (url === '/' || url === '/index.html') {
    res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' });
    res.end(htmlPage);
    return;
  }
  let filePath = null;
  if (url.startsWith('/three/')) {
    filePath = path.join(threeBuildDir, url.slice('/three/'.length));
  } else if (url.startsWith('/three-addons/')) {
    filePath = path.join(threeExamplesDir, url.slice('/three-addons/'.length));
  } else if (url.startsWith('/src/')) {
    filePath = path.join(__dirname, url.slice(1));
  } else if (url.startsWith('/baked_textures/')) {
    filePath = path.join(__dirname, url.slice(1));
  }
  if (filePath && fs.existsSync(filePath)) {
    const ext = path.extname(filePath).toLowerCase();
    const mime = ext === '.mjs' || ext === '.js'
      ? 'application/javascript; charset=utf-8'
      : ext === '.png'
        ? 'image/png'
        : 'application/octet-stream';
    res.writeHead(200, { 'Content-Type': mime });
    fs.createReadStream(filePath).pipe(res);
    return;
  }
  res.writeHead(404);
  res.end('Not found');
});

await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
const port = server.address().port;
const baseUrl = `http://127.0.0.1:${port}/`;

const chromePaths = [
  'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe',
  'C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe',
];
const executablePath = chromePaths.find(p => fs.existsSync(p));
if (!executablePath) {
  console.error('Chrome/Edge not found');
  process.exit(1);
}

const browser = await chromium.launch({
  executablePath,
  headless: true,
  args: [
    '--use-gl=angle',
    '--use-angle=swiftshader',
    '--enable-webgl',
    '--ignore-gpu-blocklist',
    '--no-sandbox',
  ],
});

const page = await browser.newPage({ viewport: { width: 1024, height: 1024 } });
const errors = [];
page.on('pageerror', e => errors.push(String(e)));
page.on('console', msg => { if (msg.type() === 'error') errors.push(msg.text()); });

await page.goto(baseUrl, { waitUntil: 'networkidle' });
await page.waitForFunction(() => window.__ready === true, { timeout: 20000 });

const views = [
  { name: 'view_front_0.png', yawDeg: 0, pitchDeg: 10, dist: 3.45, bg: '#ffffff' },
  { name: 'view_se_35.png', yawDeg: 38, pitchDeg: 20, dist: 3.55, bg: '#ffffff' },
  { name: 'view_right_90.png', yawDeg: 90, pitchDeg: 14, dist: 3.55, bg: '#ffffff' },
  { name: 'view_back_180.png', yawDeg: 180, pitchDeg: 14, dist: 3.55, bg: '#ffffff' },
  { name: 'view_left_270.png', yawDeg: 270, pitchDeg: 14, dist: 3.55, bg: '#ffffff' },
  { name: 'view_game24_se.png', yawDeg: 35, pitchDeg: 24, dist: 3.55, bg: '#e8e4dc' },
  { name: 'view_run_frame.png', yawDeg: 38, pitchDeg: 24, dist: 3.55, bg: '#e8e4dc', mode: 'run', time: 0.22 },
];

let stats = null;
for (const v of views) {
  stats = await page.evaluate(opts => window.__renderView(opts), v);
  await page.screenshot({ path: path.join(outDir, v.name), omitBackground: !v.bg });
}

// Export binary .glb with all embedded CanvasTextures
const glbBase64 = await page.evaluate(() => window.__exportGlbBase64());
const glbBuf = Buffer.from(glbBase64, 'base64');
const glbPath = path.join(__dirname, 'zhao_yun_3d.glb');
fs.writeFileSync(glbPath, glbBuf);

console.log(JSON.stringify({
  ok: errors.length === 0,
  errors,
  stats,
  glbPath,
  glbBytes: glbBuf.length,
  renders: views.map(v => v.name),
}, null, 2));

await browser.close();
server.close();
if (errors.length > 0) process.exit(1);
