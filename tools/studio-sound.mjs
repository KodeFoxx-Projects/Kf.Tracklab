// KodeFoxx ident. Instrumental stem used by tools/radio/ident.py. Original synthesis.
import { writeFileSync } from 'node:fs';

const rate = 48000, frames = 2.95 * rate;
const { sin, exp, sqrt, min, max, PI } = Math;
const mix = new Float64Array(frames * 2);
const smooth = x => (x = max(0, min(1, x)), x*x*(3-2*x));

function voice(note, at, end, attack, release, pan, gain, timbre) {
    const omega = 2*PI*440*2**((note-69)/12);
    for (let i=Math.round(at*rate); i<Math.round(end*rate); i++) {
        const t = i/rate-at;
        const x = gain*smooth(t/attack)*smooth((end-at-t)/release)*timbre(t,omega*t);
        mix[2*i] += sqrt(1-pan)*x;
        mix[2*i+1] += sqrt(1+pan)*x;
    }
}

// A major opening, then a falling bass resolves the shared A, C# and E into F#m7.
const velvet = (t,p) => sin(p)+.21*sin(2*p+.4)+.085*sin(3*p+.23*sin(4*t));
voice(45,0,1.52,.41,.61,0,.18,velvet);
voice(42,1.13,2.95,1.18,.59,0,.49,velvet);
for (const [note,pan] of [[57,-.39],[61,.44],[64,-.22]]) {
    voice(note,.02,2.89,1.98,.65,pan,.145,velvet);
    voice(note-.044,.09,2.95,2.13,.68,-pan,.087,velvet);
}
// A stereo swell of softly detuned harmonics with no broadband noise.
for (const side of [-1,1])
    for (const note of [69,76,85,88])
        voice(note+side*.083,1.04,2.95,1.34,.57,side*.84,.053,
            (t,p) => sin(p+.7*sin(4.5*t+note)));

// Two rounded, felt-like attacks, C#5 to F#5. The harmonics decay first.
const felt = (t,p) => .87*exp(-2.7*t)*sin(p+.28*exp(-9*t)*sin(2*p))
    +.31*exp(-6*t)*sin(2*p)+.13*exp(-10*t)*sin(3*p);
for (const [note,at,pan] of [[73,.14,-.23],[78,1.44,.23]]) {
    voice(note,at,2.38,.042,.51,pan,.24,felt);
    voice(note-12,at+.008,2.39,.071,.66,-pan,.17,felt);
    voice(note,at+.147,2.4,.104,.64,-pan*3,.091,felt);
}

const peak = mix.reduce((p,x)=>max(p,Math.abs(x)),0);
const gain = .69/peak;
const wav = Buffer.alloc(44+mix.length*2);
wav.write('RIFF',0);
wav.writeUInt32LE(wav.length-8,4);
wav.write('WAVEfmt ',8);
wav.writeUInt32LE(16,16);
wav.writeUInt16LE(1,20);
wav.writeUInt16LE(2,22);
wav.writeUInt32LE(rate,24);
wav.writeUInt32LE(rate*4,28);
wav.writeUInt16LE(4,32);
wav.writeUInt16LE(16,34);
wav.write('data',36);
wav.writeUInt32LE(mix.length*2,40);
for (let i=0; i<mix.length; i++) wav.writeInt16LE(Math.round(32767*gain*mix[i]),44+2*i);
writeFileSync(process.argv[2] ?? new URL('../Assets/Studio.wav', import.meta.url),wav);
