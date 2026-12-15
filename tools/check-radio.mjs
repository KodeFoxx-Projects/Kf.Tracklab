// Validate the exported sample indexes against both sets of recorded voices.
// The offline generator writes mono 16-bit WAVs with one canonical data chunk.
import { readFileSync } from 'node:fs';
import { createHash } from 'node:crypto';
import assert from 'node:assert/strict';

const read = file => readFileSync(new URL('../Assets/Radio/' + file, import.meta.url));
const json = file => JSON.parse(read(file + '.json'));
const dialogue = Object.entries(json('Dialogue'));
const words = ['point', 'seconds', 'minus', ...Array.from({ length: 60 }, (_, i) => String(i))];
for (const cue of ['lapbest', 'firsttime', 'sector1', 'sector2', 'sector3', 'check', 'checkdriver',
    'okay', 'assist', 'paceplan', 'pacepush', 'pacenext', 'pacecare', 'pacequali', 'thanks'])
    assert(dialogue.some(([key]) => key === cue), 'Missing dialogue ' + cue);

for (const voice of ['Engineer', 'EngineerF']) {
    const clips = new Map();
    for (const bank of [voice, voice + 'Extra']) {
        assert.match(read(bank + '.wav.import').toString(), /^compress\/mode=0\s*$/m, bank + ' must stay PCM in Godot');
        const wav = read(bank + '.wav');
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
            let peak = 0;
            for (let i = 0; i < pcm.length; i += 2) peak = Math.max(peak, Math.abs(pcm.readInt16LE(i)));
            assert(peak > 1000, bank + ' silent phrase ' + key);
            clips.set(key, createHash('sha256').update(pcm).digest('hex'));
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
