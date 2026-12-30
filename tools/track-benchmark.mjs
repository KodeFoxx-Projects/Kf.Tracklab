// Run a matched matrix on the unpacked game. No changes to player profiles.
import {spawnSync} from 'node:child_process';
import {introFocus, measuredDevice} from './benchmark-device.mjs';
import {mkdtempSync, readFileSync, rmSync, writeFileSync} from 'node:fs';
import {basename, resolve, join} from 'node:path';

function validOpening(build,end) {
    // Release 0.4 logged focus before it logged opening frames. The first
    // opening diagnostics also carried a 0.4 ID, so check the fields too.
    if (/^0\.[1-4]-/.test(build) && end.warmWet===undefined &&
        !Object.keys(end).some(k=>k.startsWith('firstSecond') || k==='firstFrameMs' || k==='secondFrameMs')) return true;
    const total=Number(end.frames), count=Number(end.firstSecondFrames), slow=Number(end.firstSecondOver50);
    const first=Number(end.firstFrameMs), second=Number(end.secondFrameMs);
    const p95=Number(end.firstSecondP95Ms), peak=Number(end.firstSecondMaxMs);
    // TV_DONE rounds the overall maximum to tenths. A single opening
    // interval can cross one second, leaving frame two outside this window.
    const limit=(Number(end.maxMs)*1000+50)/1000;
    const knownSlow=Number(first>=50)+Number(count>1 && second>=50);
    return end.valid!==undefined && end.focusTimeout!==undefined &&
        Number.isSafeInteger(total) && Number.isSafeInteger(count) && count>0 && count<=total &&
        end.firstSecondOver50!=='' && Number.isSafeInteger(slow) && slow>=0 && slow<=count && slow<=Number(end.over50) &&
        first>0 && first<=peak && (first>=1000)===(count===1) &&
        (total===1 ? end.secondFrameMs===undefined : second>0 && second<=(count===1?limit:peak)) &&
        p95>0 && p95<=peak && peak<=limit && count*peak>=1000 && slow>=knownSlow &&
        (count>2 || peak===Math.max(first,count===1?0:second)) &&
        (peak>=50)===(slow>0) && (p95>=50)===(slow*20>count);
}

const [game, size='1920x1080', profile='balanced', seconds='15', car='0', ...options] = process.argv.slice(2);
const warmWet=options.includes('--warm-wet');
const disableSync=options.includes('--disable-vsync');
const stopOnInvalid=options.includes('--stop-on-invalid');
const recovery=options.includes('--zolder-recovery');
const rear=options.includes('--zolder-rear');
const zolder=recovery || rear;
const woodland=options.includes('--woodland-matrix');
const renderStats=options.includes('--render-stats');
const targetFps=process.platform==='darwin'?30:60;
if (!game || options.length!==[warmWet,stopOnInvalid,disableSync,zolder,woodland,renderStats].filter(Boolean).length ||
    zolder && woodland ||
    zolder && (seconds!=='62' || car!=='1' || profile!=='native' || warmWet) ||
    !/^\d{3,5}x\d{3,5}$/.test(size) || !['balanced','low','native'].includes(profile)
    || !/^(?:[1-9]\d|1[0-9]{2})$/.test(seconds) || !/^[0-7]$/.test(car)) {
    throw Error('Usage: node tools/track-benchmark.mjs GAME [1920x1080] [balanced|low|native] [10–199 seconds] [0|1|2|3|4|5|6|7] [--warm-wet] [--stop-on-invalid] [--disable-vsync] [--render-stats] [--woodland-matrix]\nThe woodland matrix covers Circuit Zolder, Kyalami and Spa-Francorchamps. For the separate Zolder test use GAME 1280x800 native 62 1 with --zolder-recovery or --zolder-rear instead of --warm-wet.');
}
const dir=mkdtempSync(resolve('TrackLab-benchmark-'));
console.log('Private local benchmark logs in',basename(dir));
console.log('Keep raw logs local. Review summary.json before sharing.');
const setting = profile==='low'?'--low-power':profile==='native'?'--quality=2':'--quality=1';
const rows=[];
const venues=zolder ? ['Zolder'] : woodland ? ['Zolder','Kyalami','Spa'] : ['Heathrow','Antwerp','Spa'];
const routes={
    Zolder:['--track=5','Circuit Zolder'], Kyalami:['--venue=kyalami','Kyalami'],
    Spa:['--track=4','Spa-Francorchamps'], Heathrow:['--venue=heathrow','Heathrow GP'],
    Antwerp:['--venue=antwerp','Antwerp GP']
};
const carClass=['Formula','GT','Truck','ClioCup','M2CS','MonsterTruck','StadiumTruck','FunCup'][car];
matrix: for (const venue of venues) {
    const [route,trackName]=routes[venue];
    const weather=zolder ? ['wet',rear?'primed':'repeat','dry'] : ['dry','wet'];
    for (const camera of zolder?['tv']:['chase','tv']) for (const pass of weather) {
        const rain=pass==='dry'?0:3;
        const prime=pass==='primed' || warmWet && rain>0;
        const name = [venue,camera,pass].join('-');
        const log = join(dir,name+'.log');
        const args=['--windowed','--resolution',size,'--audio-driver','Dummy','--log-file',log,
            '--',...(recovery ? ['--smoke','--intro-probe','--hold-size'] : ['--tv-test']),
            route,'--layout=0','--car='+car,setting,'--filter='+(zolder?1:0),'--rain='+rain,'--seconds='+seconds];
        if (zolder) args.push('--tow');
        if (renderStats) args.push('--render-stats');
        if (disableSync) args.unshift('--disable-vsync');
        if (camera==='chase') args.push('--chase');
        if (prime) args.push('--warm-wet');
        if (stopOnInvalid) args.push('--stop-on-invalid');
        const temp=mkdtempSync(join(dir,'private-'));
        let lines,render,end,samples,device;
        const fields=line=>Object.fromEntries(line.split(' ').filter(x=>x.includes('=')).map(x=>x.split('=')));
        const entry=key=>fields(lines.find(line=>line.startsWith(key+' '))??'');
        try {
            const run=spawnSync(resolve(game),args,{timeout:(Number(seconds)+100)*1000,encoding:'utf8',
                windowsHide:true,env:{...process.env,TMP:temp,TEMP:temp,TMPDIR:temp,APPDATA:temp,LOCALAPPDATA:temp}});
            console.log(name,'PID',run.pid,'exit',run.status);
            if (run.error) throw run.error;
            lines=readFileSync(log,'utf8').split(/\r?\n/);
            if (recovery && lines.some(line=>line.includes('InvalidOperationException: Intro timeout')))
                throw Error('Intro timeout in '+basename(log)+', '+introFocus(temp));
            if (run.status!==0 || lines.some(line=>/^\s*((SCRIPT )?ERROR:|FATAL:|Unhandled exception)/.test(line)))
                throw Error('Check '+basename(log)+' before continuing');
            render=entry('TV_RENDER'); end=entry('TV_DONE');
            samples=lines.filter(line=>line.startsWith('TV_SAMPLE ')).map(fields);
            if (samples.length) device=measuredDevice(temp,render.renderer,samples.length);
        } finally {
            // Only discard the throwaway profile created for this invocation.
            rmSync(temp,{recursive:true,force:true,maxRetries:3});
        }
        if (recovery && entry('INTRO_REJECT').reason==='focusLost') {
            rows.push({venue,camera,pass,rain,car,profile,seconds,valid:false,reason:'introFocusLost'});
            console.warn(name,'excluded from the score. Opening lost focus.');
            writeFileSync(join(dir,'summary.json'),JSON.stringify(rows,null,2)+'\n');
            if (stopOnInvalid) break matrix;
            continue;
        }
        const slowFrames=lines.filter(line=>line.startsWith('TV_SLOW ')).map(fields);
        const effects=lines.filter(line=>line.startsWith('TV_EFFECT ')).map(fields);
        const start=lines.find(s=>s.startsWith('TV_START '));
        const build=start?.split(' ')[1];
        const rejected=entry('TV_REJECT');
        if ((rejected.reason==='noDraw' || stopOnInvalid && rejected.valid==='False' &&
            ['focusTimeout','focusLost','resized'].includes(rejected.reason)) &&
            build && render.camera===camera && render.rain===String(rain)) {
            rows.push({build,venue,camera,rain,car,profile,seconds,output:render.output,internal:render.resolution,
                renderer:render.renderer,msaa:render.msaa,valid:false,reason:rejected.reason});
            console.warn(name,'excluded from the score.',rejected.reason);
            writeFileSync(join(dir,'summary.json'),JSON.stringify(rows,null,2)+'\n');
            if (stopOnInvalid) break matrix;
            continue;
        }
        if (disableSync && render.vsync!=='Disabled')
            throw Error('Player did not confirm VSync off in '+basename(log));
        if (!start?.startsWith(`TV_START ${build} ${trackName} ${carClass} `))
            throw Error('Unexpected circuit or car in '+basename(log));
        if (renderStats && !['drawSamples','meanDrawCalls','maxDrawCalls','videoSamples','peakVideoBytes'].every(k=>k in end))
            throw Error('Player did not report requested render statistics in '+basename(log));
        if ((end.warmWet==='True')!==prime)
            throw Error('Wet warm-up did not match the request in '+basename(log));
        const maxMs=Math.max(...samples.map(s=>Number(s.maxMs)));
        const over50=samples.reduce((n,s)=>n+Number(s.over50),0);
        if (!build || camera!==render.camera || render.rain!==String(rain) || !samples.length ||
            Number(end.targetFps)!==targetFps ||
            ![end.avgFps,end.p95Ms,maxMs,over50].every(x=>Number.isFinite(Number(x))))
            throw Error('Incomplete or mismatched measurement in '+basename(log));
        // Earlier 0.4 packages only printed interval totals. Keep them
        // readable, without claiming their window state was verified.
        const tracked=end.valid!==undefined;
        const {duration,focus,shadows,flares,filter}=entry('TV_START');
        const elapsed=Number(end.elapsed);
        if (duration!==undefined && duration!==seconds ||
            tracked && (!Number.isFinite(elapsed) || elapsed<Number(seconds)))
            throw Error('Benchmark duration did not match the request in '+basename(log));
        const valid=tracked ? end.valid==='True' : null;
        const startup=end.focusTimeout!==undefined;
        if (tracked && (!['True','False'].includes(end.valid) || !['True','False'].includes(end.resized) ||
            !Number.isFinite(Number(end.unfocusedMs)) || Number(end.unfocusedMs)<0 ||
            startup && (!['False','True'].includes(end.focusTimeout) ||
                ![end.coldMs,end.focusWaitMs].every(x=>Number.isFinite(Number(x)) && Number(x)>=0)) ||
            valid!==(end.resized==='False' && Number(end.unfocusedMs)===0 && end.focusTimeout!=='True') ||
            Number(end.maxMs)!==maxMs || Number(end.over50)!==over50 ||
            slowFrames.length!==Math.min(over50,8) ||
            slowFrames.some(f=>!(Number(f.frameMs)>=50 && Number(f.t)>0 && Number(f.t)<=Number(end.elapsed) &&
                Number.isFinite(Number(f.m)) && Number.isFinite(Number(f.lap))))))
            throw Error('Inconsistent frame detail in '+basename(log));
        if (!validOpening(build,end))
            throw Error('Inconsistent first-second detail in '+basename(log));
        const row={build,venue,camera,rain,car,profile,seconds,output:render.output,internal:render.resolution,
            renderer:render.renderer,msaa:render.msaa,focus,shadows,flares,filter,...end,maxMs,over50,valid,slowFrames};
        if (zolder) {
            const frame=name=>fields(lines.find(s=>s.startsWith('TV_FRAME name='+name+' '))??'');
            const peak=frame('peak'), firstRear=frame('firstRear');
            if (valid && (!(Number(peak.frameMs)>0) || firstRear.shot!=='Rear' || !(Number(firstRear.frameMs)>0) ||
                recovery && !lines.includes('First recovery returned to garage=True')))
                throw Error('Missing Zolder GT timing or recovery evidence in '+basename(log));
            Object.assign(row,{pass,peak,firstRear});
            if (recovery) row.returnedToGarage=lines.includes('First recovery returned to garage=True');
        }
        if (device) row.device=device;
        if (render.vsync) row.vsync=render.vsync;
        const prior=rows.find(r=>r.reason!=='noDraw' && r.reason!=='introFocusLost');
        if (prior && JSON.stringify(prior.device)!==JSON.stringify(device))
            throw Error('Benchmark hardware or driver changed between runs');
        // Earlier players never tracked first use. Preserve their original row shape.
        if (end.warmWet!==undefined || end.glintBeforeTiming!==undefined || effects.length) {
            const flag=x=>x==='True' || x==='False';
            const number=x=>x!=='' && Number.isFinite(Number(x));
            const duration=x=>number(x) && Number(x)>=0;
            const whole=x=>number(x) && Number.isInteger(Number(x)) && Number(x)>=0;
            // TV_DONE rounds the maximum to 0.1 ms, TV_EFFECT to 0.001 ms.
            const validEffect=e=>['lens','spray','glint','yellow'].includes(e.name) && e.shot && flag(e.cut) &&
                [e.frame,e.count,e.lap,e.taps,e.uploads,e.bytes,e.groundings,e.gc0,e.gc1,e.gc2].every(whole) &&
                Number(e.count)>0 && Number(e.frame)>0 && Number(e.frame)<=Number(end.frames) &&
                Number(e.t)>0 && Number(e.t)<=Number(end.elapsed) &&
                Number(e.frameMs)>0 && Number(e.frameMs)<=maxMs+.05 &&
                number(e.m) && duration(e.cpuMs) && (e.gpuMs==='unavailable' || duration(e.gpuMs));
            if (!flag(end.warmWet) || !flag(end.glintBeforeTiming) ||
                (end.warmGlint!==undefined && !flag(end.warmGlint)) ||
                (end.warmGlint==='True' && (camera!=='tv' || end.glintBeforeTiming==='True' || render.renderer!=='gl_compatibility')) ||
                (end.warmWet==='True' && (!rain || render.renderer!=='gl_compatibility')) ||
                new Set(effects.map(e=>e.name)).size!==effects.length || !effects.every(validEffect))
                throw Error('Inconsistent effect detail in '+basename(log));
            row.effects=effects;
        }
        // A window manager can clamp the initial size without a resize event.
        // Keep the measurements, but never use a rejected row as the baseline.
        if (tracked && render.output!==size) {
            row.valid=false;
            row.reason='outputMismatch';
            row.requestedOutput=size;
        }
        const baseline=rows.find(r=>r.valid!==false);
        if (row.valid!==false && baseline && ['build','output','renderer','internal','msaa','vsync'].some(k=>row[k]!==baseline[k]))
            throw Error('Build or render settings changed in '+basename(log));
        rows.push(row);
        console.log(name,render.output,render.resolution,end.avgFps,'FPS',end.p95Ms,'ms p95,',over50,'frames at least 50 ms');
        if (row.reason==='outputMismatch') console.warn(name,'excluded from the score. Requested:',size,'actual:',render.output);
        else if (valid===false) console.warn(name,'excluded from the score. Resized:',end.resized,'unfocused ms:',end.unfocusedMs,
            'focus timeout:',end.focusTimeout??'unknown');
        writeFileSync(join(dir,'summary.json'),JSON.stringify(rows,null,2)+'\n');
        if (stopOnInvalid && row.valid===false) break matrix;
    }
}
const invalid=rows.filter(r=>r.valid===false).length;
if (invalid) {
    console.warn('Incomplete matrix.',invalid,'runs need repeating in a focused window at',size);
    process.exitCode=1;
}
if (rows.some(r=>r.valid===null)) console.warn('Earlier build. Focus and resize data unavailable. Unverified runs excluded.');
const scored=rows.filter(r=>r.valid===true);
console.log(scored.length ? scored.filter(r=>r.meanMet==='True' && r.p95Met==='True').length+'/'+scored.length+
    ' valid runs met both frame targets.' : 'No valid results.');
