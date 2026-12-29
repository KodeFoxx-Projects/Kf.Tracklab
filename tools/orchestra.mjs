// Versilian Studios Chamber Orchestra, Community Edition (CC0).
// The source samples belong in .tools, never in the exported game.
// Keep Git blob IDs to check the original file bytes even on repeat builds.
import { createHash } from 'node:crypto';
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { execFile } from 'node:child_process';
import { promisify } from 'node:util';
const revision = '440300901dfe9275fd84e0b7763af1f8443ae62e';
const cache = new URL('../.tools/orchestra/', import.meta.url);
const samples = {
    solo64: ['Strings/Solo Violin/Arco Vib/LLVln_ArcoVib_E4_p.wav', '99279ebc21258ab48aae6eb63d1eb7538f28d306'],
    solo69: ['Strings/Solo Violin/Arco Vib/LLVln_ArcoVib_A4_p.wav', 'e8667671328e1cfcd769a7624c26fac133ad7b0f'],
    solo72: ['Strings/Solo Violin/Arco Vib/LLVln_ArcoVib_C5_p.wav', '71f0671d77cf8b79ce1a18ba20d9661e24f086fc'],
    solo76: ['Strings/Solo Violin/Arco Vib/LLVln_ArcoVib_E5_p.wav', '670865e19772aceab538850ea7a0d1a86024d955'],
    solo81: ['Strings/Solo Violin/Arco Vib/LLVln_ArcoVib_A5_p.wav', '5eb8185d8ca9b3f34110654c2779e587de513921'],
    violin62: ['Strings/Violin Section/susVib/VlnEns_susVib_D3_v2.wav', '31143ae1a31ddd57baa38b3e79a4415b108a0007'],
    violin66: ['Strings/Violin Section/susVib/VlnEns_susVib_F#3_v2.wav', '33a19df9d89a5dbb174b9f72e6ae79a07327b2b6'],
    violin69: ['Strings/Violin Section/susVib/VlnEns_susVib_A3_v2.wav', '401653718e521b65712da594a53d22184f4a207a'],
    violin72: ['Strings/Violin Section/susVib/VlnEns_susVib_C4_v2.wav', '1c8e05059b270f870342a03e19b93882d6dd1e1b'],
    violin76: ['Strings/Violin Section/susVib/VlnEns_susVib_E4_v2.wav', '2c33cc296b9b3654fd08fc9e9887042eabee738d'],
    violin79: ['Strings/Violin Section/susVib/VlnEns_susVib_G4_v2.wav', 'c36674326c6d0b6ae8bf5d20b52b6ddd005719bb'],
    violin83: ['Strings/Violin Section/susVib/VlnEns_susVib_B4_v2.wav', '598c11bd6fb25e33c599836428e03336ad5a5031'],
    violin86: ['Strings/Violin Section/susVib/VlnEns_susVib_D5_v2.wav', '804a72a49c07eed754e377b354f8e54a4805476d'],
    tremolo69: ['Strings/Violin Section/Trem/VlnEns_Trem_A3_v2.wav', '66d1023bfd02f10777084846c854141139e7db6d'],
    tremolo76: ['Strings/Violin Section/Trem/VlnEns_Trem_E4_v2.wav', 'd5c2c00f2317e4bab5b30052f0e0090371ffae93'],
    tremolo83: ['Strings/Violin Section/Trem/VlnEns_Trem_B4_v2.wav', '2ef3f2574e116829c9a76ddfb8969a63971052f0'],
    viola55: ['Strings/Viola Section/susvib/ViolaEns_susvib_G2_v2_1.wav', 'e8b4cc651229723bc4dcb781d715d6b995b5589d'],
    viola59: ['Strings/Viola Section/susvib/ViolaEns_susvib_B2_v2_1.wav', '0f7bee6ccadc6e25a101cbd7be1c27ac6e896ea4'],
    viola62: ['Strings/Viola Section/susvib/ViolaEns_susvib_D3_v2_1.wav', '2f6d74aa54f4f23889de311ff85d9f704fb600b9'],
    viola65: ['Strings/Viola Section/susvib/ViolaEns_susvib_F3_v2_1.wav', 'e6b387021b4b98c926d737b2d451037aad087d0e'],
    viola69: ['Strings/Viola Section/susvib/ViolaEns_susvib_A3_v2_1.wav', 'b479361fe3bed076db011092b8d48bca54daf83f'],
    cello36: ['Strings/Cello Section/susvib/susvib_C1_v3_1.wav', 'd3820a6d57daf9a202a000bff0fa082a3f77acf6'],
    cello40: ['Strings/Cello Section/susvib/susvib_E1_v3_1.wav', '666f0d1ba1a76133c12c9859222c1c7094b613cf'],
    cello43: ['Strings/Cello Section/susvib/susvib_G1_v3_1.wav', '35971538059e18b8f38cdc556630967777a0a0d5'],
    cello47: ['Strings/Cello Section/susvib/susvib_B1_v3_1.wav', '56c81412c60a2b04b8556dfa26a7e0127357c5cb'],
    cello50: ['Strings/Cello Section/susvib/susvib_D2_v3_1.wav', 'fdb46242bb68876ad275b9b8ed10c4b8508b9292'],
    cello53: ['Strings/Cello Section/susvib/susvib_F2_v3_1.wav', 'a384e84a342ab9be12ca55b92c845a3c351b75bf'],
    cello57: ['Strings/Cello Section/susvib/susvib_A2_v3_1.wav', 'ad696c6ad3cbacb37b6d9cf4f26da4a54521e7ce'],
    bass30: ['Strings/Solo Contrabass/SusNV/BKCtbss_SusNV_F#0_v3_rr1.wav', '51a849123c202178bccee68191009a1a862cd3e1'],
    bass34: ['Strings/Solo Contrabass/SusNV/BKCtbss_SusNV_A#0_v3_rr1.wav', '938d98f61c6df3573658c7b1ebfaddc3643b29ee'],
    bass38: ['Strings/Solo Contrabass/SusNV/BKCtbss_SusNV_D1_v3_rr1.wav', '249f36163d2073c10a9085072324ac90c427641d'],
    bass40: ['Strings/Solo Contrabass/SusNV/BKCtbss_SusNV_E1_v3_rr1.wav', 'bfb7197f57602935e10486ad753a4bc20220bb2e'],
    vlnShot62_1: ['Strings/Violin Section/Spic/VlnEns_Spic_D3_v2_rr1.wav', '4894f893f93143180d5234212d0440110dac0b8f'],
    vlnShot62_2: ['Strings/Violin Section/Spic/VlnEns_Spic_D3_v2_rr2.wav', 'ec4376833eaffafb05c1895ed2f31b0f22552f57'],
    vlnShot69_1: ['Strings/Violin Section/Spic/VlnEns_Spic_A3_v2_rr1.wav', 'fb4ac5e085c3d9e4a0623247a74004cbd8881f9b'],
    vlnShot69_2: ['Strings/Violin Section/Spic/VlnEns_Spic_A3_v2_rr2.wav', 'c93c24bab8ebc7573a91f8763a665876f81febe0'],
    vlnShot72_1: ['Strings/Violin Section/Spic/VlnEns_Spic_C4_v2_rr1.wav', 'ae3b8629fbbdb12ca1c6627ecdc5c0228ecb9ed0'],
    vlnShot72_2: ['Strings/Violin Section/Spic/VlnEns_Spic_C4_v2_rr2.wav', '8ce6ba371c35d70704829e8923a0aab4621b1aa1'],
    vlnShot76_1: ['Strings/Violin Section/Spic/VlnEns_Spic_E4_v2_rr1.wav', 'f95512f43f61703daa2c436071627ef6b7bb6a9d'],
    vlnShot76_2: ['Strings/Violin Section/Spic/VlnEns_Spic_E4_v2_rr2.wav', 'c9b02904df2283cf50b765e9b16c6ccfb4c78042'],
    vcShot40_1: ['Strings/Cello Section/spic/spic_E1_v2_RR1.wav', '9d40bd22e27a51218e404019a2b5920529cb2015'],
    vcShot40_2: ['Strings/Cello Section/spic/spic_E1_v2_RR2.wav', 'aa826bae797c1c9b5a4191859fd65321c93949c0'],
    vcShot47_1: ['Strings/Cello Section/spic/spic_B1_v2_RR1.wav', '7ea6d7230a2c6c29cd6750c9ff3357edb6621ee5'],
    vcShot47_2: ['Strings/Cello Section/spic/spic_B1_v2_RR2.wav', '3e68292dfe615f66e42cb2da40486beec4675e80'],
    vcShot50_1: ['Strings/Cello Section/spic/spic_D2_v2_RR1.wav', 'feaa6ecee38e4b5dd478aaf88c2cb1264cc45c4c'],
    vcShot50_2: ['Strings/Cello Section/spic/spic_D2_v2_RR2.wav', '7566f8e267570edcdcf2e1b8069b4e30baaef610'],
    vcShot53_1: ['Strings/Cello Section/spic/spic_F2_v2_RR1.wav', '3c0258c27207d83e8f932c732c74534b077e3c08'],
    vcShot53_2: ['Strings/Cello Section/spic/spic_F2_v2_RR2.wav', 'a383e1f075923e4452286f07b4c1a2aae7b9a0b7'],
    vcShot57_1: ['Strings/Cello Section/spic/spic_A2_v2_RR1.wav', '6023bf05728d62289c152b3deb52f0e194dbf146'],
    vcShot57_2: ['Strings/Cello Section/spic/spic_A2_v2_RR2.wav', '6cf453f636aec69acaf3a67540560a6fb1b3a0c3'],
    boom: ['Percussion/BDrumNewhit_v6_rr1_Sum.wav', '0bd3b2ebbebffcd253eb9b061b24677278d0b34a'],
    boom2: ['Percussion/BDrumNewhit_v5_rr2_Sum.wav', 'cb6a7fc6201c4466ab5ea2a0bc62359a04d2ca37'],
    snare: ['Percussion/Snare2-HitSN_v7_rr1_Sum.wav', '2d1c3921045d4c2d6148a9a16e764e2bfdfc6cd7'],
    snare2: ['Percussion/Snare2-HitSN_v7_rr2_Sum.wav', '87d4aee035e4ac29ebca2787048594c059509962'],
    ghost: ['Percussion/Snare2-HitSN_v3_rr1_Sum.wav', '42b9e96ed8cc11399b12fffa7977c8e41e9c586a'],
    tom: ['Percussion/Snare2-HitNS_v6_rr1_Sum.wav', 'e4755499367a76fbe9420eb31bb340f4f2de96e0'],
    low: ['Percussion/Timpani/Timpani2_Hit_v3_rr1_Sum.wav', '23f38123671e904b64b45c694deec814daff98ce'],
    high: ['Percussion/Timpani/Timpani4_Hit_v3_rr1_Sum.wav', '198b2582307137805b0fccef4e7eb71a4398e953'],
    crash: ['Percussion/cymbal-crash1_mf_rr1.wav', '32bdfa92238d510fcd2cbe0f390e3540060146a1'],
    swell: ['Percussion/susCymb1-cresc-Short_v1.wav', '02778411d215601a2de99ac1a7210cc9a5eb32e6'],
};

function verify(key, bytes) {
    const hash = createHash('sha1').update('blob ' + bytes.length + '\0').update(bytes).digest('hex');
    if (hash !== samples[key][1]) throw new Error('Sample mismatch: ' + key);
    return bytes;
}

async function download() {
    mkdirSync(cache, { recursive: true });
    const files = Object.keys(samples);
    async function worker() {
        while (files.length) {
            const key = files.shift(), local = new URL(key + '.wav', cache);
            if (existsSync(local)) {
                verify(key, readFileSync(local));
                continue;
            }
            const path = samples[key][0].split('/').map(encodeURIComponent).join('/');
            const url = 'https://raw.githubusercontent.com/sgossner/VSCO-2-CE/' + revision + '/' + path;
            const {stdout} = await promisify(execFile)('curl', ['-fsSL', '--retry', '3', url],
                {encoding:'buffer', maxBuffer:16*1024*1024});
            writeFileSync(local, verify(key, stdout));
        }
    }
    await Promise.all(Array.from({length: 5}, worker));
    console.log('Verified ' + Object.keys(samples).length + ' orchestral recordings.');
}

if (process.argv.includes('--download')) await download();

// WAV files include varying metadata and are a mix of 16- and 24-bit PCM.
function recording(key) {
    const file = new URL(key + '.wav', cache);
    if (!existsSync(file)) throw new Error('Run node tools/orchestra.mjs --download first.');
    const data = verify(key, readFileSync(file));
    let rate, width, channels, start, size;
    for (let i=12; i+8<=data.length;) {
        const name = data.toString('ascii',i,i+4), length = data.readUInt32LE(i+4);
        i += 8;
        if (name==='fmt ') {
            if (data.readUInt16LE(i)!==1) throw new Error('Expected PCM for ' + key);
            channels = data.readUInt16LE(i+2);
            rate = data.readUInt32LE(i+4);
            width = data.readUInt16LE(i+14)/8;
        } else if (name==='data') {
            start = i;
            size = length;
        }
        i += length+(length&1);
    }
    const count = Math.min(Math.floor(size/(width*channels)), rate*7);
    const pcm = new Float32Array(count*2);
    const scale = 2 ** (1-8*width);
    for (let i=0; i<count; ++i) {
        const offset = start+i*width*channels;
        pcm[i*2] = data.readIntLE(offset,width)*scale;
        pcm[i*2+1] = data.readIntLE(offset+(channels-1)*width,width)*scale;
    }
    return {rate,pcm,count};
}

// A stage and a diffuse hall. Short reflections cross the stage before
// the damped, decorrelated reverb builds, leaving the drum attacks clear.
function stage(dry) {
    const wet = new Float64Array(dry.length);
    const lines = [1933,2251,2699,2843,3319,3607,3911,4217].map(n=>new Float64Array(n));
    const lp = new Float64Array(lines.length);
    const send = lines.map(x=>Math.exp(-6.91*x.length/(48000*1.72)));
    for (let i=0; i<dry.length; i+=2) {
        const left = dry[i]+.16*(dry[i-2235]??0)+.088*(dry[i-4266]??0);
        const right = dry[i+1]+.16*(dry[i-1950]??0)+.088*(dry[i-3909]??0);
        let sum = 0;
        for (let j=0; j<lines.length; ++j) {
            const line=lines[j];
            lp[j] += .49*(line[(i/2)%line.length]-lp[j]);
            sum += lp[j];
        }
        for (let j=0; j<lines.length; ++j) {
            const line=lines[j];
            line[(i/2)%line.length] = (j%2 ? right : left) + send[j]*(lp[j]-.25*sum);
        }
        wet[i] = left+.17*(lp[0]-lp[2]+lp[4]-lp[6]);
        wet[i+1] = right+.17*(lp[1]-lp[3]+lp[5]-lp[7]);
    }
    return wet;
}

const {min,max,sqrt} = Math;
const fade = x => (x=min(max(x,0),1),x*x*(3-2*x));

export function orchestra(seconds) {
    const hz = 48000, dry = new Float64Array(2*hz*seconds);
    const pool = new Map(), alternation = new Map();
    let seed = 0x56434f32;
    const random = () => (seed=(Math.imul(seed,1664525)+1013904223)>>>0)/4294967296;

    // Normalise the selected bow stroke, rather than a whole 12-second
    // recording. A new point along the bow avoids organ-like repeated notes.
    function play(key, at, duration, semitones, gain, pan, offset, attack, release, swell=0) {
        if (!pool.has(key)) pool.set(key,recording(key));
        const {rate,pcm,count} = pool.get(key);
        const step = rate/hz*2**(semitones/12);
        const base = Math.floor(offset*rate);
        const n = Math.min(Math.floor((count-base-1)/step),Math.round(duration*hz));
        const first = Math.round(at*hz);
        const window = key==='swell' ? n : Math.min(n,Math.floor(hz*.65));
        let power=0, peak=0;
        for (let j=0; j<window; j+=5) {
            const a = 2*(base+Math.floor(j*step));
            power += pcm[a]**2+pcm[a+1]**2;
            peak = max(peak,Math.abs(pcm[a]),Math.abs(pcm[a+1]));
        }
        const level = gain/max(sqrt(2.5*power/window),peak*.16);
        const left = sqrt(1-pan)*level, right = sqrt(1+pan)*level;
        for (let j=max(0,-first); j<n && first+j<dry.length/2; ++j) {
            const sample=base+j*step, frame=Math.floor(sample), x=sample-frame;
            const a=frame*2;
            const l=pcm[a]+x*(pcm[a+2]-pcm[a]);
            const r=pcm[a+1]+x*(pcm[a+3]-pcm[a+1]);
            const env=fade(j/(hz*attack))*fade((n-j)/(hz*release))*(1-swell+swell*fade(j/n));
            dry[(first+j)*2] += (.86*l+.14*r)*left*env;
            dry[(first+j)*2+1] += (.86*r+.14*l)*right*env;
        }
    }

    function string(part, midi, start, end, gain, pan, swell=0) {
        const short = part.endsWith('Shot');
        const roots = {
            solo:[64,69,72,76,81],
            violin:[62,66,69,72,76,79,83,86], viola:[55,59,62,65,69],
            cello:[36,40,43,47,50,53,57], bass:[30,34,38,40], tremolo:[69,76,83],
            vcShot:[40,47,50,53,57], vlnShot:[62,69,72,76],
        }[part];
        const root = roots.reduce((a,b)=>Math.abs(a-midi)<=Math.abs(b-midi) ? a : b);
        const key = part+root;
        const alternate = 3-(alternation.get(key)??2);
        alternation.set(key,alternate);
        const delay = random()*.012;
        const speed = midi-root+(random()-.5)*.068;
        if (part==='solo') {
            // Overlap the soft arco strokes to smooth the bow changes.
            const join = min(.19,(end-start)*.46);
            play(key,start-join*.62+delay,end-start+join+.12,speed,gain,pan,
                .46+random()*1.5,join,.21,swell);
        } else if (short) {
            const lead = (part==='vlnShot' ? .089 : .058)*2**(-speed/12);
            play(key+'_'+alternate,start-lead+delay,end-start+lead+.105,speed,gain,pan,0,.006,.11);
        } else {
            const attack = min(.123,(end-start)*.40);
            play(key,start-attack*.58+delay,end-start+attack+.112,speed,gain,pan,
                .89+random()*2.2,attack,.14,swell);
        }
    }
    function drum(key,t,level,shift=0,pan=0,duration=.72) {
        play(key,t,duration,shift,level*1.21,pan,0,.00036,min(duration*.4,.26));
    }
    let take = 0;
    function impact(t,level,root) {
        drum('boom',t,level*1.32,-1,0,1.22);
        drum('boom2',t+.013,level*.86,-4.5,-.085,.94);
        drum('low',t+.008,level*.92,root-46.9,.26,.88);
        drum('crash',t+.004,level*.36,-.45,-.31,1.54);
    }
    function roll(start,end,strokes,level) {
        for (let j=0; j<strokes; ++j) {
            const d=j/strokes, t=start+(end-start)*d+.004*random();
            drum(j<strokes*.35 ? 'ghost' : ++take%2 ? 'snare' : 'snare2',
                t,level*(.28+1.1*d)*(j%2 ? .74 : 1),random()*.6-.6,-.19,.33);
        }
    }

    // Inner desk holds common tones while the first violins answer the
    // opening rising sixth. Each line is a separate bow and stereo position.
    function line(part, pan, gain, start, notes, swell=.16) {
        for (const [end,note,weight=1] of notes) {
            if (note) string(part,note,start,end,gain*weight,pan,swell);
            start=end;
        }
    }
    // Slipstream. The three-note falling answer in the editor returns
    // inverted above the storm and in half time over the title.
    line('solo',-.24,.69,.08,[[.62,66],[1.30,73,.78],[1.94,76,.84],[2.43,73],[3.08,71],[3.68,69],[4.40,73]]);
    line('cello',.28,.55,0,[[1.25,42],[2.42,49],[3.77,50],[4.64,52]],.54);
    line('viola',.08,.41,.62,[[2.42,57],[3.75,57],[4.64,59],[5.75,61],[6.56,65]]);
    line('violin',-.43,.72,3.75,[[4.60,69],[5.25,71],[5.75,73],[6.55,77]]);
    line('solo',-.12,.66,4.6,[[5.18,76],[5.75,80],[6.55,78],[7.31,73],[7.69,69],[8.21,0],[9.06,76]]);
    // A lower answer across the banking, then a short rest under the deck.
    line('cello',.26,.74,5.18,[[5.75,49],[6.55,52],[7.31,54],[7.69,57]]);
    line('viola',.24,.62,8.21,[[9.05,61],[9.60,62],[10.48,66],[11.28,64],[12.02,61]]);
    // Cut-length phrases. Bass pedals, off-beat spiccato answers and
    // independently panned held bows keep the meter clear under engines.
    const bars = [
        [2.4,38,57,66,4], [3.75,40,59,68,3], [4.6,37,56,68,4],
        [5.75,37,56,65,3], [6.55,30,57,73,8], [9.05,38,57,74,6],
        [10.5,33,61,76,8], [12.77,40,59,71,4], [14.02,35,59,74,6],
        [15.65,38,57,78,6], [17.04,40,59,80,5], [18.22,30,57,81,12],
        [20.62,37,56,77,8], [22.26]
    ];
    for(let b=0;b<bars.length-1;b++) {
        const [t,root,inner,top,count]=bars[b], end=bars[b+1][0], unit=(end-t)/count;
        const level=t<6.55?.54:t<14?.85:t<16?.52:1;
        string('bass',root,t,end,level*.72,.11,.24);
        if(t>=6.55) {
            string('viola',inner,t,end,level*.53,.23,.26);
            string('violin',top,t,end,level*.69,-.45,.31);
            string('cello',root+12,t,end,level*.61,.39,.29);
        }
        for(let i=0;i<count;i++) {
            const at=t+i*unit;
            const weight=i%4===0?1:i%2?.54:.79;
            string('vcShot',root+12+(i%4===3?7:0),at,at+unit*.83,weight*level,.30);
            if(i%2 || b>=11) string('vlnShot',i%3?top:inner+12,at,at+unit*.72,
                level*(i%2?.58:.34),-.34);
            if(i%4===0) drum('tom',at,level*.56,-2,.12);
            if(i%4===2 && b>=4) drum('high',at,level*.42,-1,-.28);
        }
    }
    line('solo',-.18,.84,9.05,[[9.60,74],[10.48,78],[11.28,81],[12.02,85],[12.77,76],[14.02,71]]);
    line('solo',-.12,.75,14.02,[[14.58,71],[15.1,74],[15.65,78],[16.36,81],[17.04,78],
        [17.73,80],[18.22,83],[19.12,85],[19.36,0],[19.81,81],[20.62,85],[21.5,80],[22.23,77]]);
    string('tremolo',73,14.46,17.04,.58,-.59,.77);
    string('tremolo',85,18.22,20.62,.52,-.54,.71);
    string('tremolo',80,20.62,22.26,.84,-.36,.71);
    for(const [t,level,note] of [[2.4,.48,50],[5.75,.6,49],[6.55,.97,42],[9.05,.72,50],
        [10.5,1.04,45],[12.77,.76,40],[17.04,.68,40],[18.22,1.04,42],[20.62,.9,49],
        [22.52,1.27,37],[23.49,1.36,42],[24.54,.97,49],[25.60,.79,42]]) impact(t,level,note);
    for(const t of [2.4,6.55,10.5,17.04,20.62,23.49]) drum('swell',t-1.42,.25,0,.24,2.25);
    roll(4.44,5.18,7,.31);
    roll(6.55,7.31,8,.35);
    roll(9.60,10.48,9,.36);
    roll(15.65,17.04,12,.38);
    roll(19.42,20.62,12,.44);
    roll(21.3,22.25,14,.62);
    // Leave space for the actual strike and the short rattle of debris.
    for(const [part,note,pan,gain] of [['bass',30,.09,.92],['cello',42,.29,1.06],['viola',57,.06,.65],
        ['violin',69,-.42,.77],['violin',73,-.18,.71]]) string(part,note,23.49,26.42,gain,pan,.16);
    line('solo',-.2,.93,23.49,[[24.21,85],[24.54,81],[25.6,80],[26.5,78]]);
    return stage(dry);
}
