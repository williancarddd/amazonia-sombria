#!/usr/bin/env python3
"""Generate the approved Phase 3 ambience and nonverbal audio briefs (original CC0 audio)."""

from __future__ import annotations

import math
import random
import struct
import wave
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
RATE = 44_100


def write(path: str, samples: list[float], channels: int = 1) -> None:
    target = ROOT / path
    target.parent.mkdir(parents=True, exist_ok=True)
    interleaved = [max(-1.0, min(1.0, s)) for s in samples]
    if channels == 2:
        interleaved = [value for sample in interleaved for value in (sample * 0.96, sample)]
    pcm = struct.pack(f"<{len(interleaved)}h", *(round(v * 32767) for v in interleaved))
    with wave.open(str(target), "wb") as wav:
        wav.setnchannels(channels)
        wav.setsampwidth(2)
        wav.setframerate(RATE)
        wav.writeframes(pcm)


def noise_loop(name: str, seconds: float, seed: int, character: str) -> None:
    rng = random.Random(seed)
    n = int(RATE * seconds)
    out = [0.0] * n
    low = mid = 0.0
    for i in range(n):
        t = i / RATE
        raw = rng.uniform(-1, 1)
        low += (raw - low) * 0.018
        mid += (raw - mid) * 0.12
        if character == "waterfall":
            value = 0.26 * mid + 0.12 * low + 0.04 * raw
        elif character == "stream":
            value = 0.14 * mid + 0.08 * low + 0.025 * raw + 0.025 * math.sin(2 * math.pi * 940 * t)
        elif character == "frogs":
            pulse = max(0.0, math.sin(2 * math.pi * 2.1 * t)) ** 8
            value = 0.035 * mid + pulse * (0.11 * math.sin(2 * math.pi * (420 + 18 * math.sin(t)) * t))
        elif character == "storm":
            swell = 0.72 + 0.22 * math.sin(2 * math.pi * t / 9.0)
            thunder = 0.10 * math.sin(2 * math.pi * (42 + 2 * math.sin(t * 0.4)) * t)
            value = swell * (0.12 * mid + 0.07 * raw) + thunder
        else:
            drone_hz = 36 + 2 * math.sin(t * 0.5)
            whisper = 0.035 * math.sin(2 * math.pi * (170 + 14 * math.sin(t * 1.3)) * t)
            value = 0.14 * math.sin(2 * math.pi * drone_hz * t) + 0.06 * low + whisper + 0.018 * mid
        out[i] = value
    # A gentle, matching fade at the loop boundary suppresses clicks without a silent gap.
    edge = int(RATE * 0.10)
    for i in range(edge):
        w = (i + 1) / edge
        a, b = out[i], out[-edge + i]
        blended = a * w + b * (1 - w)
        out[i] = out[-edge + i] = blended
    write(name, out, 2 if character in {"storm", "drone"} else 1)


def one_shot(path: str, element: str, phase: int, variant: int = 0) -> None:
    rng = random.Random(8300 + sum(map(ord, path)) + variant)
    seconds = 0.85 if phase != 0 else 0.72
    n = int(RATE * seconds)
    out = [0.0] * n
    p = 0.0
    low = 0.0
    for i in range(n):
        t = i / RATE
        raw = rng.uniform(-1, 1)
        low += (raw - low) * 0.03
        if element == "seasons":
            hz = (170, 68, 42)[phase]
            env = math.exp(-t * (4.5 if phase == 2 else 3.6))
            p += 2 * math.pi * (hz + 36 * math.sin(t * 8)) / RATE
            value = env * (0.22 * math.sin(p) + 0.13 * raw)
        elif element == "flora":
            env = math.exp(-t * (8 if phase == 0 else 5))
            hz = (1450, 720, 390)[phase]
            p += 2 * math.pi * (hz * (1 - 0.35 * t) if phase != 2 else hz) / RATE
            value = env * (0.19 * math.sin(p) + 0.12 * raw)
        elif element == "dead_lights":
            env = math.exp(-t * (2.8 if phase == 2 else 4.2))
            hz = (620, 940, 510)[phase]
            p += 2 * math.pi * (hz + 70 * math.sin(2 * math.pi * 4 * t)) / RATE
            value = env * (0.16 * math.sin(p) + 0.10 * low)
        else:
            env = math.exp(-t * (5.5 if phase != 0 else 3.2))
            hz = (92, 680, 170)[phase]
            p += 2 * math.pi * (hz + 22 * math.sin(t * 14)) / RATE
            value = env * (0.21 * math.sin(p) + 0.12 * raw)
        out[i] = value
    write(path, out)


def entity_voice(path: str, seed: int) -> None:
    rng = random.Random(seed)
    n = int(RATE * 1.7)
    out = [0.0] * n
    p1 = p2 = 0.0
    for i in range(n):
        t = i / RATE
        # Wordless, breathy harmonics with slow pitch drift; no intelligible syllables.
        swell = max(0.0, math.sin(math.pi * t / 1.7)) ** 0.7
        f0 = 118 + 13 * math.sin(t * 3.1 + seed) + 5 * math.sin(t * 7.3)
        p1 += 2 * math.pi * f0 / RATE
        p2 += 2 * math.pi * (f0 * 2.03) / RATE
        breath = rng.uniform(-1, 1) * 0.025
        out[i] = swell * (0.10 * math.sin(p1) + 0.045 * math.sin(p2) + breath)
    write(path, out)


def main() -> None:
    for args in (
        ("Content/Audio/Ambience/amb_waterfall.wav", 5.2, 871, "waterfall"),
        ("Content/Audio/Ambience/amb_stream.wav", 5.5, 872, "stream"),
        ("Content/Audio/Ambience/amb_frog_chorus.wav", 6.0, 873, "frogs"),
        ("Content/Audio/Ambience/amb_jungle_storm.wav", 8.0, 874, "storm"),
        ("Content/Audio/Ambience/amb_crater_mist.wav", 9.0, 875, "drone"),
    ):
        noise_loop(*args)

    briefs = {
        "seasons": "season", "flora": "flora", "dead_lights": "dead_lights", "animals": "animals"
    }
    suffixes = ("cast", "impact", "zone")
    for element, filename in briefs.items():
        for phase, suffix in enumerate(suffixes):
            for variant in range(1, 4):
                one_shot(f"Content/Audio/Sfx/Combat/ability_{filename}_{suffix}_{variant:02}.wav", element, phase, variant)

    for variant in range(1, 4):
        one_shot(f"Content/Audio/Sfx/Combat/enemy_echo_voice_lure_{variant:02}.wav", "dead_lights", 2, variant)


if __name__ == "__main__":
    main()
