// TrackLab • acceleration in F# minor. Fetch the pinned CC0 recordings once
// with node tools/orchestra.mjs --download, then run node tools/intro.mjs.
// Race sounds and electronics are synthesised here. The orchestra is rendered
// offline and joins both picture reels in one continuous studio performance.
import { writeFileSync } from 'node:fs';
import { orchestra } from './orchestra.mjs';

const hz = 48000, originalDuration = 11.5, extension = 11.6, seconds = originalDuration + extension;
const frames = Math.round(hz * Math.max(originalDuration,extension));
// Keep the first reel and the title on their original clock. The inserted
// editor and race sequence moves the title to 19.99 and the reveal to 22.10.
// Five beats per phrase. Each of the last two races has an extra cut
// on beat four. Fit both halves to the camera cues in OpeningShots.cs.
const livery = 2.20, formula = 4.45, punch = 5.80, gt = 6.50, truck = 7.67, logo = 8.39, reveal = 10.50;
const lightning = 12.68, flyby = 13.86, gantry = 14.62, contact = 19.02;
const shots = [
    { start: 0,       cut: 1.32,  end: livery,  root: 26, third: 4, melody: [69,73,76,78] },
    { start: livery,  cut: 3.55,  end: formula, root: 35, third: 3, melody: [78,81,73,76] },
    { start: formula, cut: punch, end: gt,      root: 28, third: 4, melody: [71,73,80,78] },
    { start: gt,      cut: truck, end: logo,    root: 25, third: 4, melody: [68,73,78,77] }
];
for (const shot of shots) {
    const { start, cut, end } = shot;
    shot.at = n => {
        // Swing the inner sixteenths, keeping every eighth and camera cut exact.
        const beat = n + .034*sin(2*Math.PI*n)**2;
        return beat < 3 ? start+(cut-start)*beat/3 : cut+(end-cut)*(beat-3)/2;
    };
}
const tau = 2 * Math.PI, { sin, exp, tanh, sqrt, min, max } = Math;
const pitch = note => 440 * 2 ** ((note - 69) / 12);
const clamp = x => max(0, min(1, x));
const ease = x => (x = clamp(x), x * x * (3 - 2 * x));
const gate = (t, duration, attack, release) => ease(t/attack) * ease((duration-t)/release);
const bus = () => [new Float64Array(frames), new Float64Array(frames)];
const drums = bus(), bass = bus(), chords = bus(), lead = bus(), air = bus(), room = bus(), engines = bus();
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
for (const {start,at} of shots) {
    const opening = start === 0;
    const showroom = start === livery;
    kick(start,opening ? .86 : 1.12);
    kick(at(.75),.66);
    kick(at(1.5),.88);
    snare(at(1),opening ? .59 : .91);
    clap(at(1),opening ? .24 : .47);
    snare(at(1.75),.22);
    kick(at(2),1);
    if (showroom) snare(at(2.5),.32);
    kick(at(2.75),.57);
    snare(at(3),start===gt ? .74 : 1.02);
    clap(at(3),.45);
    if (!opening) {
        if (!showroom) kick(at(3),start===gt ? 1.25 : 1.09);
        hat(at(3),.4,.09,.16);
    }
    kick(at(3.5),.74);
    if (start<gt) {
        snare(at(3.25),.27);
        kick(at(4),.84);
        snare(at(4.5),.61);
        if (showroom) snare(at(4.75),.42);
    } else {
        for (let j = 0; j < 4; ++j) snare(at(4+j*.125),.62-j*.09);
    }
    for (let i = 0; i < (start===gt ? 18 : 20); ++i) {
        if (opening && i%2) continue;
        const open = i%4 === 2;
        hat(at(i/4), open ? .28 : i%2 ? .112 : .15,
            open ? .053 : .017, i%2 ? -.52 : .32);
    }
}
kick(logo,1.22);
kick(logo+.844,.46);
snare(logo+.844,.55);
clap(logo+.844,.26);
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
pad(livery,2.35,[47,50,54,57,61,66],.88);
pad(formula,2.18,[47,52,56,59,61,66],1.04);
pad(gt,1.81,[44,49,56,59,61],1.06);
pad(gt,.89,[66],1.32);
pad(gt+.78,1.02,[65],1.46);
pad(logo,1.24,[42,49,54,57,61,68],1.25);
pad(logo+.91,1.27,[44,49,56,59,66],.7);
pad(reveal,1.08,[42,49,54,57,61,68,73],1.45);

function low(at, duration, note, level, glide=0) {
    const f = pitch(note);
    const bend = 2**(glide/12)-1;
    voice(bass, at, duration, 0, t => {
        const cycles = f*(t + .0007*(1-exp(-55*t)) + bend*(1-exp(-33*t))/33);
        const p = tau*cycles;
        const core = .41*sin(p) + .26*sin(2*p) + .12*sin(3*p);
        const growl = wave(cycles*2 + .08*sin(p)) * (.061 + .16*exp(-19*t));
        const pluck = wave(cycles*4+.16*sin(2*p))*.235*exp(-44*t);
        return level * tanh(core+growl+pluck) * gate(t,duration,.003,min(.052,duration*.29)) * (.78+.22*exp(-6*t));
    });
}
// The bass answers the kick with octave pops, fifths and pickups into the
// next chord. In the livery shot a quick ascending fill hands off to Formula.
for (const [i,{at,start,root,third}] of shots.entries()) {
    const next = shots[i+1]?.root ?? 30;
    const seventh = start===0 || start===formula ? 11 : 10;
    const line = [
        [0,.48,0,1.02,-2], [.5,.2,12,.65], [.75,.37,0,.87], [1.25,.18,7,.66],
        [1.5,.46,third,.86,-2], [2,.68,0,1.02], [2.75,.22,12,.7],
        [3,.21,7,.8], [3.25,.19,seventh,.64], [3.5,.46,12,.84,-3],
        [4,.42,0,.98], [4.5,.2,next-root-2,.66], [4.75,.21,next-root-1,.72]
    ];
    if (start===livery) line.splice(10,3,[4,.21,7,.82],[4.25,.2,third,.73],
        [4.5,.2,0,.81],[4.75,.22,-5,.9]);
    for (const [t,d,n,v,glide] of line) {
        if (at(t)<logo-.23) low(at(t),at(t+d)-at(t),root+n,v,glide);
    }
}
low(logo,.41,30,.97);
low(logo+.422,.4,30,.43);
low(logo+.844,.32,30,.49);
low(reveal,.91,30,1.05);

// Short muted electric keys played just behind the hats. Pan the replies
// across the livery turntable, then leave some space for the engines.
function chop(at, notes, pan, level, length) {
    for (const [j,n] of notes.entries()) {
        const f = pitch(n), pickup = band(360,5200);
        voice(chords,at+.003*j,length,pan,t => {
            const phase = f*(t+.00046*(1-exp(-125*t)));
            const pick = .18*noise()*exp(-147*t);
            const strings = wave(phase)+.58*wave(phase*1.005+.12)+.26*wave(phase*2);
            const dry = tanh(.87*strings+pick);
            return level*.124*pickup(dry)*gate(t,length,.001,.027)*(.31+.69*exp(-19*t));
        });
    }
}
const voicings = [[54,61,64,69],[54,57,61,66],[56,59,61,66],[53,59,61,68]];
for (const [i,{at,start}] of shots.entries()) {
    const active = start===livery;
    for (const [n,len,level,side] of [[.5,.117,.86,-1],[1.25,.079,.77,1],[1.75,.083,.9,-1],
                                      [2.5,.153,1,1],[3.25,.079,.7,-1],[3.75,.097,.94,1],[4.5,.113,.84,-1]]) {
        if (at(n)>logo-.22) continue;
        chop(at(n)+.011,voicings[i],side*.49,level*(active ? 1.53 : i===0 ? .7 : .89),len);
    }
}

// Glassy FM pluck supported by a warm octave below. The 3+3+2 motif
// climbs through Dmaj9, Bm9, E6/9 and C#7 before landing on F#.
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
for (const {start,at,melody} of shots) {
    if (start===livery) {
        hook(at(0),78,.29,1.05);
        hook(at(.75),81,.19,.91);
        hook(at(1.5),78,.21,.88);
        hook(at(2),73,.37,.99);
        hook(at(3),76,.19,.82);
        hook(at(3.5),73,.18,.81);
        hook(at(4),71,.31,1.03);
        continue;
    }
    hook(start,melody[0],at(.75)-start,.86);
    hook(at(.75),melody[1],at(1.45)-at(.75),.88);
    hook(at(1.5),melody[2],at(1.99)-at(1.5),.86);
    hook(at(2),melody[3],at(3.33)-at(2),1.04);
    hook(at(3.5),melody[1],at(3.95)-at(3.5),.64);
    hook(at(4),start===gt ? 80 : melody[2],at(4.54)-at(4),.83);
}
hook(logo,78,1.14,1.16);
hook(logo,73,1.04,.64);
hook(reveal-1.125,68,.29,.58);
hook(reveal-.7875,73,.28,.66);
hook(reveal-.45,77,.36,.83);
hook(reveal,78,.97,1.16);
hook(reveal,66,.96,.78);

// Wide noise swells and a rising, harmonically locked turbine lead into the logo hit.
for (const side of [-.82,.82]) {
    const sweep = band(1100,7200);
    for (const [at,duration,level] of [[0,.87,.11],[livery,.69,.15],[formula,.82,.12],[gt,.74,.13],[truck,.55,.13],[logo,1.4,.16],[reveal,.99,.14]]) {
        voice(air,at,duration,side,t =>
            level*sweep(noise())*gate(t,duration,.007,.13)*exp(-4*t/duration));
    }
    for (const [at,duration,level] of [[1.14,1.06,.15],[formula-.72,.72,.15],[gt-.55,.55,.12],[gt+.14,1.58,.15],[logo-.16,.16,.15],[reveal-1.13,1.13,.19]]) {
        voice(air,at,duration,side,t => level*sweep(noise())*(t/duration)**2*gate(t,duration,.1,.036));
    }
    let cycles = 0;
    voice(air,formula+.07,3.57,side,t => {
        const x = t/3.57;
        cycles += pitch(37+24*x*x+.06*side)/hz;
        return (.026*wave(cycles)+.019*wave(cycles*2+.06*sin(cycles*1.1)))
            * gate(t,3.57,1.8,.095) * (1+.14*sin(tau*(5*t+1.1*t*t)));
    });
}
for (const hit of [logo,reveal])
    voice(drums,hit,1.04,0,t => .39*sin(tau*(35*t+.87*(1-exp(-40*t))))*exp(-4.2*t)*gate(t,1.04,.002,.1));

// Stereo drive-bys. Track each bank's exhaust pulse train through a gear change,
// then shift pitch and pan together as the source crosses the camera plane.
const passLevel = new Float64Array(frames);
function pass(start, closest, end, cylinders, rpm, redline, speed, distance, direction, level) {
    const diesel = cylinders === 6;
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
pass(formula-.08,punch,gt+.04,8,8000,11750,68,9,-.81,.255);
pass(gt-.09,gt+.42,truck+.08,8,4050,7160,44,8,.6,.198);
pass(gt+.19,truck-.25,truck+.13,8,3700,6730,49,6,-.69,.13);
pass(truck-.23,truck+.31,logo-.054,6,1690,2940,41,7,.81,.39);

// A short impact marks each camera cut, with a deeper descending hit under the truck.
for (const at of [livery,formula,punch,gt,truck,logo]) {
    const diesel = at===truck;
    const clack = band(590,5300);
    const length = diesel ? .56 : .33;
    voice(drums,at,length,0,t => {
        const fall = (diesel ? 33 : 68)*t+1.6*(1-exp(-30*t));
        const body = tanh(1.7*sin(tau*fall)+.55*wave(2*fall));
        return gate(t,length,.001,.079)*(.46*clack(noise())*exp(-71*t)
            + (diesel ? .31 : .14)*body*exp(-3*t/length));
    });
}

// Crescendo into the menu. A low pedal and staggered string-like unison
// voices open from a dark C# dominant to a bright F# minor resolution.
for (const [j,note] of [25,37,44,49,56,61,65,68,73].entries()) {
    const at = logo+.68 + .052*j;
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

// The new race sits between the original build and its resolution. Render
// both separately so the existing score, echo tails and mastering stay intact.
function battle() {
    for (const pair of [drums,bass,chords,lead,air,room,engines])
        for (const channel of pair) channel.fill(0);
    passLevel.fill(0);
    duck.fill(1);
    seed = 0x43555242;

    const overhead = 10.39-logo, brake = 11.195-logo;
    const tele = 12.00-logo, trackside = 13.54-logo;
    const wetGT = 14.72-logo, splash = 15.92-logo, slide = 17.12-logo, impact = contact-logo;
    // Accelerate the same syncopated 3+3+2 motif. Shorten the trackside
    // phrase by one eighth to put the pass and collision on musical accents.
    const cues = [[0,overhead],[2,brake],[4,tele],[8,trackside],[10,14.22-logo],[11.5,wetGT],
        [14.5,splash],[17.5,slide],[22.5,impact],[25.5,extension]];
    function at(beat) {
        const swung = beat + .028*sin(tau*beat)**2;
        for (let j = 1; j < cues.length; ++j) {
            const [b,t] = cues[j], [prev,start] = cues[j-1];
            if (swung <= b) return start+(t-start)*(swung-prev)/(b-prev);
        }
        return extension;
    }
    // Five pulses on the drawing board. Answer the second selection with
    // a pair of dry key clicks and open the filter as the radius increases.
    pad(0,overhead+.08,[42,49,54,57,61,68],.92);
    for (const [j,n] of [30,37,42,37,35].entries()) {
        const t = j*.4;
        if (j%2) snare(t,.66); else kick(t,.94);
        low(t,.33,n,.83);
        hat(t+.2,.19,.044,j%2 ? -.38 : .4);
        chop(t+.195,[54,57,61,68],j%2 ? .48 : -.42,.84,.12);
    }
    for (const [t,n] of [[0,78],[.56,81],[.8,76],[1.2,73],[1.6,76],[1.8,78]])
        hook(t,n,.21,.9);
    for (const [t,p] of [[.56,-.31],[.631,.28],[1.49,.14]]) {
        const click=band(650,7400);
        voice(air,t,.082,p,x=>gate(x,.082,.0005,.017)*exp(-66*x)*
            (.36*click(noise())+.12*sin(tau*1560*x)+.07*sin(tau*2340*x)));
    }
    const phrases = [
        [0,4,30,[49,54,57,61,64,68],[78,73,76,81]],
        [4,4,26,[50,54,57,61,64,69],[78,81,85,83]],
        [8,3.5,35,[47,50,54,57,61,66],[83,81,78]],
        [11.5,3,26,[50,54,57,61,64,69],[81,78,76,73]],
        [14.5,3,28,[47,52,56,59,61,66],[76,80,83,81]]
    ];
    for (const [start,beats,root,notes,melody] of phrases) {
        const pos = n => at(start+n);
        const drive = min(1.19,.83+.055*start);
        pad(pos(0),pos(beats)-pos(0)+.1,notes,drive);
        for (const [n,v] of [[0,1.08],[.75,.71],[1.5,.87],[2,1.06],[2.75,.64],[3.5,.78]])
            if (n<beats) kick(pos(n),v);
        for (const n of [1,3]) {
            if(n>=beats) continue;
            snare(pos(n),drive*.94);
            clap(pos(n),.38);
        }
        snare(pos(1.75),.26);
        for (let j = 0; j < 4*beats; ++j) {
            const open = j%4===2;
            hat(pos(j/4), drive*(open ? .31 : j%2 ? .11 : .165), open ? .052 : .015, j%2 ? -.52 : .32);
        }
        for (const [n,d,interval,v] of [[0,.46,0,.98],[.5,.18,12,.72],[.75,.39,0,.84],[1.25,.18,7,.64],
            [1.5,.43,root===26 || root===28 ? 4 : 3,.9],[2,.62,0,1],[2.75,.2,12,.84],[3,.22,7,.76],[3.25,.19,12,.75],
            [3.5,.24,7,.81],[3.75,.22,5,.78]]) {
            if (n<beats) low(pos(n),pos(n+d)-pos(n),root+interval,v,n===0 ? -3 : 0);
        }
        for (const [n,p] of [[.5,-.51],[1.25,.58],[1.75,-.53],[2.5,.49],[3.25,.51],[3.75,-.55]])
            if (n<beats) chop(pos(n)+.007,notes.slice(1,5),p,drive,.1);
        for (const [j,n] of [0,.75,1.5,2].entries())
            if (j<melody.length) hook(pos(n),melody[j],j===3 ? .39 : .21,drive*.88);
    }

    // Suspend the root under the lockup. The C#7 flat ninth hangs in the
    // air after the impact, with a final sixteenth-note pickup to F# minor.
    pad(slide,extension-slide,[49,53,56,59,61,68,74],1.22);
    kick(slide,1.05);
    low(slide,.76,25,1.04,-3);
    low(at(19.5),.39,32,.81,-1);
    low(at(20.5),.68,25,.89,-5);
    kick(at(19.5),.88);
    kick(at(20.5),.94);
    for (let j = 0; j < 8; ++j) {
        const t = at(20.5+j*.25);
        hat(t,.16+.026*j,j===7 ? .049 : .016,j%2 ? -.61 : .58);
        if (j>=4) snare(t,.23+.05*(j-4));
    }
    for (const [j,n] of [73,77,80,83,86].entries()) hook(at(17.5+j*.75),n,.21,.74);
    low(impact,.78,25,.89,7);
    for (let j = 0; j < 6; ++j) {
        snare(at(23.5+j*.25),.25+.086*j);
        hat(at(23.5+j*.25),.18+.025*j,.021,j%2 ? .53 : -.5);
    }
    for (const p of [-.84,.84]) {
        const wash = band(760,6800);
        voice(air,0,extension,p,t => {
            const swell = .095*exp(-5*t)+.104*gate(t-overhead+.68,.83,.66,.17)
                + .112*gate(t-tele+.35,.65,.34,.31)
                + .12*gate(t-trackside+.55,.85,.53,.32) + .13*gate(t-slide,impact-slide,1.82,.08)
                + .24*gate(t-impact,.91,.85,.06);
            return wash(noise())*swell*ease(t/.004);
        });
        for (const n of [37,44,53,59,68,73,77]) {
            const f = pitch(n+.075*p), offset = noise();
            let tone = 0;
            voice(air,impact,.91,p,t => {
                tone += (.014+.39*t*t)*(wave(f*t+offset+.024*sin(tau*4.8*t))-tone);
                return tone*t*t*(n<45 ? .133 : .077)*ease((.91-t)/.048);
            });
        }
    }

    // Let the Doppler shift cross the camera on the first beat of the
    // trackside phrase without retiming the strings or the following cut.
    pass(overhead,overhead+.66,tele+.08,8,7700,11600,65,57,.58,.076);
    pass(overhead+.01,overhead+1.12,tele+.06,8,8200,11900,71,62,.51,.069);
    pass(tele-.12,tele+.89,trackside+.11,8,8150,11900,69,32,.43,.127);
    pass(tele-.06,tele+1.14,trackside+.14,8,7820,11750,68,38,.51,.091);
    pass(trackside-.13,flyby-logo,wetGT+.048,8,8100,12000,74,6,.94,.46);

    // Lower-revving GT on the wet kerb. Two axles meet the same ridge
    // 2.79 m apart at 34 m/s. Water fans out after the leading wheel.
    const kerbSpeed = 34, wheelbase = 2.79;
    pass(wetGT-.08,splash+.09,slide+.06,8,4060,7390,kerbSpeed,14,.86,.321);
    for (const p of [-.73,.73]) {
        const mist=band(1860,10100), spray=band(300,5700), wash=band(92,1180);
        voice(engines,tele,slide-tele,p,t=>.065*mist(noise())*gate(t,slide-tele,.37,.31));
        voice(engines,splash-.036+p*.013,.91,p,t=>
            gate(t,.91,.033,.23)*(.43*spray(noise())*exp(-4.8*t)+.44*wash(noise())*exp(-7*t)));
    }
    for (const axle of [0,wheelbase/kerbSpeed]) {
        const ridges=band(85,780);
        voice(engines,splash-.12+axle,.293,.12,t=>{
            const hit=exp(-6*((t*kerbSpeed/.78)%1));
            return gate(t,.293,.042,.076)*hit*(.36*sin(tau*108*t)+.67*ridges(noise()));
        });
    }

    // The wheel camera picks up pad friction and two downshift blips.
    // Use independent noise so the pass and crash retain the same texture.
    const saveSeed = seed;
    const rotor = band(580,3750), padFriction = band(1200,6500);
    let crank = 0;
    voice(engines,at(2),tele-at(2),.24,t => {
        const blip = (delay) => gate(t-delay,.17,.025,.14);
        const load = blip(.095) + .89*blip(.45);
        crank += (151-71*t+46*load)/hz;
        const exhaust = tanh(1.7*sin(tau*crank)+.73*sin(2*tau*crank)+.34*sin(4*tau*crank));
        const grit = rotor(noise())*(.17+.045*sin(tau*(31*t-6*t*t)))+.052*padFriction(noise());
        return gate(t,tele-at(2),.052,.128)*(grit+(.053+.15*load)*exhaust);
    });
    seed = saveSeed;

    // Scrub rises in two uneven harmonics, then breaks off at contact.
    for (const p of [-.38,.47]) {
        const grit = band(610,4700);
        let phase = noise();
        voice(engines,slide,impact-slide,p,t => {
            const u = t/(impact-slide);
            phase += (974+94*p+136*sin(4.5*t)+27*sin(63*t)+8*noise())/hz;
            const groan = sin(tau*phase+.54*sin(tau*phase*.5))+.31*sin(tau*phase*2.013);
            return (.073*groan+.31*grit(noise()))*(.62+.38*u)*gate(t,impact-slide,.235,.014);
        });
    }

    // Three time scales of contact: metal snap, crushing panels, scattered chips.
    const crack = band(950,9200), crunch = band(92,1930);
    voice(drums,impact,.68,0,t => {
        const boom = sin(tau*(38*t+1.87*(1-exp(-42*t))));
        return gate(t,.68,.0005,.08)*(1.08*crack(noise())*exp(-33*t)
            + 1.31*crunch(noise())*exp(-9*t)+.79*boom*exp(-6*t));
    });
    for (const [delay,f,p] of [[0,164,-.34],[.027,328,.54],[.088,203,.27],[.155,480,-.63]]) {
        const grate = band(280,4900);
        voice(air,impact+delay,.43,p,t => {
            const phase = tau*f*(t+.004*(1-exp(-37*t)));
            return gate(t,.43,.0006,.07)*(.67*grate(noise())*exp(-29*t)
                + .129*(sin(phase)+.46*sin(2.37*phase))*exp(-13*t));
        });
    }
    for (let j=0; j<32; ++j) {
        const f = 2800+1400*noise(), tick = band(2300,10800);
        const delay = .04+.57*((j+.5+.44*noise())/32)**1.35;
        voice(air,impact+delay,.08,.91*noise(),t =>
            (.39*tick(noise())+.073*sin(tau*f*t))*exp(-55*t-2*delay)*gate(t,.08,.00038,.021));
    }

    // A distant strike reaches the microphones after the flash. The
    // deeper, later reflections drift across the track below the engines.
    for (const [delay,pan,gain] of [[.24,-.24,1],[.39,.42,.78],[.57,-.49,.62]]) {
        const low = band(29,128), cloud = band(45,305), air = band(116,740);
        voice(engines,lightning-logo+delay,1.08,pan,t => {
            const roll = low(noise())*5.15 + cloud(noise())*1.14;
            const ridge = .71+.22*sin(tau*5.7*t)+.14*sin(tau*13.4*t);
            return gain*gate(t,1.08,.024,.37)*(roll*ridge*exp(-1.85*t)+air(noise())*.61*exp(-12*t));
        });
    }
    // A brief reflected exhaust pulse as the leader clears the green lights.
    for (const p of [-.54,.76]) {
        const reflection=band(190,2350);
        const source=Math.round((gantry-logo-.084)*hz);
        voice(air,gantry-logo-.049+p*.006,.19,p,t =>
            gate(t,.19,.05,.14)*1.54*reflection(engines[1][source+Math.round(t*hz)]));
    }
}

const db = x => (20*Math.log10(x)).toFixed(2);
const rms = data => sqrt(data.reduce((s,x) => s+x*x,0)/data.length);
// Dotted-eighth stereo echo and a four-delay feedback reverb. The bass stays dry.
function masterScore(count,inserted) {
    const echo = bus(), delay = .3*hz;
    for (let ch = 0; ch < 2; ++ch) {
        for (let i = delay; i < count; ++i)
            echo[ch][i] = .21*lead[ch][i-delay] + .29*echo[ch][i-delay];
    }
    const tanks = [1423,1637,1823,2017].map(n => new Float64Array(n));
    const wet = [0,0,0,0];
    for (let i = 0; i < count; ++i) {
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

    const mix = new Float64Array(count*2);
    for (let ch = 0; ch < 2; ++ch) {
        let dc = 0, filtered = 0;
        for (let i = 0; i < count; ++i) {
            const t = i/hz;
            const pulse = duck[i];
            const collision = inserted ? gate(t-(contact-logo-.036),.68,.03,.26) : 0;
            const rhythm = drums[ch][i]*(.36+.7*collision) + bass[ch][i]*pulse*.49;
            const theme = chords[ch][i]*(.09+.13*pulse) + lead[ch][i]*(.08+.04*pulse)
                + air[ch][i]*(.59+.42*collision) + room[ch][i]*.18;
            const dry = rhythm + theme*(1-.23*passLevel[i]) + engines[ch][i]*(.74+.26*pulse);
            const opening = inserted ? 1 : ease(t/livery);
            filtered += (.093+.907*opening**2)*(dry-filtered);
            dc += .00235*(filtered-dc);
            const breath = inserted ? 1-.73*ease((t-extension+.18)/.12) : 1-.77*ease((t-logo+.19)/.08)*(1-ease((t-logo+.031)/.031));
            mix[2*i+ch] = (filtered-dc) * (.73+.27*opening) * breath * (inserted ? gate(t,extension,.001,.018) : ease((originalDuration-t)/.67));
        }
    }
    const gain = (inserted ? .136 : .111)/rms(mix);
    let peak = 0;
    for (let i = 0; i < mix.length; ++i) {
        mix[i] = tanh(mix[i]*gain);
        peak = max(peak,Math.abs(mix[i]));
    }
    const master = min(1.14, .85/peak);
    return mix.map(x => master*x);
}

const original = masterScore(hz*originalDuration,false);
battle();
const middle = masterScore(hz*extension,true);
const cut = Math.round(logo*hz)*2;
// Continue the low-level reverb across each edit to avoid a waveform step.
for (let ch = 0; ch < 2; ++ch) {
    for (let j = 0; j < 240; ++j) {
        const gain = 1-ease(j/240);
        middle[2*j+ch] += original[cut-2+ch]*gain;
        middle[middle.length-2-2*j+ch] += original[cut+ch]*gain;
    }
}
const mix = new Float64Array(2*hz*seconds);
mix.set(original.subarray(0,cut));
mix.set(middle,cut);
mix.set(original.subarray(cut),cut+middle.length);
const strings = orchestra(seconds);
// Fixed calibration from the original 17.5 s score. Extra bars must not
// change the orchestral balance of the opening shots.
const orchestralGain = .08553141737202286;
// The studio ident's last chord overlaps the first bows. The orchestra
// steps back for fly-bys, retaining the hall tail across picture edits.
for (let channel=0; channel<2; ++channel) {
    let dc=0, smooth=0;
    const balance=channel ? .96 : 1.04; // compensate for the low strings on the right
    for (let i=channel; i<mix.length; i+=2) {
        const time = i/(2*hz);
        const airSpace = 1-.19*gate(time-5.31,2.95,.45,.28)
            -.4*gate(time-flyby+.31,.85,.27,.39)-.34*gate(time-15.45,1.17,.41,.39)
            -.34*gate(time-17.12,2.24,.51,.26)-.13*ease((time-21.96)/.12);
        const dry = strings[i]*orchestralGain*airSpace*balance;
        dc += .0031*(dry-dc);
        smooth += .59*(dry-dc-smooth);
        // Bring in the electronic rhythm under the bowed melody. Draw
        // breath just before contact and between the last three strokes.
        const pulse = .19+.81*ease(time/formula);
        const build = .36 + .23*ease(time/livery) + .17*ease((time-livery)/4.3)
            + .12*ease((time-gt)/4.65) + .18*ease((time-17.12)/2.87);
        const breath = 1-.52*gate(time-contact+.142,.142,.094,.009)
            -.34*gate(time-19.85,.14,.08,.01)-.36*gate(time-20.65,.184,.119,.012)
            -.61*gate(time-21.91,.19,.106,.014);
        // Leave the downbeat at the reveal intact, then make room for the
        // player's actual arrangement as the strings decay over the menu.
        const handoff = 1 - .65*ease((time-22.16)/.89);
        mix[i] = .89*tanh(1.13*build*breath*(smooth+pulse*mix[i]))*handoff*gate(time,seconds,.43,.34);
    }
}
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
