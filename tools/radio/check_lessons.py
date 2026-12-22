"""Audit the recorded corner calls without importing Piper or downloading models.

Run python3 -B tools/radio/check_lessons.py --details for a listening sheet.
The times are offsets into each bank. Check pronunciation against its caption
and use the Godot smoke test for music ducking, which happens during playback.
"""

import argparse
from array import array
import ast
import json
import math
from pathlib import Path
import sys
import wave


HERE = Path(__file__).resolve().parent
RADIO = HERE.parents[1] / "Assets/Radio"
VOICES = ("Engineer", "EngineerF", "EngineerB", "EngineerK", "EngineerGP", "EngineerGPF")
CUES = ("linesaved", "linegain", "linkgain", "lineadopt")
RATE = 16000


def captions():
    # Read the synthesis source as data. The generator's ONNX dependencies
    # are unnecessary when checking the shipped recordings.
    tree = ast.parse((HERE / "generate.py").read_text(encoding="utf-8"))
    script = next(ast.literal_eval(stmt.value) for stmt in tree.body
                  if isinstance(stmt, ast.Assign) and isinstance(stmt.targets[0], ast.Name)
                  and stmt.targets[0].id == "LESSONS")
    dialogue = json.loads((RADIO / "Dialogue.json").read_text(encoding="utf-8"))
    lines = {}
    for cue in CUES:
        takes = dialogue[cue]
        if takes != script[cue] or len(takes) != 4 or len({t.strip().casefold() for t in takes}) != 4:
            raise ValueError(f"{cue} needs four distinct captions matching the Piper script")
        for i, text in enumerate(takes, 1):
            if not text.strip():
                raise ValueError(f"Missing caption for {cue} take {i}")
            lines[cue if i == 1 else f"{cue}_{i}"] = text
    return lines


def levels(pcm, name):
    # The generator targets RMS 0.125 with a peak ceiling of 0.90 and
    # 40 ms of zero padding at both ends of each sentence.
    peak = max(map(abs, pcm)) / 32768
    if not 0 < peak <= 0.91:
        raise ValueError(f"{name} silent or above peak ceiling ({peak:.3f})")
    pad = RATE * 40 // 1000
    if any(pcm[:pad]) or any(pcm[-pad:]):
        raise ValueError(f"{name} missing splice padding")
    # Use 5 ms RMS windows. Ignore the first and last quiet stretches when
    # measuring pauses between spoken words.
    step = RATE // 200
    threshold = (32768 * 10 ** (-44 / 20)) ** 2
    energy = 0
    first = last = None
    gap = 0
    for start in range(0, len(pcm), step):
        frame = pcm[start:start + step]
        power = sum(v * v for v in frame)
        energy += power
        if power > threshold * len(frame):
            if first is None:
                first = start
            else:
                gap = max(gap, start - last)
            last = start + len(frame)
    if first is None or max(first, len(pcm) - last) > RATE // 4 or gap > RATE * 0.4:
        raise ValueError(f"{name} missing speech or excessive silence")
    rms = 10 * math.log10(energy / len(pcm) / 32768**2)
    if not -24 <= rms <= -17:
        raise ValueError(f"{name} whole-clip level {rms:.2f} dBFS outside speech range")
    return rms, peak, gap * 1000 // RATE


def check(details):
    lines = captions()
    for voice in VOICES:
        bank = RADIO / (voice + "Lessons")
        index = json.loads(bank.with_suffix(".json").read_text(encoding="utf-8"))
        if index.keys() != lines.keys():
            raise ValueError(f"{voice} unexpected or missing lesson keys")
        with wave.open(str(bank.with_suffix(".wav")), "rb") as wav:
            if (wav.getframerate(), wav.getnchannels(), wav.getsampwidth()) != (RATE, 1, 2):
                raise ValueError(f"{voice} expected mono 16 kHz PCM16")
            measured = []
            for key, (start, count) in sorted(index.items(), key=lambda pair: pair[1][0]):
                name = f"{voice} {key}"
                if start != wav.tell() or not RATE < count < RATE * 5:
                    raise ValueError(f"{name} incorrect offset or duration")
                pcm = array("h", wav.readframes(count))
                if len(pcm) != count:
                    raise ValueError(f"{name} truncated recording")
                if sys.byteorder == "big":
                    pcm.byteswap()
                rms, peak, gap = levels(pcm, name)
                measured.append((rms, peak, gap))
                if details:
                    print(f"{voice:11} {start / RATE:6.2f}s {key:12} {rms:6.2f} dBFS {gap:3} ms  {lines[key]}")
            if wav.tell() != wav.getnframes():
                raise ValueError(f"{voice} unindexed audio")
        rms, peaks, gaps = zip(*measured)
        print(f"{voice} {len(index)} takes checked, RMS {min(rms):.2f} to {max(rms):.2f} dBFS, "
              f"peak {max(peaks):.3f}, longest pause {max(gaps)} ms")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--details", action="store_true", help="List timestamps and captions for each voice")
    check(parser.parse_args().details)
