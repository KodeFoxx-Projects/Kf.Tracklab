// Validate the exported sample indexes against every recorded voice.
// The offline generator writes mono 16-bit WAVs with one canonical data chunk.
import { readFileSync } from 'node:fs';
import { createHash } from 'node:crypto';
import assert from 'node:assert/strict';

const read = file => readFileSync(new URL('../Assets/Radio/' + file, import.meta.url));
const json = file => JSON.parse(read(file + '.json'));
const dialogue = Object.entries(json('Dialogue'));
const words = ['point', 'seconds', 'minus', ...Array.from({ length: 60 }, (_, i) => String(i))];
for (const cue of ['lapbest', 'firsttime', 'sector1', 'sector2', 'sector3', 'check', 'checkdriver', 'stintlaps',
    'okay', 'assist', 'paceplan', 'pacepush', 'pacenext', 'pacecare', 'pacequali', 'thanks','prepare','prepdriver','lateapex','wideentry','compromise','reference','linewin','lineback','tryline','boxdamage','park','parkreply','suspension','wheelgone','stintplan','stintreply','tyrehold','holdreply','finishlater','slipcorner','hotcorner','softpush','unsure','rephrase','better','tyreask','tyrebox','fuelask','fuelbox'])
    assert(dialogue.some(([key]) => key === cue), 'Missing dialogue ' + cue);

const spoken = new Set();
const service = ['pitentry', 'pithold', 'pitwheels', 'pitrepair', 'pitwait', 'pitgo'];
const cooling = ['brakehot', 'spraylow', 'brakeclear', 'sprayout'];
const rubber = ['offrubber', 'userubber'];
for (const cue of rubber)
    assert.equal(dialogue.find(([key]) => key === cue)?.[1].length, 3, 'Rubber line variants for ' + cue);
for (const cue of cooling)
    assert.equal(dialogue.find(([key]) => key === cue)?.[1].length, 3, 'Truck brake variants for ' + cue);
for (const cue of service) {
    const takes = dialogue.find(([key]) => key === cue)?.[1];
    assert.equal(takes?.length, 3, 'Pit variants for ' + cue);
    for (const text of takes)
        assert.equal(/\bgo, go, go!/i.test(text), cue === 'pitgo', 'Release phrase reserved for clearance');
}
for (const cue of ['impactcheck','impactreply','flatbed','takecare','carecopy','secured','garagecheck',
    'yellow1','yellow2','yellow3','double1','double2','double3','clearagain']) {
    const takes = dialogue.find(([key]) => key === cue)?.[1];
    assert(takes?.length >= 4 && takes.length <= 6, 'Need 4–6 incident variants for ' + cue);
}
for (const cue of ['raineasing','rainreturn','dryingline','standingwater','drysurface','inspectcar','aerofront','aerorear','checkbody','cooling','coolcopy','linesaved','linegain','linkgain','lineadopt'])
    assert.equal(dialogue.find(([key]) => key === cue)?.[1].length, 4, 'Radio variants for ' + cue);
for (const voice of ['Engineer', 'EngineerF', 'EngineerB', 'EngineerK', 'EngineerGP', 'EngineerGPF']) {
    const clips = new Map();
    const suffixes = ['', 'Extra', 'Pit', 'Coach', 'Impact', 'Flags', 'Technique', 'Weather', 'Forecast', 'Lessons', 'Diagnostics', 'Service', 'Cooling', 'Rubber'];
    if (voice.startsWith('EngineerGP')) suffixes.push('More');
    for (const bank of suffixes.map(suffix => voice + suffix)) {
        assert.match(read(bank + '.wav.import').toString(), /^compress\/mode=2\s*$/m, bank + ' must use QOA compression in Godot');
        const wav = read(bank + '.wav');
        assert(wav.length <= 8_000_000, bank + ' too large for export');
        assert.equal(wav.toString('ascii', 0, 4), 'RIFF');
        assert.equal(wav.toString('ascii', 8, 16), 'WAVEfmt ');
        assert.equal(wav.readUInt16LE(20), 1);
        assert.equal(wav.readUInt16LE(22), 1);
        assert.equal(wav.readUInt32LE(24), 16000);
        assert.equal(wav.readUInt16LE(34), 16);
        assert.equal(wav.toString('ascii', 36, 40), 'data');
        assert.equal(wav.readUInt32LE(40), wav.length - 44);
        let cursor = 0;
        for (const [key, [start, count]] of Object.entries(json(bank)).sort((a,b) => a[1][0] - b[1][0])) {
            assert(!clips.has(key), 'Duplicate radio cue ' + key);
            assert.equal(start, cursor, bank + ' offset ' + key);
            assert(Number.isInteger(count) && count > 0 && 44 + 2 * (start + count) <= wav.length);
            const pcm = wav.subarray(44 + 2 * start, 44 + 2 * (start + count));
            const cue = key.split('_')[0];
            if (rubber.includes(cue)) assert.equal(bank, voice + 'Rubber');
            if (cooling.includes(cue)) {
                assert.equal(bank, voice + 'Cooling');
                assert(count < 2.5 * 16000, 'Truck brake call too long ' + voice + ' ' + key);
            }
            if (service.includes(cue)) {
                assert.equal(bank, voice + 'Service');
                assert(count < 2.5 * 16000, 'Pit call too long ' + voice + ' ' + key);
            }
            if (voice === 'EngineerGPF' && ['go', 'go_2', 'go_3'].includes(key)) {
                const seconds = count / 16000;
                assert(seconds >= (key === 'go_2' ? 1.4 : 2) && seconds < 3, 'Pit release cadence ' + key);
            }
            if (words.includes(key)) {
                // RenderSpeech trims 32 ms at both ends of spoken clock tokens.
                // A missing pad clips the next consonant or the previous digit.
                const trim = 2 * 16000 * 0.032;
                assert(pcm.subarray(0, trim).every(x => x === 0) && pcm.subarray(-trim).every(x => x === 0),
                    bank + ' insufficient trim margin for ' + key);
                assert(count < 1.4 * 16000, bank + ' long pause in clock token ' + key);
            }
            let peak = 0;
            for (let i = 0; i < pcm.length; i += 2) peak = Math.max(peak, Math.abs(pcm.readInt16LE(i)));
            assert(peak > 1000, bank + ' silent phrase ' + key);
            const hash = createHash('sha256').update(pcm).digest('hex');
            assert(!spoken.has(hash), voice + ' reused recording for ' + key);
            spoken.add(hash);
            clips.set(key, hash);
            cursor += count;
        }
        assert.equal(44 + 2 * cursor, wav.length);
    }
    for (const key of words) assert(clips.has(key), voice + ' missing ' + key);
    for (const [key, lines] of dialogue) {
        assert(new Set(lines.map(s => s.trim().toLowerCase())).size >= 3, 'Need three captions for ' + key);
        const takes = lines.map((_, i) => clips.get(i ? key + '_' + (i + 1) : key));
        assert(takes.every(Boolean) && new Set(takes).size === lines.length, voice + ' missing or reused audio for ' + key);
    }
    console.log(voice + ' passed · ' + dialogue.length + ' dialogue cues · ' + clips.size + ' recordings');
}
