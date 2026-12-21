#!/usr/bin/env python3
"""Generate the 16-second positional Root Seal ambience loop (CC0)."""

import math
import struct
import wave
from pathlib import Path


SAMPLE_RATE = 32_000
DURATION_SECONDS = 16
OUTPUT = Path("Content/Audio/Ambience/amb_root_seal_hum.wav")


def sample_at(index: int) -> int:
    t = index / SAMPLE_RATE
    pulse = 0.78 + 0.22 * math.sin(2.0 * math.pi * 0.5 * t)
    hum = (
        0.52 * math.sin(2.0 * math.pi * 43.0 * t)
        + 0.29 * math.sin(2.0 * math.pi * 57.0 * t + 0.7)
        + 0.16 * math.sin(2.0 * math.pi * 86.0 * t + 1.2)
        + 0.08 * math.sin(2.0 * math.pi * 129.0 * t + 2.1)
    )
    return round(max(-1.0, min(1.0, hum * pulse * 0.18)) * 32767)


def main() -> None:
    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    frame_count = SAMPLE_RATE * DURATION_SECONDS
    with wave.open(str(OUTPUT), "wb") as wav:
        wav.setnchannels(1)
        wav.setsampwidth(2)
        wav.setframerate(SAMPLE_RATE)
        wav.writeframes(b"".join(struct.pack("<h", sample_at(i)) for i in range(frame_count)))
    print(f"Saved {OUTPUT} ({DURATION_SECONDS}s, mono PCM16, {SAMPLE_RATE} Hz)")


if __name__ == "__main__":
    main()
