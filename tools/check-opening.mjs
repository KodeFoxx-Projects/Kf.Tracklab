// Verify the real-time player clock. Movie Maker uses a fixed frame clock and
// deliberately omits these events. The opening blueprint starts with the music.
import { readFileSync, statSync } from 'node:fs';

// Keep this independent timing reference in sync with approved soundtrack edits.
const cues = [
    ['Livery', 2200], ['LowFront', 4450], ['FlyBy', 5800], ['Chase', 6500],
    ['Truck', 7670], ['Overhead', 8390], ['Braking', 9195], ['Approach', 10000], ['TracksidePass', 11540],
    ['Contact', 12720], ['TitleBoom', 14390], ['Menu reveal', 16500],
];
const seconds = ms => (ms / 1000).toFixed(3) + ' s';
const millis = s => Math.round(Number(s) * 1000);
const usage = 'Usage: node tools/check-opening.mjs <tracklab-run.jsonl>';

function check(file) {
    const stat = statSync(file);
    if (!stat.isFile() || stat.size > 4 * 1024 * 1024) throw Error('Expected a TrackLab run log up to 4 MiB.');
    let splash, start, previous, index = 0, worst = 0, shot = 'Blueprint';
    const failures = [];
    for (const [i, line] of readFileSync(file, 'utf8').split(/\r?\n/).entries()) {
        if (!line.trim()) continue;
        let row;
        try { row = JSON.parse(line); } catch { throw Error(`Invalid JSON on line ${i+1}.`); }
        if (!Number.isSafeInteger(row?.ms) || typeof row.message !== 'string')
            throw Error(`Invalid run entry on line ${i+1}.`);
        const { kind, message, ms } = row;
        if (kind === 'event' && message === 'KodeFoxx splash') splash = ms;
        if (kind === 'event' && message === 'Intro started') {
            if (splash === undefined || Math.abs(ms - splash - 2400) > 50) failures.push('Missing or mistimed studio splash');
            if (start !== undefined) throw Error('Intro restarted before menu reveal.');
            start = previous = ms;
            continue;
        }
        if (start === undefined) continue;
        if (ms < previous) throw Error(`Run clock reversed on line ${i+1}.`);
        previous = ms;
        const elapsed = ms - start;
        if (kind === 'stall') {
            const duration = Number(/^Frame (\d+) ms\b/.exec(message)?.[1]);
            if (!Number.isFinite(duration)) throw Error(`Unrecognized stall on line ${i+1}.`);
            if (duration >= 150) failures.push(`${shot} at ${seconds(elapsed)} · ${duration} ms frame`);
        }
        // Detailed stall messages can be rate-limited. Use the rolling sample
        // only if even the longest possible 10 s window excludes startup.
        if (kind === 'sample') {
            const peak = Number(/\bmaxFrameMs=(\d+)\b/.exec(message)?.[1]);
            if (peak >= 150 && elapsed >= 10000 + peak)
                failures.push(`Window ending at ${seconds(elapsed)} · peak frame ${peak} ms`);
        }
        if (kind !== 'event' || !/^(Intro |Menu reveal)/.test(message)) continue;
        const match = /^(?:Intro (\w+)|(Menu reveal)) at (\d+\.\d+)s · cue (\d+\.\d+)s$/.exec(message);
        if (!match) throw Error(`Unrecognized intro event on line ${i+1}.`);
        const name = match[1] ?? match[2], [expected, target] = cues[index++];
        if (name !== expected) throw Error(`Expected ${expected} at ${seconds(target)}, got ${name}.`);
        shot = name;
        const at = millis(match[3]), cue = millis(match[4]);
        if (cue !== target) failures.push(`${name} cue changed from ${seconds(target)} to ${seconds(cue)}`);
        // Check the film clock and the actual event time. Allow one 20 Hz frame
        // for delivery and a few ms of timestamp rounding at music start.
        worst = Math.max(worst, Math.abs(at - target), Math.abs(elapsed - target));
        if (at < target || at > target + 50 || elapsed < target - 5 || elapsed > target + 50)
            failures.push(`${name} · expected ${seconds(target)}, film ${seconds(at)}, wall ${seconds(elapsed)}`);
        if (name === 'Menu reveal') break;
    }
    if (start === undefined) throw Error('Missing “Intro started”. Use --record-intro without --frame-clock.');
    if (index < cues.length) throw Error(`Incomplete opening. Expected ${cues[index][0]} next.`);
    console.log(`Blueprint → ${cues.map(([name]) => name).join(' → ')}`);
    console.log(`Menu at ${seconds(previous - start)} · largest cue offset ${worst} ms`);
    if (failures.length) throw Error(failures.join('\n'));
    console.log('PASS · All cues on time. No recorded frames of 150 ms or longer during the opening.');
}

if (process.argv.length !== 3 || process.argv[2] === '--help') {
    console.log(usage);
    process.exitCode = process.argv[2] === '--help' ? 0 : 2;
} else {
    try { check(process.argv[2]); }
    catch (error) { console.error('Opening check failed\n' + error.message); process.exitCode = 1; }
}
