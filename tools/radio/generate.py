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
    "seconds": "Seconds.",
}

# First take keeps the original cue ID so gallery probes and previous
# timing scripts still work. Add variations here, including the subtitle.
DIALOGUE = {
    # Timing headers are followed by the measured clock in the same transmission.
    "lapbest": ["Personal best. Great lap!", "New personal best,", "You've beaten your best,"],
    "sessionbest": ["Fastest lap this session,", "Quickest lap of the session,", "That's our fastest lap this run,"],
    "firsttime": ["First official time,", "First lap on the board,", "That's our first timed lap,"],
    "firstrecord": ["First timed lap, personal best!", "Straight to a personal best,", "First lap on the board, new best!"],
    "laptime": ["Your lap time was,", "We clocked you at,", "That lap was,"],
    "closetime": ["Within a tenth of your best,", "Less than a tenth off,", "Very close to your best,"],
    "offpace": ["Off your best that lap,", "A little time to find,", "Slower than your best,"],
    "practice": ["Warm-up lap,", "Practice lap time,", "That warm-up lap was,"],
    "sector1": ["Sector one,", "First sector,", "Your first split,"],
    "sector2": ["Sector two,", "Middle sector,", "Your second split,"],
    "sector3": ["Sector three,", "Final sector,", "Your last split,"],
    "strong1": ["Good first sector,", "Sector one looks strong,", "Quicker in sector one,"],
    "strong2": ["Good middle sector,", "Nice work in sector two,", "Quicker in sector two,"],
    "strong3": ["Good final sector,", "Nice work in sector three,", "Quicker in sector three,"],
    "slow1": ["Lost time in sector one,", "Slower first sector,", "We gave up time in sector one,"],
    "slow2": ["Lost time in sector two,", "Slower middle sector,", "We gave up time in sector two,"],
    "slow3": ["Lost time in sector three,", "Slower final sector,", "We gave up time in sector three,"],
    "training1": ["Practice, sector one,", "Warm-up, first split,", "First practice split,"],
    "training2": ["Practice, sector two,", "Warm-up, second split,", "Middle practice sector,"],
    "training3": ["Practice, sector three,", "Warm-up, final split,", "Last practice sector,"],
    "lost": ["We lost,", "Slower by,", "We gave up,"],
    "gained": ["We gained,", "Faster by,", "We found,"],
    "quicker": ["That's quicker.", "Good pace.", "Nicely done."],
    "asktime": ["What was that lap?", "Lap time, please.", "What time did I do?"],
    "askpace": ["How's the pace?", "Where are we on time?", "Can I get a time check?"],
    "thanks": ["Yes! Great work, guys.", "Thanks, everyone!", "Yes! That felt good."],
    "banked": ["Copy. One in the bank.", "Okay, that's our reference.", "Got it. Let's keep going."],
    "heard": ["Got it, thanks.", "Roger that.", "Okay, understood."],
    "onit": ["I'll work on that.", "Copy. There's more in it.", "Okay, I'm on it."],
    "startlap": ["This one's timed. Make it count.", "You're on a flying lap now.", "Here we go. The clock's running."],

    # Driver and engineer share the same inventory regardless of chosen voice.
    "check": ["Radio check. How do you read me?", "Can you hear me okay?", "Radio check. Do you copy?"],
    "readback": ["Loud and clear.", "Five by five. Radio's good.", "I read you. Let's go."],
    "go": ["Pit lane open, go!", "You're clear to go.", "Go ahead. Pit lane is open."],
    "box": ["Box, box! Come back in this lap.", "Box this lap. Box this lap.", "Bring it in this lap, please."],
    "copy": ["Copy. Coming in.", "Box this lap. Understood.", "Understood. Heading for the pits."],
    "checkdriver": ["Are you okay? Let us know you're okay.", "Are you all right? Talk to me.", "Please confirm you're okay."],
    "red": ["Red flag! Red flag! Stop the car!", "Session stopped. Red flag.", "Stop the car. We have a red flag."],
    "wheel": ["We've lost a wheel.", "One wheel's gone.", "We've got a wheel off the car."],
    "puncture": ["Puncture, take it easy and box.", "Flat tyre. Box this lap.", "You've got a puncture. Bring it in."],
    "damage": ["We've got damage. Bring it back in.", "Car's damaged. Box this lap.", "Box for repairs. Take it easy."],
    "service": ["Hold position. Changing tyres.", "Stay there. New tyres going on.", "Changing tyres. Stand by."],
    "repair": ["Repairs under way. Stand by.", "Hold position. We're fixing the car.", "We're working on the damage."],
    "ready": ["Car ready.", "You're good to go.", "All set. Car's ready."],
    "final": ["Final lap. Box after the flag.", "Last lap. Box after the flag.", "One more lap. Then bring it in."],
    "finish": ["Chequered flag, good job, bring it home.", "That's the flag. Bring it back.", "Chequered flag. Box this lap."],
    "yellow": ["Yellow flag. Slow down.", "Yellow flag. Ease off.", "Slow down. We've got a yellow."],
    "double": ["Double yellow, be ready to stop.", "Double yellows. Slow right down.", "Prepare to stop. Double yellow."],
    "green": ["Green flag. Track is clear.", "Track clear. Green flag.", "Back to green. All clear."],
    "limits": ["Track limits. This lap will not count.", "Lap deleted. Track limits.", "Track limits. We've lost this lap."],
    "heat": ["Tyres are hot. Look after them.", "Tyre temperatures are high. Back off.", "We've got hot tyres. Cool them down."],
    "recovery": ["Recovery is on the way.", "We're sending a recovery truck.", "Hold tight. Recovery is coming."],
    "tow": ["Press R to return to the pits.", "Press R for recovery.", "Use the R key to return to the garage."],
    "black": ["Black flag, return to the pits.", "Black flag. Box now.", "Bring it straight in. Black flag."],
    "okay": ["I'm okay, the car is finished.", "I'm all right. Car's done.", "I'm fine, but I've lost a wheel."],
    "assist": ["I need recovery. I can't drive it back.", "I'm okay. I'll need a tow.", "All good here. Send the truck."],
    "loaded": ["Car secured. We're heading back to the garage.", "Car loaded. Heading for the pits.", "We're on the truck. Back to the garage."],
    "pitready": ["Back in the garage. Ready when you are.", "We're back in the pits. All set.", "Back at the garage. Ready to go."],

    "paceplan": ["Back to the run plan.", "Resume the original pace.", "Let's get back on plan."],
    "pacepush": ["Push now. Use the tyres.", "Let's go. Push this lap.", "Time to push. Pick up the pace."],
    "pacequali": ["Qualifying pace. Give it everything.", "Qualifying mode. Maximum attack.", "Go for a time. Qualifying pace."],
    "pacenext": ["Get a gap. Qualifying lap next time around.", "Prepare the tyres. Push next lap.", "Next lap is qualifying. Build a gap."],
    "pacecare": ["Back off a little. Look after the tyres.", "Ease off. Look after those tyres.", "Let's save the tyres. Back off."],
    "understood": ["Copy that.", "Okay. Back on plan.", "Understood. Original pace."],
    "pushing": ["Understood. Pushing now.", "Copy. Picking up the pace.", "Okay. Going for a time."],
    "building": ["Copy. Getting the tyres ready.", "Understood. Preparing for the next lap.", "Okay. Push next lap."],
    "manage": ["Copy. Managing the tyres.", "Understood. I'll save the tyres.", "Okay. Backing off."],
    "asktyres": ["How are my tyre temperatures?", "How are the tyres looking?", "Can I get a tyre check?"],
    "window": ["Temperatures are in the window.", "All good on tyre temperatures.", "Tyres are up to temperature."],
    "cold": ["Still a little cold. Keep building temperature.", "Tyres are cold. Take it steady.", "Let's get more heat in the tyres."],
    "cooldown": ["Copy. I'll cool them down.", "Understood. I'll look after them.", "Okay. I'll let them cool."],
    "linecoach": ["Brake a little earlier. Bring it back to the apex.", "Ease off on entry. Aim for the apex.", "Try an earlier brake point. Keep the line tidy."],
    "linecopy": ["Copy. Braking a bit earlier.", "Okay. I'll tidy that up.", "Understood. Taking a little less in."],
    "tempsdown": ["Temperatures coming down. That's better.", "Tyres are cooling off.", "That's better. Temperatures are down."],
}

for key, takes in DIALOGUE.items():
    if len(set(takes)) < 3:
        raise ValueError(f"{key} needs at least three distinct takes")
    for take, line in enumerate(takes):
        LINES[key if take == 0 else f"{key}_{take + 1}"] = line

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
    clips = {}
    for key, text in LINES.items():
        if bank == "EngineerF":
            # The isolated digits need a longer vowel in this voice.
            text = {"5": "[[fˈɑːɪv]].", "9": "[[nˈɑːɪn]]."}.get(key, text)
        clips[key] = calls[key] if key in calls else render(voice, key, text)
    # Split on a cue boundary near the midpoint for compact, separately
    # importable audio files. All offsets are local to the paired WAV.
    half = sum(map(len, clips.values())) // 2
    first, second = {}, {}
    cursor = 0
    for key, pcm in clips.items():
        (first if cursor < half else second)[key] = pcm
        cursor += len(pcm)
    write_bank(bank, first)
    write_bank(bank + "Extra", second)


def write_bank(bank, clips):
    stream = io.BytesIO()
    offsets = {}
    with wave.open(stream, "wb") as wav:
        wav.setparams((1, 2, RATE, 0, "NONE", "not compressed"))
        for key, pcm in clips.items():
            offsets[key] = [wav.tell(), len(pcm) // 2]
            wav.writeframesraw(pcm)
        duration = wav.tell() / RATE
    payload = stream.getvalue()
    if len(payload) > 8_000_000:
        raise ValueError(f"{bank} exceeds the 8 MB packaging budget")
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
    (OUTPUT / "Dialogue.json").write_text(json.dumps(DIALOGUE, indent=2) + "\n", encoding="utf-8")
