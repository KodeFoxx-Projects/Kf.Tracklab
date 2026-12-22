import './check-radio.mjs';
import { closeSync, copyFileSync, existsSync, openSync, readFileSync, readSync, statSync } from 'node:fs';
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
const readme=readFileSync(resolve(root,'README.md'),'utf8');
const id=readFileSync(resolve(root,'project.godot'),'utf8').match(/^config\/build_id="(\d+\.\d+-\d{8}\.\d{6})"$/m)?.[1];
if(!id) throw new Error('Missing or invalid project build ID');
const downloads=[...readme.matchAll(/\]\(https:\/\/github\.com\/KodeFoxx-Projects\/Kf\.Track[lL]ab\/releases\/download\/([^\s)]+)\)/g)]
    .map(match=>match[1]);
// A development branch keeps the last published packages and their media.
// On a stable branch every package must match its committed build stamp.
const development=readFileSync(resolve(root,'Editor/BuildInfo.cs'),'utf8').includes('Development ');
const downloadId=development ? downloads.find(file=>file.endsWith('-Windows.zip'))
    ?.match(/\/TrackLab-(\d+\.\d+-\d{8}\.\d{6})-Windows\.zip$/)?.[1] : id;
if(!downloadId) throw new Error('Missing published Windows build ID');
const series=downloadId.split('-')[0];
const olderFilms=['0.1','0.2','0.3'].includes(series);
const releaseFiles=[downloadId+'-Windows.zip',downloadId+'-SHA256SUMS.txt'];
if(series!=='0.3') releaseFiles.push(downloadId+'-macOS.zip');
if(olderFilms) releaseFiles.push('Intro.mp4','Broadcast.mp4','Incident.mp4');
if(series==='0.4') {
    releaseFiles.push('Intro.mp4');
    const film=resolve(root,'docs/media/TrackLab-Intro.mp4');
    const header=Buffer.alloc(16);
    const fd=openSync(film,'r');
    try {
        if(readSync(fd,header,0,header.length,0)!==header.length ||
           header.toString('latin1',4,8)!=='ftyp' || header.readUInt32BE(0)<16 ||
           header.readUInt32BE(0)>=statSync(film).size)
            throw new Error('Invalid MP4 header in docs/media/TrackLab-Intro.mp4');
    } finally { closeSync(fd); }
}
const expected=releaseFiles.map(file=>'v'+series+'/TrackLab-'+file);
for(const file of expected)
    if(!downloads.includes(file)) throw new Error('Missing or outdated README download '+file);
for(const file of downloads)
    if(/-(Windows\.zip|macOS\.zip|SHA256SUMS\.txt)$/.test(file) && !expected.includes(file))
        throw new Error('Unexpected README package or checksum '+file);
const featured=olderFilms ? ['hero-03'] : ['04-hero','04-editor','04-livery','04-heathrow','04-antwerp','04-spray'];
const loops=[...featured,'intro-rain','garage-03','teaching-03','tracklab','design','racing','incident','workshop','garage','tow','marshals','ghost'].map(x=>x+'.gif');
for (const name of loops) if(!readme.includes('docs/media/'+name)) throw new Error('Missing README animation '+name);
const stills=[...Object.keys(shots),'controller','benchmark','wet-zolder'];
for(const name of [...loops,...stills.map(name=>name+'.png')]){
    const path=resolve(root,'docs/media',name);
    const size=statSync(path).size;
    if(size<10000 || size>(name==='04-hero.gif'?8:6)*1024*1024) throw new Error('Check size of '+name);
    const data=readFileSync(path);
    if(name.endsWith('.gif') ? !/^GIF8[79]a/.test(data.toString('ascii',0,6)) ||
        !data.includes('NETSCAPE2.0\x03\x01\x00\x00\x00') : data.readUInt32BE(0)!==0x89504e47)
        throw new Error('Invalid PNG or non-looping GIF '+name);
}
console.log('Verified README downloads for '+downloadId+', local guide links, '+stills.length+' screenshots and '+loops.length+' looping GIFs.');
