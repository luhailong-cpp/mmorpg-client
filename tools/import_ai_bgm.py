#!/usr/bin/env python3
"""
AI 原创国风 BGM 一键无缝循环裁切 + 响度标准化导入工具（方案 2 专用）
====================================================================
将你在 Suno / 海绵音乐 / MiniMax / 天工音乐 等平台生成的【纯音乐原创曲目】
（支持 .mp3 / .wav / .flac / .ogg / .m4a）放入：
    AudioSource/BGM/
按目标文件名命名（例如 bgm_tianyong_ambient.mp3、bgm_battle_wuxing.mp3），
运行本脚本即可自动完成：
  1. ffmpeg 解码至 44100 Hz 立体声；
  2. 自动避开开头渐入与结尾渐弱，基于频谱/能量相似度搜索最自然循环接缝；
  3. 3.5 秒等功率余弦交叉淡接（Seamless Loop，接缝零咔哒、零突兀）；
  4. ITU-R BS.1770 K-加权响度对齐（场景 -18.0 LUFS / 战斗 -16.5 LUFS）与真峰值限制（≤ -1.2 dBTP）；
  5. 自动输出至 Assets/Resources/Audio/BGM/<name>.wav 并校验 Unity .meta（preloadAudioData=1）。

用法：
  python tools/import_ai_bgm.py
  python tools/import_ai_bgm.py --only bgm_tianyong_ambient
  python tools/import_ai_bgm.py --only bgm_tianyong_ambient --start 6.0 --duration 48.0
"""

from __future__ import annotations

import argparse
import hashlib
import json
import math
import re
import shutil
import subprocess
import sys
import wave
from pathlib import Path
from typing import Dict, List, Optional, Tuple

import numpy as np
from scipy import signal

SR = 44100
REPO_ROOT = Path(__file__).resolve().parent.parent
DEFAULT_SRC_DIR = REPO_ROOT / "AudioSource" / "BGM"
DEFAULT_DST_DIR = REPO_ROOT / "Assets" / "Resources" / "Audio" / "BGM"

SUPPORTED_EXTS = (".wav", ".mp3", ".flac", ".ogg", ".m4a", ".aac")

# 全部 9 首 BGM 目标响度与推荐循环时长区间
TRACK_TARGETS: Dict[str, Dict[str, float]] = {
    "bgm_login_xianxia":     {"lufs": -18.2, "min_sec": 38.0, "max_sec": 64.0},
    "bgm_tianyong_ambient":  {"lufs": -18.0, "min_sec": 42.0, "max_sec": 68.0},
    "bgm_village_pastoral":  {"lufs": -17.6, "min_sec": 40.0, "max_sec": 66.0},
    "bgm_harbor_water":      {"lufs": -18.2, "min_sec": 40.0, "max_sec": 66.0},
    "bgm_sect_immortal":     {"lufs": -18.4, "min_sec": 40.0, "max_sec": 64.0},
    "bgm_mountain_majestic": {"lufs": -17.6, "min_sec": 40.0, "max_sec": 66.0},
    "bgm_dungeon_mystery":   {"lufs": -18.4, "min_sec": 36.0, "max_sec": 60.0},
    "bgm_battle_wuxing":     {"lufs": -16.6, "min_sec": 32.0, "max_sec": 56.0},
    "bgm_battle_boss":       {"lufs": -16.2, "min_sec": 32.0, "max_sec": 56.0},
}


# ─────────────────────────────────────────────────────────────────────────────
# K-加权 LUFS 与真峰值（ITU-R BS.1770-4）
# ─────────────────────────────────────────────────────────────────────────────

def _k_weighting_filters(sr: int = SR):
    f0 = 1681.974450955533
    g = 3.999843853973347
    q = 0.7071752369554196
    k = math.tan(math.pi * f0 / sr)
    vh = 10.0 ** (g / 20.0)
    vb = vh ** 0.4996667741545416
    a0 = 1.0 + k / q + k * k
    b1 = np.array([(vh + vb * k / q + k * k) / a0,
                   2.0 * (k * k - vh) / a0,
                   (vh - vb * k / q + k * k) / a0], dtype=np.float64)
    a1 = np.array([1.0,
                   2.0 * (k * k - 1.0) / a0,
                   (1.0 - k / q + k * k) / a0], dtype=np.float64)
    f0_hp = 38.13547087602444
    q_hp = 0.5003270373238773
    k2 = math.tan(math.pi * f0_hp / sr)
    a0_2 = 1.0 + k2 / q_hp + k2 * k2
    b2 = np.array([1.0, -2.0, 1.0], dtype=np.float64) / a0_2
    a2 = np.array([1.0,
                   2.0 * (k2 * k2 - 1.0) / a0_2,
                   (1.0 - k2 / q_hp + k2 * k2) / a0_2], dtype=np.float64)
    return (b1, a1), (b2, a2)


_KW_F1, _KW_F2 = _k_weighting_filters(SR)


def measure_lufs(stereo: np.ndarray) -> float:
    total_energy = 0.0
    for ch in range(stereo.shape[1]):
        x = signal.lfilter(_KW_F1[0], _KW_F1[1], stereo[:, ch])
        x = signal.lfilter(_KW_F2[0], _KW_F2[1], x)
        total_energy += float(np.mean(x * x))
    if total_energy <= 1e-12:
        return -100.0
    return -0.691 + 10.0 * math.log10(total_energy)


def measure_true_peak_dbtp(stereo: np.ndarray) -> float:
    peak = 0.0
    for ch in range(stereo.shape[1]):
        up = signal.resample_poly(stereo[:, ch], 4, 1)
        peak = max(peak, float(np.max(np.abs(up))))
    return -120.0 if peak <= 1e-12 else 20.0 * math.log10(peak)


def soft_limit(audio: np.ndarray, ceiling_db: float = -1.2) -> np.ndarray:
    ceiling = 10.0 ** (ceiling_db / 20.0)
    peak = float(np.max(np.abs(audio)))
    if peak <= ceiling:
        return audio
    knee = ceiling * 0.85
    abs_x = np.abs(audio)
    over = np.maximum(abs_x - knee, 0.0)
    span = max(1e-6, ceiling - knee)
    compressed = np.where(abs_x > knee, knee + span * np.tanh(over / span), abs_x)
    out = np.sign(audio) * compressed
    final_peak = float(np.max(np.abs(out)))
    if final_peak > ceiling:
        out = out * (ceiling / final_peak)
    return out


# ─────────────────────────────────────────────────────────────────────────────
# ffmpeg 解码与智能无缝循环提取
# ─────────────────────────────────────────────────────────────────────────────

def find_ffmpeg() -> str:
    found = shutil.which("ffmpeg")
    if found:
        return found
    winget_glob = Path.home() / "AppData/Local/Microsoft/WinGet/Packages"
    if winget_glob.exists():
        for exe in winget_glob.rglob("ffmpeg.exe"):
            return str(exe)
    raise RuntimeError("ffmpeg not found on PATH; install ffmpeg before running import_ai_bgm.py.")


def decode_to_stereo_f64(src: Path, ffmpeg_bin: str) -> np.ndarray:
    cmd = [
        ffmpeg_bin, "-v", "error", "-i", str(src),
        "-f", "f32le", "-acodec", "pcm_f32le", "-ac", "2", "-ar", str(SR), "-"
    ]
    proc = subprocess.run(cmd, stdout=subprocess.PIPE, stderr=subprocess.PIPE, check=False)
    if proc.returncode != 0:
        raise RuntimeError(f"ffmpeg decode failed for {src.name}: {proc.stderr.decode('utf-8', 'replace')}")
    raw = np.frombuffer(proc.stdout, dtype="<f4")
    if raw.size < SR * 2 * 4:
        raise RuntimeError(f"Audio too short (< 4s): {src.name}")
    return raw.reshape(-1, 2).astype(np.float64)


def trim_outer_silence(stereo: np.ndarray, threshold: float = 0.004) -> np.ndarray:
    mag = np.max(np.abs(stereo), axis=1)
    idx = np.flatnonzero(mag > threshold)
    if idx.size == 0:
        return stereo
    lo = max(0, int(idx[0]) - int(0.05 * SR))
    hi = min(stereo.shape[0], int(idx[-1]) + int(0.05 * SR))
    return stereo[lo:hi]


def _frame_features(mono: np.ndarray, hop_sec: float = 0.25) -> Tuple[np.ndarray, int]:
    """按 0.25s 步长提取 16 频段对数能量谱特征，用于寻找最平滑的循环接缝。"""
    hop = int(round(hop_sec * SR))
    win = hop * 2
    n_frames = max(1, (len(mono) - win) // hop)
    window = np.hanning(win)
    feats = np.zeros((n_frames, 16), dtype=np.float64)
    freqs = np.fft.rfftfreq(win, 1.0 / SR)
    edges = np.geomspace(50.0, 8000.0, 17)
    masks = [(freqs >= edges[i]) & (freqs < edges[i + 1]) for i in range(16)]
    for f_idx in range(n_frames):
        s = f_idx * hop
        seg = mono[s:s + win] * window
        mag = np.abs(np.fft.rfft(seg))
        for b, m in enumerate(masks):
            feats[f_idx, b] = math.log1p(float(np.mean(mag[m])) if np.any(m) else 0.0)
    return feats, hop


def build_seamless_loop(
    stereo: np.ndarray,
    min_sec: float,
    max_sec: float,
    crossfade_sec: float = 3.5,
    manual_start_sec: Optional[float] = None,
    manual_duration_sec: Optional[float] = None,
) -> Tuple[np.ndarray, float, float]:
    """截取主段并做等功率余弦交叉淡接，保证循环接缝无咔哒、无能量跌落。"""
    trimmed = trim_outer_silence(stereo)
    total_sec = trimmed.shape[0] / float(SR)
    xfade = min(crossfade_sec, max(0.8, total_sec * 0.12))

    if manual_start_sec is not None or manual_duration_sec is not None:
        start_s = max(0.0, manual_start_sec or 0.0)
        avail = max(4.0, total_sec - start_s - xfade)
        dur_s = min(avail, manual_duration_sec if manual_duration_sec is not None else min(max_sec, avail))
    elif total_sec <= min_sec + xfade + 4.0:
        # 音频本身较短：留出开头与末尾缓冲，直接对全曲做无缝交叉淡接
        start_s = min(1.5, max(0.0, (total_sec - xfade) * 0.05))
        dur_s = max(4.0, total_sec - start_s - xfade - 0.5)
    else:
        # 智能搜索：避开前 4-10s 渐入和尾段 8s 渐弱，匹配频谱最相近的入/出点
        mono = 0.5 * (trimmed[:, 0] + trimmed[:, 1])
        hop_sec = 0.25
        feats, hop = _frame_features(mono, hop_sec=hop_sec)
        n_frames = feats.shape[0]
        # 计算每帧能量，过滤掉偏弱的开头与尾声
        energy = np.mean(feats, axis=1)
        med_e = float(np.median(energy))

        start_lo = int(round(min(6.0, total_sec * 0.10) / hop_sec))
        start_hi = int(round(min(18.0, total_sec * 0.25) / hop_sec))
        end_limit = int(round(max(start_lo + min_sec / hop_sec, (total_sec - xfade - 6.0) / hop_sec)))
        end_limit = min(end_limit, n_frames - int(round(xfade / hop_sec)) - 2)
        min_f = int(round(min_sec / hop_sec))
        max_f = int(round(max_sec / hop_sec))

        best_score = float("inf")
        best_pair = (start_lo, min(end_limit, start_lo + min_f))
        ctx = 8  # 连续 2 秒窗口频谱对比（比单帧匹配更顺耳！）

        for s_f in range(max(0, start_lo), max(start_lo + 1, min(start_hi, n_frames - ctx - 1))):
            if energy[s_f] < med_e * 0.65:
                continue
            win_s = feats[s_f:s_f + ctx]
            e_lo = max(s_f + min_f, 0)
            e_hi = min(s_f + max_f, end_limit - ctx)
            for e_f in range(e_lo, e_hi + 1):
                if energy[e_f] < med_e * 0.65:
                    continue
                win_e = feats[e_f:e_f + ctx]
                # L2 频谱距离（越小衔接越自然）
                diff = float(np.mean((win_s - win_e) ** 2))
                if diff < best_score:
                    best_score = diff
                    best_pair = (s_f, e_f)

        start_s = best_pair[0] * hop_sec
        dur_s = max(8.0, (best_pair[1] - best_pair[0]) * hop_sec)

    # 在精确采样级别做等功率余弦交叉淡接（尾部 xfade 叠回头部 xfade）
    start_idx = int(round(start_s * SR))
    loop_len = int(round(dur_s * SR))
    xf_len = int(round(xfade * SR))
    if start_idx + loop_len + xf_len > trimmed.shape[0]:
        loop_len = max(SR * 4, trimmed.shape[0] - start_idx - xf_len)

    body = trimmed[start_idx:start_idx + loop_len].copy()
    tail = trimmed[start_idx + loop_len:start_idx + loop_len + xf_len].copy()

    # 寻找最优小范围相位对齐（±25ms），避免交叉淡接处相位抵消
    max_shift = min(int(0.025 * SR), loop_len // 16)
    if max_shift > 16 and len(tail) == xf_len:
        probe_len = min(xf_len, int(0.4 * SR))
        ref_l = body[:probe_len, 0]
        best_shift = 0
        best_corr = -1e18
        for sh in range(-max_shift, max_shift + 1, 8):
            idx0 = start_idx + loop_len + sh
            if idx0 < 0 or idx0 + xf_len > trimmed.shape[0]:
                continue
            cand = trimmed[idx0:idx0 + probe_len, 0]
            corr = float(np.dot(ref_l, cand))
            if corr > best_corr:
                best_corr = corr
                best_shift = sh
        if best_shift != 0:
            loop_len += best_shift
            body = trimmed[start_idx:start_idx + loop_len].copy()
            tail = trimmed[start_idx + loop_len:start_idx + loop_len + xf_len].copy()

    # 等功率余弦淡入淡出：head 从 0→1，tail 从 1→0，保证总能量恒定
    t = np.linspace(0.0, math.pi * 0.5, len(tail), dtype=np.float64)[:, None]
    fade_in = np.sin(t)
    fade_out = np.cos(t)
    body[:len(tail)] = body[:len(tail)] * fade_in + tail * fade_out
    return body, start_s, body.shape[0] / float(SR)


def master_loop(stereo: np.ndarray, target_lufs: float, ceiling_db: float = -1.2) -> np.ndarray:
    sos_hp = signal.butter(2, 30.0, btype="highpass", fs=SR, output="sos")
    out = np.empty_like(stereo, dtype=np.float64)
    pad = min(SR, stereo.shape[0] // 2)
    for ch in range(2):
        ext = np.concatenate([stereo[-pad:, ch], stereo[:, ch], stereo[:pad, ch]])
        out[:, ch] = signal.sosfilt(sos_hp, ext)[pad:pad + stereo.shape[0]]

    cur_lufs = measure_lufs(out)
    out *= 10.0 ** ((target_lufs - cur_lufs) / 20.0)
    out = soft_limit(out, ceiling_db=ceiling_db)

    # 极短 4ms 边界微平滑，确保首尾零咔哒
    fade = min(192, out.shape[0] // 32)
    if fade > 4:
        w = 0.5 * (1.0 - np.cos(np.linspace(0.0, math.pi, fade)))
        seam = 0.5 * (out[0] + out[-1])
        out[:fade] = out[:fade] * w[:, None] + seam * (1.0 - w[:, None])
        out[-fade:] = out[-fade:] * w[::-1, None] + seam * (1.0 - w[::-1, None])
    return out


def write_wav_stereo(path: Path, stereo: np.ndarray) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    pcm = np.clip(stereo, -1.0, 1.0).reshape(-1)
    int16 = np.round(pcm * 32767.0).astype("<i2")
    with wave.open(str(path), "wb") as wf:
        wf.setnchannels(2)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(int16.tobytes())


def ensure_unity_bgm_meta(wav_path: Path) -> None:
    meta = wav_path.with_suffix(".wav.meta")
    if meta.exists():
        txt = meta.read_text(encoding="utf-8")
        m = re.search(r"^guid:\s*([0-9a-f]{32})", txt, re.M)
        guid = m.group(1) if m else hashlib.md5(("mmorpg-audio-bgm:" + wav_path.name).encode()).hexdigest()
    else:
        guid = hashlib.md5(("mmorpg-audio-bgm:" + wav_path.name).encode()).hexdigest()

    content = f"""fileFormatVersion: 2
guid: {guid}
AudioImporter:
  externalObjects: {{}}
  serializedVersion: 8
  defaultSettings:
    serializedVersion: 2
    loadType: 1
    sampleRateSetting: 0
    sampleRateOverride: 44100
    compressionFormat: 1
    quality: 0.58
    conversionMode: 0
    preloadAudioData: 1
  platformSettingOverrides: {{}}
  forceToMono: 0
  normalize: 1
  loadInBackground: 0
  ambisonic: 0
  3D: 1
  userData: 
  assetBundleName: 
  assetBundleVariant: 
"""
    if not meta.exists() or meta.read_text(encoding="utf-8") != content:
        meta.write_text(content, encoding="utf-8", newline="\n")


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(65536), b""):
            h.update(chunk)
    return h.hexdigest()


def find_source_files(src_dir: Path, only: Optional[str]) -> List[Tuple[str, Path]]:
    found: List[Tuple[str, Path]] = []
    if not src_dir.exists():
        return found
    for track_name in TRACK_TARGETS:
        if only and track_name != only:
            continue
        for ext in SUPPORTED_EXTS:
            cand = src_dir / f"{track_name}{ext}"
            if cand.exists():
                found.append((track_name, cand))
                break
    return found


def main() -> int:
    parser = argparse.ArgumentParser(description="Import AI-generated BGM into Unity as seamless mastered WAV loops.")
    parser.add_argument("--src-dir", type=Path, default=DEFAULT_SRC_DIR, help="Source folder containing downloaded AI BGM files")
    parser.add_argument("--dst-dir", type=Path, default=DEFAULT_DST_DIR, help="Unity BGM output folder")
    parser.add_argument("--only", type=str, default=None, help="Process only one track stem (e.g. bgm_tianyong_ambient)")
    parser.add_argument("--start", type=float, default=None, help="Optional manual loop start offset in seconds")
    parser.add_argument("--duration", type=float, default=None, help="Optional manual loop length in seconds")
    parser.add_argument("--crossfade", type=float, default=3.5, help="Equal-power loop crossfade duration in seconds")
    parser.add_argument("--no-meta", action="store_true", help="Skip creating/updating Unity .meta files")
    args = parser.parse_args()

    ffmpeg_bin = find_ffmpeg()
    items = find_source_files(args.src_dir, args.only)
    if not items:
        print(f"No source BGM files found in: {args.src_dir}")
        print("Expected filenames (any of .mp3/.wav/.flac/.ogg/.m4a):")
        for k in TRACK_TARGETS:
            print(f"  - {k}.mp3")
        return 0

    manifest_path = args.src_dir / "IMPORT_MANIFEST.json"
    manifest: Dict[str, dict] = {}
    if manifest_path.exists():
        try:
            manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
        except Exception:
            manifest = {}

    for track_name, src_path in items:
        cfg = TRACK_TARGETS[track_name]
        print(f"[Import] {src_path.name} -> {track_name}.wav ...")
        raw = decode_to_stereo_f64(src_path, ffmpeg_bin)
        looped, start_s, dur_s = build_seamless_loop(
            raw,
            min_sec=cfg["min_sec"],
            max_sec=cfg["max_sec"],
            crossfade_sec=args.crossfade,
            manual_start_sec=args.start,
            manual_duration_sec=args.duration,
        )
        mastered = master_loop(looped, target_lufs=cfg["lufs"])
        dst_wav = args.dst_dir / f"{track_name}.wav"
        write_wav_stereo(dst_wav, mastered)
        if not args.no_meta:
            ensure_unity_bgm_meta(dst_wav)

        lufs = measure_lufs(mastered)
        dbtp = measure_true_peak_dbtp(mastered)
        seam = float(np.max(np.abs(mastered[0] - mastered[-1])))
        print(f"  [OK] {dst_wav.name:28s} start={start_s:5.2f}s  loop={dur_s:5.2f}s  LUFS={lufs:6.2f}  dBTP={dbtp:5.2f}  seam={seam:.5f}")

        manifest[track_name] = {
            "sourceFile": src_path.name,
            "sourceSha256": sha256_file(src_path),
            "outputPath": str(dst_wav.relative_to(REPO_ROOT).as_posix()) if dst_wav.is_relative_to(REPO_ROOT) else str(dst_wav),
            "loopStartSec": round(start_s, 2),
            "loopDurationSec": round(dur_s, 2),
            "lufs": round(lufs, 2),
            "truePeakDbTP": round(dbtp, 2),
            "seamDelta": round(seam, 5),
            "copyrightNote": "Original AI instrumental; verify paid commercial license tier before store release.",
        }

    if args.src_dir.exists():
        manifest_path.write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"\nDone! Imported {len(items)} BGM track(s). Switch back to Unity (Ctrl+R) to audition.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
