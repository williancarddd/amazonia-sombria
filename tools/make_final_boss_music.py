#!/usr/bin/env python3
"""Generate the M8 final boss music track (aud_mus_final_boss, original CC0 audio).

Outputs:
    Content/Audio/Music/mus_final_boss_p1.ogg (44.1 kHz stereo Vorbis, seamless 32 s loop)
"""

from __future__ import annotations

import math
import random
import struct
import subprocess
import tempfile
import wave
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OUT_OGG = ROOT / "Content/Audio/Music/mus_final_boss_p1.ogg"
RATE = 44_100
DURATION_S = 32.0  # 16 bars at 120 BPM (2.0 s per bar)


def midi_to_hz(midi: float) -> float:
    return 440.0 * (2.0 ** ((midi - 69.0) / 12.0))


def synthesize() -> tuple[list[float], list[float]]:
    n = int(RATE * DURATION_S)
    left = [0.0] * n
    right = [0.0] * n
    rng = random.Random(8088)

    # 16-bar progression in D Phrygian / D minor (2 s per bar):
    # Bars 0-7: tragic betrayal (Mestre Kaue)
    # Bars 8-15: cosmic dread (Anhanga-Vazio / As Luzes Mortas)
    bar_roots = [
        38, 38, 39, 36, 38, 34, 33, 33,  # D2, D2, Eb2, C2, D2, Bb1, A1, A1
        38, 39, 38, 36, 34, 39, 33, 38,  # D2, Eb2, D2, C2, Bb1, Eb2, A1, D2
    ]

    # Haunting wooden-flute / reed motif (eighth-note grid: 0.25 s steps, 128 steps total)
    # None = rest, int = MIDI note
    melody = [
        62, None, 65, 67, 69, None, 67, 65,
        63, None, 62, None, 60, None, None, None,
        62, None, 65, 69, 70, None, 69, 67,
        65, 63, 62, None, 60, 62, None, None,
        62, None, 63, 65, 67, None, 65, 63,
        62, None, 58, None, 60, None, None, None,
        57, None, 60, 62, 63, None, 62, 60,
        57, None, None, None, None, None, None, None,
        # Second half: higher tension / cosmic dissonance
        74, None, 75, None, 74, 72, 70, None,
        69, None, 70, 72, 69, None, None, None,
        74, None, 75, 77, 75, None, 74, 70,
        69, 67, 65, None, 63, None, None, None,
        70, None, 72, 74, 75, None, 74, 70,
        69, None, 67, 65, 63, None, 62, None,
        60, None, 62, 63, 65, None, 63, 62,
        62, None, None, None, None, None, None, None,
    ]

    # Pre-synthesize filtered noise buffer for drums and breath
    noise_buf = [rng.uniform(-1.0, 1.0) for _ in range(n)]
    low_n = 0.0
    low_noise = [0.0] * n
    for i, s in enumerate(noise_buf):
        low_n += (s - low_n) * 0.045
        low_noise[i] = low_n

    # 1) Deep bowed-bass drone + dark fifth/tritone pad
    for i in range(n):
        t = i / RATE
        bar = min(15, int(t / 2.0))
        bar_t = (t % 2.0) / 2.0
        root_hz = midi_to_hz(bar_roots[bar])
        fifth_hz = root_hz * (1.5 if bar < 8 or bar % 2 == 0 else 1.4142)  # occasional tritone in phase 2
        oct_hz = root_hz * 2.0

        swell = 0.78 + 0.22 * math.sin(math.pi * bar_t)
        # Bowed saw-like harmonic sum
        drone = (
            0.42 * math.sin(2.0 * math.pi * root_hz * t)
            + 0.22 * math.sin(2.0 * math.pi * oct_hz * t + 0.3)
            + 0.14 * math.sin(2.0 * math.pi * (root_hz * 3.0) * t)
            + 0.18 * math.sin(2.0 * math.pi * fifth_hz * t)
        ) * swell * 0.28

        # Eerie cosmic shimmer in second half (bars 8..15)
        shimmer = 0.0
        if bar >= 8:
            shimmer_hz = root_hz * 8.0 * (1.0 + 0.004 * math.sin(2.0 * math.pi * 0.7 * t))
            shimmer_env = 0.5 + 0.5 * math.sin(2.0 * math.pi * 0.25 * t)
            shimmer = 0.06 * shimmer_env * math.sin(2.0 * math.pi * shimmer_hz * t)

        left[i] += drone + shimmer * 0.85
        right[i] += drone * 0.96 + shimmer * 1.15

    # 2) War drums & syncopated frame-drum hits (every 0.25 s eighth-note grid)
    step_samples = int(RATE * 0.25)
    for step in range(128):
        pos_in_bar = step % 8
        bar = step // 8
        is_kick = pos_in_bar in (0, 3, 6) or (bar >= 8 and pos_in_bar == 4)
        is_snare = pos_in_bar in (2, 5, 7)
        start = step * step_samples

        if is_kick:
            accent = 1.0 if pos_in_bar == 0 else 0.72
            dur = int(RATE * 0.34)
            for k in range(dur):
                idx = (start + k) % n
                kt = k / RATE
                freq = 92.0 * math.exp(-kt * 14.0) + 42.0
                env = math.exp(-kt * 8.5) * min(1.0, k / 90.0)
                hit = accent * 0.36 * env * (math.sin(2.0 * math.pi * freq * kt) + 0.25 * low_noise[idx])
                left[idx] += hit
                right[idx] += hit

        if is_snare:
            accent = 0.85 if pos_in_bar == 5 else 0.52
            dur = int(RATE * 0.16)
            for k in range(dur):
                idx = (start + k) % n
                kt = k / RATE
                env = math.exp(-kt * 22.0) * min(1.0, k / 50.0)
                tone = math.sin(2.0 * math.pi * 195.0 * kt)
                hit = accent * 0.18 * env * (0.55 * noise_buf[idx] + 0.45 * tone)
                pan_l = 0.85 if pos_in_bar == 2 else 1.1
                pan_r = 1.1 if pos_in_bar == 2 else 0.85
                left[idx] += hit * pan_l
                right[idx] += hit * pan_r

    # 3) Haunting wooden flute / reed melody with stereo delay
    delay_samples = int(RATE * 0.375)  # dotted-eighth echo
    for step, note in enumerate(melody):
        if note is None:
            continue
        start = step * step_samples
        # Extend note until next non-rest (max 4 steps)
        span = 1
        while step + span < len(melody) and melody[step + span] is None and span < 4:
            span += 1
        dur = int(span * step_samples * 0.95)
        hz = midi_to_hz(note)
        for k in range(dur):
            idx = (start + k) % n
            kt = k / RATE
            attack = min(1.0, kt / 0.035)
            release = min(1.0, (dur - k) / (RATE * 0.06))
            env = attack * release
            vib = 1.0 + 0.005 * math.sin(2.0 * math.pi * 5.2 * kt)
            sig = (
                0.70 * math.sin(2.0 * math.pi * hz * vib * kt)
                + 0.20 * math.sin(2.0 * math.pi * hz * 2.0 * vib * kt)
                + 0.08 * math.sin(2.0 * math.pi * hz * 3.0 * vib * kt)
                + 0.05 * low_noise[idx]
            ) * env * 0.20
            left[idx] += sig * 1.05
            right[idx] += sig * 0.95
            echo_idx = (idx + delay_samples) % n
            left[echo_idx] += sig * 0.22
            right[echo_idx] += sig * 0.34

    # 4) Seamless loop boundary crossfade (last 0.15 s blended into first 0.15 s)
    edge = int(RATE * 0.15)
    for i in range(edge):
        w = (i + 1) / edge
        for ch in (left, right):
            a, b = ch[i], ch[-edge + i]
            ch[i] = w * a + (1.0 - w) * b
            ch[-edge + i] = (1.0 - w) * a + w * b

    # 5) Normalize to -1.5 dBFS
    peak = max(max(abs(s) for s in left), max(abs(s) for s in right), 1e-6)
    scale = 0.84 / peak
    return [s * scale for s in left], [s * scale for s in right]


def main() -> None:
    left, right = synthesize()
    interleaved = []
    for l, r in zip(left, right):
        interleaved.append(round(max(-1.0, min(1.0, l)) * 32767))
        interleaved.append(round(max(-1.0, min(1.0, r)) * 32767))

    OUT_OGG.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory() as tmp:
        wav_path = Path(tmp) / "boss.wav"
        with wave.open(str(wav_path), "wb") as wav:
            wav.setnchannels(2)
            wav.setsampwidth(2)
            wav.setframerate(RATE)
            wav.writeframes(struct.pack(f"<{len(interleaved)}h", *interleaved))

        subprocess.run(
            [
                "ffmpeg", "-y", "-i", str(wav_path),
                "-c:a", "libvorbis", "-q:a", "5",
                str(OUT_OGG),
            ],
            check=True,
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
        )
    print(f"SAVED {OUT_OGG}")


if __name__ == "__main__":
    main()
