#!/usr/bin/env python3
"""Generate the remaining Phase 1/2 audio assets from the approved catalog briefs (CC0)."""

from __future__ import annotations

import math
import random
import struct
import subprocess
import tempfile
import wave
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
RATE = 44_100
MUSIC_RATE = 44_100


def clamp(value: float) -> float:
    return max(-1.0, min(1.0, value))


def envelope(t: float, start: float, attack: float, decay: float) -> float:
    if t < start:
        return 0.0
    age = t - start
    if age < attack:
        return age / max(attack, 1e-5)
    return math.exp(-(age - attack) / max(decay, 1e-5))


def normalize(samples: list[float], peak: float = 0.82) -> list[float]:
    scale = peak / max(max((abs(x) for x in samples), default=1.0), 1e-5)
    return [clamp(x * scale) for x in samples]


def seam(samples: list[float], seconds: float = 0.12) -> None:
    """Crossfade the loop boundary over a short window so it does not click."""
    count = min(int(RATE * seconds), len(samples) // 8)
    if count < 2:
        return
    start = len(samples) - count
    for i in range(count):
        blend = i / (count - 1)
        value = samples[start + i] * (1.0 - blend) + samples[i] * blend
        samples[i] = value
        samples[start + i] = value


def write_wav(path: Path, samples: list[float], channels: int = 1, rate: int = RATE) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    pcm = struct.pack(f"<{len(samples)}h", *(round(clamp(x) * 32767) for x in samples))
    with wave.open(str(path), "wb") as wav:
        wav.setnchannels(channels)
        wav.setsampwidth(2)
        wav.setframerate(rate)
        wav.writeframes(pcm)


def write_mono(name: str, samples: list[float], peak: float = 0.82) -> None:
    write_wav(ROOT / "Content/Audio/Sfx" / name, normalize(samples, peak))


def make_step_mud(variant: int) -> list[float]:
    rng = random.Random(7110 + variant)
    duration = 0.34 + 0.025 * (variant % 3)
    count = int(RATE * duration)
    out = [0.0] * count
    phase = 0.0
    low_noise = 0.0
    for i in range(count):
        t = i / RATE
        low_noise += (rng.uniform(-1.0, 1.0) - low_noise) * 0.075
        suction = envelope(t, 0.025, 0.025, 0.095)
        release = envelope(t, 0.09, 0.002, 0.12)
        phase += 2.0 * math.pi * (70.0 + 24.0 * math.exp(-t * 17.0)) / RATE
        out[i] = 0.34 * suction * math.sin(phase) + 0.22 * release * low_noise
        if 0.075 <= t <= 0.10:
            out[i] += 0.14 * math.sin(2.0 * math.pi * 180.0 * (t - 0.075)) * math.exp(-(t - 0.075) * 70.0)
    return out


def make_stone_impact(kind: int) -> list[float]:
    rng = random.Random(7230 + kind)
    duration = (0.62, 0.82, 0.74)[kind]
    count = int(RATE * duration)
    noise = [rng.uniform(-1.0, 1.0) for _ in range(count)]
    out = [0.0] * count
    phase = 0.0
    for i in range(count):
        t = i / RATE
        if kind == 0:  # a sharp ground fissure
            crack = envelope(t, 0.0, 0.001, 0.075)
            phase += 2.0 * math.pi * (520.0 - 260.0 * math.exp(-t * 22.0)) / RATE
            out[i] = 0.34 * crack * noise[i] + 0.18 * crack * math.sin(phase)
        elif kind == 1:  # a heavy basalt impact
            low = envelope(t, 0.0, 0.003, 0.19)
            rumble = envelope(t, 0.03, 0.025, 0.26)
            phase += 2.0 * math.pi * (82.0 + 53.0 * math.exp(-t * 22.0)) / RATE
            debris = math.sin(2.0 * math.pi * 505.0 * t) * math.exp(-t * 5.0)
            out[i] = 0.60 * low * math.sin(phase) + 0.28 * low * noise[i] + 0.13 * rumble * debris
        else:  # bright fragments skittering away
            scatter = 0.0
            for hit in (0.0, 0.075, 0.19, 0.32):
                age = t - hit
                if 0 <= age < 0.16:
                    hz = (980.0, 720.0, 1260.0, 860.0)[(0.0, 0.075, 0.19, 0.32).index(hit)]
                    scatter += 0.18 * math.exp(-age * 19.0) * math.sin(2 * math.pi * hz * age)
            out[i] = scatter + 0.12 * envelope(t, 0.0, 0.003, 0.11) * noise[i]
    return out


def make_item_sound(kind: str, variant: int = 0) -> list[float]:
    rng = random.Random(7400 + variant + sum(ord(c) for c in kind))
    duration = {"drink": 0.58, "trade": 0.48, "repair": 0.72, "degrade": 0.56}[kind]
    count = int(RATE * duration)
    out = [0.0] * count
    noise = [rng.uniform(-1.0, 1.0) for _ in range(count)]
    for i in range(count):
        t = i / RATE
        if kind == "drink":
            env = envelope(t, 0.0, 0.08, 0.18)
            tone = math.sin(2 * math.pi * (420.0 + 130.0 * math.sin(t * 9.0)) * t)
            out[i] = env * (0.12 * noise[i] + 0.20 * tone)
        elif kind == "trade":
            out[i] = 0.42 * envelope(t, 0.0, 0.002, 0.075) * math.sin(2 * math.pi * 1180.0 * t)
            out[i] += 0.28 * envelope(t, 0.075, 0.002, 0.10) * math.sin(2 * math.pi * 1720.0 * t)
        elif kind == "repair":
            env = envelope(t, 0.0, 0.04, 0.30)
            out[i] = env * (0.22 * math.sin(2 * math.pi * 660.0 * t) + 0.11 * math.sin(2 * math.pi * 990.0 * t))
            out[i] += 0.10 * envelope(t, 0.04, 0.002, 0.07) * noise[i]
        else:
            env = envelope(t, 0.0, 0.001, 0.12)
            out[i] = env * (0.26 * noise[i] + 0.24 * math.sin(2 * math.pi * (240.0 - 110.0 * t) * t))
    return out


def make_tool_sound(kind: str, variant: int = 0) -> list[float]:
    rng = random.Random(7510 + variant)
    duration = {"campfire_save": 0.82, "smoke_gourd": 0.66, "canopy_lantern": 0.72, "root_seal_open": 1.05}[kind]
    count = int(RATE * duration)
    noise = [rng.uniform(-1.0, 1.0) for _ in range(count)]
    out = [0.0] * count
    phase = 0.0
    for i in range(count):
        t = i / RATE
        if kind == "campfire_save":
            env = envelope(t, 0.0, 0.018, 0.31)
            phase += 2.0 * math.pi * (55.0 + 95.0 * math.exp(-t * 14.0)) / RATE
            out[i] = 0.38 * env * math.sin(phase) + 0.12 * envelope(t, 0.08, 0.03, 0.24) * noise[i]
        elif kind == "smoke_gourd":
            rise = max(0.0, min(1.0, t / 0.17))
            out[i] = 0.24 * envelope(t, 0.0, 0.10, 0.28) * noise[i] * (0.4 + rise)
            out[i] += 0.10 * envelope(t, 0.10, 0.08, 0.25) * math.sin(2 * math.pi * 145.0 * t)
        elif kind == "canopy_lantern":
            env = envelope(t, 0.0, 0.025, 0.35)
            out[i] = env * (0.17 * math.sin(2 * math.pi * 520.0 * t) + 0.10 * math.sin(2 * math.pi * 780.0 * t))
            out[i] += 0.05 * envelope(t, 0.0, 0.002, 0.07) * noise[i]
        else:
            env = envelope(t, 0.0, 0.10, 0.45)
            phase += 2.0 * math.pi * (74.0 + 8.0 * math.sin(t * 4.0)) / RATE
            out[i] = 0.25 * env * math.sin(phase) + 0.12 * envelope(t, 0.12, 0.02, 0.22) * noise[i]
            out[i] += 0.08 * envelope(t, 0.16, 0.02, 0.18) * math.sin(2 * math.pi * 320.0 * t)
    return out


def make_enemy_sound(kind: str, variant: int) -> list[float]:
    rng = random.Random(7630 + variant + (100 if kind == "attack" else 0))
    duration = 0.72 if kind == "alert" else 0.92
    count = int(RATE * duration)
    noise = [rng.uniform(-1.0, 1.0) for _ in range(count)]
    out = [0.0] * count
    phase = 0.0
    for i in range(count):
        t = i / RATE
        if kind == "alert":
            env = envelope(t, 0.0, 0.035, 0.21)
            hz = (variant + 1) * 92.0 + 48.0 * math.sin(t * 13.0)
            phase += 2.0 * math.pi * hz / RATE
            out[i] = env * (0.26 * math.sin(phase) + 0.12 * math.sin(phase * 2.1) + 0.12 * noise[i])
        else:
            env = envelope(t, 0.0, 0.006, 0.18)
            hz = 125.0 + 44.0 * math.exp(-t * 7.0)
            phase += 2.0 * math.pi * hz / RATE
            out[i] = env * (0.38 * math.sin(phase) + 0.24 * noise[i])
    return out


def make_voice(kind: str, variant: int) -> list[float]:
    """A short synthetic nonverbal vocalization; no words or identifiable real voice."""
    rng = random.Random(7750 + variant + sum(ord(c) for c in kind))
    durations = {
        "male": (0.58, 0.72, 0.64),
        "female": (0.50, 0.62, 0.56),
        "protagonist": (0.34, 0.42, 0.38),
        "monster": (0.68, 0.84, 0.76),
    }[kind]
    duration = durations[variant]
    count = int(RATE * duration)
    out = [0.0] * count
    base = {"male": 118.0, "female": 196.0, "protagonist": 152.0, "monster": 76.0}[kind]
    formants = {
        "male": (540.0, 1140.0),
        "female": (620.0, 1420.0),
        "protagonist": (560.0, 1260.0),
        "monster": (360.0, 860.0),
    }[kind]
    noise = [rng.uniform(-1.0, 1.0) for _ in range(count)]
    phase = 0.0
    for i in range(count):
        t = i / RATE
        breath = envelope(t, 0.0, 0.08, 0.34)
        vibrato = 1.0 + (0.035 * math.sin(2 * math.pi * 11.0 * t) if kind == "monster" else 0.012 * math.sin(2 * math.pi * 5.1 * t))
        hz = base * vibrato * (1.0 + 0.05 * math.sin(t * 3.0 + variant))
        phase += 2.0 * math.pi * hz / RATE
        glottal = sum(math.sin(phase * n) / n for n in range(1, 10))
        f1, f2 = formants
        vowel = (0.55 * math.sin(2 * math.pi * f1 * t) + 0.24 * math.sin(2 * math.pi * f2 * t))
        if kind == "protagonist":
            noise_scale = 0.18 if variant != 1 else 0.24
        elif kind == "monster":
            noise_scale = 0.16 if variant != 1 else 0.22
        else:
            noise_scale = 0.08 if variant != 1 else 0.14
        breath_noise = noise[i] * noise_scale
        # Variant 0: closed-mouth hum; 1: soft exhale; 2: restrained low chuckle.
        if variant == 2:
            pulse = 0.55 + 0.45 * max(0.0, math.sin(2 * math.pi * 4.2 * t))
        else:
            pulse = 1.0
        out[i] = breath * pulse * (0.20 * glottal + 0.24 * vowel + breath_noise)
    return out


def make_fire_bed() -> list[float]:
    rng = random.Random(7901)
    duration = 16.0
    count = int(RATE * duration)
    out = [0.0] * count
    low = 0.0
    mid = 0.0
    pops: list[tuple[int, float, float]] = []
    for _ in range(140):
        pops.append((rng.randrange(count), rng.uniform(0.06, 0.28), rng.uniform(1800, 6200)))
    for i in range(count):
        t = i / RATE
        n = rng.uniform(-1.0, 1.0)
        low += (n - low) * 0.015
        mid += (n - mid) * 0.12
        flicker = 0.78 + 0.22 * math.sin(2 * math.pi * 0.17 * t + 0.4 * math.sin(t * 0.9))
        out[i] = (0.055 * low + 0.065 * mid + 0.025 * n) * flicker
    for at, amp, freq in pops:
        for age in range(int(RATE * 0.025)):
            index = (at + age) % count
            out[index] += amp * math.exp(-age / 180.0) * math.sin(2 * math.pi * freq * age / RATE)
    seam(out)
    return normalize(out, 0.42)


def make_dusk_bed() -> list[float]:
    rng = random.Random(7917)
    seconds = 20.0
    frames = int(RATE * seconds)
    out: list[float] = []
    owl_times = (2.4, 9.3, 16.1)
    for i in range(frames):
        t = i / RATE
        n = rng.uniform(-1.0, 1.0)
        wind = 0.065 * n * (0.65 + 0.35 * math.sin(2 * math.pi * 0.09 * t))
        drone = 0.032 * math.sin(2 * math.pi * 48.0 * t) + 0.018 * math.sin(2 * math.pi * 63.0 * t + 0.8)
        owl = 0.0
        for start in owl_times:
            age = t - start
            if 0.0 <= age < 1.1:
                f = 760.0 + 180.0 * math.sin(age * 2.1)
                owl += 0.11 * envelope(age, 0.0, 0.10, 0.36) * math.sin(2 * math.pi * f * age)
        out.append(wind + drone + owl)
    seam(out, 0.4)
    return normalize(out, 0.28)


def midi_hz(midi: int) -> float:
    return 440.0 * (2.0 ** ((midi - 69) / 12.0))


def music_track(kind: str) -> list[float]:
    bpm = 72.0 if kind != "combat" else 108.0
    beats = 32
    beat_seconds = 60.0 / bpm
    seconds = beats * beat_seconds
    frames = int(MUSIC_RATE * seconds)
    roots = [45, 41, 48, 43] if kind == "clearing" else ([45, 48, 41, 43] if kind == "forest" else [33, 36, 31, 38])
    motif = [0, 3, 7, 10, 7, 3, 2, 0] if kind != "combat" else [0, 0, 7, 3, 10, 7, 3, 10]
    events = []
    for beat in range(beats):
        bar = (beat // 4) % 4
        root = roots[bar]
        if kind == "clearing":
            if beat % 4 == 0:
                events.append((beat * beat_seconds, midi_hz(root), 0.20, 1.1, "bass"))
            if beat % 2 == 0:
                note = root + 19 + motif[(beat // 2) % len(motif)]
                events.append((beat * beat_seconds + 0.05, midi_hz(note), 0.16, 0.72, "wood"))
                events.append((beat * beat_seconds + 0.18, midi_hz(note + 7), 0.08, 0.55, "wood"))
        elif kind == "forest":
            if beat % 4 == 0:
                events.append((beat * beat_seconds, midi_hz(root), 0.22, 0.95, "bass"))
            if beat % 2 == 0:
                note = root + 24 + motif[(beat // 2) % len(motif)]
                events.append((beat * beat_seconds + 0.03, midi_hz(note), 0.19, 0.55, "flute"))
            if beat % 4 in (1, 3):
                events.append((beat * beat_seconds, 70.0 + 8.0 * (beat % 3), 0.10, 0.18, "drum"))
        else:
            if beat % 2 == 0:
                events.append((beat * beat_seconds, midi_hz(root), 0.28, 0.50, "bass"))
            if beat % 4 in (0, 2):
                events.append((beat * beat_seconds, 64.0 + 7.0 * (bar % 2), 0.19, 0.21, "drum"))
            if beat % 4 == 3:
                events.append((beat * beat_seconds, 920.0, 0.075, 0.06, "seed"))
            note = root + 12 + motif[(beat // 2) % len(motif)]
            if beat % 2 == 1:
                events.append((beat * beat_seconds, midi_hz(note), 0.10, 0.28, "plucked"))

    mono = [0.0] * frames
    for start, freq, amp, decay, instrument in events:
        start_index = int(start * MUSIC_RATE)
        length = min(int(min(1.2, decay * 3.8) * MUSIC_RATE), frames - start_index)
        for offset in range(max(0, length)):
            age = offset / MUSIC_RATE
            phase = 2.0 * math.pi * freq * age
            if instrument == "bass":
                tone = math.sin(phase) + 0.20 * math.sin(phase * 2.0)
            elif instrument == "flute":
                tone = (math.sin(phase) + 0.16 * math.sin(phase * 2.0) + 0.07 * math.sin(phase * 3.0)) * (0.92 + 0.08 * math.sin(age * 5.3))
            elif instrument == "wood":
                tone = (math.sin(phase) + 0.28 * math.sin(phase * 2.0) + 0.12 * math.sin(phase * 3.0)) * math.exp(-age * 3.0)
            elif instrument == "plucked":
                tone = (math.sin(phase) + 0.30 * math.sin(phase * 2.01)) * math.exp(-age * 6.0)
            elif instrument == "seed":
                tone = math.sin(phase) * math.exp(-age * 34.0)
            else:
                tone = (math.sin(phase) + 0.22 * math.sin(phase * 2.7)) * math.exp(-age * 19.0)
            mono[start_index + offset] += amp * tone * math.exp(-age / decay)
    out = [0.0] * (frames * 2)
    for i in range(frames):
        t = i / MUSIC_RATE
        value = mono[i]
        if kind != "combat":
            value += 0.018 * math.sin(2 * math.pi * 55.0 * t) * (0.6 + 0.4 * math.sin(2 * math.pi * t / seconds))
        else:
            value += 0.025 * math.sin(2 * math.pi * 41.2 * t)
        value = math.tanh(value * 1.25) * 0.66
        pan = 0.08 * math.sin(2 * math.pi * t / seconds)
        out[i * 2] = value * (1.0 - pan)
        out[i * 2 + 1] = value * (1.0 + pan)
    seam_stereo(out, 2)
    return normalize(out, 0.75)


def seam_stereo(samples: list[float], channels: int, seconds: float = 0.12) -> None:
    count = min(int(MUSIC_RATE * seconds), len(samples) // (channels * 8))
    count *= channels
    start = len(samples) - count
    for i in range(count):
        blend = (i // channels) / max(1, count // channels - 1)
        value = samples[start + i] * (1.0 - blend) + samples[i] * blend
        samples[i] = value
        samples[start + i] = value


def write_music(kind: str, catalog_id: str) -> None:
    target = ROOT / "Content/Audio/Music" / {
        "clearing": "mus_master_clearing.ogg",
        "forest": "mus_forest_day.ogg",
        "combat": "mus_combat.ogg",
    }[kind]
    target.parent.mkdir(parents=True, exist_ok=True)
    samples = music_track(kind)
    with tempfile.NamedTemporaryFile(suffix=".wav", delete=False) as tmp:
        tmp_path = Path(tmp.name)
    try:
        write_wav(tmp_path, samples, channels=2, rate=MUSIC_RATE)
        subprocess.run([
            "ffmpeg", "-hide_banner", "-loglevel", "error", "-y", "-i", str(tmp_path),
            "-c:a", "libvorbis", "-q:a", "5", str(target),
        ], check=True)
    finally:
        tmp_path.unlink(missing_ok=True)
    print(f"Wrote {target} from {catalog_id}")


def main() -> None:
    movement = ROOT / "Content/Audio/Sfx/Movement"
    for variant in range(1, 5):
        write_wav(movement / f"step_mud_0{variant}.wav", normalize(make_step_mud(variant)), rate=RATE)

    combat = ROOT / "Content/Audio/Sfx/Combat"
    for variant, name in enumerate(("elem_stone_crack.wav", "elem_stone_impact.wav", "elem_stone_shards.wav")):
        write_mono(name, make_stone_impact(variant))
    for kind, stem in (("drink", "item_extract_drink"), ("trade", "item_amber_trade"),
                       ("repair", "item_scroll_repair"), ("degrade", "item_equipment_degrade")):
        write_mono(f"{stem}.wav", make_item_sound(kind))
    for kind in ("campfire_save", "smoke_gourd", "canopy_lantern", "root_seal_open"):
        write_mono(f"{kind}.wav", make_tool_sound(kind))
    for variant in range(1, 4):
        write_mono(f"enemy_alert_0{variant}.wav", make_enemy_sound("alert", variant))
        write_mono(f"enemy_attack_0{variant}.wav", make_enemy_sound("attack", variant))

    voices = ROOT / "Content/Audio/Voices"
    for kind in ("female", "male", "protagonist", "monster"):
        for variant in range(3):
            write_wav(voices / f"voice_{kind}_0{variant + 1}.wav", normalize(make_voice(kind, variant)))

    ambience = ROOT / "Content/Audio/Ambience"
    write_wav(ambience / "amb_campfire.wav", make_fire_bed())
    write_wav(ambience / "amb_dusk_silence.wav", make_dusk_bed())
    for kind, asset_id in (("clearing", "aud_mus_clearing_base"),
                           ("forest", "aud_mus_forest_day"),
                           ("combat", "aud_mus_combat")):
        write_music(kind, asset_id)

    print("Generated the 11 requested asset groups; all original audio is procedural and CC0.")


if __name__ == "__main__":
    main()
