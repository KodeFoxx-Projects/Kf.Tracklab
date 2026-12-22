// Read the active renderer reported for each sample from this launch only.
// Never follow TRACKLAB_RUN_LOG or save private paths, adapter IDs or other events.
import {lstatSync, readFileSync, readdirSync} from 'node:fs';
import {join} from 'node:path';

// GraphicsDevice.Summary can contain a two-part status.
const statuses=new Set([
    'Checking device','Device details unavailable','Software renderer detected',
    'Multiple matches · driver unconfirmed','Windows device not started',
    'Rendering active · macOS manages drivers','Rendering active · driver unconfirmed',
    'Rendering active · device status unavailable','Rendering active · Windows reports no device problem'
]);

function deviceFields(message, renderer) {
    if (typeof message!=='string') return;
    const [name,vendor,method,api,os,driver,...detail]=message.split(' · ');
    const status=detail.join(' · ');
    // Only the adapter name can have the OpenGL bus suffix. Keep paths out.
    const safe=value=>typeof value==='string' && value.trim()!=='' && value.length<=160 &&
        !/[\\/:@\x00-\x1f]|(?:[0-9a-f]{8}-|[0-9a-f]{16})|\b(?:serial|uuid|ven_|dev_|subsys_|deviceid|adapterid|sid\b)/i.test(value);
    const adapter=name.replace(/\/PCIe?\/SSE2$/i,'');
    if (![adapter,vendor,method,api,os,driver,status].every(safe) || method!==renderer ||
        !(statuses.has(status) || /^Windows reports device problem \d+$/.test(status)) ||
        !/^(?:Windows|macOS) [\d.]+$/.test(os) ||
        !/^(?:Version unavailable|Included with macOS [\d.]+|\d+(?:\.\d+){1,6})$/.test(driver)) return;
    return {name,vendor,method,api,os,driver,status};
}

export function measuredDevice(temp, renderer, samples) {
    // Older builds do not emit these events. Leave those reports unchanged.
    const profiles=readdirSync(temp,{withFileTypes:true}).filter(p=>p.isDirectory() && /^TrackLab-test-[a-f0-9]{32}$/.test(p.name));
    if (!profiles.length) return;
    const error=()=>new Error('Missing, ambiguous or unsafe benchmark device data');
    if (profiles.length!==1) throw error();
    const runs=join(temp,profiles[0].name,'runs');
    const info=lstatSync(runs,{throwIfNoEntry:false});
    if (!info) return;
    if (!info.isDirectory()) throw error();
    const logs=readdirSync(runs).filter(n=>/^tracklab-\d{8}T\d{6}\.\d{7}Z-[a-f0-9]{32}\.jsonl$/.test(n));
    if (!logs.length) return;
    if (logs.length!==1) throw error();
    const file=join(runs,logs[0]);
    const stat=lstatSync(file);
    if (!stat.isFile() || stat.size>4*1024*1024) throw error();
    const devices=[];
    for (const line of readFileSync(file,'utf8').split(/\r?\n/)) {
        if (!line) continue;
        let record;
        try { record=JSON.parse(line); } catch { throw error(); }
        if (record?.kind!=='benchmark-device') continue;
        const device=deviceFields(record.message,renderer);
        if (!device) throw error();
        devices.push(device);
    }
    if (!devices.length) return;
    if (devices.length!==samples || devices.some(d=>JSON.stringify(d)!==JSON.stringify(devices[0])))
        throw error();
    return devices[0];
}
