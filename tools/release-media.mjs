import './check-radio.mjs';
import { copyFileSync, existsSync, readFileSync, statSync } from 'node:fs';
import { resolve, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';

const root=resolve(dirname(fileURLToPath(import.meta.url)), '..');
const mode=process.argv[2] ?? 'check';
if(!['check','refresh'].includes(mode)) throw new Error('Use check or refresh');
const shots={'intro-brakes':'Intro-Brakes',brakes:'Brakes',library:'Library',graphics:'Graphics','pit-wall':'Pit-wall',overhead:'Intro-Overhead',approach:'Intro-Approach',sun:'Intro-Pass',grid:'Intro-Grid',livery:'Intro-Livery',elevation:'Elevation',garage:'Setup',hotlap:'Hotlap',
    flags:'Flags',driver:'Driver',lineup:'Lineup','session-log':'Session-log',
    recovery:'Recovery',pits:'Tow-pits',mix:'Mix-desk'};
if(mode==='refresh'){
    for(const [name,source] of Object.entries(shots))
        copyFileSync(resolve(root,'Builds',source+'.png'),resolve(root,'docs/media',name+'.png'));
}
for(const doc of ['README.md','CHANGELOG.md','docs/Release.md','logging.md']){
    const file=resolve(root,doc);
    const text=readFileSync(file,'utf8');
    for(const [,target] of text.matchAll(/\]\(([^)#]+)(?:#[^)]*)?\)/g)){
        if(!target.startsWith('https://') && !existsSync(resolve(dirname(file),target)))
            throw new Error('Missing link in '+doc+' to '+target);
    }
}
for(const name of ['design.gif','racing.gif','incident.gif',...Object.keys(shots).map(name=>name+'.png')]){
    const path=resolve(root,'docs/media',name);
    const size=statSync(path).size;
    if(size<10000 || size>6*1024*1024) throw new Error('Check size of '+name);
    const data=readFileSync(path);
    if(name.endsWith('.gif') ? !data.includes('NETSCAPE2.0') : data.readUInt32BE(0)!==0x89504e47)
        throw new Error('Invalid PNG or non-looping GIF '+name);
}
console.log('Verified local player guide links, '+Object.keys(shots).length+' screenshots and three looping GIFs.');
