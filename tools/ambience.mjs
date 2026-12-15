// Original garage soundscape. Render the pad and venue stems separately so
// the music bus goes silent at the start of every run. No recorded speech.
import { writeFileSync } from 'node:fs';
const rate=32000, bar=2.5, n=rate*bar*12, tau=2*Math.PI;
const {sin,cos,exp,min,max,pow,tanh}=Math;
const music=new Float32Array(n), garage=new Float32Array(n), radio=new Float32Array(n);
let seed=9573;
function rand(){ seed=(Math.imul(seed,1664525)+1013904223)>>>0;return seed/4294967296 }
const noise=()=>2*rand()-1;
const hz=m=>440*2**((m-69)/12);
const window=(t,l,a,d)=>min(1,t/a,(l-t)/d);
function draw(track,time,len,fn){
    const from=Math.round(time*rate), total=Math.round(len*rate);
    for(let i=0;i<total;i++) track[(from+i)%n]+=fn(i/rate,len);
}
function lowpass(f){
    const a=1-exp(-tau*f/rate);
    let v=0;
    return s=>v+=a*(s-v);
}
function bounce(track,spread,gain){
    for(let i=0;i<n;i++) track[(i+Math.round(rate*spread))%n]+=gain*track[i];
}
// F# minor. Twelve bars of broken suspended and extended chords at 96 bpm.
const chords=[[42,54,57,61,68],[38,54,57,61,64],[45,52,56,61,64],[40,52,59,62,66]];
for(let k=0;k<12;k++){
    const notes=chords[k%4];
    for(const [j,key] of notes.entries()){
        const omega=tau*hz(key);
        draw(music,k*bar+.035*j,bar+1.15,(t,d)=>{
            const pad=sin(omega*t)+.44*sin(omega*t*1.004)+.17*sin(2*omega*t+.6*sin(3*t));
            return (j?.09:.21)*window(t,d,.4,1.31)**2*pad;
        });
    }
    for(const [j,idx] of [1,2,4,3,2,1].entries()){
        const f=tau*hz(notes[idx]+(j%3===0?0:12));
        draw(music,k*bar+[0,.46875,.9375,1.25,1.875,2.1875][j],1.9,(t,d)=>
            .072*window(t,d,.011,.13)*exp(-3.3*t)*sin(f*t+.51*exp(-7*t)*sin(2*f*t)));
    }
    for(let beat=0;beat<4;beat++){
        draw(music,k*bar+beat*.625,.48,(t,d)=>
            .17*window(t,d,.006,.04)*exp(-11*t)*sin(tau*(49*t+.62*(1-exp(-44*t)))));
        const lo=lowpass(3400);
        draw(music,k*bar+beat*.625+.3125,.19,(t,d)=>.026*exp(-27*t)*window(t,d,.003,.055)*lo(noise()));
    }
}
bounce(music,.46875,.23);bounce(music,.319,.12);
// Pneumatic wrench, release valve and tool rattles.
for(const start of [1.32,10.45,22.5]){
    for (const delay of [0,.38,1.94]){
        const sm=lowpass(4900),pitch=220+rand()*74;
        draw(garage,start+delay,.29,(t,d)=>{
            const p=tau*pitch*(t-.006*(1-exp(-84*t)));
            const wrench=sin(p*3.1)+.56*sin(p*6)+sm(noise())*2;
            return .25*window(t,d,.023,.09)*wrench*(.64+.35*cos(p*.1));
        });
    }
    const l=lowpass(3300);
    draw(garage,start+2.35,.61,(t,d)=>.22*window(t,d,.03,.35)*l(noise()));
}
for(let j=0;j<21;j++){
    const f=tau*(380+rand()*550);
    draw(garage,rand()*29,.61,(t,d)=>.21*window(t,d,.002,.1)*exp(-12*t)*(sin(t*f)+.44*sin(2.42*t*f)));
}
const fan=lowpass(420);
draw(garage,0,30,t=>.047*sin(t*tau*61)+.21*fan(noise()));
bounce(garage,.047,.31);bounce(garage,.123,.23);
// Distant, band-limited synthetic PA syllables. Their formants have no words.
const vowels=[[530,1500],[420,1950],[680,1220],[360,960],[510,1320]];
for(const at of [.4,5.6,14.4,20.2,25.9]){
    const count=7+Math.floor(rand()*7);
    for(let k=0;k<count;k++){
        const [u,v]=vowels[Math.floor(rand()*vowels.length)];
        const f=124+rand()*34-17*k/count, len=.14+rand()*.16;
        const hiss=lowpass(2500);
        draw(radio,at+.212*k+rand()*.055,len,(t,d)=>{
            let s=0;
            const phase=tau*(f*t+1.07*sin(10*t));
            for(let i=3;i<18;i++) {
                const a=f*i;
                s+=sin(i*phase)*(.71*exp(-(((a-u)/140)**2))+.4*exp(-(((a-v)/210)**2)));
            }
            return window(t,d,.036,.087)*(.45*tanh(s)+hiss(noise())*exp(-26*t));
        });
    }
}
for(const [d,g] of [[.027,.7],[.085,.47],[.16,.31],[.218,.29]]) bounce(radio,d,g);
for(let i=0;i<n;i++)garage[i]+=radio[i]*.32;
function wav(name,pcm){
    let b=Buffer.alloc(44+2*n);
    const word=(v,i)=>b.writeUInt16LE(v,i), dword=(v,i)=>b.writeUInt32LE(v,i);
    b.write("RIFF");dword(b.length-8,4);b.write("WAVEfmt ",8);dword(16,16);
    word(1,20);word(1,22);dword(rate,24);dword(rate*2,28);word(2,32);word(16,34);
    b.write('data',36);dword(n*2,40);
    for(let i=0;i<n;i++)b.writeInt16LE(Math.round(31200*tanh(pcm[i]*1.3)*min(1,i/350,(n-1-i)/350)),44+i*2);
    writeFileSync(new URL('../Assets/'+name+'.wav',import.meta.url),b);
}
wav('AfterHours',music);wav('PitLane',garage);
