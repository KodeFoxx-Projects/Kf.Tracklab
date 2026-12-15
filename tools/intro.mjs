// TrackLab • acceleration in F# minor. Run with node tools/intro.mjs.
// All voices, percussion and effects are synthesised here from scratch.
import { writeFileSync } from 'node:fs';

const hz = 48000, seconds = 9.25, frames = hz * seconds;
// Five beats per shot. The racing cuts get progressively faster, then the
// tempo opens up for the title and the orchestra takes over for the reveal.
const shots = [
    { start: 0,    beat: .44, root: 26, melody: [69,73,76,78] },
    { start: 2.20, beat: .41, root: 28, melody: [71,73,80,78] },
    { start: 4.25, beat: .35, root: 25, melody: [68,73,78,77] }
];
const logo = 6, reveal = 8.25;
const tau = 2 * Math.PI, { sin, exp, tanh, sqrt, min, max } = Math;
const pitch = note => 440 * 2 ** ((note - 69) / 12);
const clamp = x => max(0, min(1, x));
const ease = x => (x = clamp(x), x * x * (3 - 2 * x));
const gate = (t, duration, attack, release) => ease(t/attack) * ease((duration-t)/release);
const bus = () => [new Float64Array(frames), new Float64Array(frames)];
const drums = bus(), bass = bus(), chords = bus(), lead = bus(), air = bus(), room = bus();
const duck = new Float64Array(frames).fill(1);
let seed = 0x746c6162;
function noise() {
    seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0;
    return seed / 2147483648 - 1;
}

function voice(output, at, duration, pan, render) {
    const left = sqrt(1-pan), right = sqrt(1+pan);
    const start = Math.round(at*hz), stop = min(frames, start + Math.round(duration*hz));
    for (let i = start; i < stop; ++i) {
        const x = render((i-start)/hz, i);
        output[0][i] += x * left;
        output[1][i] += x * right;
    }
}

// Two parallel low passes give the percussion its own band of noise.
function band(low, high) {
    const a = 1-exp(-tau*low/hz), b = 1-exp(-tau*high/hz);
    let l = 0, h = 0;
    return x => { l += (x-l)*a; h += (x-h)*b; return h-l; };
}

function kick(at, level) {
    const click = band(1900, 7800);
    voice(drums, at, .42, 0, (t,i) => {
        duck[i] = min(duck[i], 1 - .72*level*exp(-19*t));
        const phase = tau*(45*t + 1.65*(1-exp(-54*t)) + .27*(1-exp(-310*t)));
        const body = tanh(1.65*sin(phase) + .21*sin(2*phase)*exp(-25*t));
        return level * gate(t,.42,.0009,.055) * (.63*body*exp(-12*t) + .54*click(noise())*exp(-245*t));
    });
}
function snare(at, level) {
    const snap = band(1000, 9000), wire = band(350, 3600);
    voice(drums, at, .38, 0, t => {
        const body = sin(tau*(184*t + .64*(1-exp(-95*t)))) * exp(-24*t);
        return level*gate(t,.38,.0008,.05) * (.29*body + .55*snap(noise())*exp(-17*t));
    });
    for (const p of [-.54,.48]) {
        voice(air, at+.004+.004*p, .45, p, t => {
            const tail = .43*exp(-11*t) + .8*exp(-165*(t%.011))*exp(-43*t);
            return level*.34*wire(noise())*tail*gate(t,.45,.001,.04);
        });
    }
}
function hat(at, level, decay, pan) {
    const metal = band(5400, 13500);
    voice(drums, at, 5*decay, pan, t => {
        const partials = .19*sin(4627*tau*t) + .11*sin(7833*tau*t) + .08*sin(9320*tau*t);
        return level*metal(noise()+partials)*exp(-t/decay)*gate(t,5*decay,.0008,decay);
    });
}
for (const {start,beat} of shots) {
    const opening = start === 0;
    kick(start,opening ? .8 : 1);
    kick(start+beat,.79);
    kick(start+2*beat,.92);
    snare(start+2*beat,opening ? .7 : 1);
    kick(start+2.75*beat,.61);
    kick(start+3.5*beat,.74);
    if (start<4) {
        snare(start+3.26*beat,.24);
        kick(start+4*beat,.76);
        snare(start+4*beat,.52);
    } else {
        for (let j = 0; j < 4; ++j) snare(start+(4+j*.125)*beat,.6-j*.09);
    }
    for (let i = 0; i < (start>4 ? 18 : 20); ++i) {
        if (opening && i%2) continue;
        const open = i%4 === 2;
        hat(start+i*beat/4 + (i%2)*.007, open ? .23 : i%2 ? .085 : .15,
            open ? .049 : .017, i%2 ? -.52 : .32);
    }
}
kick(logo,1.15);
kick(logo+.45,.62);
kick(logo+.90,.74);
snare(logo+.90,.75);
kick(reveal,1.08);

// Additive wavetable keeps the higher partials of the unison synth band-limited.
const table = new Float64Array(8192);
for (let i = 0; i < table.length; ++i)
    for (let k = 1; k <= 12; ++k)
        table[i] += sin(tau*k*i/table.length) * (1-k/14) / k;
const wave = cycles => table[Math.floor(cycles*table.length)&8191];

function pad(at, duration, notes, level) {
    for (let j = 0; j < notes.length; ++j) {
        const f = pitch(notes[j]), tone = level * (j<2 ? .027 : .020);
        for (const detune of [-7,-2,3,8]) {
            const pan = detune/10 * (j%2 ? -1 : 1);
            const shift = .5*noise(), freq = f * 2 ** (detune/1200);
            let filtered = 0;
            voice(chords, at, duration, pan, t => {
                const phase = t*freq + shift + .028*sin(tau*.72*t + 4*shift);
                const shine = .069 + .26*exp(-6*t) + .16*ease(t/duration);
                filtered += shine*(wave(phase)-filtered);
                return tone * filtered * gate(t,duration,.053,.27) * (.79 + .21*exp(-4*t));
            });
        }
    }
}
pad(0,2.34,[45,50,54,57,61,64],1);
pad(2.2,2.18,[47,52,56,59,61,66],1.04);
pad(4.25,1.64,[44,49,56,59,61],1.06);
pad(4.25,.84,[66],1.32);
pad(4.95,.91,[65],1.46);
pad(logo,1.24,[42,49,54,57,61,68],1.25);
pad(7.05,1.27,[44,49,56,59,66],.7);
pad(reveal,1.08,[42,49,54,57,61,68,73],1.45);

function low(at, duration, note, level) {
    const f = pitch(note);
    voice(bass, at, duration, 0, t => {
        const p = tau*f*(t + .0007*(1-exp(-55*t)));
        const core = .39*sin(p) + .23*sin(2*p) + .085*sin(3*p);
        const growl = wave(f*t*2 + .08*sin(p)) * (.056 + .12*exp(-16*t));
        return level * tanh(core+growl) * gate(t,duration,.008,min(.08,duration*.3)) * (.7+.3*exp(-6*t));
    });
}
for (const {start,beat,root} of shots) {
    for (const [t,d,n,v] of [[0,.72,0,.94],[.75,.23,12,.51],[1,.46,0,.79],[1.5,.46,0,.87],
                              [2,.7,0,.97],[2.75,.24,12,.57],[3,.46,0,.8],[3.5,.45,0,.76],
                              [4,.44,0,.94],[4.5,.42,12,.5]]) {
        if (start+t*beat<5.8) low(start+t*beat,d*beat,root+n,v);
    }
}
low(6,.43,30,.97);
low(6.45,.42,30,.65);
low(6.90,.32,30,.79);
low(reveal,.91,30,1.05);

// Glassy FM pluck supported by a warm octave below. The 3+3+2 motif
// climbs through Dmaj9, E6/9 and C#7 before landing on F#.
function hook(at, note, duration, level) {
    const f = pitch(note);
    voice(lead, at, duration, 0, t => {
        const a = tau*f*t + .055*sin(tau*5*t);
        const attack = exp(-18*t);
        const bell = sin(a+(.23+.82*attack)*sin(2*a)) + .19*sin(2.004*a)*exp(-5*t);
        const body = .62*sin(.5*a) + .24*wave(.5*f*t);
        return .106*level * (bell+body) * gate(t,duration,.004,min(.14,duration*.45))
            * (.34+.66*exp(-5*t));
    });
    for (const pan of [-.75,.75]) {
        voice(lead, at+.008, duration, pan, t =>
            .034*level*wave(f*t*(1+.005*pan)) * gate(t,duration,.025,.14) * exp(-2.2*t));
    }
}
for (const {start,beat,melody} of shots) {
    hook(start,melody[0],.75*beat,.86);
    hook(start+.75*beat,melody[1],.70*beat,.88);
    hook(start+1.5*beat,melody[2],.49*beat,.86);
    hook(start+2*beat,melody[3],1.33*beat,1.04);
    hook(start+3.5*beat,melody[1],.45*beat,.64);
    hook(start+4*beat,start>4 ? 80 : melody[2],.54*beat,.83);
}
hook(logo,78,1.14,1.16);
hook(logo,73,1.04,.64);
hook(7.125,68,.29,.58);
hook(7.4625,73,.28,.66);
hook(7.8,77,.36,.83);
hook(reveal,78,.97,1.16);
hook(reveal,66,.96,.78);

// Wide noise swells and a rising, harmonically locked turbine lead into the logo hit.
for (const side of [-.82,.82]) {
    const sweep = band(1100,7200);
    for (const [at,duration,level] of [[0,.87,.11],[2.2,.82,.12],[4.25,.74,.13],[6,1.4,.16],[8.25,.99,.14]]) {
        voice(air,at,duration,side,t =>
            level*sweep(noise())*gate(t,duration,.007,.13)*exp(-4*t/duration));
    }
    for (const [at,duration,level] of [[1.14,1.06,.15],[3.7,.55,.12],[4.39,1.45,.18],[5.84,.16,.15],[7.12,1.13,.19]]) {
        voice(air,at,duration,side,t => level*sweep(noise())*(t/duration)**2*gate(t,duration,.1,.036));
    }
    let cycles = 0;
    voice(air,2.27,3.57,side,t => {
        const x = t/3.57;
        cycles += pitch(37+24*x*x+.06*side)/hz;
        return (.026*wave(cycles)+.019*wave(cycles*2+.06*sin(cycles*1.1)))
            * gate(t,3.57,1.8,.095) * (1+.14*sin(tau*(5*t+1.1*t*t)));
    });
}
for (const hit of [logo,reveal])
    voice(drums,hit,1.04,0,t => .39*sin(tau*(35*t+.87*(1-exp(-40*t))))*exp(-4.2*t)*gate(t,1.04,.002,.1));

// Crescendo into the menu. A low pedal and staggered string-like unison
// voices open from a dark C# dominant to a bright F# minor resolution.
for (const [j,note] of [25,37,44,49,56,61,65,68,73].entries()) {
    const at = 6.82 + .052*j;
    const duration = reveal-at;
    for (const side of [-.78,.78]) {
        const freq = pitch(note+.07*side);
        const offset = noise();
        let tone = 0;
        voice(air,at,duration,side,t => {
            const u = t/duration;
            const phase = freq*t + offset + .023*sin(tau*(4.4+.12*j)*t);
            tone += (.018+.42*u*u)*(wave(phase)-tone);
            const gain = j<2 ? .124 : .052;
            return gain*tone*u*u*ease((duration-t)/.043);
        });
    }
}

// Dotted-eighth stereo echo and a four-delay feedback reverb. The bass stays dry.
const echo = bus(), delay = .3*hz;
for (let ch = 0; ch < 2; ++ch) {
    for (let i = delay; i < frames; ++i)
        echo[ch][i] = .21*lead[ch][i-delay] + .29*echo[ch][i-delay];
}
const tanks = [1423,1637,1823,2017].map(n => new Float64Array(n));
const wet = [0,0,0,0];
for (let i = 0; i < frames; ++i) {
    for (let ch = 0; ch < 2; ++ch) {
        const ping = .73*echo[ch][i] + .27*echo[ch][max(0,i-811)];
        lead[ch][i] += ping * (ch ? 1.3 : .69);
        room[ch][i] = lead[ch][i]*.23 + chords[ch][i]*.17 + drums[ch][i]*.08 + air[ch][i]*.23;
    }
    let sum = 0;
    for (let j = 0; j < 4; ++j) {
        wet[j] += .43*(tanks[j][i%tanks[j].length] - wet[j]);
        sum += wet[j];
    }
    for (let j = 0; j < 4; ++j)
        tanks[j][i%tanks[j].length] = room[j%2][i] + .77*(wet[j] - sum*.5);
    room[0][i] = wet[0] - .68*wet[2];
    room[1][i] = wet[1] - .68*wet[3];
}

const mix = new Float64Array(frames*2);
for (let ch = 0; ch < 2; ++ch) {
    let dc = 0, filtered = 0;
    for (let i = 0; i < frames; ++i) {
        const t = i/hz;
        const pulse = duck[i];
        const dry = drums[ch][i] + bass[ch][i]*pulse + chords[ch][i]*(.37+.63*pulse)
            + lead[ch][i]*(.78+.22*pulse) + air[ch][i] + room[ch][i]*.53;
        const opening = ease(t/2.2);
        filtered += (.055+.945*opening**3)*(dry-filtered);
        dc += .00235*(filtered-dc);
        const breath = 1-.66*ease((t-5.77)/.09)*(1-ease((t-5.95)/.05));
        mix[2*i+ch] = (filtered-dc) * (.73+.27*opening) * breath * ease((seconds-t)/.67);
    }
}
const db = x => (20*Math.log10(x)).toFixed(2);
const rms = data => sqrt(data.reduce((s,x) => s+x*x,0)/data.length);
const gain = .20/rms(mix);
let peak = 0;
for (let i = 0; i < mix.length; ++i) {
    mix[i] = tanh(mix[i]*gain);
    peak = max(peak,Math.abs(mix[i]));
}
const master = min(1.14, .87/peak);
const wav = Buffer.alloc(44+mix.length*2);
wav.write('RIFF',0);
wav.writeUInt32LE(wav.length-8,4);
wav.write('WAVEfmt ',8);
wav.writeUInt32LE(16,16);
wav.writeUInt16LE(1,20);
wav.writeUInt16LE(2,22);
wav.writeUInt32LE(hz,24);
wav.writeUInt32LE(hz*4,28);
wav.writeUInt16LE(4,32);
wav.writeUInt16LE(16,34);
wav.write('data',36);
wav.writeUInt32LE(mix.length*2,40);
for (let i = 0; i < mix.length; ++i)
    wav.writeInt16LE(Math.round(32767*master*mix[i]),44+2*i);
writeFileSync(new URL('../Assets/Intro.wav',import.meta.url),wav);
console.log(`Intro.wav  ${seconds}s  peak ${db(peak*master)} dBFS  RMS ${db(rms(mix)*master)} dBFS`);
