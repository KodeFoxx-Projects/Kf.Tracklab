import test from 'node:test';
import assert from 'node:assert/strict';
import {mkdtempSync,mkdirSync,rmSync,writeFileSync} from 'node:fs';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {measuredDevice} from './benchmark-device.mjs';

const renderer='gl_compatibility';
const windows='NVIDIA GeForce RTX 4080/PCIe/SSE2 · NVIDIA · gl_compatibility · opengl3 3.3.0 NVIDIA 621.47 · Windows 10.0.26300 · 32.0.16.2147 · Rendering active · Windows reports no device problem';
function fixture(t) {
    const temp=mkdtempSync(join(tmpdir(),'TrackLab-meter-test-'));
    t.after(()=>rmSync(temp,{recursive:true,force:true}));
    const path=join(temp,'TrackLab-test-'+'a'.repeat(32),'runs');
    mkdirSync(path,{recursive:true});
    const log=join(path,'tracklab-20261222T123456.1234567Z-'+'b'.repeat(32)+'.jsonl');
    return {temp,write:(...devices)=>writeFileSync(log,[{kind:'startup',message:'unrelated local profile'},
        ...devices.map(message=>({kind:'benchmark-device',message}))].map(e=>JSON.stringify(e)).join('\r\n'))};
}
test('keep a valid OpenGL suffix but never export paths or mixed adapters',t=>{
    const {temp,write}=fixture(t);
    write(windows);
    assert.equal(measuredDevice(temp,renderer,1).name,'NVIDIA GeForce RTX 4080/PCIe/SSE2');
    write(windows,windows.replace('4080','4090'));
    assert.throws(()=>measuredDevice(temp,renderer,2),/device data/);
    for (const unsafe of ['/Users/Private/'+windows,windows+' \u00b7 personal note']) {
        write(unsafe);
        assert.throws(()=>measuredDevice(temp,renderer,1),/device data/);
    }
});
