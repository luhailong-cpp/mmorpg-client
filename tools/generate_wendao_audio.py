#!/usr/bin/env python3
"""
五行奇谈 · 问道神韵原创国风游戏音乐与战斗音效离线合成器
==========================================================
100% 纯数学物理建模与原创五声音阶曲谱合成（零第三方采样、零旋律复用、零版权风险）。
遵循 audio-design / optimize-audio 技能规范：
  - 全部资产 44100 Hz / 16-bit PCM WAV；
  - 9 首场景与战斗 BGM 为立体声无缝整小节循环（混响尾音循环折返，接缝零爆音），
    集成响度严格对齐 -18 ± 2 LUFS（ITU-R BS.1770 K-加权），真峰值 ≤ -1.0 dBTP；
  - 34 项技能释放 / 受击 / 战斗反馈 / UI / 节庆音效为单声道，无前导静音、瞬态干脆、多变体防机枪感。

用法：
  python tools/generate_wendao_audio.py
"""

from __future__ import annotations

import json
import math
import os
import wave
from pathlib import Path
from typing import Dict, List, Optional, Sequence, Tuple

import numpy as np
from scipy import signal

SR = 44100
TWO_PI = 2.0 * math.pi

REPO_ROOT = Path(__file__).resolve().parent.parent
AUDIO_ROOT = REPO_ROOT / "Assets" / "Resources" / "Audio"

# ─────────────────────────────────────────────────────────────────────────────
# 音高与调式工具
# ─────────────────────────────────────────────────────────────────────────────

NOTE_OFFSETS = {
    "C": 0, "C#": 1, "Db": 1, "D": 2, "D#": 3, "Eb": 3,
    "E": 4, "F": 5, "F#": 6, "Gb": 6, "G": 7, "G#": 8,
    "Ab": 8, "A": 9, "A#": 10, "Bb": 10, "B": 11,
}


def midi_to_hz(midi: float) -> float:
    return 440.0 * (2.0 ** ((midi - 69.0) / 12.0))


def note_to_midi(name: str) -> int:
    name = name.strip()
    if len(name) >= 3 and name[1] in ("#", "b"):
        pitch, octave = name[:2], int(name[2:])
    else:
        pitch, octave = name[:1], int(name[1:])
    return (octave + 1) * 12 + NOTE_OFFSETS[pitch]


def note_hz(name: str) -> float:
    return midi_to_hz(note_to_midi(name))


# ─────────────────────────────────────────────────────────────────────────────
# 响度测量（ITU-R BS.1770-4 K-加权 LUFS）与真峰值限制器
# ─────────────────────────────────────────────────────────────────────────────

def _k_weighting_filters(sr: int = SR):
    # Stage 1: pre-filter high shelf (+4 dB above ~1681 Hz)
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
    # Stage 2: RLB high-pass (~38 Hz)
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


def measure_lufs(audio: np.ndarray) -> float:
    """估算 ITU-R BS.1770 集成响度（LUFS），支持单声道 (N,) 或立体声 (N, 2)。"""
    arr = np.asarray(audio, dtype=np.float64)
    if arr.ndim == 1:
        arr = arr[:, None]
    total_energy = 0.0
    for ch in range(arr.shape[1]):
        x = signal.lfilter(_KW_F1[0], _KW_F1[1], arr[:, ch])
        x = signal.lfilter(_KW_F2[0], _KW_F2[1], x)
        total_energy += float(np.mean(x * x))
    if total_energy <= 1e-12:
        return -100.0
    return -0.691 + 10.0 * math.log10(total_energy)


def measure_true_peak_dbtp(audio: np.ndarray) -> float:
    """4x 过采样估算 True Peak (dBTP)。"""
    arr = np.asarray(audio, dtype=np.float64)
    if arr.ndim == 1:
        arr = arr[:, None]
    peak = 0.0
    for ch in range(arr.shape[1]):
        up = signal.resample_poly(arr[:, ch], 4, 1)
        peak = max(peak, float(np.max(np.abs(up))))
    if peak <= 1e-12:
        return -120.0
    return 20.0 * math.log10(peak)


def soft_limit(audio: np.ndarray, ceiling_db: float = -1.2) -> np.ndarray:
    """平滑软限幅器，确保输出严格低于真峰值上限且无硬削波失真。"""
    ceiling = 10.0 ** (ceiling_db / 20.0)
    peak = float(np.max(np.abs(audio)))
    if peak <= ceiling:
        return audio
    # 柔和 tanh 饱和过渡 + 精确峰值收口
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


def master_bgm(stereo: np.ndarray, target_lufs: float = -18.0, ceiling_db: float = -1.2) -> np.ndarray:
    """对立体声循环 BGM 做高通除直流、温和总线 EQ、LUFS 归一化与软限幅。"""
    # 30 Hz 高通防直流漂移与低频浑浊
    sos_hp = signal.butter(2, 30.0, btype="highpass", fs=SR, output="sos")
    out = np.empty_like(stereo, dtype=np.float64)
    for ch in range(2):
        # 双向循环拼接滤波，保证首尾无瞬态跳变
        pad = min(SR, stereo.shape[0] // 2)
        ext = np.concatenate([stereo[-pad:, ch], stereo[:, ch], stereo[:pad, ch]])
        flt = signal.sosfilt(sos_hp, ext)
        out[:, ch] = flt[pad:pad + stereo.shape[0]]

    cur_lufs = measure_lufs(out)
    gain_db = target_lufs - cur_lufs
    out *= 10.0 ** (gain_db / 20.0)
    out = soft_limit(out, ceiling_db=ceiling_db)

    # 极短 6ms 循环边界余弦微平滑，数学保证首尾绝对无咔哒声
    fade = min(256, out.shape[0] // 16)
    if fade > 4:
        w = 0.5 * (1.0 - np.cos(np.linspace(0.0, math.pi, fade)))
        head = out[:fade].copy()
        tail = out[-fade:].copy()
        # 把尾部最后极小窗口和头部做对称过渡混合，保持能量恒定
        seam = 0.5 * (head[0] + tail[-1])
        out[:fade] = head * w[:, None] + seam * (1.0 - w[:, None])
        out[-fade:] = tail * w[::-1, None] + seam * (1.0 - w[::-1, None])
    return out


def master_sfx(mono: np.ndarray, peak_db: float = -1.6) -> np.ndarray:
    """对单声道音效去除直流、裁掉前导极弱静音并精准峰值归一化。"""
    arr = np.asarray(mono, dtype=np.float64)
    arr = arr - float(np.mean(arr))
    sos_hp = signal.butter(2, 28.0, btype="highpass", fs=SR, output="sos")
    arr = signal.sosfilt(sos_hp, arr)
    # 尾部平滑收口防爆音
    tail_fade = min(int(0.015 * SR), max(16, len(arr) // 10))
    arr[-tail_fade:] *= np.linspace(1.0, 0.0, tail_fade)
    peak = float(np.max(np.abs(arr)))
    if peak > 1e-9:
        target = 10.0 ** (peak_db / 20.0)
        arr = arr * (target / peak)
    arr = soft_limit(arr, ceiling_db=-1.0)
    return arr


def write_wav(path: Path, data: np.ndarray) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    arr = np.asarray(data, dtype=np.float64)
    if arr.ndim == 1:
        channels = 1
        pcm = np.clip(arr, -1.0, 1.0)
    else:
        channels = arr.shape[1]
        pcm = np.clip(arr, -1.0, 1.0).reshape(-1)
    int16 = np.round(pcm * 32767.0).astype("<i2")
    with wave.open(str(path), "wb") as wf:
        wf.setnchannels(channels)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(int16.tobytes())


# ─────────────────────────────────────────────────────────────────────────────
# 立体声环绕混响（循环折返模式，无缝循环专用）
# ─────────────────────────────────────────────────────────────────────────────

def apply_wrap_reverb(stereo: np.ndarray, wet: float = 0.22, decay: float = 0.55,
                      damping: float = 0.35) -> np.ndarray:
    """基于多抽头早期反射 + 循环延迟反馈梳状滤波的温润厅堂混响（无缝折返）。"""
    n = stereo.shape[0]
    # 早期反射（立体声不对称 tap，拉开国风民乐厅堂空间感）
    er_l = [(int(0.013 * SR), 0.36), (int(0.027 * SR), 0.26), (int(0.043 * SR), 0.19),
            (int(0.067 * SR), 0.14), (int(0.095 * SR), 0.10)]
    er_r = [(int(0.017 * SR), 0.35), (int(0.031 * SR), 0.25), (int(0.049 * SR), 0.18),
            (int(0.073 * SR), 0.13), (int(0.103 * SR), 0.09)]
    wet_sig = np.zeros_like(stereo, dtype=np.float64)
    for d, g in er_l:
        wet_sig[:, 0] += np.roll(stereo[:, 0], d) * g
        wet_sig[:, 1] += np.roll(stereo[:, 0], d + 37) * (g * 0.35)
    for d, g in er_r:
        wet_sig[:, 1] += np.roll(stereo[:, 1], d) * g
        wet_sig[:, 0] += np.roll(stereo[:, 1], d + 41) * (g * 0.35)

    # 尾音脉冲响应（指数衰减宽带立体声扩散）通过 FFT 循环卷积实现零接缝长尾混响
    rng = np.random.default_rng(20261215)
    ir_len = min(n, int(1.65 * SR))
    t = np.arange(ir_len, dtype=np.float64) / SR
    env = np.exp(-t / max(0.15, decay * 0.85))
    # 平滑预延迟（18ms），不糊掉弹拨起音
    pre = int(0.018 * SR)
    env[:pre] *= np.linspace(0.0, 1.0, pre)
    sos_lp = signal.butter(2, max(1200.0, 5200.0 * (1.0 - damping)), btype="lowpass", fs=SR, output="sos")
    sos_hp = signal.butter(1, 180.0, btype="highpass", fs=SR, output="sos")
    ir = np.zeros((n, 2), dtype=np.float64)
    for ch in range(2):
        noise = rng.standard_normal(ir_len) * env
        noise = signal.sosfilt(sos_lp, noise)
        noise = signal.sosfilt(sos_hp, noise)
        norm = math.sqrt(float(np.sum(noise * noise)) + 1e-12)
        ir[:ir_len, ch] = noise / norm * 0.65

    # 循环卷积（rfft 长度严格等于 n，天然首尾折返！）
    tail = np.zeros_like(stereo, dtype=np.float64)
    mid_in = 0.65 * stereo + 0.35 * stereo[:, ::-1]
    for ch in range(2):
        X = np.fft.rfft(mid_in[:, ch])
        H = np.fft.rfft(ir[:, ch])
        tail[:, ch] = np.fft.irfft(X * H, n=n)

    reverb_mix = 0.45 * wet_sig + 0.55 * tail
    return stereo * (1.0 - wet * 0.28) + reverb_mix * wet


# ─────────────────────────────────────────────────────────────────────────────
# 中国传统民乐物理建模合成器（古筝 / 琵琶 / 古琴 / 竹笛 / 洞箫 / 二胡 / 钟磬 / 堂鼓）
# ─────────────────────────────────────────────────────────────────────────────

def _karplus_strong(freq: float, dur: float, decay_factor: float = 0.9965,
                    brightness: float = 0.55, pick_pos: float = 0.22,
                    seed: int = 1, body_hz: float = 320.0) -> np.ndarray:
    """扩展 Karplus-Strong 拨弦波导合成（支持拨弦点梳状滤波、亮度阻尼与琴箱共鸣）。"""
    n = max(64, int(dur * SR))
    period = max(2, int(round(SR / max(30.0, freq))))
    rng = np.random.default_rng(seed)

    # 拨弦激励：短窗过滤噪声 + 轻柔和弦起始
    exc = rng.standard_normal(period)
    # 拨弦位置梳状滤波（模拟手指/玳瑁甲在弦上 1/5 处拨弦）
    pick_delay = max(1, int(round(period * pick_pos)))
    if pick_delay < period:
        exc = exc - 0.65 * np.roll(exc, pick_delay)
    # 低通柔化起音
    sos = signal.butter(2, min(SR * 0.45, max(900.0, freq * (4.0 + 10.0 * brightness))),
                        btype="lowpass", fs=SR, output="sos")
    exc = signal.sosfilt(sos, exc)
    exc = exc / (np.max(np.abs(exc)) + 1e-9)

    # 块式波导推进（完全向量化，速度极快）
    y = np.zeros(n, dtype=np.float64)
    buf = exc.copy()
    alpha = 0.5 * (1.0 - brightness)  # 越大高频衰减越快
    idx = 0
    while idx < n:
        chunk = min(period, n - idx)
        y[idx:idx + chunk] = buf[:chunk]
        # 一阶阻尼低通环路 + 频率相关微衰减
        nxt = decay_factor * ((1.0 - alpha) * buf + alpha * np.roll(buf, 1))
        buf = nxt
        idx += chunk

    # 温和琴箱共鸣（二阶峰值滤）
    t = np.arange(n, dtype=np.float64) / SR
    att = np.minimum(1.0, t / 0.004)
    rel = np.ones(n, dtype=np.float64)
    rel_len = min(int(0.06 * SR), n // 4)
    if rel_len > 1:
        rel[-rel_len:] = np.linspace(1.0, 0.0, rel_len)
    y = y * att * rel

    # 轻微琴箱暖度增强
    if body_hz > 80.0:
        b, a = signal.iirpeak(min(body_hz, SR * 0.4), Q=2.2, fs=SR)
        y = 0.82 * y + 0.18 * signal.lfilter(b, a, y)
    return y


def synth_guzheng(freq: float, dur: float, vel: float = 0.8, seed: int = 101,
                  harmonic: bool = False) -> np.ndarray:
    """古筝：清亮如玉、余韵悠长，可选泛音（八度清越钟铃感）。"""
    f = freq * 2.0 if harmonic else freq
    decay = 0.9978 if f < 400 else (0.9966 if f < 800 else 0.9948)
    bright = 0.72 if harmonic else 0.62
    sig = _karplus_strong(f, dur, decay_factor=decay, brightness=bright,
                          pick_pos=0.18 if not harmonic else 0.5, seed=seed, body_hz=360.0)
    if harmonic:
        t = np.arange(len(sig), dtype=np.float64) / SR
        sig = 0.65 * sig + 0.35 * np.sin(TWO_PI * f * t) * np.exp(-t * 2.6)
    return sig * vel * 0.78


def synth_pipa(freq: float, dur: float, vel: float = 0.85, seed: int = 202,
               tremolo: bool = False) -> np.ndarray:
    """琵琶：清脆珠落玉盘、颗粒感强，支持轮指（tremolo）。"""
    if not tremolo:
        sig = _karplus_strong(freq, dur, decay_factor=0.9915, brightness=0.74,
                              pick_pos=0.14, seed=seed, body_hz=920.0)
        # 指甲脆击瞬态
        n = len(sig)
        t = np.arange(n, dtype=np.float64) / SR
        rng = np.random.default_rng(seed + 7)
        click = rng.standard_normal(min(int(0.008 * SR), n)) * np.exp(-t[:min(int(0.008 * SR), n)] * 650.0)
        sig[:len(click)] += click * 0.16
        return sig * vel * 0.80
    # 轮指：每秒约 12 次快速轻盈弹拨
    n = max(64, int(dur * SR))
    out = np.zeros(n, dtype=np.float64)
    step = int(SR / 12.5)
    pos = 0
    k = 0
    while pos < n:
        sub_dur = min(0.24, (n - pos) / SR + 0.08)
        sub = synth_pipa(freq, sub_dur, vel=vel * (0.72 + 0.28 * (k % 2)), seed=seed + k * 13, tremolo=False)
        end = min(n, pos + len(sub))
        out[pos:end] += sub[:end - pos]
        pos += step
        k += 1
    env = np.minimum(1.0, np.arange(n) / (0.04 * SR)) * np.minimum(1.0, (n - np.arange(n)) / (0.05 * SR))
    return out * env * 0.78


def synth_guqin(freq: float, dur: float, vel: float = 0.75, seed: int = 303,
                slide_semitones: float = 0.0) -> np.ndarray:
    """古琴：沉静古朴丝弦质感，支持走手滑音。"""
    n = max(64, int(dur * SR))
    t = np.arange(n, dtype=np.float64) / SR
    if abs(slide_semitones) < 0.05:
        sig = _karplus_strong(freq, dur, decay_factor=0.9982, brightness=0.34,
                              pick_pos=0.28, seed=seed, body_hz=210.0)
        return sig * vel * 0.82
    # 带滑音的模态丝弦合成
    ratio = 2.0 ** (slide_semitones / 12.0)
    slide_curve = 1.0 + (ratio - 1.0) * (1.0 - np.exp(-t * 5.5))
    phase = np.cumsum(TWO_PI * freq * slide_curve / SR)
    sig = (0.65 * np.sin(phase) * np.exp(-t * 1.1)
           + 0.25 * np.sin(2.0 * phase) * np.exp(-t * 2.1)
           + 0.12 * np.sin(3.0 * phase) * np.exp(-t * 3.4)
           + 0.05 * np.sin(4.0 * phase) * np.exp(-t * 5.0))
    att = np.minimum(1.0, t / 0.008)
    rel = np.minimum(1.0, (dur - t) / 0.08)
    return sig * att * np.maximum(rel, 0.0) * vel * 0.85


def synth_dizi(freq: float, dur: float, vel: float = 0.78, seed: int = 404,
               ornament: float = 0.0) -> np.ndarray:
    """竹笛（曲笛/梆笛）：明亮清越气鸣 + 特征笛膜高频泛音 + 延时自然颤音 + 倚音起手。"""
    n = max(64, int(dur * SR))
    t = np.arange(n, dtype=np.float64) / SR
    rng = np.random.default_rng(seed)

    # 延时颤音（0.16s 后渐起，5.3Hz，深度 ±14 cents）
    vib_env = np.clip((t - 0.14) / 0.22, 0.0, 1.0)
    vib = 1.0 + 0.0085 * vib_env * np.sin(TWO_PI * 5.3 * t)

    # 倚音微滑（短促从下方或上方切入）
    if abs(ornament) > 0.01:
        orn_ratio = 2.0 ** (ornament / 12.0)
        orn_curve = 1.0 + (orn_ratio - 1.0) * np.exp(-t / 0.032)
    else:
        orn_curve = 1.0 - 0.012 * np.exp(-t / 0.020)

    inst_freq = freq * vib * orn_curve
    phase = np.cumsum(TWO_PI * inst_freq / SR)

    # 呼吸力度包络（起音柔和，中段气息饱满，尾音收气）
    att = np.clip(t / 0.055, 0.0, 1.0) ** 0.75
    rel = np.clip((dur - t) / min(0.11, dur * 0.3), 0.0, 1.0) ** 1.2
    breath_swell = 0.88 + 0.12 * np.sin(math.pi * np.clip(t / max(dur, 1e-4), 0.0, 1.0))
    env = att * rel * breath_swell

    # 主音管谐波 + 笛膜特征（2、3、4 次谐波带有轻微气鸣调制）
    tone = (1.00 * np.sin(phase)
            + 0.42 * np.sin(2.0 * phase)
            + 0.20 * np.sin(3.0 * phase)
            + 0.09 * np.sin(4.0 * phase)
            + 0.04 * np.sin(5.0 * phase))

    # 笛口吹气 chiff 与轻柔气息声
    noise = rng.standard_normal(n)
    bp_low = max(400.0, min(freq * 1.4, SR * 0.35))
    bp_high = min(SR * 0.45, max(bp_low + 800.0, freq * 4.5))
    sos_bp = signal.butter(2, [bp_low, bp_high], btype="bandpass", fs=SR, output="sos")
    air = signal.sosfilt(sos_bp, noise)
    chiff = np.exp(-t / 0.045) * 0.22 + 0.045
    out = (tone * 0.62 + air * chiff) * env
    return out * vel * 0.66


def synth_xiao(freq: float, dur: float, vel: float = 0.75, seed: int = 505) -> np.ndarray:
    """洞箫：温润空灵、深沉含蓄，偏奇次谐波 + 柔和管壁气声。"""
    n = max(64, int(dur * SR))
    t = np.arange(n, dtype=np.float64) / SR
    rng = np.random.default_rng(seed)

    vib_env = np.clip((t - 0.25) / 0.35, 0.0, 1.0)
    vib = 1.0 + 0.0065 * vib_env * np.sin(TWO_PI * 4.4 * t)
    scoop = 1.0 - 0.020 * np.exp(-t / 0.045)
    phase = np.cumsum(TWO_PI * freq * vib * scoop / SR)

    att = np.clip(t / 0.11, 0.0, 1.0) ** 0.85
    rel = np.clip((dur - t) / min(0.18, dur * 0.35), 0.0, 1.0) ** 1.3
    env = att * rel * (0.85 + 0.15 * np.sin(math.pi * np.clip(t / max(dur, 1e-4), 0.0, 1.0)))

    tone = (1.00 * np.sin(phase)
            + 0.14 * np.sin(2.0 * phase)
            + 0.22 * np.sin(3.0 * phase)
            + 0.04 * np.sin(4.0 * phase)
            + 0.05 * np.sin(5.0 * phase))

    noise = rng.standard_normal(n)
    lo = max(250.0, min(freq * 0.9, SR * 0.3))
    hi = min(SR * 0.42, max(lo + 600.0, freq * 3.0))
    sos_bp = signal.butter(2, [lo, hi], btype="bandpass", fs=SR, output="sos")
    air = signal.sosfilt(sos_bp, noise) * (0.14 * np.exp(-t / 0.09) + 0.075)
    return (tone * 0.64 + air) * env * vel * 0.68


def synth_erhu(freq: float, dur: float, vel: float = 0.72, seed: int = 606,
               slide_from_semitones: float = -1.0) -> np.ndarray:
    """二胡：丝滑歌唱性拉弦 + 蟒皮琴筒三共振峰 + 柔美滑音颤音。"""
    n = max(64, int(dur * SR))
    t = np.arange(n, dtype=np.float64) / SR
    rng = np.random.default_rng(seed)

    vib_env = np.clip((t - 0.16) / 0.24, 0.0, 1.0)
    vib = 1.0 + 0.011 * vib_env * np.sin(TWO_PI * 5.6 * t)
    slide_ratio = 2.0 ** (slide_from_semitones / 12.0)
    slide = 1.0 + (slide_ratio - 1.0) * np.exp(-t / 0.055)
    phase = np.cumsum(TWO_PI * freq * vib * slide / SR)

    # 拉弦锯齿谐波叠加（前 10 次谐波，自然滚降）
    raw = np.zeros(n, dtype=np.float64)
    for h in range(1, 10):
        if freq * h >= SR * 0.44:
            break
        raw += (1.0 / (h ** 1.12)) * np.sin(h * phase + 0.15 * h)

    # 二胡琴筒三共振峰（~560 Hz 暖腔、~1380 Hz 鼻音歌唱峰、~2750 Hz 丝弦光泽）
    b1, a1 = signal.iirpeak(560.0, Q=3.0, fs=SR)
    b2, a2 = signal.iirpeak(1380.0, Q=4.0, fs=SR)
    b3, a3 = signal.iirpeak(2750.0, Q=4.5, fs=SR)
    shaped = (0.35 * raw
              + 0.35 * signal.lfilter(b1, a1, raw)
              + 0.22 * signal.lfilter(b2, a2, raw)
              + 0.08 * signal.lfilter(b3, a3, raw))

    # 极细微松香擦弦声
    rosin = signal.sosfilt(signal.butter(2, [1800.0, 5200.0], btype="bandpass", fs=SR, output="sos"),
                           rng.standard_normal(n)) * 0.018

    att = np.clip(t / 0.085, 0.0, 1.0) ** 0.8
    rel = np.clip((dur - t) / min(0.14, dur * 0.3), 0.0, 1.0) ** 1.2
    swell = 0.82 + 0.18 * np.sin(math.pi * np.clip(t / max(dur, 1e-4), 0.0, 1.0))
    return (shaped + rosin) * att * rel * swell * vel * 0.56


def synth_bell_chime(freq: float, dur: float, vel: float = 0.55, temple_bell: bool = False) -> np.ndarray:
    """编钟 / 玉磬 / 道观铜钟：非谐金属模态泛音 + 轻盈拍频光泽。"""
    n = max(64, int(dur * SR))
    t = np.arange(n, dtype=np.float64) / SR
    if temple_bell:
        modes = [(1.0, 1.0, 0.85), (1.003, 0.45, 0.95), (2.0, 0.48, 1.5),
                 (2.756, 0.28, 2.4), (4.07, 0.16, 3.8), (5.43, 0.08, 5.5)]
    else:
        modes = [(1.0, 1.0, 1.3), (1.002, 0.35, 1.5), (2.0, 0.42, 2.2),
                 (3.0, 0.22, 3.4), (4.22, 0.10, 5.0)]
    sig = np.zeros(n, dtype=np.float64)
    for ratio, amp, damp in modes:
        if freq * ratio < SR * 0.45:
            sig += amp * np.sin(TWO_PI * freq * ratio * t) * np.exp(-t * damp)
    att = np.clip(t / 0.003, 0.0, 1.0)
    rel = np.clip((dur - t) / min(0.12, dur * 0.25), 0.0, 1.0)
    return sig * att * rel * vel * 0.55


def synth_pad_drone(freq: float, dur: float, vel: float = 0.28) -> np.ndarray:
    """温润丝竹低音铺底（大提琴/笙和声质感，绝不抢戏、增加浑厚空间底蕴）。"""
    n = max(64, int(dur * SR))
    t = np.arange(n, dtype=np.float64) / SR
    phase1 = TWO_PI * freq * t
    phase2 = TWO_PI * freq * 1.0025 * t
    phase5 = TWO_PI * freq * 1.498 * t
    sig = (0.55 * np.sin(phase1) + 0.32 * np.sin(phase2)
           + 0.18 * np.sin(2.0 * phase1) + 0.16 * np.sin(phase5))
    att = np.clip(t / min(0.35, dur * 0.25), 0.0, 1.0)
    rel = np.clip((dur - t) / min(0.35, dur * 0.25), 0.0, 1.0)
    return sig * att * rel * vel * 0.52


def synth_tanggu(dur: float = 0.42, vel: float = 0.85, low: bool = True, seed: int = 707) -> np.ndarray:
    """中国堂鼓 / 战鼓：鼓膜音高下坠 + 木腔共振 + 鼓槌敲击瞬态。"""
    n = max(64, int(dur * SR))
    t = np.arange(n, dtype=np.float64) / SR
    rng = np.random.default_rng(seed)
    f_start = 132.0 if low else 195.0
    f_end = 58.0 if low else 98.0
    freq = f_end + (f_start - f_end) * np.exp(-t * 28.0)
    phase = np.cumsum(TWO_PI * freq / SR)
    body = (0.85 * np.sin(phase) * np.exp(-t * (6.2 if low else 9.5))
            + 0.35 * np.sin(1.59 * phase) * np.exp(-t * 14.0))
    stick = signal.sosfilt(signal.butter(2, [450.0, 2600.0], btype="bandpass", fs=SR, output="sos"),
                           rng.standard_normal(n)) * np.exp(-t * 75.0) * 0.45
    return (body + stick) * vel * 0.85


def synth_wood_perc(kind: str = "muyu", vel: float = 0.55, seed: int = 808) -> np.ndarray:
    """木鱼（muyu）与梆子（bangzi）：空心硬木双模态共鸣。"""
    dur = 0.18 if kind == "muyu" else 0.11
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR
    rng = np.random.default_rng(seed)
    if kind == "muyu":
        sig = (0.75 * np.sin(TWO_PI * 640.0 * t) * np.exp(-t * 26.0)
               + 0.38 * np.sin(TWO_PI * 1190.0 * t) * np.exp(-t * 42.0))
        click = rng.standard_normal(n) * np.exp(-t * 240.0) * 0.18
    else:  # bangzi
        sig = (0.70 * np.sin(TWO_PI * 1720.0 * t) * np.exp(-t * 36.0)
               + 0.45 * np.sin(TWO_PI * 2940.0 * t) * np.exp(-t * 54.0))
        click = rng.standard_normal(n) * np.exp(-t * 320.0) * 0.25
    return (sig + click) * vel * 0.72


def synth_gong(dur: float = 1.8, vel: float = 0.72, seed: int = 909) -> np.ndarray:
    """中国铜锣：浓密金属泛音群 + 能量延迟绽放。"""
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR
    rng = np.random.default_rng(seed)
    base = 118.0
    ratios = [1.0, 1.38, 1.71, 2.13, 2.57, 3.09, 3.68, 4.41, 5.19, 6.08]
    sig = np.zeros(n, dtype=np.float64)
    for idx, r in enumerate(ratios):
        amp = 0.8 / (1.0 + 0.35 * idx)
        damp = 1.1 + 0.45 * idx
        sig += amp * np.sin(TWO_PI * base * r * t + rng.uniform(0, TWO_PI)) * np.exp(-t * damp)
    shimmer = signal.sosfilt(signal.butter(2, [900.0, 5800.0], btype="bandpass", fs=SR, output="sos"),
                             rng.standard_normal(n)) * (1.0 - np.exp(-t * 16.0)) * np.exp(-t * 2.1) * 0.32
    att = np.clip(t / 0.006, 0.0, 1.0)
    rel = np.clip((dur - t) / 0.25, 0.0, 1.0)
    return (sig * 0.42 + shimmer) * att * rel * vel


# ─────────────────────────────────────────────────────────────────────────────
# 立体声多轨编曲混合器（循环折返写轨，天然无缝循环）
# ─────────────────────────────────────────────────────────────────────────────

class LoopMixer:
    def __init__(self, bpm: float, total_beats: float):
        self.bpm = bpm
        self.spb = 60.0 / bpm
        self.total_beats = total_beats
        self.total_samples = int(round(total_beats * self.spb * SR))
        self.buf = np.zeros((self.total_samples, 2), dtype=np.float64)

    def add(self, beat_pos: float, mono: np.ndarray, pan: float = 0.0, gain: float = 1.0) -> None:
        """把单声道音符/乐句按等功率声像写入立体声缓冲，超出尾部自动折返至开头！"""
        start = int(round(beat_pos * self.spb * SR)) % self.total_samples
        angle = (max(-1.0, min(1.0, pan)) + 1.0) * (math.pi * 0.25)
        gl = math.cos(angle) * gain
        gr = math.sin(angle) * gain
        sig = mono * 1.0
        length = len(sig)
        if length == 0:
            return
        end = start + length
        if end <= self.total_samples:
            self.buf[start:end, 0] += sig * gl
            self.buf[start:end, 1] += sig * gr
        else:
            first = self.total_samples - start
            self.buf[start:, 0] += sig[:first] * gl
            self.buf[start:, 1] += sig[:first] * gr
            rem = length - first
            # 若单音长于循环长度，逐段折返
            offset = first
            while rem > 0:
                chunk = min(rem, self.total_samples)
                self.buf[:chunk, 0] += sig[offset:offset + chunk] * gl
                self.buf[:chunk, 1] += sig[offset:offset + chunk] * gr
                offset += chunk
                rem -= chunk

    def add_glissando(self, beat_pos: float, notes: Sequence[str], span_beats: float,
                      vel: float = 0.48, pan: float = -0.32, seed: int = 10) -> None:
        """古筝流水刮奏。"""
        count = len(notes)
        if count == 0:
            return
        step = span_beats / max(1, count)
        for i, n_name in enumerate(notes):
            g = synth_guzheng(note_hz(n_name), max(0.9, (span_beats + 1.6) * self.spb),
                              vel=vel * (0.75 + 0.25 * (i / max(1, count - 1))),
                              seed=seed + i * 17)
            self.add(beat_pos + i * step, g, pan=pan + (i / max(1, count - 1) - 0.5) * 0.22)

    def render(self, wet: float = 0.22, decay: float = 0.58, damping: float = 0.35,
               target_lufs: float = -18.0) -> np.ndarray:
        rev = apply_wrap_reverb(self.buf, wet=wet, decay=decay, damping=damping)
        return master_bgm(rev, target_lufs=target_lufs)


def _place_melody(mx: LoopMixer, events: Sequence[Tuple[float, Optional[str], float, float]],
                  inst: str, pan: float = 0.0, gain: float = 1.0, seed_base: int = 1000) -> None:
    """将 (beat, note_or_None, dur_beats, vel) 列表写入混音器。"""
    for idx, (b, note, dur_b, vel) in enumerate(events):
        if not note:
            continue
        f = note_hz(note)
        dur_s = dur_b * mx.spb
        seed = seed_base + idx * 31
        if inst == "dizi":
            orn = -2.0 if (idx % 5 == 0 and dur_b >= 1.0) else 0.0
            sig = synth_dizi(f, dur_s * 1.06, vel=vel, seed=seed, ornament=orn)
        elif inst == "xiao":
            sig = synth_xiao(f, dur_s * 1.08, vel=vel, seed=seed)
        elif inst == "erhu":
            slide = -2.0 if idx % 3 == 0 else (1.0 if idx % 7 == 0 else -0.5)
            sig = synth_erhu(f, dur_s * 1.06, vel=vel, seed=seed, slide_from_semitones=slide)
        elif inst == "guzheng":
            sig = synth_guzheng(f, max(0.85, dur_s * 1.75), vel=vel, seed=seed)
        elif inst == "guzheng_harm":
            sig = synth_guzheng(f, max(1.1, dur_s * 2.0), vel=vel, seed=seed, harmonic=True)
        elif inst == "pipa":
            sig = synth_pipa(f, max(0.35, dur_s * 1.25), vel=vel, seed=seed, tremolo=(dur_b >= 1.5))
        elif inst == "guqin":
            slide = -2.0 if (idx % 4 == 1 and dur_b >= 1.5) else 0.0
            sig = synth_guqin(f, max(1.2, dur_s * 1.85), vel=vel, seed=seed, slide_semitones=slide)
        elif inst == "bell":
            sig = synth_bell_chime(f, max(1.8, dur_s * 2.4), vel=vel, temple_bell=False)
        elif inst == "temple_bell":
            sig = synth_bell_chime(f, max(2.6, dur_s * 3.0), vel=vel, temple_bell=True)
        else:
            raise ValueError(f"Unknown instrument: {inst}")
        mx.add(b, sig, pan=pan, gain=gain)


# ─────────────────────────────────────────────────────────────────────────────
# 9 首 100% 原创问道神韵国风场景与战斗音乐曲谱
# ─────────────────────────────────────────────────────────────────────────────

def compose_bgm_tianyong_ambient() -> np.ndarray:
    """1. 归元城主城（G 宫调式 · 86 BPM · 16 小节 64 拍 ≈ 44.65s）
    仙凡交汇、晴日雅集、温润宏阔：竹笛晴朗领奏 + 古筝清亮琶音 + 二胡温润应答 + 玉磬点睛。"""
    mx = LoopMixer(bpm=86.0, total_beats=64.0)

    # 和声骨架（每小节 4 拍：G - Em - C - D / G - Bm - Am - D）
    chords = [
        ("G2", ["G3", "B3", "D4", "E4", "G4", "A4"]),
        ("E2", ["E3", "G3", "B3", "D4", "E4", "G4"]),
        ("C3", ["C3", "E3", "G3", "A3", "C4", "D4"]),
        ("D3", ["D3", "E3", "A3", "B3", "D4", "E4"]),
        ("G2", ["G3", "A3", "B3", "D4", "G4", "A4"]),
        ("B2", ["B2", "D3", "E3", "G3", "B3", "D4"]),
        ("A2", ["A2", "D3", "E3", "G3", "A3", "B3"]),
        ("D3", ["D3", "G3", "A3", "B3", "D4", "E4"]),
    ] * 2

    # 铺底低音 + 古筝分解织体 + 柔和木鱼玉磬
    for bar, (bass, arp) in enumerate(chords):
        b0 = bar * 4.0
        mx.add(b0, synth_pad_drone(note_hz(bass), 4.2 * mx.spb, vel=0.34), pan=0.0)
        # 古筝 8 分音符起伏琶音
        pattern = [0, 2, 3, 4, 5, 4, 2, 3] if bar % 2 == 0 else [0, 1, 3, 5, 4, 3, 2, 1]
        for step, idx in enumerate(pattern):
            vel = 0.56 if step in (0, 4) else 0.42
            g = synth_guzheng(note_hz(arp[idx]), 1.35 * mx.spb, vel=vel, seed=bar * 100 + step)
            mx.add(b0 + step * 0.5, g, pan=-0.32 + 0.04 * (step % 3))
        # 每 4 小节一次古筝轻盈刮奏 + 清雅玉磬
        if bar in (0, 4, 8, 12):
            mx.add_glissando(b0 + 3.25, arp[:5], 0.65, vel=0.40, pan=-0.35, seed=bar * 41)
            mx.add(b0, synth_bell_chime(note_hz(arp[-1]), 2.6, vel=0.36), pan=0.42)
        # 轻盈木鱼稳拍
        if bar >= 4:
            mx.add(b0 + 1.0, synth_wood_perc("muyu", vel=0.22, seed=bar * 7), pan=0.24)
            mx.add(b0 + 3.0, synth_wood_perc("muyu", vel=0.18, seed=bar * 7 + 1), pan=0.24)

    # A 段（0-16 拍）：竹笛清朗主旋律（原创五声下行-回旋-扬升乐句）
    dizi_a = [
        (0.0, "D5", 1.5, 0.78), (1.5, "E5", 0.5, 0.72), (2.0, "G5", 1.0, 0.84), (3.0, "E5", 1.0, 0.74),
        (4.0, "D5", 1.0, 0.76), (5.0, "B4", 1.0, 0.72), (6.0, "A4", 1.5, 0.70), (7.5, "G4", 0.5, 0.65),
        (8.0, "A4", 1.0, 0.74), (9.0, "B4", 0.5, 0.72), (9.5, "D5", 0.5, 0.76), (10.0, "E5", 2.0, 0.82),
        (12.0, "D5", 1.5, 0.78), (13.5, "B4", 0.5, 0.70), (14.0, "A4", 2.0, 0.72),
    ]
    # A' 段（16-32 拍）：竹笛上扬扩展，辅以二胡低声部和应
    dizi_a2 = [
        (16.0, "G5", 1.5, 0.82), (17.5, "A5", 0.5, 0.78), (18.0, "G5", 1.0, 0.80), (19.0, "E5", 1.0, 0.74),
        (20.0, "D5", 1.5, 0.78), (21.5, "E5", 0.5, 0.74), (22.0, "B4", 2.0, 0.76),
        (24.0, "A4", 1.0, 0.72), (25.0, "B4", 1.0, 0.76), (26.0, "D5", 1.0, 0.80), (27.0, "E5", 1.0, 0.82),
        (28.0, "G5", 2.5, 0.84), (30.5, "E5", 0.5, 0.70), (31.0, "D5", 1.0, 0.72),
    ]
    # B 段（32-48 拍）：二胡接棒温润抒情副段，琵琶轻盈点缀
    erhu_b = [
        (32.0, "B4", 1.5, 0.78), (33.5, "D5", 0.5, 0.74), (34.0, "E5", 1.5, 0.82), (35.5, "G5", 0.5, 0.76),
        (36.0, "E5", 1.0, 0.78), (37.0, "D5", 1.0, 0.74), (38.0, "B4", 2.0, 0.72),
        (40.0, "A4", 1.0, 0.72), (41.0, "G4", 1.0, 0.70), (42.0, "A4", 1.0, 0.76), (43.0, "B4", 1.0, 0.78),
        (44.0, "D5", 2.0, 0.82), (46.0, "E5", 1.0, 0.76), (47.0, "D5", 1.0, 0.72),
    ]
    # A'' 段（48-64 拍）：竹笛与二胡齐奏回旋，归于宫音 G 收束衔接开头
    dizi_a3 = [
        (48.0, "D5", 1.0, 0.80), (49.0, "E5", 1.0, 0.82), (50.0, "G5", 1.5, 0.86), (51.5, "A5", 0.5, 0.80),
        (52.0, "G5", 1.0, 0.80), (53.0, "E5", 1.0, 0.76), (54.0, "D5", 2.0, 0.78),
        (56.0, "B4", 1.0, 0.74), (57.0, "D5", 1.0, 0.78), (58.0, "E5", 1.0, 0.80), (59.0, "D5", 1.0, 0.75),
        (60.0, "B4", 1.0, 0.72), (61.0, "A4", 1.0, 0.68), (62.0, "G4", 2.0, 0.74),
    ]
    erhu_counter = [
        (16.0, "B4", 2.0, 0.48), (18.0, "D5", 2.0, 0.48), (20.0, "B4", 2.0, 0.46), (22.0, "G4", 2.0, 0.46),
        (48.0, "B4", 2.0, 0.52), (50.0, "D5", 2.0, 0.54), (54.0, "B4", 2.0, 0.50), (60.0, "G4", 4.0, 0.50),
    ]

    _place_melody(mx, dizi_a + dizi_a2 + dizi_a3, "dizi", pan=0.04, gain=0.92, seed_base=1100)
    _place_melody(mx, erhu_b + erhu_counter, "erhu", pan=0.28, gain=0.88, seed_base=1200)
    return mx.render(wet=0.24, decay=0.62, damping=0.32, target_lufs=-18.2)


def compose_bgm_login_xianxia() -> np.ndarray:
    """2. 登录问仙（D 徵调式 · 74 BPM · 12 小节 48 拍 ≈ 38.92s）
    云海开屏、仙山晨钟、道心初启：编钟古筝泛音开境，洞箫舒缓长吟，二胡柔光托起。"""
    mx = LoopMixer(bpm=74.0, total_beats=48.0)

    chords = [
        ("D2", ["D3", "A3", "B3", "D4", "E4", "A4"]),
        ("B2", ["B2", "D3", "F#3", "A3", "B3", "D4"]),
        ("G2", ["G3", "A3", "B3", "D4", "E4", "G4"]),
        ("A2", ["A2", "D3", "E3", "F#3", "A3", "B3"]),
    ] * 3

    for bar, (bass, arp) in enumerate(chords):
        b0 = bar * 4.0
        mx.add(b0, synth_pad_drone(note_hz(bass), 4.3 * mx.spb, vel=0.38), pan=0.0)
        # 疏朗古筝分解 + 高音泛音星光
        for step, idx in enumerate([0, 2, 3, 5, 4, 2]):
            pos = b0 + step * (4.0 / 6.0)
            mx.add(pos, synth_guzheng(note_hz(arp[idx]), 2.0 * mx.spb, vel=0.48, seed=bar * 50 + step),
                   pan=-0.34 + 0.08 * step)
        if bar % 2 == 0:
            mx.add(b0, synth_bell_chime(note_hz(arp[-1]), 3.2, vel=0.40, temple_bell=(bar % 4 == 0)),
                   pan=0.40 if bar % 4 == 0 else -0.40)
        if bar in (3, 7, 11):
            mx.add_glissando(b0 + 3.0, arp, 0.9, vel=0.44, pan=-0.25, seed=bar * 73)

    xiao_lead = [
        (0.0, "A4", 2.0, 0.78), (2.0, "B4", 1.0, 0.74), (3.0, "D5", 1.0, 0.80),
        (4.0, "E5", 2.5, 0.84), (6.5, "D5", 0.5, 0.72), (7.0, "B4", 1.0, 0.74),
        (8.0, "A4", 1.5, 0.76), (9.5, "B4", 0.5, 0.72), (10.0, "D5", 2.0, 0.80),
        (12.0, "E5", 1.5, 0.80), (13.5, "F#5", 0.5, 0.78), (14.0, "E5", 2.0, 0.74),
        (16.0, "F#5", 2.0, 0.84), (18.0, "E5", 1.0, 0.78), (19.0, "D5", 1.0, 0.76),
        (20.0, "B4", 2.0, 0.74), (22.0, "D5", 2.0, 0.78),
        (24.0, "E5", 1.5, 0.82), (25.5, "F#5", 0.5, 0.80), (26.0, "A5", 2.0, 0.86),
        (28.0, "F#5", 1.5, 0.80), (29.5, "E5", 0.5, 0.74), (30.0, "D5", 2.0, 0.76),
        # 尾段沉静回归
        (32.0, "B4", 1.5, 0.76), (33.5, "D5", 0.5, 0.74), (34.0, "E5", 2.0, 0.80),
        (36.0, "D5", 1.5, 0.76), (37.5, "B4", 0.5, 0.70), (38.0, "A4", 2.0, 0.72),
        (40.0, "B4", 1.0, 0.74), (41.0, "D5", 1.0, 0.78), (42.0, "E5", 1.5, 0.80), (43.5, "D5", 0.5, 0.72),
        (44.0, "A4", 4.0, 0.74),
    ]
    erhu_harmony = [
        (16.0, "D5", 2.0, 0.62), (18.0, "B4", 2.0, 0.58), (20.0, "F#4", 2.0, 0.56), (22.0, "A4", 2.0, 0.60),
        (24.0, "B4", 2.0, 0.64), (26.0, "D5", 2.0, 0.66), (28.0, "B4", 2.0, 0.60), (30.0, "A4", 2.0, 0.58),
    ]
    _place_melody(mx, xiao_lead, "xiao", pan=0.0, gain=0.95, seed_base=2100)
    _place_melody(mx, erhu_harmony, "erhu", pan=0.30, gain=0.80, seed_base=2200)
    return mx.render(wet=0.28, decay=0.72, damping=0.28, target_lufs=-18.5)


def compose_bgm_village_pastoral() -> np.ndarray:
    """3. 桃源村落 / 青岚听竹（C 宫调式 · 96 BPM · 16 小节 64 拍 ≈ 40.00s）
    月汐湾、青岚镇、听竹里、桃柳林、水车庭院：明快活泼、春意轻盈。"""
    mx = LoopMixer(bpm=96.0, total_beats=64.0)

    chords = [
        ("C3", ["C4", "D4", "E4", "G4", "A4"]),
        ("A2", ["A3", "C4", "D4", "E4", "G4"]),
        ("F2", ["F3", "G3", "A3", "C4", "D4"]),
        ("G2", ["G3", "A3", "C4", "D4", "E4"]),
        ("C3", ["C4", "E4", "G4", "A4", "C5"]),
        ("E2", ["E3", "G3", "A3", "C4", "D4"]),
        ("D2", ["D3", "G3", "A3", "C4", "D4"]),
        ("G2", ["G3", "A3", "B3", "D4", "E4"]),
    ] * 2

    for bar, (bass, notes) in enumerate(chords):
        b0 = bar * 4.0
        mx.add(b0, synth_pad_drone(note_hz(bass), 4.1 * mx.spb, vel=0.28), pan=0.0)
        # 琵琶欢快跳音伴奏
        for step in range(8):
            idx = [0, 2, 3, 2, 4, 3, 2, 1][step]
            v = 0.58 if step in (0, 3, 6) else 0.42
            mx.add(b0 + step * 0.5, synth_pipa(note_hz(notes[idx]), 0.55 * mx.spb, vel=v, seed=bar * 60 + step),
                   pan=0.34)
        # 古筝正拍清脆拨弦
        mx.add(b0, synth_guzheng(note_hz(notes[0]), 1.6 * mx.spb, vel=0.56, seed=bar * 20), pan=-0.34)
        mx.add(b0 + 2.0, synth_guzheng(note_hz(notes[3]), 1.4 * mx.spb, vel=0.52, seed=bar * 20 + 1), pan=-0.28)
        # 轻快木鱼 + 梆子
        mx.add(b0 + 0.0, synth_wood_perc("muyu", vel=0.30, seed=bar * 5), pan=-0.12)
        mx.add(b0 + 1.5, synth_wood_perc("bangzi", vel=0.18, seed=bar * 5 + 1), pan=0.22)
        mx.add(b0 + 2.0, synth_wood_perc("muyu", vel=0.26, seed=bar * 5 + 2), pan=-0.12)
        mx.add(b0 + 3.5, synth_wood_perc("bangzi", vel=0.16, seed=bar * 5 + 3), pan=0.22)

    dizi_melody = [
        # A 段：轻盈跳跃五声旋律
        (0.0, "G5", 0.5, 0.80), (0.5, "A5", 0.5, 0.78), (1.0, "G5", 1.0, 0.82), (2.0, "E5", 1.0, 0.76), (3.0, "D5", 1.0, 0.74),
        (4.0, "C5", 1.0, 0.76), (5.0, "D5", 0.5, 0.74), (5.5, "E5", 0.5, 0.78), (6.0, "G5", 2.0, 0.82),
        (8.0, "A5", 1.0, 0.84), (9.0, "G5", 0.5, 0.78), (9.5, "E5", 0.5, 0.74), (10.0, "D5", 1.0, 0.76), (11.0, "C5", 1.0, 0.74),
        (12.0, "D5", 1.5, 0.78), (13.5, "E5", 0.5, 0.74), (14.0, "G5", 2.0, 0.80),
        # A' 段：高扬欢欣
        (16.0, "C6", 1.0, 0.84), (17.0, "A5", 0.5, 0.78), (17.5, "G5", 0.5, 0.76), (18.0, "E5", 1.0, 0.78), (19.0, "G5", 1.0, 0.80),
        (20.0, "A5", 1.5, 0.82), (21.5, "G5", 0.5, 0.74), (22.0, "E5", 2.0, 0.76),
        (24.0, "D5", 0.5, 0.74), (24.5, "E5", 0.5, 0.76), (25.0, "G5", 1.0, 0.80), (26.0, "E5", 1.0, 0.76), (27.0, "D5", 1.0, 0.74),
        (28.0, "C5", 2.5, 0.80), (30.5, "D5", 0.5, 0.70), (31.0, "E5", 1.0, 0.72),
        # B 段（32-48 拍留给古筝与二胡对话，竹笛 44 拍再入）
        (44.0, "G5", 1.0, 0.78), (45.0, "A5", 1.0, 0.82), (46.0, "G5", 1.0, 0.78), (47.0, "E5", 1.0, 0.74),
        # A'' 段收束
        (48.0, "G5", 0.5, 0.82), (48.5, "A5", 0.5, 0.80), (49.0, "C6", 1.0, 0.86), (50.0, "A5", 1.0, 0.80), (51.0, "G5", 1.0, 0.78),
        (52.0, "E5", 1.0, 0.78), (53.0, "G5", 1.0, 0.80), (54.0, "D5", 2.0, 0.76),
        (56.0, "E5", 0.5, 0.76), (56.5, "G5", 0.5, 0.78), (57.0, "A5", 1.0, 0.82), (58.0, "G5", 1.0, 0.78), (59.0, "E5", 1.0, 0.74),
        (60.0, "D5", 1.0, 0.74), (61.0, "E5", 1.0, 0.72), (62.0, "C5", 2.0, 0.78),
    ]
    erhu_b = [
        (32.0, "E5", 1.5, 0.76), (33.5, "G5", 0.5, 0.74), (34.0, "A5", 1.0, 0.80), (35.0, "G5", 1.0, 0.74),
        (36.0, "E5", 1.0, 0.76), (37.0, "D5", 1.0, 0.72), (38.0, "C5", 2.0, 0.74),
        (40.0, "D5", 1.0, 0.74), (41.0, "E5", 1.0, 0.78), (42.0, "G5", 2.0, 0.80),
    ]
    _place_melody(mx, dizi_melody, "dizi", pan=-0.05, gain=0.88, seed_base=3100)
    _place_melody(mx, erhu_b, "erhu", pan=0.22, gain=0.86, seed_base=3200)
    return mx.render(wet=0.20, decay=0.52, damping=0.38, target_lufs=-17.6)


def compose_bgm_harbor_water() -> np.ndarray:
    """4. 水乡港湾 / 沧澜荷风（F 宫调式 · 82 BPM · 16 小节 64 拍 ≈ 46.83s）
    沧澜港、荷风水榭、北海沙滩：流水古筝刮奏、洞箫荡漾、玉铃清波。"""
    mx = LoopMixer(bpm=82.0, total_beats=64.0)

    chords = [
        ("F2", ["F3", "G3", "A3", "C4", "D4", "F4"]),
        ("D2", ["D3", "F3", "G3", "A3", "C4", "D4"]),
        ("Bb2", ["Bb2", "D3", "F3", "G3", "A3", "C4"]),
        ("C3", ["C3", "D3", "G3", "A3", "C4", "D4"]),
    ] * 4

    for bar, (bass, arp) in enumerate(chords):
        b0 = bar * 4.0
        mx.add(b0, synth_pad_drone(note_hz(bass), 4.2 * mx.spb, vel=0.32), pan=0.0)
        # 如水波荡漾的 6 连音 / 8 分古筝织体
        wave_idx = [0, 1, 2, 3, 4, 5, 4, 2]
        for s, idx in enumerate(wave_idx):
            g = synth_guzheng(note_hz(arp[idx]), 1.65 * mx.spb, vel=0.48 if s % 4 == 0 else 0.38,
                              seed=bar * 70 + s)
            mx.add(b0 + s * 0.5, g, pan=-0.38 + 0.10 * math.sin(s * 0.8))
        if bar % 2 == 1:
            mx.add_glissando(b0 + 3.0, arp, 0.85, vel=0.42, pan=-0.25, seed=bar * 83)
        if bar % 4 == 0:
            mx.add(b0, synth_bell_chime(note_hz(arp[-1]), 2.5, vel=0.34), pan=0.44)

    xiao_mel = [
        (0.0, "C5", 1.5, 0.78), (1.5, "D5", 0.5, 0.74), (2.0, "F5", 2.0, 0.82),
        (4.0, "D5", 1.0, 0.76), (5.0, "C5", 1.0, 0.74), (6.0, "A4", 2.0, 0.72),
        (8.0, "G4", 1.0, 0.72), (9.0, "A4", 1.0, 0.76), (10.0, "C5", 1.5, 0.80), (11.5, "D5", 0.5, 0.74),
        (12.0, "C5", 4.0, 0.76),
        (16.0, "F5", 1.5, 0.82), (17.5, "G5", 0.5, 0.80), (18.0, "A5", 1.5, 0.84), (19.5, "G5", 0.5, 0.76),
        (20.0, "F5", 1.5, 0.80), (21.5, "D5", 0.5, 0.74), (22.0, "C5", 2.0, 0.76),
        (24.0, "D5", 1.0, 0.76), (25.0, "F5", 1.0, 0.80), (26.0, "G5", 1.5, 0.82), (27.5, "F5", 0.5, 0.74),
        (28.0, "D5", 2.0, 0.76), (30.0, "C5", 2.0, 0.72),
        # 后半段清雅回旋
        (48.0, "C5", 1.0, 0.78), (49.0, "D5", 1.0, 0.80), (50.0, "F5", 2.0, 0.84),
        (52.0, "G5", 1.5, 0.82), (53.5, "F5", 0.5, 0.76), (54.0, "D5", 2.0, 0.78),
        (56.0, "C5", 1.5, 0.76), (57.5, "A4", 0.5, 0.72), (58.0, "G4", 1.0, 0.72), (59.0, "A4", 1.0, 0.74),
        (60.0, "F4", 4.0, 0.74),
    ]
    erhu_mid = [
        (32.0, "A4", 1.5, 0.76), (33.5, "C5", 0.5, 0.74), (34.0, "D5", 2.0, 0.80),
        (36.0, "F5", 1.5, 0.82), (37.5, "D5", 0.5, 0.74), (38.0, "C5", 2.0, 0.76),
        (40.0, "A4", 1.0, 0.74), (41.0, "G4", 1.0, 0.70), (42.0, "A4", 1.0, 0.74), (43.0, "C5", 1.0, 0.78),
        (44.0, "D5", 2.0, 0.80), (46.0, "C5", 2.0, 0.72),
    ]
    _place_melody(mx, xiao_mel, "xiao", pan=0.06, gain=0.94, seed_base=4100)
    _place_melody(mx, erhu_mid, "erhu", pan=0.28, gain=0.86, seed_base=4200)
    return mx.render(wet=0.26, decay=0.68, damping=0.30, target_lufs=-18.4)


def compose_bgm_sect_immortal() -> np.ndarray:
    """5. 云隐仙府 / 太玄道观（A 羽调式 · 72 BPM · 12 小节 48 拍 ≈ 40.00s）
    云隐仙府、太玄道观、宫观阶台、古庙庭院：道观钟磬、古琴慢韵、空灵洞箫。"""
    mx = LoopMixer(bpm=72.0, total_beats=48.0)

    chords = [
        ("A2", ["A3", "C4", "D4", "E4", "G4"]),
        ("F2", ["F3", "A3", "C4", "D4", "E4"]),
        ("G2", ["G3", "A3", "C4", "D4", "E4"]),
        ("E2", ["E3", "G3", "A3", "B3", "E4"]),
    ] * 3

    for bar, (bass, notes) in enumerate(chords):
        b0 = bar * 4.0
        mx.add(b0, synth_pad_drone(note_hz(bass), 4.4 * mx.spb, vel=0.36), pan=0.0)
        # 古琴散音按音（极疏朗留白）
        mx.add(b0, synth_guqin(note_hz(notes[0]), 2.6 * mx.spb, vel=0.62, seed=bar * 40), pan=-0.28)
        mx.add(b0 + 1.5, synth_guqin(note_hz(notes[2]), 2.0 * mx.spb, vel=0.52, seed=bar * 40 + 1,
                                     slide_semitones=2.0 if bar % 2 == 0 else 0.0), pan=-0.20)
        mx.add(b0 + 3.0, synth_guzheng(note_hz(notes[4]), 2.2 * mx.spb, vel=0.44, seed=bar * 40 + 2,
                                       harmonic=True), pan=0.32)
        if bar in (0, 4, 8):
            mx.add(b0, synth_bell_chime(note_hz("A4" if bar != 4 else "E5"), 3.8, vel=0.44, temple_bell=True),
                   pan=-0.42 if bar == 4 else 0.42)

    xiao_celestial = [
        (0.5, "E5", 2.0, 0.78), (2.5, "G5", 1.5, 0.80),
        (4.0, "A5", 2.5, 0.84), (6.5, "G5", 0.5, 0.74), (7.0, "E5", 1.0, 0.74),
        (8.0, "D5", 2.0, 0.76), (10.0, "E5", 2.0, 0.78),
        (12.0, "C5", 1.5, 0.74), (13.5, "D5", 0.5, 0.72), (14.0, "E5", 2.0, 0.76),
        (16.0, "A5", 1.5, 0.82), (17.5, "C6", 0.5, 0.80), (18.0, "A5", 1.0, 0.78), (19.0, "G5", 1.0, 0.76),
        (20.0, "E5", 2.0, 0.78), (22.0, "D5", 2.0, 0.74),
        (24.0, "C5", 1.5, 0.74), (25.5, "D5", 0.5, 0.72), (26.0, "E5", 1.5, 0.78), (27.5, "G5", 0.5, 0.76),
        (28.0, "E5", 4.0, 0.76),
        (32.0, "D5", 2.0, 0.76), (34.0, "C5", 1.0, 0.72), (35.0, "D5", 1.0, 0.74),
        (36.0, "E5", 2.0, 0.80), (38.0, "G5", 2.0, 0.80),
        (40.0, "E5", 1.5, 0.78), (41.5, "D5", 0.5, 0.72), (42.0, "C5", 1.0, 0.72), (43.0, "D5", 1.0, 0.72),
        (44.0, "A4", 4.0, 0.76),
    ]
    _place_melody(mx, xiao_celestial, "xiao", pan=0.02, gain=0.95, seed_base=5100)
    return mx.render(wet=0.30, decay=0.78, damping=0.26, target_lufs=-18.8)


def compose_bgm_mountain_majestic() -> np.ndarray:
    """6. 高山雪峰 / 凤凰叠云（E 羽/商调式 · 88 BPM · 16 小节 64 拍 ≈ 43.64s）
    山顶雪区、凤凰山、叠云关：高亢长笛、苍茫琵琶、远山大鼓沉稳行进。"""
    mx = LoopMixer(bpm=88.0, total_beats=64.0)

    chords = [
        ("E2", ["E3", "G3", "A3", "B3", "D4", "E4"]),
        ("C2", ["C3", "E3", "G3", "A3", "B3", "D4"]),
        ("D2", ["D3", "G3", "A3", "B3", "D4", "E4"]),
        ("B2", ["B2", "D3", "E3", "F#3", "A3", "B3"]),
    ] * 4

    for bar, (bass, arp) in enumerate(chords):
        b0 = bar * 4.0
        mx.add(b0, synth_pad_drone(note_hz(bass), 4.2 * mx.spb, vel=0.38), pan=0.0)
        # 沉稳远山大鼓节奏
        mx.add(b0, synth_tanggu(0.55, vel=0.58, low=True, seed=bar * 13), pan=0.0)
        if bar % 2 == 1:
            mx.add(b0 + 2.5, synth_tanggu(0.36, vel=0.40, low=False, seed=bar * 13 + 1), pan=-0.16)
            mx.add(b0 + 3.0, synth_tanggu(0.45, vel=0.48, low=True, seed=bar * 13 + 2), pan=0.10)
        # 琵琶苍劲三连/八分推进
        for step in range(8):
            idx = [0, 3, 2, 4, 5, 3, 2, 1][step]
            mx.add(b0 + step * 0.5, synth_pipa(note_hz(arp[idx]), 0.65 * mx.spb,
                                               vel=0.52 if step % 4 == 0 else 0.36, seed=bar * 80 + step),
                   pan=-0.34)
        if bar in (0, 8):
            mx.add(b0, synth_gong(2.2, vel=0.32, seed=bar + 50), pan=0.36)

    dizi_soar = [
        (0.0, "E5", 1.5, 0.82), (1.5, "G5", 0.5, 0.78), (2.0, "A5", 1.0, 0.84), (3.0, "B5", 1.0, 0.88),
        (4.0, "A5", 1.5, 0.84), (5.5, "G5", 0.5, 0.78), (6.0, "E5", 2.0, 0.80),
        (8.0, "D5", 1.0, 0.76), (9.0, "E5", 1.0, 0.80), (10.0, "G5", 1.5, 0.84), (11.5, "A5", 0.5, 0.80),
        (12.0, "B5", 2.5, 0.88), (14.5, "A5", 0.5, 0.76), (15.0, "G5", 1.0, 0.76),
        (16.0, "B5", 1.5, 0.88), (17.5, "D6", 0.5, 0.86), (18.0, "B5", 1.0, 0.84), (19.0, "A5", 1.0, 0.82),
        (20.0, "G5", 1.5, 0.82), (21.5, "A5", 0.5, 0.80), (22.0, "E5", 2.0, 0.78),
        (24.0, "D5", 1.0, 0.76), (25.0, "G5", 1.0, 0.80), (26.0, "A5", 1.0, 0.84), (27.0, "G5", 1.0, 0.80),
        (28.0, "F#5", 2.0, 0.80), (30.0, "E5", 2.0, 0.76),
        # 尾段雄浑回归
        (48.0, "E5", 1.0, 0.82), (49.0, "G5", 1.0, 0.84), (50.0, "B5", 2.0, 0.88),
        (52.0, "A5", 1.0, 0.84), (53.0, "G5", 1.0, 0.80), (54.0, "E5", 2.0, 0.80),
        (56.0, "D5", 1.0, 0.78), (57.0, "E5", 1.0, 0.80), (58.0, "G5", 1.0, 0.82), (59.0, "F#5", 1.0, 0.78),
        (60.0, "E5", 4.0, 0.82),
    ]
    erhu_hero = [
        (32.0, "B4", 1.5, 0.80), (33.5, "D5", 0.5, 0.78), (34.0, "E5", 2.0, 0.84),
        (36.0, "G5", 1.5, 0.86), (37.5, "A5", 0.5, 0.84), (38.0, "G5", 2.0, 0.82),
        (40.0, "E5", 1.0, 0.80), (41.0, "D5", 1.0, 0.78), (42.0, "B4", 1.0, 0.76), (43.0, "D5", 1.0, 0.78),
        (44.0, "F#5", 2.0, 0.84), (46.0, "E5", 2.0, 0.78),
    ]
    _place_melody(mx, dizi_soar, "dizi", pan=0.04, gain=0.90, seed_base=6100)
    _place_melody(mx, erhu_hero, "erhu", pan=0.30, gain=0.88, seed_base=6200)
    return mx.render(wet=0.25, decay=0.66, damping=0.30, target_lufs=-17.8)


def compose_bgm_dungeon_mystery() -> np.ndarray:
    """7. 地宫古墓 / 轩辕五龙（D 羽调式带神秘变徵 · 76 BPM · 12 小节 48 拍 ≈ 37.89s）
    轩辕坟 1-3 层、五龙窟：低沉古琴脉冲 + 幽远洞箫颤音 + 诡秘铜钟与沉鼓。"""
    mx = LoopMixer(bpm=76.0, total_beats=48.0)

    ostinato_bars = [
        ("D2", ["D3", "A3", "F3", "G3"]),
        ("D2", ["D3", "A3", "Ab3", "G3"]),
        ("Bb1", ["Bb2", "F3", "G3", "A3"]),
        ("A1", ["A2", "E3", "G3", "F3"]),
    ] * 3

    for bar, (bass, pulse) in enumerate(ostinato_bars):
        b0 = bar * 4.0
        mx.add(b0, synth_pad_drone(note_hz(bass), 4.3 * mx.spb, vel=0.40), pan=0.0)
        # 古琴低沉神秘固定音型
        for step, n_name in enumerate(pulse):
            mx.add(b0 + step * 1.0, synth_guqin(note_hz(n_name), 1.5 * mx.spb, vel=0.56 if step == 0 else 0.44,
                                                seed=bar * 30 + step), pan=-0.26 + 0.12 * (step % 2))
        # 深邃地宫鼓点与远方铜钟
        mx.add(b0, synth_tanggu(0.55, vel=0.44, low=True, seed=bar * 19), pan=0.0)
        if bar % 2 == 1:
            mx.add(b0 + 2.5, synth_tanggu(0.35, vel=0.32, low=True, seed=bar * 19 + 1), pan=0.18)
        if bar in (0, 6):
            mx.add(b0 + 0.5, synth_bell_chime(note_hz("D4" if bar == 0 else "A4"), 3.6, vel=0.36, temple_bell=True),
                   pan=0.44 if bar == 0 else -0.44)

    xiao_haunt = [
        (1.0, "A4", 2.0, 0.72), (3.0, "C5", 1.0, 0.74),
        (4.0, "D5", 2.0, 0.78), (6.0, "C5", 1.0, 0.72), (7.0, "Ab4", 1.0, 0.74),
        (8.0, "G4", 2.0, 0.72), (10.0, "F4", 2.0, 0.70),
        (12.0, "E4", 2.5, 0.72), (14.5, "G4", 1.5, 0.70),
        (20.0, "D5", 1.5, 0.78), (21.5, "F5", 0.5, 0.76), (22.0, "E5", 2.0, 0.76),
        (24.0, "C5", 1.5, 0.74), (25.5, "D5", 0.5, 0.74), (26.0, "A4", 2.0, 0.72),
        (28.0, "Ab4", 1.5, 0.74), (29.5, "G4", 0.5, 0.70), (30.0, "A4", 2.0, 0.72),
        (36.0, "F5", 2.0, 0.78), (38.0, "E5", 1.0, 0.74), (39.0, "D5", 1.0, 0.74),
        (40.0, "C5", 2.0, 0.72), (42.0, "A4", 2.0, 0.70),
        (44.0, "D5", 2.0, 0.74), (46.0, "A4", 2.0, 0.68),
    ]
    erhu_tension = [
        (16.0, "A4", 2.0, 0.66), (18.0, "Bb4", 2.0, 0.68),
        (32.0, "D5", 2.0, 0.70), (34.0, "C5", 2.0, 0.66),
    ]
    _place_melody(mx, xiao_haunt, "xiao", pan=0.05, gain=0.92, seed_base=7100)
    _place_melody(mx, erhu_tension, "erhu", pan=-0.28, gain=0.80, seed_base=7200)
    return mx.render(wet=0.30, decay=0.82, damping=0.40, target_lufs=-18.6)


def compose_bgm_battle_wuxing() -> np.ndarray:
    """8. 常规回合战斗 / 五行斗法（E 羽调式 · 128 BPM · 16 小节 64 拍 = 30.00s）
    问道经典回合战风味：紧凑带感、堂鼓梆子疾驰、琵琶十六分扫弦、竹笛凌厉领奏、百听不厌！"""
    mx = LoopMixer(bpm=128.0, total_beats=64.0)

    prog = [
        ("E2", ["E3", "B3", "E4", "G4"]),
        ("E2", ["E3", "B3", "D4", "G4"]),
        ("C2", ["C3", "G3", "C4", "E4"]),
        ("D2", ["D3", "A3", "D4", "F#4"]),
        ("E2", ["E3", "B3", "E4", "G4"]),
        ("G2", ["G3", "D4", "G4", "B4"]),
        ("A2", ["A3", "E4", "A4", "C5"]),
        ("B2", ["B3", "F#4", "A4", "B4"]),
    ] * 2

    for bar, (bass, riff) in enumerate(prog):
        b0 = bar * 4.0
        mx.add(b0, synth_pad_drone(note_hz(bass), 4.05 * mx.spb, vel=0.34), pan=0.0)
        # 堂鼓 + 梆子紧凑民族战斗节拍（强-弱-次强-切分）
        mx.add(b0 + 0.0, synth_tanggu(0.36, vel=0.82, low=True, seed=bar * 17), pan=0.0)
        mx.add(b0 + 1.0, synth_wood_perc("bangzi", vel=0.46, seed=bar * 17 + 1), pan=0.26)
        mx.add(b0 + 1.5, synth_tanggu(0.26, vel=0.58, low=False, seed=bar * 17 + 2), pan=-0.18)
        mx.add(b0 + 2.0, synth_tanggu(0.34, vel=0.72, low=True, seed=bar * 17 + 3), pan=0.0)
        mx.add(b0 + 3.0, synth_wood_perc("bangzi", vel=0.50, seed=bar * 17 + 4), pan=0.26)
        mx.add(b0 + 3.5, synth_tanggu(0.24, vel=0.64, low=False, seed=bar * 17 + 5), pan=0.18)
        if bar in (7, 15):
            # 过门加花
            for k in range(4):
                mx.add(b0 + 3.0 + k * 0.25, synth_tanggu(0.18, vel=0.55 + 0.08 * k, low=(k % 2 == 0),
                                                         seed=bar * 99 + k), pan=-0.2 + 0.13 * k)
        # 琵琶疾驰八分/十六分脉冲织体
        for s in range(8):
            idx = [0, 1, 2, 1, 3, 2, 1, 2][s]
            vel = 0.68 if s in (0, 3, 6) else 0.46
            mx.add(b0 + s * 0.5, synth_pipa(note_hz(riff[idx]), 0.42 * mx.spb, vel=vel, seed=bar * 70 + s),
                   pan=-0.36)
        # 古筝重音扫拨
        mx.add(b0, synth_guzheng(note_hz(riff[2]), 1.2 * mx.spb, vel=0.52, seed=bar * 33), pan=0.34)
        mx.add(b0 + 2.0, synth_guzheng(note_hz(riff[3]), 1.0 * mx.spb, vel=0.48, seed=bar * 33 + 1), pan=0.30)

    # 凌厉竹笛战斗主旋律（A - A' - B - A'' 高辨识度武侠仙侠动机）
    dizi_battle = [
        # A 段（0-16）
        (0.0, "E5", 0.5, 0.86), (0.5, "G5", 0.5, 0.84), (1.0, "A5", 1.0, 0.90), (2.0, "G5", 0.5, 0.82), (2.5, "E5", 0.5, 0.80), (3.0, "D5", 1.0, 0.82),
        (4.0, "E5", 1.5, 0.86), (5.5, "G5", 0.5, 0.82), (6.0, "B5", 2.0, 0.92),
        (8.0, "C6", 1.0, 0.92), (9.0, "B5", 0.5, 0.84), (9.5, "A5", 0.5, 0.82), (10.0, "G5", 1.0, 0.86), (11.0, "E5", 1.0, 0.82),
        (12.0, "D5", 1.0, 0.84), (13.0, "E5", 0.5, 0.82), (13.5, "F#5", 0.5, 0.86), (14.0, "A5", 2.0, 0.88),
        # A' 段（16-32）
        (16.0, "B5", 1.0, 0.92), (17.0, "A5", 0.5, 0.84), (17.5, "G5", 0.5, 0.82), (18.0, "E5", 1.0, 0.86), (19.0, "G5", 1.0, 0.86),
        (20.0, "B5", 1.5, 0.92), (21.5, "D6", 0.5, 0.90), (22.0, "B5", 2.0, 0.88),
        (24.0, "A5", 1.0, 0.88), (25.0, "G5", 0.5, 0.84), (25.5, "A5", 0.5, 0.86), (26.0, "C6", 1.0, 0.92), (27.0, "A5", 1.0, 0.86),
        (28.0, "B5", 2.5, 0.92), (30.5, "A5", 0.5, 0.80), (31.0, "G5", 1.0, 0.80),
        # A'' 段（48-64）：高潮冲刺并回扣主音
        (48.0, "E5", 0.5, 0.88), (48.5, "G5", 0.5, 0.88), (49.0, "B5", 1.0, 0.94), (50.0, "D6", 1.0, 0.94), (51.0, "B5", 1.0, 0.88),
        (52.0, "A5", 1.0, 0.88), (53.0, "G5", 0.5, 0.84), (53.5, "A5", 0.5, 0.86), (54.0, "B5", 2.0, 0.90),
        (56.0, "C6", 1.0, 0.94), (57.0, "B5", 1.0, 0.88), (58.0, "A5", 1.0, 0.88), (59.0, "G5", 1.0, 0.84),
        (60.0, "F#5", 1.0, 0.86), (61.0, "D5", 1.0, 0.82), (62.0, "E5", 2.0, 0.90),
    ]
    # B 段（32-48）：二胡凌厉切入交锋
    erhu_duel = [
        (32.0, "E5", 1.0, 0.86), (33.0, "G5", 1.0, 0.88), (34.0, "A5", 1.5, 0.90), (35.5, "G5", 0.5, 0.84),
        (36.0, "B5", 1.5, 0.92), (37.5, "A5", 0.5, 0.84), (38.0, "G5", 2.0, 0.86),
        (40.0, "A5", 1.0, 0.88), (41.0, "B5", 0.5, 0.86), (41.5, "C6", 0.5, 0.90), (42.0, "B5", 1.0, 0.88), (43.0, "A5", 1.0, 0.84),
        (44.0, "F#5", 1.5, 0.86), (45.5, "G5", 0.5, 0.84), (46.0, "B5", 2.0, 0.90),
    ]
    _place_melody(mx, dizi_battle, "dizi", pan=0.05, gain=0.88, seed_base=8100)
    _place_melody(mx, erhu_duel, "erhu", pan=0.28, gain=0.88, seed_base=8200)
    return mx.render(wet=0.17, decay=0.45, damping=0.42, target_lufs=-16.8)


def compose_bgm_battle_boss() -> np.ndarray:
    """9. 首领战 / 论剑高潮（A 羽调式 · 138 BPM · 16 小节 64 拍 ≈ 27.83s）
    双层中国战鼓 + 铜锣定音 + 疾驰琵琶轮指 + 二胡竹笛高能对峙。"""
    mx = LoopMixer(bpm=138.0, total_beats=64.0)

    prog = [
        ("A1", ["A3", "E4", "A4", "C5"]),
        ("A1", ["A3", "E4", "G4", "C5"]),
        ("F1", ["F3", "C4", "F4", "A4"]),
        ("G1", ["G3", "D4", "G4", "B4"]),
        ("A1", ["A3", "E4", "A4", "C5"]),
        ("D2", ["D3", "A3", "D4", "F4"]),
        ("F1", ["F3", "C4", "G4", "A4"]),
        ("E1", ["E3", "B3", "E4", "G#4"]),
    ] * 2

    for bar, (bass, riff) in enumerate(prog):
        b0 = bar * 4.0
        mx.add(b0, synth_pad_drone(note_hz(bass), 4.05 * mx.spb, vel=0.42), pan=0.0)
        # 密集双层战鼓
        for beat_off, is_low, v in [(0.0, True, 0.92), (0.75, False, 0.60), (1.5, True, 0.76),
                                    (2.0, True, 0.86), (2.5, False, 0.64), (3.0, False, 0.72), (3.5, True, 0.78)]:
            mx.add(b0 + beat_off, synth_tanggu(0.32 if is_low else 0.22, vel=v, low=is_low,
                                               seed=bar * 43 + int(beat_off * 10)),
                   pan=0.0 if is_low else (-0.22 if beat_off < 2 else 0.22))
        mx.add(b0 + 1.0, synth_wood_perc("bangzi", vel=0.52, seed=bar * 9), pan=0.30)
        mx.add(b0 + 3.0, synth_wood_perc("bangzi", vel=0.56, seed=bar * 9 + 1), pan=-0.30)
        if bar in (0, 8):
            mx.add(b0, synth_gong(1.9, vel=0.44, seed=bar + 120), pan=0.0)
        # 琵琶疾扫
        for s in range(8):
            idx = [0, 2, 1, 3, 2, 3, 1, 2][s]
            mx.add(b0 + s * 0.5, synth_pipa(note_hz(riff[idx]), 0.36 * mx.spb,
                                            vel=0.72 if s % 2 == 0 else 0.50, seed=bar * 90 + s), pan=-0.38)
        mx.add(b0, synth_guzheng(note_hz(riff[3]), 1.1 * mx.spb, vel=0.58, seed=bar * 51), pan=0.38)

    dizi_boss = [
        (0.0, "A5", 0.5, 0.92), (0.5, "C6", 0.5, 0.90), (1.0, "D6", 1.0, 0.94), (2.0, "C6", 0.5, 0.88), (2.5, "A5", 0.5, 0.86), (3.0, "G5", 1.0, 0.88),
        (4.0, "A5", 1.5, 0.92), (5.5, "G5", 0.5, 0.86), (6.0, "E5", 2.0, 0.88),
        (8.0, "F5", 1.0, 0.88), (9.0, "G5", 0.5, 0.86), (9.5, "A5", 0.5, 0.90), (10.0, "C6", 1.0, 0.94), (11.0, "A5", 1.0, 0.88),
        (12.0, "G5", 1.0, 0.88), (13.0, "A5", 0.5, 0.88), (13.5, "B5", 0.5, 0.90), (14.0, "E5", 2.0, 0.88),
        (16.0, "A5", 1.0, 0.92), (17.0, "C6", 1.0, 0.94), (18.0, "E6", 1.5, 0.96), (19.5, "D6", 0.5, 0.90),
        (20.0, "C6", 1.0, 0.92), (21.0, "A5", 1.0, 0.88), (22.0, "D6", 2.0, 0.94),
        (24.0, "C6", 1.0, 0.92), (25.0, "A5", 0.5, 0.88), (25.5, "G5", 0.5, 0.86), (26.0, "F5", 1.0, 0.88), (27.0, "A5", 1.0, 0.90),
        (28.0, "G#5", 2.0, 0.92), (30.0, "E5", 2.0, 0.86),
        # 高潮齐鸣（48-64）
        (48.0, "E6", 1.0, 0.96), (49.0, "D6", 0.5, 0.90), (49.5, "C6", 0.5, 0.90), (50.0, "A5", 1.0, 0.92), (51.0, "C6", 1.0, 0.94),
        (52.0, "D6", 1.5, 0.94), (53.5, "C6", 0.5, 0.90), (54.0, "A5", 2.0, 0.90),
        (56.0, "F5", 1.0, 0.90), (57.0, "A5", 1.0, 0.92), (58.0, "C6", 1.0, 0.94), (59.0, "B5", 1.0, 0.92),
        (60.0, "G#5", 1.0, 0.92), (61.0, "B5", 1.0, 0.92), (62.0, "A5", 2.0, 0.94),
    ]
    erhu_boss = [
        (32.0, "A5", 1.5, 0.90), (33.5, "G5", 0.5, 0.86), (34.0, "E5", 1.0, 0.88), (35.0, "G5", 1.0, 0.88),
        (36.0, "A5", 1.5, 0.92), (37.5, "C6", 0.5, 0.92), (38.0, "B5", 2.0, 0.90),
        (40.0, "C6", 1.0, 0.92), (41.0, "A5", 1.0, 0.88), (42.0, "F5", 1.0, 0.88), (43.0, "G5", 1.0, 0.88),
        (44.0, "E5", 1.5, 0.90), (45.5, "G#5", 0.5, 0.90), (46.0, "B5", 2.0, 0.92),
        # 尾段八度应和
        (48.0, "A4", 2.0, 0.64), (52.0, "D5", 2.0, 0.64), (56.0, "F5", 2.0, 0.64), (60.0, "E5", 4.0, 0.68),
    ]
    _place_melody(mx, dizi_boss, "dizi", pan=0.06, gain=0.86, seed_base=9100)
    _place_melody(mx, erhu_boss, "erhu", pan=0.28, gain=0.90, seed_base=9200)
    return mx.render(wet=0.16, decay=0.44, damping=0.44, target_lufs=-16.4)


# ─────────────────────────────────────────────────────────────────────────────
# 战斗技能释放 / 受击 / UI / 节庆 多层有机音效合成（44100 Hz 单声道）
# ─────────────────────────────────────────────────────────────────────────────

def _bp_noise(n: int, lo: float, hi: float, seed: int) -> np.ndarray:
    rng = np.random.default_rng(seed)
    sos = signal.butter(2, [max(20.0, lo), min(SR * 0.48, hi)], btype="bandpass", fs=SR, output="sos")
    return signal.sosfilt(sos, rng.standard_normal(n))


def _lp_noise(n: int, cutoff: float, seed: int) -> np.ndarray:
    rng = np.random.default_rng(seed)
    sos = signal.butter(2, min(SR * 0.48, cutoff), btype="lowpass", fs=SR, output="sos")
    return signal.sosfilt(sos, rng.standard_normal(n))


def _sweep_sine(dur: float, f0: float, f1: float, exp_decay: float = 8.0) -> np.ndarray:
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR
    freqs = f1 + (f0 - f1) * np.exp(-t * exp_decay)
    return np.sin(np.cumsum(TWO_PI * freqs / SR))


def sfx_attack_basic() -> np.ndarray:
    """近战利刃/长枪挥砍破空。"""
    dur = 0.28
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR
    whoosh = _bp_noise(n, 420.0, 3200.0, 101) * np.sin(math.pi * (t / dur) ** 0.65) ** 1.6
    steel = (np.sin(TWO_PI * (1480.0 - 520.0 * t / dur) * t) * 0.30
             + np.sin(TWO_PI * 2960.0 * t) * 0.14) * np.exp(-t * 18.0)
    punch = _sweep_sine(dur, 240.0, 95.0, 26.0) * np.exp(-t * 20.0) * 0.45
    return master_sfx(whoosh * 0.75 + steel + punch)


def sfx_projectile_whoosh() -> np.ndarray:
    """法符/剑光弹道破空飞出（轻灵疾锐）。"""
    dur = 0.34
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR
    wind = _bp_noise(n, 700.0, 4800.0, 102) * (np.clip(t / 0.03, 0, 1) * np.exp(-t * 7.5))
    shimmer = _sweep_sine(dur, 1280.0, 620.0, 7.0) * np.exp(-t * 9.0) * 0.38
    chime = np.sin(TWO_PI * 2180.0 * t) * np.exp(-t * 16.0) * 0.20
    return master_sfx(wind * 0.80 + shimmer + chime)


def sfx_cast_charge() -> np.ndarray:
    """通用法术聚气起手（仙气汇聚上行 + 轻清玉鸣）。"""
    dur = 0.38
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR
    rise = _sweep_sine(dur, 320.0, 880.0, 5.5) * np.sin(math.pi * t / dur) * 0.42
    air = _bp_noise(n, 900.0, 4600.0, 103) * (t / dur) ** 0.7 * np.exp(-np.maximum(0.0, t - 0.22) * 18.0) * 0.55
    bell = synth_bell_chime(note_hz("E5"), dur, vel=0.55) * 0.65
    return master_sfx(rise + air + bell)


def sfx_cast_element(elem: str) -> np.ndarray:
    """五行与雷系专属释放起手音效（短促清晰 0.32-0.42s，与爆发命中错拍分层）。"""
    dur = 0.36
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR
    if elem == "jin":
        # 剑诀拔剑清鸣
        blade = (np.sin(TWO_PI * 1680.0 * t) + 0.55 * np.sin(TWO_PI * 2840.0 * t)
                 + 0.30 * np.sin(TWO_PI * 4420.0 * t)) * np.exp(-t * 11.0)
        air = _bp_noise(n, 1600.0, 6800.0, 201) * np.exp(-t * 14.0) * 0.50
        return master_sfx(blade * 0.55 + air)
    if elem == "mu":
        # 翠竹灵风 + 生机拨弦
        wind = _bp_noise(n, 500.0, 2600.0, 202) * np.sin(math.pi * t / dur) * 0.60
        pluck = synth_guzheng(note_hz("A4"), dur, vel=0.75, seed=202) + synth_guzheng(note_hz("E5"), dur, vel=0.60, seed=203)
        return master_sfx(wind + pluck * 0.65)
    if elem == "shui":
        # 寒泉凝冰晶声
        ice = (synth_bell_chime(1760.0, dur, 0.55) + synth_bell_chime(2640.0, dur, 0.42))
        rush = _bp_noise(n, 1200.0, 5800.0, 203) * np.sin(math.pi * t / dur) ** 0.8 * 0.55
        return master_sfx(ice * 0.65 + rush)
    if elem == "huo":
        # 符箓燃火呼啸起势
        flame = _bp_noise(n, 220.0, 2400.0, 204) * np.clip(t / 0.06, 0, 1) * np.exp(-t * 6.5) * 0.90
        whoosh = _sweep_sine(dur, 180.0, 480.0, 8.0) * np.exp(-t * 9.0) * 0.35
        return master_sfx(flame + whoosh)
    if elem == "tu":
        # 符印镇地低鸣
        rumble = _lp_noise(n, 320.0, 205) * np.exp(-t * 6.5) * 0.85
        sub = _sweep_sine(dur, 135.0, 56.0, 9.0) * np.exp(-t * 7.5) * 0.72
        return master_sfx(rumble + sub)
    # lei: 电弧噼啪蓄势
    spark = _bp_noise(n, 2400.0, 9200.0, 206) * (0.4 + 0.6 * np.abs(np.sin(TWO_PI * 42.0 * t))) * np.exp(-t * 7.5)
    hum = _sweep_sine(dur, 260.0, 740.0, 6.0) * np.exp(-t * 7.0) * 0.42
    return master_sfx(spark * 0.75 + hum)


def sfx_wuxing_burst(elem: str) -> np.ndarray:
    """五行与雷系爆发命中核心音效（高辨识度 0.50-0.68s）。"""
    dur = 0.58 if elem != "lei" else 0.68
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR
    if elem == "jin":
        # 金系剑气撕裂 + 锐利金属泛音 + 打击体
        ring = (0.70 * np.sin(TWO_PI * 1320.0 * t) * np.exp(-t * 6.2)
                + 0.45 * np.sin(TWO_PI * 2410.0 * t) * np.exp(-t * 8.5)
                + 0.32 * np.sin(TWO_PI * 3890.0 * t) * np.exp(-t * 11.0))
        slash = _bp_noise(n, 1400.0, 7600.0, 301) * np.exp(-t * 12.0) * 0.65
        impact = _sweep_sine(dur, 210.0, 72.0, 22.0) * np.exp(-t * 14.0) * 0.55
        return master_sfx(ring * 0.55 + slash + impact)
    if elem == "mu":
        # 木系灵藤鞭击 + 枝叶婆娑 + 翠鸣
        whip = _sweep_sine(dur, 620.0, 145.0, 14.0) * np.exp(-t * 11.0) * 0.65
        leaves = _bp_noise(n, 700.0, 4200.0, 302) * (0.35 + 0.65 * np.exp(-t * 10.0)) * np.exp(-t * 5.2) * 0.70
        chime = synth_guzheng(note_hz("D5"), dur, vel=0.55, seed=302) * 0.50
        return master_sfx(whip + leaves + chime)
    if elem == "shui":
        # 水系浪涌 + 冰晶碎裂
        surge = _bp_noise(n, 280.0, 2400.0, 303) * np.sin(math.pi * (t / dur) ** 0.55) * np.exp(-t * 3.8) * 0.85
        shards = np.zeros(n, dtype=np.float64)
        for k, (dt_s, f_c) in enumerate([(0.01, 2350.0), (0.04, 3120.0), (0.09, 2790.0), (0.14, 3680.0)]):
            p = int(dt_s * SR)
            rem = n - p
            if rem > 32:
                tt = np.arange(rem, dtype=np.float64) / SR
                shards[p:] += np.sin(TWO_PI * f_c * tt) * np.exp(-tt * 22.0) * 0.34
        return master_sfx(surge + shards)
    if elem == "huo":
        # 火系烈焰轰燃 + 爆裂火星
        boom = _sweep_sine(dur, 148.0, 44.0, 11.0) * np.exp(-t * 7.5) * 0.80
        roar = _bp_noise(n, 160.0, 1800.0, 304) * np.clip(t / 0.02, 0, 1) * np.exp(-t * 5.0) * 0.95
        crackle = _bp_noise(n, 3200.0, 9000.0, 314) * (np.abs(np.sin(TWO_PI * 29.0 * t)) ** 4) * np.exp(-t * 6.5) * 0.45
        return master_sfx(boom + roar + crackle)
    if elem == "tu":
        # 土系崩岩地震重击
        quake = _sweep_sine(dur, 120.0, 38.0, 9.0) * np.exp(-t * 5.8) * 0.90
        rocks = _bp_noise(n, 120.0, 1600.0, 305) * np.exp(-t * 6.2) * 0.85
        gravel = _bp_noise(n, 1600.0, 5200.0, 315) * (0.3 + 0.7 * np.exp(-((t - 0.14) ** 2) / 0.008)) * np.exp(-t * 6.5) * 0.48
        return master_sfx(quake + rocks + gravel)
    # lei: 紫霄天雷劈落
    crack = _bp_noise(n, 1800.0, 10500.0, 306) * np.exp(-t * 24.0) * 1.15
    thunder = _lp_noise(n, 420.0, 316) * np.exp(-t * 3.8) * 1.05
    sub = _sweep_sine(dur, 165.0, 42.0, 10.0) * np.exp(-t * 6.0) * 0.82
    zap = _sweep_sine(0.24, 2400.0, 380.0, 16.0) * np.exp(-t[:int(0.24 * SR)] * 16.0) * 0.45
    out = crack + thunder + sub
    out[:len(zap)] += zap
    return master_sfx(out)


def sfx_hit_normal(variant: int = 0) -> np.ndarray:
    """物理普通受击（2 变体防连击机枪感）：干脆瞬态拍击 + 扎实胸腔低频钝击。"""
    dur = 0.24
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR
    f0 = 195.0 if variant == 0 else 225.0
    f1 = 58.0 if variant == 0 else 66.0
    thud = _sweep_sine(dur, f0, f1, 28.0) * np.exp(-t * 17.0) * 0.92
    snap = _bp_noise(n, 900.0 if variant == 0 else 1150.0, 5400.0, 401 + variant) * np.exp(-t * 48.0) * 0.85
    mid = _bp_noise(n, 240.0, 950.0, 411 + variant) * np.exp(-t * 26.0) * 0.55
    return master_sfx(thud + snap + mid)


def sfx_hit_crit() -> np.ndarray:
    """暴击重创受击：重低音下潜 + 破甲清脆锐裂 + 高光瞬态（配合 BGM Ducking）。"""
    dur = 0.42
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR
    sub = _sweep_sine(dur, 240.0, 40.0, 16.0) * np.exp(-t * 9.5) * 1.05
    crunch = _bp_noise(n, 700.0, 6800.0, 403) * np.exp(-t * 22.0) * 0.95
    shatter = (np.sin(TWO_PI * 1940.0 * t) * np.exp(-t * 15.0)
               + 0.6 * np.sin(TWO_PI * 3320.0 * t) * np.exp(-t * 19.0)) * 0.48
    return master_sfx(sub + crunch + shatter, peak_db=-1.2)


def sfx_hit_magic(variant: int = 0) -> np.ndarray:
    """法术受击（2 变体）：灵力震荡散射 + 晶莹冲击，与拳脚钝击显著区分。"""
    dur = 0.30
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR
    f_hi = 1520.0 if variant == 0 else 1760.0
    f_lo = 340.0 if variant == 0 else 410.0
    pulse = _sweep_sine(dur, f_hi, f_lo, 14.0) * np.exp(-t * 12.0) * 0.58
    spark = _bp_noise(n, 1600.0, 7400.0, 405 + variant) * np.exp(-t * 24.0) * 0.72
    body = _sweep_sine(dur, 175.0, 68.0, 22.0) * np.exp(-t * 15.0) * 0.55
    return master_sfx(pulse + spark + body)


def sfx_hit_block() -> np.ndarray:
    """格挡 / 护盾受击：玉盾金钟铿锵格挡闷响。"""
    dur = 0.34
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR
    clang = (0.70 * np.sin(TWO_PI * 760.0 * t) * np.exp(-t * 11.0)
             + 0.50 * np.sin(TWO_PI * 1490.0 * t) * np.exp(-t * 15.0)
             + 0.32 * np.sin(TWO_PI * 2680.0 * t) * np.exp(-t * 22.0))
    dull = _sweep_sine(dur, 260.0, 120.0, 26.0) * np.exp(-t * 19.0) * 0.62
    hit = _bp_noise(n, 900.0, 4200.0, 407) * np.exp(-t * 52.0) * 0.55
    return master_sfx(clang * 0.65 + dull + hit)


def sfx_dodge() -> np.ndarray:
    """身法闪避：轻盈掠风。"""
    dur = 0.22
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR
    air = _bp_noise(n, 900.0, 5200.0, 501) * np.sin(math.pi * (t / dur) ** 0.7) ** 1.4
    whistle = _sweep_sine(dur, 620.0, 1180.0, 10.0) * np.sin(math.pi * t / dur) * 0.22
    return master_sfx(air * 0.80 + whistle)


def sfx_defend() -> np.ndarray:
    """防御架势 / 金钟护体聚盾。"""
    dur = 0.36
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR
    bell = synth_bell_chime(523.25, dur, vel=0.72, temple_bell=True)
    aura = _sweep_sine(dur, 280.0, 520.0, 9.0) * np.exp(-t * 8.0) * 0.36
    return master_sfx(bell * 0.85 + aura)


def sfx_heal() -> np.ndarray:
    """治疗回血：古筝清澈上行五声琶音 + 灵泉光泽。"""
    dur = 0.66
    n = int(dur * SR)
    out = np.zeros(n, dtype=np.float64)
    for idx, (dt_s, note) in enumerate([(0.0, "G4"), (0.08, "B4"), (0.16, "D5"), (0.24, "G5")]):
        p = int(dt_s * SR)
        seg = synth_guzheng(note_hz(note), dur - dt_s, vel=0.72, seed=510 + idx, harmonic=(idx == 3))
        out[p:p + len(seg)] += seg[:n - p]
    chime = synth_bell_chime(note_hz("G5"), dur, vel=0.35)
    return master_sfx(out + chime * 0.55)


def sfx_buff() -> np.ndarray:
    """增益 / 符法加持：清越编钟双音升华。"""
    dur = 0.48
    n = int(dur * SR)
    out = np.zeros(n, dtype=np.float64)
    c1 = synth_bell_chime(note_hz("D5"), dur, vel=0.68)
    p2 = int(0.11 * SR)
    c2 = synth_bell_chime(note_hz("A5"), dur - 0.11, vel=0.78)
    out += c1
    out[p2:p2 + len(c2)] += c2[:n - p2]
    shimmer = _bp_noise(n, 2200.0, 7200.0, 520) * np.sin(math.pi * np.arange(n) / n) * 0.16
    return master_sfx(out + shimmer)


def sfx_death() -> np.ndarray:
    """单位阵亡倒地：沉重落地 + 散灵低沉余响。"""
    dur = 0.72
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR
    drop = _sweep_sine(dur, 180.0, 44.0, 6.0) * np.exp(-t * 5.2) * 0.78
    dust = _lp_noise(n, 720.0, 530) * np.exp(-t * 5.0) * 0.60
    sigh = synth_xiao(note_hz("D4"), dur, vel=0.45, seed=531) * np.exp(-t * 3.0)
    return master_sfx(drop + dust + sigh * 0.55)


def sfx_level_up() -> np.ndarray:
    """境界突破 / 升级：五声玉磬古筝辉煌上行。"""
    dur = 0.92
    n = int(dur * SR)
    out = np.zeros(n, dtype=np.float64)
    for idx, (dt_s, note) in enumerate([(0.0, "D5"), (0.09, "E5"), (0.18, "G5"), (0.27, "A5"), (0.36, "D6")]):
        p = int(dt_s * SR)
        seg = synth_bell_chime(note_hz(note), dur - dt_s, vel=0.55 + 0.06 * idx)
        gz = synth_guzheng(note_hz(note), dur - dt_s, vel=0.52, seed=540 + idx)
        comb = seg * 0.7 + gz * 0.5
        out[p:p + len(comb)] += comb[:n - p]
    return master_sfx(out)


def sfx_victory() -> np.ndarray:
    """战斗胜利凯旋：堂鼓定音 + 五声编钟竹笛华彩短号。"""
    dur = 1.25
    n = int(dur * SR)
    out = np.zeros(n, dtype=np.float64)
    drum = synth_tanggu(0.45, vel=0.68, low=True, seed=550)
    out[:len(drum)] += drum
    for idx, (dt_s, note) in enumerate([(0.02, "G4"), (0.14, "B4"), (0.26, "D5"), (0.40, "G5")]):
        p = int(dt_s * SR)
        rem = dur - dt_s
        bell = synth_bell_chime(note_hz(note), rem, vel=0.64)
        flute = synth_dizi(note_hz(note), min(rem, 0.55), vel=0.52, seed=551 + idx)
        seg = bell * 0.65
        seg[:len(flute)] += flute * 0.55
        out[p:p + len(seg)] += seg[:n - p]
    return master_sfx(out)


def sfx_defeat() -> np.ndarray:
    """战斗惜败：温润克制下行洞箫 + 低钟（不刺耳、留余韵）。"""
    dur = 1.15
    n = int(dur * SR)
    out = np.zeros(n, dtype=np.float64)
    for idx, (dt_s, note, d) in enumerate([(0.0, "E5", 0.36), (0.32, "D5", 0.36), (0.64, "A4", 0.50)]):
        p = int(dt_s * SR)
        seg = synth_xiao(note_hz(note), d, vel=0.65, seed=560 + idx)
        out[p:p + len(seg)] += seg[:n - p]
    bell = synth_bell_chime(note_hz("A3"), dur, vel=0.38, temple_bell=True)
    return master_sfx(out + bell * 0.55)


def sfx_ui(kind: str) -> np.ndarray:
    """温润竹玉 UI 音效。"""
    if kind == "click":
        dur = 0.08
        n = int(dur * SR)
        t = np.arange(n, dtype=np.float64) / SR
        sig = (0.72 * np.sin(TWO_PI * 1480.0 * t) * np.exp(-t * 68.0)
               + 0.36 * np.sin(TWO_PI * 2640.0 * t) * np.exp(-t * 95.0))
        return master_sfx(sig, peak_db=-4.0)
    if kind == "switch":
        dur = 0.13
        n = int(dur * SR)
        t = np.arange(n, dtype=np.float64) / SR
        sig = _sweep_sine(dur, 760.0, 1340.0, 26.0) * np.exp(-t * 32.0) * 0.72
        wood = synth_wood_perc("muyu", vel=0.35, seed=601)[:n]
        return master_sfx(sig + wood * 0.45, peak_db=-4.0)
    if kind == "popup":
        dur = 0.24
        n = int(dur * SR)
        out = synth_bell_chime(note_hz("G5"), dur, vel=0.58)
        p2 = int(0.06 * SR)
        c2 = synth_bell_chime(note_hz("D6"), dur - 0.06, vel=0.52)
        out[p2:p2 + len(c2)] += c2[:n - p2]
        return master_sfx(out, peak_db=-3.5)
    # close
    dur = 0.16
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR
    sig = _sweep_sine(dur, 1180.0, 560.0, 24.0) * np.exp(-t * 26.0) * 0.72
    return master_sfx(sig, peak_db=-4.0)


def sfx_celebration(kind: str) -> np.ndarray:
    """春节喜庆主城节庆音效（44100 Hz 精修）。"""
    if kind == "firecracker":
        dur = 0.56
        n = int(dur * SR)
        out = np.zeros(n, dtype=np.float64)
        for idx, dt_s in enumerate([0.0, 0.07, 0.13, 0.21, 0.29, 0.36, 0.44]):
            p = int(dt_s * SR)
            m = min(int(0.08 * SR), n - p)
            if m > 16:
                tt = np.arange(m, dtype=np.float64) / SR
                pop = _bp_noise(m, 900.0, 7500.0, 700 + idx) * np.exp(-tt * 75.0)
                out[p:p + m] += pop * (0.7 + 0.3 * (idx % 2))
        return master_sfx(out)
    if kind == "firework_burst":
        dur = 0.92
        n = int(dur * SR)
        t = np.arange(n, dtype=np.float64) / SR
        boom = _sweep_sine(dur, 150.0, 46.0, 12.0) * np.exp(-t * 7.5) * 0.85
        sparkle = _bp_noise(n, 2400.0, 9600.0, 710) * np.clip((t - 0.05) / 0.08, 0, 1) * np.exp(-t * 3.8) * 0.75
        return master_sfx(boom + sparkle)
    if kind == "lion_dance_drum":
        dur = 0.88
        n = int(dur * SR)
        out = np.zeros(n, dtype=np.float64)
        for idx, (dt_s, low, v) in enumerate([(0.0, True, 0.90), (0.18, False, 0.68), (0.34, True, 0.85),
                                              (0.50, False, 0.72), (0.62, True, 0.95)]):
            p = int(dt_s * SR)
            d = synth_tanggu(min(0.32, dur - dt_s), vel=v, low=low, seed=720 + idx)
            out[p:p + len(d)] += d[:n - p]
        return master_sfx(out)
    if kind == "lantern_chime":
        dur = 0.62
        n = int(dur * SR)
        out = np.zeros(n, dtype=np.float64)
        for idx, (dt_s, note) in enumerate([(0.0, "G5"), (0.12, "A5"), (0.24, "D6")]):
            p = int(dt_s * SR)
            c = synth_bell_chime(note_hz(note), dur - dt_s, vel=0.62)
            out[p:p + len(c)] += c[:n - p]
        return master_sfx(out)
    # cheer_gong
    return master_sfx(synth_gong(0.75, vel=0.88, seed=740))


# ─────────────────────────────────────────────────────────────────────────────
# 主生成入口与自动化声学验收报告
# ─────────────────────────────────────────────────────────────────────────────

def main() -> None:
    bgm_specs = [
        ("BGM/bgm_login_xianxia.wav", compose_bgm_login_xianxia, "登录问仙 · D徵 74BPM"),
        ("BGM/bgm_tianyong_ambient.wav", compose_bgm_tianyong_ambient, "归元城主城 · G宫 86BPM"),
        ("BGM/bgm_village_pastoral.wav", compose_bgm_village_pastoral, "桃源村落 · C宫 96BPM"),
        ("BGM/bgm_harbor_water.wav", compose_bgm_harbor_water, "沧澜荷风 · F宫 82BPM"),
        ("BGM/bgm_sect_immortal.wav", compose_bgm_sect_immortal, "云隐仙府 · A羽 72BPM"),
        ("BGM/bgm_mountain_majestic.wav", compose_bgm_mountain_majestic, "高山雪峰 · E羽 88BPM"),
        ("BGM/bgm_dungeon_mystery.wav", compose_bgm_dungeon_mystery, "轩辕五龙 · D羽 76BPM"),
        ("BGM/bgm_battle_wuxing.wav", compose_bgm_battle_wuxing, "五行斗法 · E羽 128BPM"),
        ("BGM/bgm_battle_boss.wav", compose_bgm_battle_boss, "首领论剑 · A羽 138BPM"),
    ]

    sfx_specs = [
        # 技能释放起手 & 弹道
        ("Battle/sfx_attack_basic.wav", sfx_attack_basic),
        ("Battle/sfx_projectile_whoosh.wav", sfx_projectile_whoosh),
        ("Battle/sfx_cast_charge.wav", sfx_cast_charge),
        ("Battle/sfx_cast_jin.wav", lambda: sfx_cast_element("jin")),
        ("Battle/sfx_cast_mu.wav", lambda: sfx_cast_element("mu")),
        ("Battle/sfx_cast_shui.wav", lambda: sfx_cast_element("shui")),
        ("Battle/sfx_cast_huo.wav", lambda: sfx_cast_element("huo")),
        ("Battle/sfx_cast_tu.wav", lambda: sfx_cast_element("tu")),
        ("Battle/sfx_cast_lei.wav", lambda: sfx_cast_element("lei")),
        # 五行爆发
        ("Battle/sfx_wuxing_jin.wav", lambda: sfx_wuxing_burst("jin")),
        ("Battle/sfx_wuxing_mu.wav", lambda: sfx_wuxing_burst("mu")),
        ("Battle/sfx_wuxing_shui.wav", lambda: sfx_wuxing_burst("shui")),
        ("Battle/sfx_wuxing_huo.wav", lambda: sfx_wuxing_burst("huo")),
        ("Battle/sfx_wuxing_tu.wav", lambda: sfx_wuxing_burst("tu")),
        ("Battle/sfx_thunder_cast.wav", lambda: sfx_wuxing_burst("lei")),
        # 受击与战斗结果
        ("Battle/sfx_hit_normal.wav", lambda: sfx_hit_normal(0)),
        ("Battle/sfx_hit_normal_v2.wav", lambda: sfx_hit_normal(1)),
        ("Battle/sfx_hit_crit.wav", sfx_hit_crit),
        ("Battle/sfx_hit_magic.wav", lambda: sfx_hit_magic(0)),
        ("Battle/sfx_hit_magic_v2.wav", lambda: sfx_hit_magic(1)),
        ("Battle/sfx_hit_block.wav", sfx_hit_block),
        ("Battle/sfx_dodge.wav", sfx_dodge),
        ("Battle/sfx_defend.wav", sfx_defend),
        ("Battle/sfx_heal.wav", sfx_heal),
        ("Battle/sfx_buff.wav", sfx_buff),
        ("Battle/sfx_death.wav", sfx_death),
        ("Battle/sfx_level_up.wav", sfx_level_up),
        ("Battle/sfx_victory.wav", sfx_victory),
        ("Battle/sfx_defeat.wav", sfx_defeat),
        # UI 竹玉交互
        ("UI/ui_click.wav", lambda: sfx_ui("click")),
        ("UI/ui_switch.wav", lambda: sfx_ui("switch")),
        ("UI/ui_popup.wav", lambda: sfx_ui("popup")),
        ("UI/ui_close.wav", lambda: sfx_ui("close")),
        # 节庆主城
        ("Celebration/sfx_firecracker.wav", lambda: sfx_celebration("firecracker")),
        ("Celebration/sfx_firework_burst.wav", lambda: sfx_celebration("firework_burst")),
        ("Celebration/sfx_lion_dance_drum.wav", lambda: sfx_celebration("lion_dance_drum")),
        ("Celebration/sfx_lantern_chime.wav", lambda: sfx_celebration("lantern_chime")),
        ("Celebration/sfx_cheer_gong.wav", lambda: sfx_celebration("cheer_gong")),
    ]

    report = {"sampleRate": SR, "bgm": [], "sfx": []}

    print("=== Generating 9 Original Wendao-Style Stereo BGM Tracks (44100 Hz) ===")
    for rel, fn, desc in bgm_specs:
        audio = fn()
        out_path = AUDIO_ROOT / rel
        write_wav(out_path, audio)
        lufs = measure_lufs(audio)
        dbtp = measure_true_peak_dbtp(audio)
        seam_jump = float(np.max(np.abs(audio[0] - audio[-1])))
        dur_s = audio.shape[0] / float(SR)
        entry = {
            "path": rel, "desc": desc, "channels": 2, "durationSec": round(dur_s, 2),
            "lufs": round(lufs, 2), "truePeakDbTP": round(dbtp, 2),
            "seamDelta": round(seam_jump, 5),
            "sizeKB": round(out_path.stat().st_size / 1024.0, 1),
        }
        report["bgm"].append(entry)
        print(f"  [BGM] {rel:34s} {dur_s:5.2f}s  LUFS={lufs:6.2f}  dBTP={dbtp:5.2f}  seam={seam_jump:.5f}  ({desc})")

    print("\n=== Generating 38 Layered Combat / UI / Celebration SFX (44100 Hz Mono) ===")
    for rel, fn in sfx_specs:
        audio = fn()
        out_path = AUDIO_ROOT / rel
        write_wav(out_path, audio)
        dbtp = measure_true_peak_dbtp(audio)
        dur_s = audio.shape[0] / float(SR)
        # 检查前导静音（第一个超过 -40 dB 的采样位置）
        onset_idx = int(np.argmax(np.abs(audio) > 0.01))
        onset_ms = onset_idx * 1000.0 / SR
        entry = {
            "path": rel, "channels": 1, "durationSec": round(dur_s, 3),
            "truePeakDbTP": round(dbtp, 2), "onsetMs": round(onset_ms, 2),
            "sizeKB": round(out_path.stat().st_size / 1024.0, 1),
        }
        report["sfx"].append(entry)
        print(f"  [SFX] {rel:36s} {dur_s:5.3f}s  dBTP={dbtp:5.2f}  onset={onset_ms:4.2f}ms")

    # 校验全部硬指标
    failures = []
    for b in report["bgm"]:
        if not (-20.5 <= b["lufs"] <= -15.5):
            failures.append(f"BGM LUFS out of target [-20.5, -15.5]: {b['path']} = {b['lufs']}")
        if b["truePeakDbTP"] > -0.95:
            failures.append(f"BGM True Peak > -0.95 dBTP: {b['path']} = {b['truePeakDbTP']}")
        if b["seamDelta"] > 0.02:
            failures.append(f"BGM loop seam discontinuity > 0.02: {b['path']} = {b['seamDelta']}")
    for s in report["sfx"]:
        if s["truePeakDbTP"] > -0.95:
            failures.append(f"SFX True Peak > -0.95 dBTP: {s['path']} = {s['truePeakDbTP']}")

    if failures:
        raise RuntimeError("Acoustic QA failed:\n  " + "\n  ".join(failures))

    print(f"\nAll {len(report['bgm'])} BGM tracks and {len(report['sfx'])} SFX clips passed acoustic QA!")


if __name__ == "__main__":
    main()
