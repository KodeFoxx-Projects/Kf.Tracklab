"""Rebuild the two prerecorded radio banks from the repository root.

    python3 -m venv .tools/radio-venv
    .tools/radio-venv/bin/python -m pip install piper-tts==1.4.1 onnxruntime==1.19.2 numpy==2.0.2 scipy==1.13.1
    .tools/radio-venv/bin/python tools/radio/generate.py --download

Tested with Python 3.9.6 on Apple silicon. Omit --download to work offline
with cached models. Synthesis is local. Regenerate the audio and its matching
sample index together, since ONNX results can vary between platforms.
"""

import argparse
import hashlib
import io
import json
from pathlib import Path
import subprocess
import wave

import numpy as np
import onnxruntime as ort
from piper import PiperVoice, SynthesisConfig
from scipy.signal import resample_poly

ROOT = Path(__file__).resolve().parents[2]
CACHE = ROOT / ".tools/radio"
OUTPUT = ROOT / "Assets/Radio"
RATE = 16000
REVISION = "58a8b9408e89ae616f72cdef2df05ebce43aa58d"
MODELS = {
    "Engineer": (
        "en_US-john-medium",
        "789c6c875726e627ddee93d51d8727859abe9c091c3d141591f4b83c2072e988",
        "af60f177b6b550f3d7a302720c0fb89e7f94a82b5dca464775ef63b1c69ba09a",
    ),
    "EngineerF": (
        "en_GB-cori-high",
        "470b4dd634c98f8a4850d7626ffc3dfc90774628eeef6605a6dd8f88f30a5903",
        "9e7fb5b5671612c22f3c81cbe46c1ae87b031a4632bcb509e499dad6f1e2adec",
    ),
}

UNITS = ("zero one two three four five six seven eight nine ten eleven twelve "
         "thirteen fourteen fifteen sixteen seventeen eighteen nineteen").split()
TENS = ["twenty", "thirty", "forty", "fifty"]


def number(n):
    if n < 20:
        return UNITS[n]
    return TENS[n // 10 - 2] + ("-" + UNITS[n % 10] if n % 10 else "")


LINES = {
    **{str(i): number(i).capitalize() + "." for i in range(60)},
    "point": "Point.",
    "minus": "Minus.",
    "lapbest": "Personal best. Great lap!",
    "sessionbest": "Fastest lap this session.",
    "laptime": "Your lap time was",
    "sector1": "Sector one",
    "sector2": "Sector two",
    "sector3": "Sector three",
    "lost": "We lost,",
    "gained": "We gained,",
    "seconds": "Seconds!",
    "quicker": "That's quicker.",
    "check": "Radio check. Loud and clear.",
    "go": "Pit lane open, go!",
    "box": "Box, box! Come back in this lap.",
    "copy": "Copy. Coming in.",
    "checkdriver": "Are you okay? Let us know you're okay.",
    "red": "Red flag! Red flag! Stop the car!",
    "wheel": "We've lost a wheel.",
    "puncture": "Puncture, take it easy and box.",
    "damage": "We've got damage. Bring it back in.",
    "service": "Hold position. Changing tyres.",
    "repair": "Repairs under way. Stand by.",
    "ready": "Car ready.",
    "final": "Final lap. Box after the flag.",
    "finish": "Chequered flag, good job, bring it home.",
    "yellow": "Yellow flag. Slow down.",
    "double": "Double yellow, be ready to stop.",
    "green": "Green flag. Track is clear.",
    "limits": "Track limits. This lap will not count.",
    "heat": "Tyres are hot. Look after them.",
    "recovery": "Recovery is on the way.",
    "tow": "Press R to return to the pits.",
    "black": "Black flag, return to the pits.",
    "okay": "I'm okay, the car is finished.",
    "assist": "I need recovery. I can't drive it back.",
    "loaded": "Car secured. We're heading back to the garage.",
    "pitready": "Back in the garage. Ready when you are.",
}

# Render urgent calls with more separation and consonant emphasis. These
# use a separate model session to keep the cadence of the numbers stable.
CALLS = ["gained", "lost", "go", "box", "red", "black", "puncture", "double",
         "finish", "seconds", "okay"]


def load_voice(bank, download):
    model, weights_hash, config_hash = MODELS[bank]
    folder = model.replace("-", "/")
    for extension, digest in [(".onnx", weights_hash), (".onnx.json", config_hash)]:
        path = CACHE / (model + extension)
        if download and not path.exists():
            path.parent.mkdir(parents=True, exist_ok=True)
            url = f"https://huggingface.co/rhasspy/piper-voices/resolve/{REVISION}/en/{folder}/{path.name}"
            subprocess.run(["curl", "-fsSL", url, "-o", str(path)], check=True)
        if not path.exists() or hashlib.sha256(path.read_bytes()).hexdigest() != digest:
            raise RuntimeError(f"Missing or incorrect model file {path}")
    ort.set_seed(77)
    return PiperVoice.load(CACHE / (model + ".onnx"))


def prepare(data, rate, key):
    """Keep initial consonants and breath tails, level the voice, and avoid splice clicks."""
    data = resample_poly(data, RATE, rate)
    # Measure 5 ms blocks, leaving 20 ms of original audio around detected speech.
    block = RATE // 200
    frames = np.pad(data, (0, -len(data) % block)).reshape(-1, block)
    rms = np.sqrt(np.mean(frames**2, axis=1))
    active = np.flatnonzero(rms > 0.003)
    if not len(active):
        raise ValueError("Silent phrase")
    if key.isdigit() or key in ("seconds", "point", "minus"):
        # A long pause inside a single word precedes an unwanted breath.
        gaps = np.flatnonzero(np.diff(active) > 40)
        if len(gaps):
            active = active[:gaps[0]+1]
    start = max(0, (active[0] - 4) * block)
    audio = data[start:(active[-1] + 5) * block].copy()
    audio *= min(0.9 / np.max(np.abs(audio)), 0.125 / np.sqrt(np.mean(audio**2)))
    ramp = np.linspace(0, 1, RATE // 250)
    audio[:len(ramp)] *= ramp
    audio[-len(ramp):] *= ramp[::-1]
    return np.pad(audio, RATE * 40 // 1000)


def render(voice, key, text):
    short = key.isdigit() or key in ("point", "minus")
    call = key in CALLS
    config = SynthesisConfig(length_scale=0.93 if call else (0.83 if short else 0.92),
                             noise_scale=0.55 if call else 0.45, noise_w_scale=0.32)
    parts = []
    for phones in voice.phonemize(text):
        if call:
            phones = [" "] + phones + [" "]
        ids = voice.phonemes_to_ids(phones)
        data = voice.phoneme_ids_to_audio(ids, config)
        data = data / np.max(np.abs(data))
        parts.append(prepare(data, voice.config.sample_rate, key))
    audio = np.concatenate(parts)
    if not np.isfinite(audio).all() or not RATE * 0.18 < len(audio) < RATE * 5:
        raise ValueError(f"Check synthesis of {key} ({len(audio) / RATE:.2f} s)")
    return np.rint(audio * 32767).astype("<i2").tobytes()


def generate(bank, download):
    voice = load_voice(bank, download)
    calls = {key: render(voice, key, LINES[key]) for key in CALLS}
    voice = load_voice(bank, download)
    offsets = {}
    stream = io.BytesIO()
    with wave.open(stream, "wb") as wav:
        wav.setparams((1, 2, RATE, 0, "NONE", "not compressed"))
        for key, text in LINES.items():
            if bank == "EngineerF":
                # The isolated digits need a longer vowel in this voice.
                text = {"5": "[[fˈɑːɪv]].", "9": "[[nˈɑːɪn]]."}.get(key, text)
            pcm = calls[key] if key in calls else render(voice, key, text)
            offsets[key] = [wav.tell(), len(pcm) // 2]
            wav.writeframesraw(pcm)
        duration = wav.tell() / RATE
    payload = stream.getvalue()
    if len(payload) > 4_000_000:
        raise ValueError(f"{bank} exceeds the 4 MB packaging budget")
    OUTPUT.mkdir(parents=True, exist_ok=True)
    (OUTPUT / (bank + ".wav")).write_bytes(payload)
    (OUTPUT / (bank + ".json")).write_text(json.dumps(offsets, indent=2) + "\n", encoding="utf-8")
    print(f"{bank}  {len(offsets)} clips, {duration:.2f} s, {len(payload)} bytes", flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--download", action="store_true", help="Download missing voice models")
    args = parser.parse_args()
    for name in MODELS:
        generate(name, args.download)
