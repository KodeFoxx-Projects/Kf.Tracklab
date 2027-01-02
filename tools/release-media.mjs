import './check-radio.mjs';
import { previewDownload } from './preview-download.mjs';
import { closeSync, copyFileSync, existsSync, openSync, readFileSync, readSync, statSync } from 'node:fs';
import { resolve, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';

const root=resolve(dirname(fileURLToPath(import.meta.url)), '..');
const mode=process.argv[2] ?? 'check';
if(!['check','refresh'].includes(mode)) throw new Error('Use check or refresh');
const id=readFileSync(resolve(root,'project.godot'),'utf8').match(/^config\/build_id="(\d+(?:\.\d+){1,3}-\d{8}\.\d{6})"$/m)?.[1];
if(!id) throw new Error('Missing or invalid project build ID');
const tour=!/^0\.[1-4]-/.test(id);
// The banner, still and Kyalami chase are selected by hand. Refresh only probe captures.
const shots=tour ? {'05-first-drive':'First-Shape','05-lesson-compare':'Lesson-Compare','05-replay92-PitWheel':'Replay-PitWheel'}
    : {about:'About','intro-brakes':'Intro-Brakes',brakes:'Brakes',library:'Library',graphics:'Graphics','pit-wall':'Pit-wall',overhead:'Intro-Overhead',approach:'Intro-Approach',sun:'Intro-Pass',grid:'Intro-Grid',livery:'Intro-Livery',elevation:'Elevation',garage:'Setup',hotlap:'Hotlap',
    flags:'Flags',driver:'Driver',lineup:'Lineup','session-log':'Session-log',
    highbank:'Highbank-Chase','run-history':'Dev-History','pit-strategy':'Dev-PitWall',
    banking:'Design-Banking',practice:'Dev-Practice',ghost:'Ghost',
    'service-bay':'Pit-Bay','wet-chase':'Weather-Wet',
    recovery:'Recovery',pits:'Tow-pits',mix:'Mix-desk'};
if(mode==='refresh'){
    const captures=process.env.TRACKLAB_CAPTURE_DIR || resolve(root,'Builds');
    for(const source of Object.values(shots))
        if(!existsSync(resolve(captures,source+'.png'))) throw new Error('Missing capture '+source+'.png');
    for(const [name,source] of Object.entries(shots))
        copyFileSync(resolve(captures,source+'.png'),resolve(root,'docs/media',name+'.png'));
}
const images=new Set();
for(const doc of ['README.md','CHANGELOG.md','docs/Release.md','logging.md']){
    const file=resolve(root,doc);
    const text=readFileSync(file,'utf8');
    for(const [,target] of text.matchAll(/\]\(([^)#]+)(?:#[^)]*)?\)/g)){
        if(!target.startsWith('https://') && !existsSync(resolve(dirname(file),target)))
            throw new Error('Missing link in '+doc+' to '+target);
        if(doc==='README.md' && /^docs\/media\/.+\.(png|jpg|gif)$/.test(target))
            images.add(target.slice('docs/media/'.length));
    }
}
const readme=readFileSync(resolve(root,'README.md'),'utf8');
const downloads=[...readme.matchAll(/\]\(https:\/\/github\.com\/KodeFoxx-Projects\/Kf\.Track[lL]ab\/releases\/download\/([^\s)]+)\)/g)]
    .map(match=>match[1]);
// A release binary can be in review before its downloads are public.
// Removing the review notice restores the exact current-stamp check.
const development=readFileSync(resolve(root,'Editor/BuildInfo.cs'),'utf8').includes('Development ');
const reviewing=id.startsWith('0.6-') && readme.includes('**0.6 is in review.**') &&
    readme.includes('**0.5 is the published release.**');
// The preview and stable Windows builds may appear in either order.
const preview=development && id.startsWith('0.7-');
const release=JSON.parse(readFileSync(resolve(root,'tools/release.json'),'utf8'));
const winPreview=development && !preview && previewDownload(readme, release.version);
const downloadId=winPreview ? release.previousPublishedBuildId : preview ? '0.6-20261229.014648' : development || reviewing ? downloads.find(file=>file.endsWith('-Windows.zip'))
    ?.match(/\/TrackLab-(\d+(?:\.\d+){1,3}-\d{8}\.\d{6})-Windows\.zip$/)?.[1] : id;
if(!downloadId) throw new Error('Missing published Windows build ID');
if((development || reviewing) && id.startsWith('0.6-') && downloadId!=='0.5-20261226.205758')
    throw new Error('Unpublished 0.6 must link to the published 0.5 build');
const series=downloadId.split('-')[0];
const olderFilms=['0.1','0.2','0.3'].includes(series);
const releaseFiles=[downloadId+'-Windows.zip',downloadId+'-SHA256SUMS.txt'];
if(series!=='0.3') releaseFiles.push(downloadId+'-macOS.zip');
if(olderFilms) releaseFiles.push('Intro.mp4','Broadcast.mp4','Incident.mp4');
if(!olderFilms) {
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
if(winPreview) expected.push(winPreview);
if(preview) expected.push(
    'v0.7-preview.130AG/TrackLab-0.7-20261229.141855-Windows.zip',
    'v0.7-preview.130AG/Windows.sha256');
for(const file of expected)
    if(!downloads.includes(file)) throw new Error('Missing or outdated README download '+file);
for(const file of downloads)
    if((tour || /-(Windows\.zip|macOS\.zip|SHA256SUMS\.txt)$/.test(file)) && !expected.includes(file))
        throw new Error('Unexpected README download '+file);
// Follow the published download series even during the next development cycle.
// Patch releases share their major/minor gallery.
const prefix=series.split('.').slice(0,2).join('');
let required;
if(!/^0\.[1-6](?:\.|$)/.test(series)){
    if(downloads.length!==expected.length) throw new Error('Expected each release download exactly once');
    required=['hero.gif','cup.gif','stunts.gif','service.gif','rain.gif','editor.jpg','driving.jpg']
        .map(name=>prefix+'-'+name);
}else{
    const featured=olderFilms ? ['hero-03'] : ['04-hero','04-editor','04-livery','04-heathrow','04-antwerp','04-spray'];
    const current=series==='0.6';
    const loops=tour ? [current?'06-hero':'05-hero'] : [...featured,'intro-rain','garage-03','teaching-03','tracklab','design','racing','incident','workshop','garage','tow','marshals','ghost'];
    const stills=tour ? ['05-kyalami-crest',...Object.keys(shots)] : [...Object.keys(shots),'controller','benchmark','wet-zolder'];
    const banner=tour ? current ? ['06-film-269.jpg','06-monza-slab.jpg','06-ghost-picker.jpg'] : ['05-hero.png'] : [];
    required=[...loops.map(name=>name+'.gif'),...stills.map(name=>name+'.png'),...banner];
}
for(const name of required)
    if((tour || name.endsWith('.gif')) && !images.has(name)) throw new Error('Missing README media '+name);
const media=tour ? [...images] : required;
for(const name of media){
    const path=resolve(root,'docs/media',name);
    const size=statSync(path).size;
    if(size<10000 || size>(name===prefix+'-hero.gif' || ['04-hero.gif','05-hero.gif','06-hero.gif'].includes(name)?8:6)*1024*1024) throw new Error('Check size of '+name);
    const data=readFileSync(path);
    if(name.endsWith('.jpg')){
        if(data.readUInt16BE(0)!==0xffd8 || data.readUInt16BE(size-2)!==0xffd9)
            throw new Error('Invalid JPEG '+name);
        continue;
    }
    if(name.endsWith('.gif') ? !/^GIF8[79]a/.test(data.toString('ascii',0,6)) ||
        !data.includes('NETSCAPE2.0\x03\x01\x00\x00\x00') : data.readUInt32BE(0)!==0x89504e47)
        throw new Error('Invalid PNG or non-looping GIF '+name);
}
const gifs=media.filter(name=>name.endsWith('.gif')).length;
console.log('Verified README downloads for '+downloadId+(winPreview?' and '+winPreview:preview?' and Preview 130AG':'')+', local guide links, '+(media.length-gifs)+' stills and '+gifs+' looping GIF'+(gifs===1?'.':'s.'));
