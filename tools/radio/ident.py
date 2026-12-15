"""Rebuild the KodeFoxx ident offline after tools/radio/generate.py.

Run .tools/radio-venv/bin/python tools/radio/ident.py from the repository root.
The final half-second of the pad plays under the first shot of the film.
"""
import subprocess
import tempfile
from pathlib import Path
import numpy as np
from scipy import signal
from scipy.io import wavfile
from generate import load_voice, SynthesisConfig, OUTPUT, ROOT

with tempfile.TemporaryDirectory() as working:
    stem = Path(working) / "pad.wav"
    subprocess.run(["node", str(ROOT / "tools/studio-sound.mjs"), str(stem)], check=True)
    rate, bed = wavfile.read(stem)
assert rate == 48000 and bed.shape == (141600, 2)
bed = bed.astype(float) / 32768
time = np.arange(len(bed)) / rate
bed *= np.interp(time, [0, .35, 1.18, 1.8, 2.4], [.32, .20, .20, .41, .56])[:, None]

# Keep the original mouth sounds and consonants in the centre at full bandwidth.
voice = load_voice("EngineerK", False)
config = SynthesisConfig(length_scale=1.04, noise_scale=.55, noise_w_scale=.46)
for text in ["Code Fox.", "Codefox.", "Code Fox!"]:
    # Use the third deterministic reading, a shorter upward inflection.
    ids = voice.phonemes_to_ids(voice.phonemize(text)[0])
    x = voice.phoneme_ids_to_audio(ids, config)
    x = x / np.max(abs(x))
ix = np.flatnonzero(abs(x) > .01)
word = x[max(0, ix[0]-990):ix[-1]+1510]
word = signal.resample_poly(word, rate, voice.config.sample_rate)
word = signal.sosfilt(signal.butter(2, 92, "high", fs=rate, output="sos"), word)
word = np.tanh(1.6*word)
word *= .60 / np.max(np.abs(word))
edge = np.linspace(0, 1, 384)
word[:384] *= edge
word[-384:] *= edge[::-1]
start = round(.426*rate)
bed[start:start+len(word)] += word[:, None]
# Bounce the last syllable between the channels, progressively darker on each return.
# None of the direct voice is passed through a noise carrier.
tail = word * np.interp(np.arange(len(word))/len(word), [0, .33, .54, 1], [.31, .31, 1, 1])
for delay, gain, pan, cutoff in [(.246, .235, -.65, 5700), (.492, .137, .69, 4050),
                                 (.738, .078, -.46, 3200), (.984, .041, .45, 2050)]:
    echo = signal.sosfilt(signal.butter(2, cutoff, fs=rate, output="sos"), tail)
    at = start + round(delay*rate)
    bed[at:at+len(echo)] += gain*echo[:, None]*np.sqrt([1-pan, 1+pan])
assert np.max(abs(bed)) < .98
wavfile.write(OUTPUT.parent / "Studio.wav", rate, np.int16(np.rint(bed*32767)))
