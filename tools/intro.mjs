// Master the original OpenAI Sound take for the opening film.
// Times here use the picture clock after the separate 2.4 s studio cue.
import { readFileSync, writeFileSync } from 'node:fs';
import { createHash } from 'node:crypto';

const [input, option] = process.argv.slice(2);
if (!input || input.startsWith('-') || (option && option !== '--preview') || process.argv.length > 4)
    throw Error('Usage: node tools/intro.mjs <original Sound WAV> [--preview]');

const rate = 48000, seconds = 31.5, frames = rate * seconds;
const wav = readFileSync(input);
// Check the source before writing. A second mastering pass would double the dips.
if (createHash('sha256').update(wav).digest('hex') !== '785169a30393ebd967cdd14fd094c910c7bb7beafa2c1e4b81ba1e4e32645bf6')
    throw Error('Expected the original 31.5 s stereo 48 kHz PCM16 Sound take.');

// Start and end of full attenuation in seconds, depth in dB.
// The two tool strikes use the time-compressed pit clock from OpeningPit.cs.
const dips = [
    [14.70, 14.91, 4],     // wheels touch down at 14.72
    [16.98, 17.24, 4],     // release gun
    [17.63, 17.92, 4],     // tightening gun
    [24.07, 24.22, 5],     // GT upshift
    [27.36, 27.61, 8],     // impact
    [27.66, 29.52, 5]      // pit wall reply
];
function ramp(t) {
    const x = Math.max(0, Math.min(1, t));
    return x * x * (3 - 2 * x);
}

let peak = 0, energy = 0;
for (let frame = 0; frame < frames; frame++) {
    const t = frame / rate;
    let dip = 0;
    for (const [start, end, depth] of dips) {
        if (t < start - .12 || t > end + .25) continue;
        dip = Math.max(dip, depth * ramp(1 + (t - start) / .12) * ramp(1 - (t - end) / .25));
    }
    // Preserve the recording's natural decay under the title. Fade the
    // residual tail as the menu music takes over, with identical stereo gain.
    const gain = 10 ** ((1.25 - dip) / 20) * ramp(t / .035) * ramp((seconds - t) / 1.1);
    for (let ch = 0; ch < 2; ch++) {
        const offset = 44 + 4 * frame + ch * 2;
        const sample = Math.round(wav.readInt16LE(offset) * gain);
        peak = Math.max(peak, Math.abs(sample));
        energy += sample * sample;
        wav.writeInt16LE(sample, offset);
    }
}
const db = x => (20 * Math.log10(x / 32768)).toFixed(2);
const output = option === '--preview' ? new URL('../Builds/Intro-preview.wav', import.meta.url)
    : new URL('../Assets/Intro.wav', import.meta.url);
writeFileSync(output, wav);
console.log(`${output.pathname.split('/').pop()}  ${seconds}s  peak ${db(peak)} dBFS  RMS ${db(Math.sqrt(energy / (2 * frames)))} dBFS`);
