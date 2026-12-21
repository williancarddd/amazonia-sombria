#!/usr/bin/env python3
"""
Generates the procedural SFX for Rito da Muda (Content/Audio/Sfx/Ritual/ritual_molt.wav).
Format matches Content/Audio/CREDITS.md: 16-bit signed PCM WAV, mono, 44.1 kHz.

Sound design (dark Amazonian campfire renewal ritual, ~2.2 s):
- Deep wooden/hide ceremonial thump at ignition + soft second pulse.
- Campfire flame whoosh with subtle rising ember crackles.
- Organic seed-shaker sweep + warm hollow bamboo/wood harmonic bloom (no sci-fi synths).
"""

from __future__ import annotations

import math
import os
import random
import struct
import wave

SAMPLE_RATE = 44100
DURATION_S = 2.25
NUM_SAMPLES = int(SAMPLE_RATE * DURATION_S)


def clamp(v: float, lo: float, hi: float) -> float:
    return lo if v < lo else hi if v > hi else v


def env_attack_decay(t: float, start: float, attack: float, decay: float) -> float:
    if t < start:
        return 0.0
    dt = t - start
    if dt < attack:
        return dt / max(attack, 1e-6)
    return math.exp(-(dt - attack) / max(decay, 1e-6))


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


def synthesize() -> list[float]:
    rng = random.Random(20261125)

    # 1. White noise sources for fire whoosh, seed-shaker, and ember crackles
    raw_fire = [rng.uniform(-1.0, 1.0) for _ in range(NUM_SAMPLES)]
    raw_shaker = [rng.uniform(-1.0, 1.0) for _ in range(NUM_SAMPLES)]

    fire_low = biquad_lowpass(raw_fire, 420.0, q=0.9)
    fire_mid = biquad_bandpass(raw_fire, 880.0, q=1.1)
    shaker_band = biquad_bandpass(raw_shaker, 3600.0, q=1.8)

    # Pre-place short crisp ember pops along the flare
    pops = [0.0] * NUM_SAMPLES
    for _ in range(38):
        pop_t = rng.uniform(0.06, 1.65)
        idx = int(pop_t * SAMPLE_RATE)
        amp = rng.uniform(0.18, 0.55) * math.exp(-pop_t * 0.9)
        pop_len = rng.randint(24, 95)
        pop_freq = rng.uniform(1800.0, 5200.0)
        for k in range(pop_len):
            pos = idx + k
            if pos >= NUM_SAMPLES:
                break
            kt = k / SAMPLE_RATE
            pops[pos] += amp * math.exp(-kt * 95.0) * (
                0.6 * math.sin(2.0 * math.pi * pop_freq * kt) + 0.4 * rng.uniform(-1.0, 1.0)
            )

    mix = [0.0] * NUM_SAMPLES
    phase_drum1 = 0.0
    phase_drum2 = 0.0
    phase_wood = [0.0, 0.0, 0.0, 0.0]

    # Pentatonic / natural wooden flute & bone-chime intervals (warm earthy A-minor / Dorian)
    wood_freqs = (196.0, 293.66, 392.0, 523.25)  # G3, D4, G4, C5
    wood_gains = (0.28, 0.22, 0.14, 0.08)
    wood_starts = (0.08, 0.16, 0.26, 0.36)

    for i in range(NUM_SAMPLES):
        t = i / SAMPLE_RATE

        # Layer A: Primary deep ceremonial hide-drum thump at t=0.0
        d1_env = env_attack_decay(t, 0.0, 0.008, 0.24)
        d1_freq = 50.0 + 46.0 * math.exp(-t / 0.055)
        phase_drum1 += 2.0 * math.pi * d1_freq / SAMPLE_RATE
        drum1 = d1_env * (0.78 * math.sin(phase_drum1) + 0.22 * math.sin(phase_drum1 * 2.02))

        # Layer B: Secondary softer heartbeat pulse at t=0.46s
        d2_env = env_attack_decay(t, 0.46, 0.010, 0.20)
        d2_dt = max(0.0, t - 0.46)
        d2_freq = 54.0 + 30.0 * math.exp(-d2_dt / 0.05)
        phase_drum2 += 2.0 * math.pi * d2_freq / SAMPLE_RATE
        drum2 = 0.42 * d2_env * math.sin(phase_drum2)

        # Layer C: Campfire surge whoosh (warm roaring air + mid flame)
        whoosh_env = env_attack_decay(t, 0.02, 0.18, 0.48)
        flare_mod = 1.0 + 0.18 * math.sin(2.0 * math.pi * 6.5 * t)
        fire_sample = whoosh_env * flare_mod * (1.55 * fire_low[i] + 0.65 * fire_mid[i])

        # Layer D: Shamanic seed-shaker sweep (two gentle swells evoking shedding leaves/scales)
        shaker_env = (
            0.55 * env_attack_decay(t, 0.04, 0.12, 0.22)
            + 0.45 * env_attack_decay(t, 0.38, 0.16, 0.32)
        )
        shaker_sample = shaker_env * 0.75 * shaker_band[i]

        # Layer E: Hollow wooden/bamboo harmonic resonance swelling and fading organically
        wood_sample = 0.0
        for h in range(len(wood_freqs)):
            h_env = env_attack_decay(t, wood_starts[h], 0.24, 0.62 - h * 0.06)
            vib = 1.0 + 0.0045 * math.sin(2.0 * math.pi * (4.1 + h * 0.4) * t)
            phase_wood[h] += 2.0 * math.pi * wood_freqs[h] * vib / SAMPLE_RATE
            # Soft odd-harmonic warmth like a hollow wooden tube
            tone = math.sin(phase_wood[h]) + 0.14 * math.sin(phase_wood[h] * 3.0)
            wood_sample += wood_gains[h] * h_env * tone

        # Master gentle fade-out over the last 0.25 s
        tail = 1.0
        if t > DURATION_S - 0.25:
            tail = max(0.0, (DURATION_S - t) / 0.25)
            tail = tail * tail * (3.0 - 2.0 * tail)

        sample = (0.58 * drum1 + 0.42 * drum2 + 0.56 * fire_sample + 0.38 * shaker_sample + 0.62 * wood_sample + 0.45 * pops[i]) * tail
        # Subtle warm soft-clip
        mix[i] = math.tanh(sample * 1.15)

    # Normalize to -1.5 dBFS (~0.84)
    peak = max((abs(s) for s in mix), default=1.0)
    gain = 0.84 / max(peak, 1e-6)
    return [clamp(s * gain, -1.0, 1.0) for s in mix]


def main() -> None:
    repo_root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    out_path = os.path.join(repo_root, "Content", "Audio", "Sfx", "Ritual", "ritual_molt.wav")
    os.makedirs(os.path.dirname(out_path), exist_ok=True)

    samples = synthesize()
    pcm = struct.pack(f"<{len(samples)}h", *(int(round(s * 32767.0)) for s in samples))

    with wave.open(out_path, "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(SAMPLE_RATE)
        wf.writeframes(pcm)

    print(f"Wrote {out_path} ({len(samples)} samples, {DURATION_S:.2f} s, 44.1 kHz 16-bit mono)")


if __name__ == "__main__":
    main()
