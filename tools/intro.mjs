// Slipstream • banked reprise • original TrackLab overture in F-sharp minor.
// All times refer to the end of the KodeFoxx ident. See OpeningShots.cs.
import { writeFileSync } from 'node:fs';
import { orchestra } from './orchestra.mjs';

const hz = 48000, seconds = 26.6, frames = Math.round(hz*seconds);
const tau = 2 * Math.PI, { sin, exp, tanh, sqrt, min, max } = Math;
const pitch = note => 440 * 2 ** ((note - 69) / 12);
const clamp = x => max(0, min(1, x));
const ease = x => (x = clamp(x), x * x * (3 - 2 * x));
const gate = (t, duration, attack, release) => ease(t/attack) * ease((duration-t)/release);
const bus = () => [new Float64Array(frames), new Float64Array(frames)];
const drums = bus(), bass = bus(), air = bus(), engines = bus();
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
function clap(at, level) {
    // Three staggered palms around the dry snare, followed by a short room slap.
    for (const side of [-.65,.65]) {
        const slap = band(580,5100);
        voice(drums,at+.009+side*.004,.23,side,t => {
            const body = t < .026 ? exp(-240*(t%.009)) : .54*exp(-21*(t-.026));
            return level*slap(noise())*body*gate(t,.23,.0006,.045);
        });
    }
}
// Additive wavetable keeps the higher partials of the unison synth band-limited.
const table = new Float64Array(8192);
for (let i = 0; i < table.length; ++i)
    for (let k = 1; k <= 12; ++k)
        table[i] += sin(tau*k*i/table.length) * (1-k/14) / k;
const wave = cycles => table[Math.floor(cycles*table.length)&8191];

// Stereo drive-bys. Track each bank's exhaust pulse train through a gear change,
// then shift pitch and pan together as the source crosses the camera plane.
const passLevel = new Float64Array(frames);
function pass(start, closest, end, cylinders, rpm, redline, speed, distance, direction, level) {
    const diesel = rpm < 2100;
    const induction = band(580,3100), buffeting = band(72,650), slipstream = band(1700,7200);
    const shift = start+(closest-start)*.52;
    let turns = 0, turbo = 0, exhaust = 0;
    for (let i = Math.round(start*hz); i < Math.round(end*hz); ++i) {
        const t = i/hz, elapsed = t-start, progress = elapsed/(end-start);
        const range = (t-closest)*speed/distance;
        const radial = range/sqrt(1+range*range);
        const doppler = 343/(343+speed*radial);
        const near = 1/(1+range*range)**.39;
        const clutch = ease((t-shift)/.042);
        const revs = rpm + (redline-rpm)*min(1,progress*1.72) - rpm*.19*clutch;
        const throttle = 1-.73*gate(t-shift+.007,.084,.013,.046);
        turns += revs/60 * doppler * (1+.005*sin(37*t)+.002*noise()) / hz;
        const pulses = turns*cylinders/2;
        const uneven = .024*sin(tau*turns) + .015*sin(tau*turns*.5);
        const leftBank = wave(pulses*.5+uneven);
        const rightBank = wave(pulses*.5+.5-uneven);
        const vibration = sin(tau*turns*1.5) * (diesel ? .36 : .12);
        const rasp = induction(noise())*(.54+.46*sin(tau*pulses));
        const stack = leftBank+.77*rightBank+.53*wave(pulses)+vibration+.53*rasp;
        exhaust += (diesel ? .17 : .38)*(tanh(stack*1.65)-exhaust);
        turbo += (diesel ? 12 : 4.65)*revs*cylinders*doppler/(120*hz);
        const whine = sin(tau*turbo+.52*sin(tau*turns))*(diesel ? .11 : .062);
        const airRush = .68*buffeting(noise())+.29*slipstream(noise());
        const gateGain = gate(elapsed,end-start,diesel ? .16 : .23,.15);
        const amplitude = gateGain*near*level;
        const signal = amplitude*(throttle*exhaust+whine+near*airRush);
        const pan = direction*radial;
        engines[0][i] += signal*sqrt(1-pan);
        engines[1][i] += signal*sqrt(1+pan);
        passLevel[i] = max(passLevel[i],gateGain*near);
    }
}

// The kit tightens from the editor grid into a running pulse on the wet kerb.
for(const [at,end,note,count] of [[2.4,3.75,38,2],[3.75,4.60,40,2],[4.60,5.75,37,2],[5.75,6.55,37,2],
        [6.55,9.05,30,4],[9.05,10.50,38,3],[10.50,12.77,33,4],[12.77,14.02,40,2],
        [14.02,15.65,35,3],[15.65,17.04,38,3],[17.04,18.22,40,2],[18.22,20.62,30,6],
        [20.62,22.26,37,4],[23.49,25.60,30,2]]) {
    const beat=(end-at)/count, strength=at<6?.44:at===14.02?.35:.72;
    const f=pitch(note);
    voice(bass,at,end-at,0,t=>strength*gate(t,end-at,.042,.084)*(.28*sin(tau*f*t)+.095*wave(2*f*t)));
    for(let i=0;i<count;i++) {
        const t=at+i*beat;
        if(i%2===0 || at>=18.22) kick(t,strength);
        if(at>=6.55 && at<22) {
            if(i%2) { snare(t,strength*.54); clap(t,strength*.22); }
            hat(t+beat*.5,.087,.046,i%2?-.4:.4);
        }
    }
}
// The crest of each pass sits at the nearest point to the moving camera.
// The live Formula, joint, tunnel and truck layers now carry the bridge
// and city cuts. Keep the two distant cars only in the storm panorama.
pass(1.94,3.18,3.77,6,3650,6550,24,9,-.64,.20);
pass(14.03,17.36,18.41,8,7560,11900,67,9,.83,.44);
pass(15.07,17.58,18.38,8,7130,11060,62,7,.58,.21);
pass(20.51,21.54,22.51,8,7860,10870,35,18,.27,.39);
for (const side of [-.74,.74]) {
    const road=band(650,6350), gravel=band(380,3450);
    voice(air,15.15,5.62,side,t=>.128*road(noise())*gate(t,5.62,3.07,.23));
    voice(air,19.1,.81,side,t=>gate(t,.81,.19,.54)*(.36*road(noise())+.091*sin(tau*81*t)));
    voice(air,21.21,1.34,side,t=>gate(t,1.34,.27,.07)*(.37*gravel(noise())+.065*sin(tau*(980*t-103*t*t)+3*sin(48*t))));
    for(const at of [1.94,4.4,5.18,8.21,10.48,14.02,18.22,20.62,23.49]) {
        const wind=band(180,2400);
        voice(air,at-.39,.65,side,t=>.16*wind(noise())*gate(t,.65,.38,.27));
    }
    for(const [offset,gain] of [[0,.82],[.047,.54],[.166,.27],[.293,.19],[.48,.1]]) {
        const crunch=band(115,4680);
        voice(engines,22.52+offset,.63,side*.5,t=>gain*gate(t,.63,.001,.1)*exp(-14*t)*
            (crunch(noise())+.24*sin(tau*(187*t+3*(1-exp(-46*t))))));
    }
}
const strings=orchestra(seconds), mix=new Float64Array(2*frames);
for(let ch=0;ch<2;ch++) {
    let dc=0, bow=0;
    for(let i=0;i<frames;i++) {
        const t=i/hz;
        const dry=strings[i*2+ch]*.084*(1-.35*passLevel[i])*(ch?.96:1.04);
        dc+=.0031*(dry-dc);
        bow+=.59*(dry-dc-bow);
        const echo=i>=5808?engines[1-ch][i-5808]*.095:0;
        const drive=drums[ch][i]+bass[ch][i]*duck[i]+air[ch][i]+engines[ch][i]+echo;
        const rise=.6+.32*ease(t/7)+.15*ease((t-14)/6);
        // Brief spaces leave the deck echo, gear cut and radio intelligible.
        const breath=(1-.77*gate(t-22.24,.28,.112,.012))*(1-.41*gate(t-7.59,.49,.11,.14))*
            (1-.57*gate(t-19.04,.42,.14,.19))*(1-.29*gate(t-21.49,1.03,.12,.08))*
            (1-.37*gate(t-22.76,.86,.09,.16));
        const fade=gate(t,seconds,.43,.63)*(1-.56*ease((t-25.62)/.90));
        mix[2*i+ch]=.89*tanh(rise*(bow+drive)*breath)*fade;
    }
}
const db = x => (20*Math.log10(x)).toFixed(2);
const rms = data => sqrt(data.reduce((s,x) => s+x*x,0)/data.length);
// Dotted-eighth stereo echo and a four-delay feedback reverb. The bass stays dry.
const peak = mix.reduce((p,x) => max(p,Math.abs(x)),0);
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
    wav.writeInt16LE(Math.round(32767*mix[i]),44+2*i);
const path = process.argv.includes('--preview') ? '../.tools/orchestra/preview.wav' : '../Assets/Intro.wav';
writeFileSync(new URL(path,import.meta.url),wav);
console.log(`Intro.wav  ${seconds}s  peak ${db(peak)} dBFS  RMS ${db(rms(mix))} dBFS`);
