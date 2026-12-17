import './check-radio.mjs';
import { copyFileSync, existsSync, readFileSync, statSync } from 'node:fs';
import { resolve, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';

const root=resolve(dirname(fileURLToPath(import.meta.url)), '..');
const mode=process.argv[2] ?? 'check';
if(!['check','refresh'].includes(mode)) throw new Error('Use check or refresh');
const shots={about:'About','intro-brakes':'Intro-Brakes',brakes:'Brakes',library:'Library',graphics:'Graphics','pit-wall':'Pit-wall',overhead:'Intro-Overhead',approach:'Intro-Approach',sun:'Intro-Pass',grid:'Intro-Grid',livery:'Intro-Livery',elevation:'Elevation',garage:'Setup',hotlap:'Hotlap',
    flags:'Flags',driver:'Driver',lineup:'Lineup','session-log':'Session-log',
    highbank:'Highbank-Chase','run-history':'Dev-History','pit-strategy':'Dev-PitWall',
    banking:'Design-Banking',practice:'Dev-Practice',ghost:'Ghost',
    'service-bay':'Pit-Bay','wet-chase':'Weather-Wet',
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
const loops=['hero-03','intro-rain','garage-03','teaching-03','tracklab','design','racing','incident','workshop','garage','tow','marshals','ghost'].map(x=>x+'.gif');
const readme=readFileSync(resolve(root,'README.md'),'utf8');
const id=readFileSync(resolve(root,'project.godot'),'utf8').match(/^config\/build_id="([^"]+)"$/m)?.[1];
// During development the README continues to point to the last published downloads.
const downloadId=readFileSync(resolve(root,'Editor/BuildInfo.cs'),'utf8').includes('Development ') ? readme.match(/TrackLab-(\d+\.\d+-\d{8}\.\d{6})-Windows\.zip/)?.[1] : id;
if (!downloadId) throw new Error('Missing published Windows build ID');
const releaseFiles=[downloadId+'-Windows.zip',downloadId+'-SHA256SUMS.txt','Intro.mp4','Broadcast.mp4','Incident.mp4'];
if(downloadId.startsWith('0.3-')){
    if(readme.includes('/releases/download/v0.3/TrackLab-'+downloadId+'-macOS.zip'))
        throw new Error('0.3 ships on Windows only');
} else releaseFiles.push(downloadId+'-macOS.zip');
for(const suffix of releaseFiles)
    if(!readme.includes('/releases/download/v'+downloadId.split('-')[0]+'/TrackLab-'+suffix+')'))
        throw new Error('Missing or outdated README download '+suffix);
for (const name of loops) if(!readme.includes('docs/media/'+name)) throw new Error('Missing README animation '+name);
const stills=[...Object.keys(shots),'controller','benchmark','wet-zolder'];
for(const name of [...loops,...stills.map(name=>name+'.png')]){
    const path=resolve(root,'docs/media',name);
    const size=statSync(path).size;
    if(size<10000 || size>6*1024*1024) throw new Error('Check size of '+name);
    const data=readFileSync(path);
    if(name.endsWith('.gif') ? !data.includes('NETSCAPE2.0') : data.readUInt32BE(0)!==0x89504e47)
        throw new Error('Invalid PNG or non-looping GIF '+name);
}
console.log('Verified local player guide links, '+stills.length+' screenshots and '+loops.length+' looping GIFs.');
