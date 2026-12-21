#!/usr/bin/env python3
"""
Generates procedural death sound effects for Amazonia Sombria:
- Content/Audio/Sfx/Combat/player_death.wav (~1.85 s): dramatic dark Amazonian fall & doom resonance
- Content/Audio/Sfx/Combat/enemy_death_01.wav (~0.85 s): corrupted collapse & mist dissipation (var 1)
- Content/Audio/Sfx/Combat/enemy_death_02.wav (~0.85 s): corrupted collapse & mist dissipation (var 2)

Format matches Content/Audio/CREDITS.md: 16-bit signed PCM WAV, mono, 44.1 kHz.
"""

from __future__ import annotations

import math
import os
import random
import struct
import wave

SAMPLE_RATE = 44100


def clamp(v: float, lo: float, hi: float) -> float:
    return lo if v < lo else hi if v > hi else v


def env_ad(t: float, start: float, attack: float, decay: float) -> float:
    if t < start:
        return 0.0
    dt = t - start
    if dt < attack:
        return dt / max(attack, 1e-6)
    return math.exp(-(dt - attack) / max(decay, 1e-6))


def biquad_lowpass(samples: list[float], cutoff_hz: float, q: float = 0.707) -> list[float]:
    w0 = 2.0 * math.pi * cutoff_hz / SAMPLE_RATE
    alpha = math.sin(w0) / (2.0 * q)
    cos_w0 = math.cos(w0)
    b0 = (1.0 - cos_w0) * 0.5
    b1 = 1.0 - cos_w0
    b2 = (1.0 - cos_w0) * 0.5
    a0 = 1.0 + alpha
    a1 = -2.0 * cos_w0
    a2 = 1.0 - alpha

    b0 /= a0
    b1 /= a0
    b2 /= a0
    a1 /= a0
    a2 /= a0

    out = [0.0] * len(samples)
    x1 = x2 = y1 = y2 = 0.0
    for i, x0 in enumerate(samples):
        y0 = b0 * x0 + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2
        out[i] = y0
        x2, x1 = x1, x0
        y2, y1 = y1, y0
    return out


def biquad_bandpass(samples: list[float], center_hz: float, q: float) -> list[float]:
    w0 = 2.0 * math.pi * center_hz / SAMPLE_RATE
    alpha = math.sin(w0) / (2.0 * q)
    cos_w0 = math.cos(w0)
    b0 = alpha
    b1 = 0.0
    b2 = -alpha
    a0 = 1.0 + alpha
    a1 = -2.0 * cos_w0
    a2 = 1.0 - alpha

    b0 /= a0
    b1 /= a0
    b2 /= a0
    a1 /= a0
    a2 /= a0

    out = [0.0] * len(samples)
    x1 = x2 = y1 = y2 = 0.0
    for i, x0 in enumerate(samples):
        y0 = b0 * x0 + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2
        out[i] = y0
        x2, x1 = x1, x0
        y2, y1 = y1, y0
    return out


def normalize_and_write(path: str, mix: list[float], target_peak: float = 0.86) -> None:
    peak = max((abs(s) for s in mix), default=1.0)
    gain = target_peak / max(peak, 1e-6)
    samples = [clamp(s * gain, -1.0, 1.0) for s in mix]
    pcm = struct.pack(f"<{len(samples)}h", *(int(round(s * 32767.0)) for s in samples))

    os.makedirs(os.path.dirname(path), exist_ok=True)
    with wave.open(path, "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(SAMPLE_RATE)
        wf.writeframes(pcm)


def synthesize_player_death() -> list[float]:
    """
    Dark Amazonian defeat sting (~1.85 s):
    - Heavy body fall / fatal blow thump at t=0.0
    - Deep funeral hide-drum & sub-bass descent
    - Cold mist exhale (Bruma-Fria) sweeping downward
    - Somber descending minor third wooden/bone drone fading into silence
    """
    duration_s = 1.85
    n = int(SAMPLE_RATE * duration_s)
    rng = random.Random(20261126)

    raw_noise = [rng.uniform(-1.0, 1.0) for _ in range(n)]
    thud_noise = biquad_lowpass(raw_noise, 240.0, q=0.85)
    mist_mid = biquad_bandpass(raw_noise, 520.0, q=1.4)
    mist_air = biquad_bandpass(raw_noise, 1450.0, q=1.8)

    mix = [0.0] * n
    phase_sub = 0.0
    phase_drum = 0.0
    phase_tone1 = 0.0
    phase_tone2 = 0.0

    for i in range(n):
        t = i / SAMPLE_RATE

        # 1. Immediate fatal impact / body collapse thud
        impact_env = env_ad(t, 0.0, 0.004, 0.14)
        drum_freq = 44.0 + 78.0 * math.exp(-t / 0.045)
        phase_drum += 2.0 * math.pi * drum_freq / SAMPLE_RATE
        impact = impact_env * (0.72 * math.sin(phase_drum) + 0.55 * thud_noise[i])

        # 2. Deep descending doom sub-pulse (evokes fading heartbeat/darkness)
        sub_env = env_ad(t, 0.06, 0.04, 0.72)
        sub_freq = 64.0 * math.exp(-t * 0.34) + 32.0
        phase_sub += 2.0 * math.pi * sub_freq / SAMPLE_RATE
        sub = sub_env * (0.82 * math.sin(phase_sub) + 0.18 * math.sin(phase_sub * 2.0))

        # 3. Somber descending wooden/bone harmonic (D3 -> Bb2 dark lament)
        t1_env = env_ad(t, 0.08, 0.10, 0.58)
        f1 = 146.83 * (1.0 - 0.08 * min(1.0, t / 1.4))
        phase_tone1 += 2.0 * math.pi * f1 / SAMPLE_RATE
        tone1 = t1_env * (math.sin(phase_tone1) + 0.16 * math.sin(phase_tone1 * 3.0))

        t2_env = env_ad(t, 0.24, 0.14, 0.78)
        f2 = 116.54 * (1.0 - 0.06 * min(1.0, max(0.0, t - 0.24) / 1.4))
        phase_tone2 += 2.0 * math.pi * f2 / SAMPLE_RATE
        tone2 = t2_env * (math.sin(phase_tone2) + 0.12 * math.sin(phase_tone2 * 2.01))

        # 4. Cold Bruma-Fria exhale / shadow sweep
        mist_env = env_ad(t, 0.02, 0.12, 0.46)
        mist = mist_env * (0.70 * mist_mid[i] + 0.28 * mist_air[i])

        # Gentle fade-out over the last 0.30 s
        tail = 1.0
        if t > duration_s - 0.30:
            tail = max(0.0, (duration_s - t) / 0.30)
            tail = tail * tail * (3.0 - 2.0 * tail)

        sample = (0.72 * impact + 0.62 * sub + 0.34 * tone1 + 0.36 * tone2 + 0.42 * mist) * tail
        mix[i] = math.tanh(sample * 1.15)

    return mix


def synthesize_enemy_death(seed: int, pitch_scale: float) -> list[float]:
    """
    Corrupted enemy death (~0.82 s):
    - Crisp snap/collapse of root-bark & bone
    - Short low groan/drop as the corruption unravels
    - Wispy dark mist exhale
    """
    duration_s = 0.82
    n = int(SAMPLE_RATE * duration_s)
    rng = random.Random(seed)

    raw_noise = [rng.uniform(-1.0, 1.0) for _ in range(n)]
    crunch = biquad_bandpass(raw_noise, 920.0 * pitch_scale, q=1.2)
    mist = biquad_bandpass(raw_noise, 1850.0 * pitch_scale, q=1.5)
    low_rumble = biquad_lowpass(raw_noise, 210.0, q=0.9)

    # Short brittle bark/bone cracks in the first 0.20 s
    cracks = [0.0] * n
    for _ in range(7):
        ct = rng.uniform(0.01, 0.18)
        idx = int(ct * SAMPLE_RATE)
        amp = rng.uniform(0.25, 0.65)
        length = rng.randint(45, 130)
        freq = rng.uniform(1100.0, 2900.0) * pitch_scale
        for k in range(length):
            pos = idx + k
            if pos >= n:
                break
            kt = k / SAMPLE_RATE
            cracks[pos] += amp * math.exp(-kt * 75.0) * (
                0.55 * math.sin(2.0 * math.pi * freq * kt) + 0.45 * rng.uniform(-1.0, 1.0)
            )

    mix = [0.0] * n
    phase_drop = 0.0
    phase_groan = 0.0

    for i in range(n):
        t = i / SAMPLE_RATE

        # 1. Collapse thud
        drop_env = env_ad(t, 0.0, 0.005, 0.14)
        drop_freq = (58.0 + 95.0 * math.exp(-t / 0.04)) * pitch_scale
        phase_drop += 2.0 * math.pi * drop_freq / SAMPLE_RATE
        drop = drop_env * (0.75 * math.sin(phase_drop) + 0.45 * low_rumble[i])

        # 2. Descending hollow corruption exhale
        groan_env = env_ad(t, 0.03, 0.04, 0.24)
        groan_freq = (165.0 * math.exp(-t * 2.4) + 52.0) * pitch_scale
        phase_groan += 2.0 * math.pi * groan_freq / SAMPLE_RATE
        groan = groan_env * (0.65 * math.sin(phase_groan) + 0.25 * math.sin(phase_groan * 1.5))

        # 3. Dissipating shadow mist & dry crunch
        crunch_env = env_ad(t, 0.0, 0.01, 0.16)
        mist_env = env_ad(t, 0.04, 0.06, 0.28)
        noise_part = crunch_env * 0.52 * crunch[i] + mist_env * 0.42 * mist[i]

        tail = 1.0
        if t > duration_s - 0.16:
            tail = max(0.0, (duration_s - t) / 0.16)
            tail = tail * tail * (3.0 - 2.0 * tail)

        sample = (0.72 * drop + 0.46 * groan + noise_part + 0.45 * cracks[i]) * tail
        mix[i] = math.tanh(sample * 1.18)

    return mix


def main() -> None:
    repo_root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    out_dir = os.path.join(repo_root, "Content", "Audio", "Sfx", "Combat")

    player_path = os.path.join(out_dir, "player_death.wav")
    normalize_and_write(player_path, synthesize_player_death())
    print(f"Wrote {player_path}")

    for idx, (seed, pitch) in enumerate([(20261127, 1.0), (20261128, 0.91)], start=1):
        enemy_path = os.path.join(out_dir, f"enemy_death_{idx:02d}.wav")
        normalize_and_write(enemy_path, synthesize_enemy_death(seed, pitch))
        print(f"Wrote {enemy_path}")


if __name__ == "__main__":
    main()
